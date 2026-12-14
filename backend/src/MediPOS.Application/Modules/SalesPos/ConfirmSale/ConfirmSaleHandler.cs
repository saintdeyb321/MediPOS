using System.Diagnostics;
using System.Text.Json;
using MediPOS.Application.Errors;
using MediPOS.Application.Modules.AuditSupport;
using MediPOS.Application.Modules.Cash;
using MediPOS.Application.Modules.Catalog;
using MediPOS.Application.Modules.Catalog.ReplaceProductUnits;
using MediPOS.Application.Modules.Commissions;
using MediPOS.Application.Modules.IdentityAccess.OperationalAccess;
using MediPOS.Application.Modules.Inventory;
using MediPOS.Domain.Modules.AuditSupport;
using MediPOS.Domain.Modules.Cash;
using MediPOS.Domain.Modules.Catalog;
using MediPOS.Domain.Modules.Commissions;
using MediPOS.Domain.Modules.Inventory;
using MediPOS.Domain.Modules.SalesPos;
using MediPOS.SharedKernel;

namespace MediPOS.Application.Modules.SalesPos.ConfirmSale;

public sealed record SalePaymentInput(PaymentMethod Method, decimal Amount);
public sealed record ConfirmSaleCommand(Guid TenantId, Guid BranchId, Guid SaleId, uint ExpectedVersion, IReadOnlyList<SalePaymentInput> Payments);
public sealed record SalePaymentDetails(Guid SalePaymentId, PaymentMethod Method, decimal Amount);
public sealed record ConfirmSaleResult(Guid SaleId, decimal TotalAmount, DateTimeOffset ConfirmedAt, uint Version, IReadOnlyList<SalePaymentDetails> Payments);

public sealed class ConfirmSaleHandler(ResolveAccessContextHandler resolver, ISaleDraftStore drafts,
    IFindOpenCashSession cashSessions, ISaleCheckoutTransaction transactions, IBusinessProductStore products, TimeProvider clock, IProductUnitConfigurationStore? catalog = null, PresentationPricingOptions? pricing = null)
{
    private static readonly ActivitySource Activities = new("MediPOS.Performance.Sale");

    public async Task<ConfirmSaleResult> HandleAsync(ConfirmSaleCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        if (command.SaleId == Guid.Empty || command.ExpectedVersion == 0) throw new ApplicationErrorException(ApplicationErrors.InvalidRequest);
        var inputs = ValidatePayments(command.Payments);
        RequireCentPayments(inputs);

        using var accessRead = Activities.StartActivity("sale.access.initial");
        var access = await SaleDraftAccess.ResolveAsync(resolver, command.TenantId, command.BranchId, clock.GetUtcNow(), cancellationToken).ConfigureAwait(false);
        accessRead?.Stop();
        using var draftRead = Activities.StartActivity("sale.draft-read");
        var draft = await drafts.FindAsync(access.TenantId, command.BranchId, command.SaleId, cancellationToken).ConfigureAwait(false)
            ?? throw new ApplicationErrorException(SalesPosErrors.DraftNotFound);
        SaleDraftAccess.RequireSeller(draft.Sale, access);
        if (draft.Version != command.ExpectedVersion) throw new ApplicationErrorException(SalesPosErrors.ConcurrentEdit);
        draftRead?.Stop();
        using var cashRead = Activities.StartActivity("sale.cash-read");
        await SaleDraftAccess.RequireOpenCashAsync(cashSessions, access, draft.Sale.CashSessionId, cancellationToken).ConfigureAwait(false);
        cashRead?.Stop();
        using var locks = Activities.StartActivity("sale.cash-sale-locks");
        await using var scope = await transactions.BeginAsync(access.TenantId, command.BranchId, access.MembershipId,
            draft.Sale.CashSessionId, draft.Sale.Id, cancellationToken).ConfigureAwait(false);
        locks?.Stop();
        if (scope.Version != command.ExpectedVersion) throw new ApplicationErrorException(SalesPosErrors.ConcurrentEdit);
        if (pricing?.Enabled == true || scope.Sale.Lines.Any(line => line.PresentationPriceVersion.HasValue))
        {
            if (pricing?.Enabled != true || catalog is null) throw new ApplicationErrorException(CatalogErrors.ConcurrentChange);
            foreach (var group in scope.Sale.Lines.GroupBy(line => line.BusinessProductId).OrderBy(group => group.Key))
            {
                var state = await catalog.LockAsync(access.TenantId, group.Key, cancellationToken).ConfigureAwait(false)
                    ?? throw new ApplicationErrorException(CatalogErrors.ConcurrentChange);
                var product = await products.FindAsync(access.TenantId, group.Key, cancellationToken).ConfigureAwait(false)
                    ?? throw new ApplicationErrorException(CatalogErrors.ConcurrentChange);
                foreach (var line in group)
                {
                    var unit = state.Units.SingleOrDefault(value => value.Id == line.ProductUnitIdSnapshot)
                        ?? throw new ApplicationErrorException(CatalogErrors.ConcurrentChange);
                    PresentationSaleReview.Revalidate(line, product, unit, true, state.Version);
                }
            }
        }
        return await new SaleConfirmationPosting(resolver, products, clock).ExecuteAsync(scope, inputs, cancellationToken).ConfigureAwait(false);
    }

    internal static SalePaymentInput[] ValidatePayments(IReadOnlyList<SalePaymentInput> payments)
    {
        if (payments is null || payments.Count == 0) throw new ApplicationErrorException(SalesPosErrors.InvalidPayments);
        if (payments.Count > 5) throw new ApplicationErrorException(SalesPosErrors.DuplicatePaymentMethod);
        var inputs = payments.ToArray();
        if (inputs.Any(payment => payment is null || !Enum.IsDefined(payment.Method) || !SalePayment.IsValidAmount(payment.Amount)))
            throw new ApplicationErrorException(SalesPosErrors.InvalidPayments);
        if (inputs.Select(payment => payment.Method).Distinct().Count() != inputs.Length)
            throw new ApplicationErrorException(SalesPosErrors.DuplicatePaymentMethod);
        return inputs;
    }

    internal static void RequireCentPayments(IEnumerable<SalePaymentInput> payments)
    {
        if (payments.Any(payment => !ExactMoney.IsCentAmount(payment.Amount)))
            throw new ApplicationErrorException(SalesPosErrors.PaymentPrecision);
    }
}
