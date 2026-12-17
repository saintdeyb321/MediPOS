using System.Text.Json.Serialization;
using MediPOS.Application.Errors;
using MediPOS.Application.Modules.Catalog;
using MediPOS.Application.Modules.Catalog.ReplaceProductUnits;
using MediPOS.Application.Modules.Catalog.UpdateBusinessProductPrices;
using MediPOS.Application.Modules.IdentityAccess.OperationalAccess;
using MediPOS.Application.Modules.Purchasing.ConfirmPurchase;
using MediPOS.Application.Modules.Purchasing.CreatePurchase;
using MediPOS.Application.Modules.Purchasing.ReplacePurchaseLines;

namespace MediPOS.Application.Modules.Purchasing;

public sealed record ReviewedReceiptLine(PurchaseLineInput Line, uint ExpectedProductVersion);
public sealed record PurchasePriceChange(int LineIndex, decimal RetailPrice);
public sealed record DirectPurchaseInput(Guid? SupplierId, string? DocumentReference, IReadOnlyList<ReviewedReceiptLine> Lines,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] PurchaseTermsInput? Terms = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] IReadOnlyList<PurchasePriceChange>? PriceChanges = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] IReadOnlyList<PurchaseDistributionAllocation>? Distribution = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] bool DispatchNow = false);

public sealed class DirectPurchaseHandler(IRecoverableOperations receipts, CreatePurchaseHandler create,
    ReplacePurchaseLinesHandler replace, ConfirmPurchaseHandler confirm, IProductUnitConfigurationStore catalog,
    UpdateBusinessProductPricesHandler updatePrices, PurchaseDistribution distribution)
{
    public const string ReceiptKind = "purchase-receipt-v1";

    public Task<PostedDocument> HandleAsync(Guid tenantId, Guid branchId, Guid actorId, Guid requestId,
        DirectPurchaseInput input, CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(input);
        if (requestId == Guid.Empty || input.Lines is not { Count: > 0 and <= 200 } ||
            input.Lines.Any(row => row?.Line is null || row.ExpectedProductVersion == 0) ||
            (input.DispatchNow && input.Distribution is not { Count: > 0 }))
            throw new ApplicationErrorException(ApplicationErrors.InvalidRequest);
        var priceChanges = input.PriceChanges ?? [];
        if (priceChanges.Count > input.Lines.Count || priceChanges.Any(change => change is null || change.LineIndex < 0 || change.LineIndex >= input.Lines.Count) ||
            priceChanges.Select(change => input.Lines[change.LineIndex].Line.BusinessProductId).Distinct().Count() != priceChanges.Count)
            throw new ApplicationErrorException(ApplicationErrors.InvalidRequest);
        return RecoverablePosting.ExecuteAsync(receipts, tenantId, branchId, requestId, ReceiptKind, input, async ct =>
        {
            // The receipt owns the commit. All three handlers enlist through TenantLicenseProvisioning.
            var draft = await create.HandleAsync(new(tenantId, branchId, input.SupplierId, input.DocumentReference, actorId, input.Terms), ct).ConfigureAwait(false);
            foreach (var group in input.Lines.GroupBy(row => row.Line.BusinessProductId).OrderBy(group => group.Key))
            {
                var state = await catalog.LockAsync(tenantId, group.Key, ct).ConfigureAwait(false);
                if (state is null || group.Any(row => row.ExpectedProductVersion != state.Version))
                    throw new ApplicationErrorException(CatalogErrors.ConcurrentChange);
            }
            var lines = await replace.HandleAsync(new(tenantId, draft.Id, input.Lines.Select(row => row.Line).ToArray(),
                actorId, PurchaseRevision.For(draft.Id, [])), ct).ConfigureAwait(false);
            var result = await confirm.HandleAsync(new(tenantId, draft.Id, actorId, PurchaseRevision.For(draft.Id, lines)), ct).ConfigureAwait(false);
            foreach (var change in priceChanges.OrderBy(change => input.Lines[change.LineIndex].Line.BusinessProductId))
            {
                var line = lines[change.LineIndex];
                await updatePrices.HandleAsync(new(tenantId, line.BusinessProductId, change.RetailPrice, null, actorId,
                    PreserveWholesale: true, SourcePurchaseLineId: line.Id), ct).ConfigureAwait(false);
            }
            if (input.Distribution is { Count: > 0 } plan)
                await distribution.PlanAsync(tenantId, branchId, actorId, result.Id, input.Lines, lines, plan, input.DispatchNow, ct).ConfigureAwait(false);
            return result.Id;
        }, token);
    }
}
