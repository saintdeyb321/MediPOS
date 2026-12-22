using System.Diagnostics;
using System.Text.Json;
using System.Text.Json.Nodes;
using MediPOS.Application.Errors;
using MediPOS.Application.Modules.AuditSupport;
using MediPOS.Application.Modules.Cash;
using MediPOS.Application.Modules.Catalog;
using MediPOS.Application.Modules.Commissions;
using MediPOS.Application.Modules.IdentityAccess.OperationalAccess;
using MediPOS.Application.Modules.Inventory;
using MediPOS.Domain.Modules.AuditSupport;
using MediPOS.Domain.Modules.Cash;
using MediPOS.Domain.Modules.Catalog;
using MediPOS.Domain.Modules.Commissions;
using MediPOS.Domain.Modules.Inventory;
using MediPOS.Domain.Modules.SalesPos;

namespace MediPOS.Application.Modules.SalesPos.ConfirmSale;

public sealed record SaleConfirmationOrigin(Guid SyncEventId, Guid ClientEventId, Guid DeviceId, DateTimeOffset ClientOccurredAtUtc, DateOnly ClientLocalDate, string ClientTimeZoneId, DateTimeOffset ReceivedAtUtc);

// Shared confirmation rules; the scope owns persistence and determines whether it commits or enlists.
public sealed class SaleConfirmationPosting(ResolveAccessContextHandler resolver, IBusinessProductStore products, TimeProvider clock)
{
    private static readonly ActivitySource Activities = new("MediPOS.Performance.Sale");
    private static readonly TimeZoneInfo Lima = TimeZoneInfo.FindSystemTimeZoneById("America/Lima");
    public async Task<ConfirmSaleResult> ExecuteAsync(ISaleCheckoutScope scope, IReadOnlyList<SalePaymentInput> paymentsInput, CancellationToken cancellationToken, Func<CancellationToken, Task>? revalidateSnapshots = null, SaleConfirmationOrigin? origin = null)
    {
        var sale = scope.Sale;
        var inputs = paymentsInput.ToArray();
        using var lockedAccessRead = Activities.StartActivity("sale.access.locked");
        var lockedAccess = await SaleDraftAccess.ResolveAsync(resolver, sale.TenantId, sale.BranchId, clock.GetUtcNow(), cancellationToken).ConfigureAwait(false);
        SaleDraftAccess.RequireSeller(sale, lockedAccess);
        RequireCash(scope, lockedAccess);
        ValidateDraft(sale);
        if (origin is null && sale.Lines.Any(line => !line.HasCommercialAmounts()))
            throw new ApplicationErrorException(SalesPosErrors.LegacyDraftPrecision);
        lockedAccessRead?.Stop();
        var payments = inputs.Select(input => SalePayment.Create(sale, input.Method, input.Amount)).ToArray();
        if (payments.Sum(payment => payment.Amount) != sale.TotalAmount)
            throw new ApplicationErrorException(SalesPosErrors.PaymentTotalMismatch);

        // One statement captures a coherent configuration version; a concurrent Owner change affects a later checkout.
        using var commissionRead = Activities.StartActivity("sale.commission-snapshot");
        var commissionConfiguration = await scope.ReadCommissionConfigurationAsync(cancellationToken).ConfigureAwait(false);
        ValidateCommissionConfiguration(sale, commissionConfiguration);
        commissionRead?.Stop();
        // Preflight exact arithmetic before stock lock waits; eligibility is re-evaluated at the final ConfirmedAt.
        if (commissionConfiguration.IsEnabled)
            foreach (var line in sale.Lines)
            {
                var rule = commissionConfiguration.Rules.SingleOrDefault(rule => rule.BusinessProductId == line.BusinessProductId && rule.AppliesAt(clock.GetUtcNow()));
                if (rule is not null) CalculateCommission(line, rule);
            }

        var today = LocalDate(clock.GetUtcNow());
        var groups = sale.Lines.GroupBy(line => line.BusinessProductId).OrderBy(group => group.Key).ToArray();
        var productIds = groups.Select(group => group.Key).ToArray();
        using var preflightRead = Activities.StartActivity("sale.product-preflight");
        var catalog = await products.ReadByIdsAsync(sale.TenantId, productIds, cancellationToken).ConfigureAwait(false);
        preflightRead?.Stop();
        var selections = new List<(Guid ProductId, ProductType ProductType, IReadOnlyList<InventoryLot> Lots)>();
        foreach (var group in groups)
        {
            var product = RequireProduct(catalog, sale.TenantId, group.Key);
            var lockedProductType = product.ProductType;
            if (lockedProductType == ProductType.Medicine && group.Any(line => line.ConversionToBaseSnapshot != 1m))
                throw new ApplicationErrorException(SalesPosErrors.UnverifiedPackage);
            decimal required;
            try { required = SaleStockAllocation.RequiredQuantity(group); }
            catch (ArithmeticException) { throw new ApplicationErrorException(SalesPosErrors.InconsistentDraft); }
            using var lotsRead = Activities.StartActivity("sale.lot-locks");
            IReadOnlyList<InventoryLot> lots;
            try { lots = await scope.LockLotsAsync(product.Id, lockedProductType, required, today, cancellationToken).ConfigureAwait(false); }
            catch (ArithmeticException) { throw new ApplicationErrorException(SalesPosErrors.InconsistentDraft); }
            lotsRead?.Stop();
            selections.Add((product.Id, lockedProductType, lots));
        }
        // Re-evaluate after potentially long lock waits; never commit with an expired license/schedule/date policy.
        using var recheckRead = Activities.StartActivity("sale.product-recheck");
        var currentCatalog = await products.ReadByIdsAsync(sale.TenantId, productIds, cancellationToken).ConfigureAwait(false);
        recheckRead?.Stop();
        foreach (var selection in selections)
        {
            var product = RequireProduct(currentCatalog, sale.TenantId, selection.ProductId);
            if (product.ProductType != selection.ProductType) throw new ApplicationErrorException(SalesPosErrors.ProductUnavailable);
        }
        if (revalidateSnapshots is not null) await revalidateSnapshots(cancellationToken).ConfigureAwait(false);
        var now = clock.GetUtcNow();
        using var finalAccessRead = Activities.StartActivity("sale.access.final");
        var finalAccess = await SaleDraftAccess.ResolveAsync(resolver, sale.TenantId, sale.BranchId, now, cancellationToken).ConfigureAwait(false);
        SaleDraftAccess.RequireSeller(sale, finalAccess);
        RequireCash(scope, finalAccess);
        if (LocalDate(now) != today) throw new ApplicationErrorException(SalesPosErrors.CheckoutWindowChanged);
        finalAccessRead?.Stop();
        using var posting = Activities.StartActivity("sale.posting-and-commit");
        var movements = new List<StockMovement>();
        CommissionEntry[] commissions;
        try
        {
            var lines = sale.Lines.ToDictionary(line => line.Id);
            foreach (var selection in selections)
            {
                var lots = selection.Lots.ToDictionary(lot => lot.Id);
                foreach (var allocation in SaleStockAllocation.Plan(sale, selection.ProductId, selection.ProductType, selection.Lots, today))
                    movements.Add(StockMovement.Sell(lots[allocation.InventoryLotId], sale, lines[allocation.SaleLineId], allocation.QuantityBase, finalAccess.UserId, now));
            }
            sale.Confirm(payments, now);
            commissions = commissionConfiguration.IsEnabled
                ? sale.Lines.Select(line => (Line: line, Rule: commissionConfiguration.Rules.SingleOrDefault(rule => rule.BusinessProductId == line.BusinessProductId && rule.AppliesAt(sale.ConfirmedAt!.Value))))
                    .Where(value => value.Rule is not null && CalculateCommission(value.Line, value.Rule) > 0)
                    .Select(value => CommissionEntry.Earn(sale, value.Line, value.Rule!, sale.ConfirmedAt!.Value)).ToArray()
                : [];
            sale.RecordCommissionPosting(commissions.Length);
        }
        catch (InsufficientStockException) { throw new ApplicationErrorException(InventoryErrors.InsufficientStock); }
        catch (Exception error) when (error is ArgumentException or ArithmeticException or InvalidOperationException)
        { throw new ApplicationErrorException(SalesPosErrors.InconsistentDraft); }
        var auditState = JsonSerializer.Serialize(new
        {
            branchId = sale.BranchId,
            sellerMembershipId = sale.SellerMembershipId,
            cashSessionId = sale.CashSessionId,
            totalAmount = sale.TotalAmount,
            lineCount = sale.Lines.Count,
            paymentMethods = payments.Select(payment => PaymentMethodCodes.ToCode(payment.Method)).Order(StringComparer.Ordinal).ToArray(),
            confirmedAt = sale.ConfirmedAt!.Value,
            commissionEntryCount = commissions.Length,
            totalCommissionAmount = commissions.Sum(entry => entry.Amount),
        });
        if (origin is not null)
        {
            var state = JsonNode.Parse(auditState)!.AsObject();
            state["offlineOrigin"] = JsonSerializer.SerializeToNode(origin);
            auditState = state.ToJsonString();
        }
        var audit = AuditTrail.Record(sale.TenantId, finalAccess.UserId, AuditAction.SaleConfirmed, sale.Id, sale.ConfirmedAt!.Value, null, auditState);
        var version = await scope.CompleteAsync(payments, movements, commissions, audit, cancellationToken).ConfigureAwait(false);
        return new(sale.Id, sale.TotalAmount, sale.ConfirmedAt!.Value, version,
            payments.Select(payment => new SalePaymentDetails(payment.Id, payment.Method, payment.Amount)).ToArray());
    }

