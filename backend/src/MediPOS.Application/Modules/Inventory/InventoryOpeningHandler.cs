using System.Text.Json;
using System.Text.Json.Serialization;
using MediPOS.Application.Errors;
using MediPOS.Application.Modules.AuditSupport;
using MediPOS.Application.Modules.Catalog;
using MediPOS.Application.Modules.Catalog.ReplaceProductUnits;
using MediPOS.Application.Modules.IdentityAccess.OperationalAccess;
using MediPOS.Application.Modules.Purchasing;
using MediPOS.Application.Modules.TenancyLicensing;
using MediPOS.Domain.Modules.AuditSupport;
using MediPOS.Domain.Modules.Catalog;
using MediPOS.Domain.Modules.Inventory;

namespace MediPOS.Application.Modules.Inventory;

public sealed record InventoryOpeningRow([property: JsonRequired] string ProductCode, [property: JsonRequired] decimal QuantityBase, [property: JsonRequired] decimal UnitCostBase,
    string? BatchNumber, DateOnly? ExpirationDate);
public sealed record InventoryOpeningInput(string Reference, IReadOnlyList<InventoryOpeningRow> Rows);
public sealed record ReviewedOpeningRow(string ProductCode, Guid ProductUnitId, uint ExpectedProductVersion, decimal Quantity,
    decimal UnitCost, string? BatchNumber, DateOnly? ExpirationDate);
public sealed record ReviewedOpeningInput(string Reference, IReadOnlyList<ReviewedOpeningRow> Rows,
    IReadOnlyList<PurchaseDistributionAllocation>? Distribution = null, bool DispatchNow = false);

public interface IInventoryOpeningWorkbook
{
    byte[] Template();
    IReadOnlyList<InventoryOpeningRow> Read(Stream file, CancellationToken token);
}

public interface IInventoryOpeningStore
{
    Task<IReadOnlyList<BusinessProduct>> FindProductsAsync(Guid tenant, IReadOnlyList<string> codes, CancellationToken token);
    Task<bool> ContainsReferenceAsync(Guid tenant, Guid branch, string reference, CancellationToken token);
    Task StageAsync(InventoryOpening document, AuditLog audit, CancellationToken token);
}

