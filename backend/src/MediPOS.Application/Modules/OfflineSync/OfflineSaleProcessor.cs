using MediPOS.Application.Errors;
using MediPOS.Application.Modules.Catalog;
using MediPOS.Application.Modules.Catalog.ReplaceProductUnits;
using MediPOS.Application.Modules.IdentityAccess.OperationalAccess;
using MediPOS.Application.Modules.SalesPos;
using MediPOS.Application.Modules.SalesPos.ConfirmSale;
using MediPOS.Domain.Modules.OfflineSync;
using MediPOS.Domain.Modules.SalesPos;

namespace MediPOS.Application.Modules.OfflineSync;

public sealed record OfflineSaleOutcome(string Status, string Code, Guid? ReferenceId);

// The caller owns the Device -> Event reservation and terminal commit.
public sealed class OfflineSaleProcessor(ResolveAccessContextHandler resolver, ISyncDeviceStore devices,
    IBusinessProductStore products, IProductUnitStore units, IOfflineSaleCheckoutTransaction checkout,
    SaleConfirmationPosting posting, IOfflineSaleConflictStore conflicts, TimeProvider clock, IProductUnitConfigurationStore? catalog = null, PresentationPricingOptions? pricing = null)
{
    public async Task<OfflineSaleOutcome> ProcessAsync(ISyncEventReservation reservation, CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(reservation);
        var receipt = reservation.Receipt;
        var presented = receipt.EventType == SyncEvent.OfflineSaleV2 && receipt.SchemaVersion == 2;
        if (receipt.ProcessingStatus != "pending" || (!presented && (receipt.EventType != SyncEvent.OfflineSaleV1 || receipt.SchemaVersion != 1)))
            throw new InvalidOperationException("Process only a reserved pending offline sale.");
        if (presented && (pricing?.Enabled != true || catalog is null))
            throw SyncAccess.Error("sync.pricing_unavailable", ErrorCategory.Conflict);
        var device = await devices.FindAsync(receipt.TenantId, receipt.DeviceId, token).ConfigureAwait(false)
            ?? throw SyncAccess.Error("sync.device_not_found", ErrorCategory.NotFound);
        var access = await SyncAccess.RequireAsync(resolver, receipt.TenantId, device.BranchId, clock, token).ConfigureAwait(false);
        SyncAccess.RequireDevice(device, access);
        if (device.RegisteredByMembershipId != access.MembershipId) throw SyncAccess.Error("sync.device_denied", ErrorCategory.Forbidden);
        OfflineSalePayload payload;
        try { payload = OfflineSalePayloadPolicy.Read(receipt.Payload, receipt.SchemaVersion); }
        catch (ApplicationErrorException error) when (error.Error.Code == "sync.sale_payload_invalid")
        { return new("rejected", error.Error.Code, null); }
        if (payload.BranchId != device.BranchId) return new("rejected", "sync.sale_branch_mismatch", null);
        var draft = Sale.CreateDraft(receipt.TenantId, device.BranchId, device.RegisteredByMembershipId, payload.CashSessionId, SyncEvent.ServerTime(clock.GetUtcNow()));
        draft.LinkOfflineEvent(receipt.Id);
        try
        {
            if (!presented) await PrepareLinesAsync(token).ConfigureAwait(false);
            // The v2 preparation takes catalog locks after the drawer, before inserting lines or locking lots.
            await using var scope = await checkout.BeginAsync(draft, token, presented ? PrepareLinesAsync : null).ConfigureAwait(false);
            await posting.ExecuteAsync(scope, OfflineSalePayloadPolicy.PaymentInputs(payload), token,
                presented ? null : async cancellation => { _ = await ReadLinesAsync(draft, payload, false, cancellation).ConfigureAwait(false); },
                new(receipt.Id, receipt.EventId, receipt.DeviceId, receipt.ClientOccurredAtUtc, receipt.ClientLocalDate,
                    receipt.ClientTimeZoneId, receipt.ReceivedAtUtc)).ConfigureAwait(false);
            return new("accepted", "sync.sale_accepted", draft.Id);

            async Task PrepareLinesAsync(CancellationToken cancellation)
            {
                var lines = await ReadLinesAsync(draft, payload, presented, cancellation).ConfigureAwait(false);
                draft.ReplaceLines(lines, draft.CreatedAt);
                if (draft.TotalAmount != payload.TotalAmountSnapshot) throw SyncAccess.Error("sync.sale_payload_invalid");
            }
        }
        catch (ApplicationErrorException error) when (error.Error.Code == "sync.sale_payload_invalid")
        { return new("rejected", error.Error.Code, null); }
        catch (ApplicationErrorException error) when (ConflictType(error.Error.Code) is not null)
        {
            var type = ConflictType(error.Error.Code)!;
            var conflict = OfflineSaleConflict.Detect(receipt, device.BranchId, type, "sync.sale_" + type, clock.GetUtcNow());
            await conflicts.AddAsync(conflict, token).ConfigureAwait(false);
            return new("conflict", conflict.ConflictCode, conflict.Id);
        }
        // Access losses and database failures abort without an invented commercial result; pending recovery is by UUID.
    }

    private async Task<IReadOnlyList<SaleLine>> ReadLinesAsync(Sale draft, OfflineSalePayload payload, bool presented, CancellationToken token)
    {
        var result = new List<SaleLine>();
        var states = new Dictionary<Guid, ProductUnitState>();
        if (presented)
            foreach (var id in payload.Lines.Select(line => line.BusinessProductId).Distinct().Order())
            {
                var locked = await catalog!.LockAsync(draft.TenantId, id, token).ConfigureAwait(false)
                    ?? throw SyncAccess.Error("sync.sale_unit_or_price_changed");
                states.Add(id, locked);
            }
        foreach (var input in payload.Lines)
        {
            var state = states.GetValueOrDefault(input.BusinessProductId);
            var product = await products.FindAsync(draft.TenantId, input.BusinessProductId, token).ConfigureAwait(false);
            if (product is null || product.TenantId != draft.TenantId || !product.IsActive) throw SyncAccess.Error("sync.sale_product_unavailable");
            var options = state?.Units ?? await units.FindAsync(draft.TenantId, product.Id, token).ConfigureAwait(false);
            var unit = options.SingleOrDefault(unit => unit.Id == input.ProductUnitId && unit.TenantId == draft.TenantId &&
                unit.BusinessProductId == product.Id && unit.IsActive);
            if (unit is null || unit.ConversionToBase != input.ConversionToBaseSnapshot)
                throw SyncAccess.Error("sync.sale_unit_or_price_changed");
            var kind = OfflineSalePayloadPolicy.Price(input.PriceKind);
            var review = input.PresentationPriceVersion is { } version ? new PresentationPriceReview(version, input.UnitPriceSnapshot, input.ConversionToBaseSnapshot) : null;
            var price = SalePrice.Resolve(product, kind, presented ? unit.SalePrices() : null);
            if (price is null || price.Value.Amount != input.UnitPriceSnapshot || price.Value.PerPresentation != (review is not null))
                throw SyncAccess.Error("sync.sale_unit_or_price_changed");
            try { result.Add(PresentationSaleReview.Create(draft, product, unit, input.Quantity, kind, presented, state?.Version ?? 0, review, payload.UsesCommercialCents())); }
            catch (ApplicationErrorException error) when (error.Error == CatalogErrors.ConcurrentChange || error.Error == SalesPosErrors.WholesaleUnavailable || error.Error == SalesPosErrors.LegacyPricePrecision)
            { throw SyncAccess.Error("sync.sale_unit_or_price_changed"); }
            catch (Exception error) when (error is ArgumentException or ArithmeticException) { throw SyncAccess.Error("sync.sale_inconsistent_payload"); }
        }
        return result;
    }

    private static string? ConflictType(string code) => code switch
    {
        "inventory.insufficient_stock" => "insufficient_stock",
        "inventory.expired_stock" => "expired_stock",
        "sale.open_cash_session_required" or "sale.cash_session_mismatch" => "cash_session_unavailable",
        "sale.product_unavailable" or "sync.sale_product_unavailable" => "product_unavailable",
        "sync.sale_unit_or_price_changed" => "unit_or_price_changed",
        "sale.inconsistent_draft" or "sync.sale_inconsistent_payload" => "inconsistent_payload",
        "sale.checkout_window_changed" => "access_requires_review",
        _ => null,
    };
}
