using System.Text.Json;
using System.Text.Json.Serialization;
using MediPOS.Application.Errors;
using MediPOS.Application.Modules.AuditSupport;
using MediPOS.Application.Modules.Catalog.ReplaceProductUnits;
using MediPOS.Application.Modules.IdentityAccess.OperationalAccess;
using MediPOS.Application.Modules.TenancyLicensing;
using MediPOS.Domain.Modules.AuditSupport;
using MediPOS.Domain.Modules.Catalog;
using MediPOS.Domain.Modules.Inventory;

namespace MediPOS.Application.Modules.Inventory;

public sealed record InventoryOpeningRow([property: JsonRequired] string ProductCode, [property: JsonRequired] decimal QuantityBase, [property: JsonRequired] decimal UnitCostBase,
    string? BatchNumber, DateOnly? ExpirationDate);
public sealed record InventoryOpeningInput(string Reference, IReadOnlyList<InventoryOpeningRow> Rows);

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
    ITenantLicenseProvisioning licensing, IInventoryOpeningStore store, IProductUnitConfigurationStore products, TimeProvider time)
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
            var audit = AuditTrail.Record(tenant, actor, AuditAction.InventoryOpened, document.Id, document.CreatedAt, null,
                JsonSerializer.Serialize(new { branchId = branch, lineCount = document.Lines.Count }));
            await store.StageAsync(document, audit, ct).ConfigureAwait(false);
            await license.CompleteAsync(ct).ConfigureAwait(false);
            return document.Id;
        }, token);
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