    private static DateOnly LocalDate(DateTimeOffset instant) => DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(instant, Lima).DateTime);

    private static decimal CalculateCommission(SaleLine line, CommissionRule rule)
    {
        try { return CommissionCalculation.Calculate(line, rule); }
        catch (Exception error) when (error is ArgumentException or ArithmeticException)
        { throw new ApplicationErrorException(new("commissions.invalid_amount", ErrorCategory.Validation, "Commission exceeds the supported exact monetary range.")); }
    }

    private static void ValidateCommissionConfiguration(Sale sale, CommissionConfigurationSnapshot configuration)
    {
        if (!configuration.IsEnabled) return;
        if (configuration.Rules.Any(rule => rule.TenantId != sale.TenantId || !rule.IsActive || !sale.Lines.Any(line => line.BusinessProductId == rule.BusinessProductId)) ||
            configuration.Rules.Select(rule => rule.BusinessProductId).Distinct().Count() != configuration.Rules.Count)
            throw new ApplicationErrorException(new("commissions.corrupted_configuration", ErrorCategory.Conflict, "Commission configuration is inconsistent."));
        try { foreach (var rule in configuration.Rules) rule.Validate(); }
        catch (ArgumentException) { throw new ApplicationErrorException(new("commissions.corrupted_configuration", ErrorCategory.Conflict, "Commission configuration is inconsistent.")); }
    }

    private static void RequireCash(ISaleCheckoutScope scope, AccessContext access)
    {
        var cash = scope.CashSession;
        if (cash.Status != CashSessionStatus.Open) throw new ApplicationErrorException(SalesPosErrors.CashSessionRequired);
        if (cash.TenantId != access.TenantId || cash.BranchId != access.BranchId || cash.MembershipId != access.MembershipId || cash.Id != scope.Sale.CashSessionId)
            throw new ApplicationErrorException(SalesPosErrors.CashSessionMismatch);
    }

    private static void ValidateDraft(Sale sale)
    {
        try { sale.ValidateForCheckout(); }
        catch (Exception error) when (error is ArgumentException or ArithmeticException or InvalidOperationException)
        { throw new ApplicationErrorException(SalesPosErrors.InconsistentDraft); }
    }

    private static BusinessProduct RequireProduct(IReadOnlyDictionary<Guid, BusinessProduct> catalog, Guid tenantId, Guid productId)
    {
        if (!catalog.TryGetValue(productId, out var product) || product.Id != productId || product.TenantId != tenantId ||
            !product.IsActive || !Enum.IsDefined(product.ProductType))
            throw new ApplicationErrorException(SalesPosErrors.ProductUnavailable);
        return product;
    }
}