public sealed class InventoryOpeningHandler(IRecoverableOperations operations, ITenantOperationAuthorizer authorization,
    ITenantLicenseProvisioning licensing, IInventoryOpeningStore store, IProductUnitConfigurationStore products, TimeProvider time,
    PurchaseDistribution? distribution = null)
{
    public const string ReceiptKind = "inventory-opening-v1";
    public static readonly ApplicationError InvalidRows = new("inventory.opening_invalid_rows", ErrorCategory.Validation, "Review the opening inventory rows.");
    private static readonly ApplicationError ReferenceUsed = new("inventory.opening_reference_used", ErrorCategory.Conflict, "An opening document already uses this reference.");

    public async Task<IReadOnlyList<InventoryOpeningRow>> PreviewAsync(Guid tenant, Guid branch, Guid actor,
        IReadOnlyList<InventoryOpeningRow> rows, CancellationToken token)
    {
        await AuthorizeAsync(tenant, branch, actor, token).ConfigureAwait(false);
        var normalized = Normalize(rows);
        var catalog = await ReadProductsAsync(tenant, normalized, token).ConfigureAwait(false);
        CreateDocument(tenant, branch, actor, "Preview", normalized, catalog);
        return normalized;
    }

    public Task<PostedDocument> ReceiveAsync(Guid tenant, Guid branch, Guid actor, Guid key,
        InventoryOpeningInput input, CancellationToken token)
    {
        if (string.IsNullOrWhiteSpace(input.Reference) || input.Reference.Trim().Length > 256)
            throw new ApplicationErrorException(InvalidRows);
        var normalized = input with { Reference = input.Reference.Trim(), Rows = Normalize(input.Rows) };
        return RecoverablePosting.ExecuteAsync(operations, tenant, branch, key, ReceiptKind, normalized, async ct =>
        {
            await using var license = await licensing.BeginAsync(tenant, ct).ConfigureAwait(false)
                ?? throw new ApplicationErrorException(ApplicationErrors.LicenseNotFound);
            await AuthorizeAsync(tenant, branch, actor, ct).ConfigureAwait(false);
            if (await store.ContainsReferenceAsync(tenant, branch, normalized.Reference, ct).ConfigureAwait(false))
                throw new ApplicationErrorException(ReferenceUsed);
            var before = await ReadProductsAsync(tenant, normalized.Rows, ct).ConfigureAwait(false);
            foreach (var id in before.Values.Select(product => product.Id).Order())
                if (await products.LockAsync(tenant, id, ct).ConfigureAwait(false) is null)
                    throw new ApplicationErrorException(InvalidRows);
            var catalog = await ReadProductsAsync(tenant, normalized.Rows, ct).ConfigureAwait(false);
            if (catalog.Any(pair => before[pair.Key].Id != pair.Value.Id))
                throw new ApplicationErrorException(InvalidRows);
            await AuthorizeAsync(tenant, branch, actor, ct).ConfigureAwait(false);
            var document = CreateDocument(tenant, branch, actor, normalized.Reference, normalized.Rows, catalog);
            await StageAsync(document, ct).ConfigureAwait(false);
            await license.CompleteAsync(ct).ConfigureAwait(false);
            return document.Id;
        }, token);
    }

    public Task<PostedDocument> ReceiveReviewedAsync(Guid tenant, Guid branch, Guid actor, Guid key, ReviewedOpeningInput input, CancellationToken token)
    {
        if (string.IsNullOrWhiteSpace(input.Reference) || input.Reference.Trim().Length > 256 ||
            input.Rows is not { Count: > 0 and <= InventoryOpening.MaximumLines } ||
            input.DispatchNow && input.Distribution is not { Count: > 0 } ||
            input.Rows.Any(row => row is null || string.IsNullOrWhiteSpace(row.ProductCode) || row.ProductCode.Trim().Length > 64 ||
                row.ProductUnitId == Guid.Empty || row.ExpectedProductVersion == 0 || row.Quantity <= 0))
            throw new ApplicationErrorException(InvalidRows);
        var request = input with { Reference = input.Reference.Trim(), Rows = input.Rows.Select(row => row with { ProductCode = row.ProductCode.Trim() }).ToArray() };
        return RecoverablePosting.ExecuteAsync(operations, tenant, branch, key, ReceiptKind, request, async ct =>
        {
            await using var license = await licensing.BeginAsync(tenant, ct).ConfigureAwait(false)
                ?? throw new ApplicationErrorException(ApplicationErrors.LicenseNotFound);
            await AuthorizeAsync(tenant, branch, actor, ct).ConfigureAwait(false);
            if (await store.ContainsReferenceAsync(tenant, branch, request.Reference, ct).ConfigureAwait(false))
                throw new ApplicationErrorException(ReferenceUsed);
            var observed = request.Rows.Select(row => new InventoryOpeningRow(row.ProductCode, row.Quantity, row.UnitCost, row.BatchNumber, row.ExpirationDate)).ToArray();
            var before = await ReadProductsAsync(tenant, observed, ct).ConfigureAwait(false);
            var states = new Dictionary<Guid, ProductUnitState>();
            foreach (var id in before.Values.Select(product => product.Id).Order())
                states.Add(id, await products.LockAsync(tenant, id, ct).ConfigureAwait(false)
                    ?? throw new ApplicationErrorException(InvalidRows));
            var catalog = await ReadProductsAsync(tenant, observed, ct).ConfigureAwait(false);
            if (catalog.Any(pair => before[pair.Key].Id != pair.Value.Id))
                throw new ApplicationErrorException(InvalidRows);
            var factors = new decimal[observed.Length];
            for (var index = 0; index < observed.Length; index++)
            {
                var row = request.Rows[index];
                var state = states[catalog[row.ProductCode].Id];
                var unit = state.Units.SingleOrDefault(item => item.Id == row.ProductUnitId && item.IsActive);
                if (state.Version != row.ExpectedProductVersion || unit is null)
                    throw new ApplicationErrorException(CatalogErrors.ConcurrentChange);
                factors[index] = unit.ConversionToBase;
                try
                {
                    var baseCost = decimal.Round(row.UnitCost / unit.ConversionToBase, 4);
                    if (baseCost * unit.ConversionToBase != row.UnitCost) throw new ArgumentException("Opening cost cannot be converted exactly.");
                    observed[index] = observed[index] with { QuantityBase = ProductUnit.ConvertExactly(row.Quantity, unit.ConversionToBase), UnitCostBase = baseCost };
                }
                catch (Exception error) when (error is ArgumentException or ArithmeticException) { throw new ApplicationErrorException(InvalidRows); }
            }
            await AuthorizeAsync(tenant, branch, actor, ct).ConfigureAwait(false);
            var document = CreateDocument(tenant, branch, actor, request.Reference, observed, catalog);
            await StageAsync(document, ct).ConfigureAwait(false);
            if (request.Distribution is { Count: > 0 } plan)
            {
                if (distribution is null) throw new ApplicationErrorException(InvalidRows);
                var lines = document.Lines.Select((line, index) => new IntakeDistributionLine(line.Id, line.BusinessProductId,
                    request.Rows[index].ProductUnitId, request.Rows[index].Quantity, factors[index])).ToArray();
                await distribution.PlanOpeningAsync(tenant, branch, actor, document.Id, lines, plan, request.DispatchNow, ct).ConfigureAwait(false);
            }
            await license.CompleteAsync(ct).ConfigureAwait(false);
            return document.Id;
        }, token);
    }

    private Task StageAsync(InventoryOpening document, CancellationToken token)
    {
        var audit = AuditTrail.Record(document.TenantId, document.ActorId, AuditAction.InventoryOpened, document.Id, document.CreatedAt, null,
            JsonSerializer.Serialize(new { branchId = document.BranchId, lineCount = document.Lines.Count }));
        return store.StageAsync(document, audit, token);
    }

    private Task<AccessContext> AuthorizeAsync(Guid tenant, Guid branch, Guid actor, CancellationToken token) =>
        authorization.RequireAsync(tenant, branch, actor, TenantOperation.Administration, token);

    private static InventoryOpeningRow[] Normalize(IReadOnlyList<InventoryOpeningRow>? rows)
    {
        if (rows is not { Count: > 0 and <= InventoryOpening.MaximumLines } ||
            rows.Any(row => row is null || string.IsNullOrWhiteSpace(row.ProductCode) || row.ProductCode.Trim().Length > 64))
            throw new ApplicationErrorException(InvalidRows);
        return rows.Select(row => row with
        {
            ProductCode = row.ProductCode.Trim(),
            BatchNumber = string.IsNullOrWhiteSpace(row.BatchNumber) ? null : row.BatchNumber.Trim(),
        }).ToArray();
    }

    private async Task<Dictionary<string, BusinessProduct>> ReadProductsAsync(Guid tenant, IReadOnlyList<InventoryOpeningRow> rows, CancellationToken token)
    {
        var codes = rows.Select(row => row.ProductCode).Distinct(StringComparer.Ordinal).ToArray();
        var found = (await store.FindProductsAsync(tenant, codes, token).ConfigureAwait(false))
            .ToDictionary(product => product.InternalCode, StringComparer.Ordinal);
        if (found.Count != codes.Length) throw new ApplicationErrorException(InvalidRows);
        return found;
    }

    private InventoryOpening CreateDocument(Guid tenant, Guid branch, Guid actor, string reference,
        IReadOnlyList<InventoryOpeningRow> rows, Dictionary<string, BusinessProduct> catalog)
    {
        try
        {
            var document = InventoryOpening.Create(tenant, branch, actor, reference, time.GetUtcNow());
            foreach (var row in rows)
            {
                var product = catalog[row.ProductCode];
                if (!product.HasRequiredTraceability(row.BatchNumber, row.ExpirationDate))
                    throw new ArgumentException("Opening is missing required traceability.");
                document.AddLine(product.Id, row.QuantityBase, row.UnitCostBase, row.BatchNumber, row.ExpirationDate,
                    product.ProductType == ProductType.Medicine);
            }
            return document;
        }
        catch (ArgumentException) { throw new ApplicationErrorException(InvalidRows); }
    }
}
