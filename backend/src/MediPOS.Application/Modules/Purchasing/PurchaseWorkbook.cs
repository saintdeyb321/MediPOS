using System.Globalization;
using MediPOS.Application.Errors;
using MediPOS.Application.Modules.Branches;
using MediPOS.Application.Modules.Catalog;
using MediPOS.Application.Modules.Catalog.ReplaceProductUnits;
using MediPOS.Application.Modules.IdentityAccess.OperationalAccess;
using MediPOS.Domain.Modules.Catalog;
using MediPOS.Domain.Modules.Purchasing;

namespace MediPOS.Application.Modules.Purchasing;

public sealed record PurchaseWorkbookBranch(Guid Id, string Name);
public sealed record PurchaseWorkbookRow(int Row, string Sku, string Presentation, string Quantity, string Cost,
    string Batch, string Expiration, string Destinations, string Factor, string? ReadError = null, string? Nature = null,
    string? Selection = null, Guid? SelectedProductId = null);

public static class IntakeWorkbookSelection
{
    public static string Format(BusinessProductDetails product, ProductUnitDetails unit) =>
        $"{Limit(product.Name, 60)} — {Limit(unit.Name, 33)} × {unit.ConversionToBase.ToString("G29", CultureInfo.InvariantCulture)} · {Limit(product.InternalCode, 24)} [{product.Id:D}|{unit.Id:D}]";

    public static Guid? ReadProductId(string selection)
    {
        var start = selection.LastIndexOf(" [", StringComparison.Ordinal);
        var separator = selection.LastIndexOf('|');
        return start >= 0 && separator > start + 2 && selection.EndsWith(']') &&
            Guid.TryParseExact(selection.AsSpan(start + 2, separator - start - 2), "D", out var product)
            ? product : null;
    }

    private static string Limit(string value, int length) => value.Length <= length ? value :
        value[..(char.IsHighSurrogate(value[length - 1]) ? length - 1 : length)] + "…";
}
public sealed record PurchaseWorkbookDestination(Guid BranchId, decimal Quantity);
public sealed record PurchaseWorkbookLine(int Row, string Sku, string Presentation, Guid? ProductId, Guid? UnitId, string Quantity, string Cost, string Batch,
    string Expiration, IReadOnlyList<PurchaseWorkbookDestination> Destinations, IReadOnlyList<string> Errors, string? Nature = null);
public sealed record PurchaseWorkbookPreview(IReadOnlyList<CatalogProductView> Products, IReadOnlyList<PurchaseWorkbookLine> Lines);

public interface IPurchaseWorkbook
{
    byte[] Create(Guid tenantId, IReadOnlyList<CatalogProductView> products, IReadOnlyList<PurchaseWorkbookBranch> destinations, bool stockIntake = false);
    IReadOnlyList<PurchaseWorkbookRow> Read(Stream stream, Guid tenantId, CancellationToken token, bool stockIntake = false);
}

public interface IPurchaseWorkbookDirectory
{
    Task<IReadOnlyList<CatalogProductView>> ProductsAsync(Guid tenantId, string[]? skus, CancellationToken token, Guid[]? productIds = null);
    Task<IReadOnlyList<PurchaseWorkbookBranch>> DestinationsAsync(Guid tenantId, Guid branchId, CancellationToken token);
}

public sealed class PurchaseWorkbookService(IPurchaseWorkbook workbook, IPurchaseWorkbookDirectory directory,
    ITenantOperationAuthorizer authorization, IBranchDirectoryReader branchDirectory)
{
    public static readonly ApplicationError InvalidWorkbook = new("purchasing.workbook_invalid", ErrorCategory.Validation,
        "Use the current purchase workbook, with plain text in input cells and no formulas or external links.");

    public async Task<byte[]> TemplateAsync(Guid tenantId, Guid branchId, Guid actorId, CancellationToken token)
    {
        await authorization.RequireAsync(tenantId, branchId, actorId, TenantOperation.Purchasing, token).ConfigureAwait(false);
        var products = await directory.ProductsAsync(tenantId, null, token).ConfigureAwait(false);
        var destinations = await directory.DestinationsAsync(tenantId, branchId, token).ConfigureAwait(false);
        await authorization.RequireAsync(tenantId, branchId, actorId, TenantOperation.Purchasing, token).ConfigureAwait(false);
        return workbook.Create(tenantId, products, destinations);
    }

    public async Task<PurchaseWorkbookPreview> PreviewAsync(Guid tenantId, Guid branchId, Guid actorId, Stream stream, CancellationToken token)
    {
        await authorization.RequireAsync(tenantId, branchId, actorId, TenantOperation.Purchasing, token).ConfigureAwait(false);
        var rows = workbook.Read(stream, tenantId, token);
        var products = await directory.ProductsAsync(tenantId, rows.Select(row => row.Sku).Where(sku => sku.Length is > 0 and <= 128)
            .Distinct(StringComparer.Ordinal).ToArray(), token).ConfigureAwait(false);
        var bySku = products.ToDictionary(product => product.Product.InternalCode, StringComparer.Ordinal);
        var branches = (await directory.DestinationsAsync(tenantId, branchId, token).ConfigureAwait(false)).Select(branch => branch.Id).ToHashSet();
        var lines = rows.Select(row => Resolve(row, bySku.GetValueOrDefault(row.Sku), branches)).ToArray();
        await authorization.RequireAsync(tenantId, branchId, actorId, TenantOperation.Purchasing, token).ConfigureAwait(false);
        return new(products, lines);
    }

    public async Task<byte[]> IntakeTemplateAsync(Guid tenant, Guid actor, CancellationToken token)
    {
        await authorization.RequireAsync(tenant, null, actor, TenantOperation.Administration, token).ConfigureAwait(false);
        var products = await directory.ProductsAsync(tenant, null, token).ConfigureAwait(false);
        await authorization.RequireAsync(tenant, null, actor, TenantOperation.Administration, token).ConfigureAwait(false);
        return workbook.Create(tenant, products, [], stockIntake: true);
    }

    public async Task<PurchaseWorkbookPreview> IntakePreviewAsync(Guid tenant, Guid actor, Stream stream, bool existing, CancellationToken token)
    {
        await authorization.RequireAsync(tenant, null, actor, TenantOperation.Administration, token).ConfigureAwait(false);
        var rows = workbook.Read(stream, tenant, token, stockIntake: true);
        var products = await directory.ProductsAsync(tenant, rows.Select(row => row.Sku).Where(sku => sku.Length is > 0 and <= 128)
            .Distinct(StringComparer.Ordinal).ToArray(), token,
            rows.Where(row => row.SelectedProductId.HasValue).Select(row => row.SelectedProductId!.Value).Distinct().ToArray()).ConfigureAwait(false);
        var bySku = products.ToDictionary(product => product.Product.InternalCode, StringComparer.Ordinal);
        var byId = products.ToDictionary(product => product.Product.Id);
        var branches = await branchDirectory.BranchesAsync(tenant, null, 0, 2, token).ConfigureAwait(false);
        var lines = rows.Select(row => Resolve(row, row.SelectedProductId is { } id ? byId.GetValueOrDefault(id) : bySku.GetValueOrDefault(row.Sku), [], stockIntake: true, existing,
            needsDistribution: branches.Count > 1)).ToArray();
        await authorization.RequireAsync(tenant, null, actor, TenantOperation.Administration, token).ConfigureAwait(false);
        return new(products, lines);
    }

    private static PurchaseWorkbookLine Resolve(PurchaseWorkbookRow row, CatalogProductView? product, HashSet<Guid> branches,
        bool stockIntake = false, bool existing = false, bool needsDistribution = false)
    {
        var errors = new List<string>();
        if (row.ReadError is not null) errors.Add(row.ReadError);
        var nature = stockIntake ? row.Nature switch
        {
            null or "" => existing ? "existing" : "purchase",
            "Nueva compra" or "Adquisición" => "purchase",
            "Stock inicial" or "Mercadería existente" => "existing",
            _ => null
        } : null;
        if (stockIntake && nature is null) errors.Add("Tipo de ingreso: elige Nueva compra o Stock inicial.");
        if (existing && nature == "purchase") errors.Add("Tipo de ingreso: aquí solo se admite Stock inicial.");
        if (product?.Product.IsActive != true) errors.Add("Producto: inexistente o inactivo.");
        var unit = product?.Units.SingleOrDefault(unit => unit.IsActive && (row.Selection is null
            ? string.Equals(unit.Name, row.Presentation, StringComparison.Ordinal)
            : IntakeWorkbookSelection.Format(product.Product, unit) == row.Selection));
        if (unit is null) errors.Add("Presentación: elige una opción vigente para este producto.");
        if (row.Factor.Length != 0 && (!Number(row.Factor, out var factor) || unit?.ConversionToBase != factor))
            errors.Add("Factor: la presentación vigente tiene otro factor.");
        var validQuantity = Number(row.Quantity, out var quantity, stockIntake) && quantity > 0;
        var validCost = Number(row.Cost, out var cost, stockIntake);
        if (!validQuantity) errors.Add("Cantidad: ingresa un decimal positivo.");
        if (!validCost && !(nature == "existing" && row.Cost.Length == 0)) errors.Add("Costo: ingresa un decimal mayor o igual a cero.");
        var expirationValid = DateOnly.TryParseExact(row.Expiration, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var expiration)
            && (!stockIntake || expiration != DateOnly.MinValue && expiration != DateOnly.MaxValue);
        if (row.Expiration.Length > 0 && !expirationValid || (product?.Product.ProductType == ProductType.Medicine ||
            !stockIntake && product?.Product.Traceability is "expiration" or "lot_and_expiration") && !expirationValid)
            errors.Add("Vencimiento: usa AAAA-MM-DD.");
        if (row.Batch.Length > 128 || (product?.Product.ProductType == ProductType.Medicine ||
            !stockIntake && product?.Product.Traceability is "lot" or "lot_and_expiration") && row.Batch.Length == 0)
            errors.Add("Lote: falta el valor requerido o supera 128 caracteres.");
        if (stockIntake && product?.Product.ProductType == ProductType.Retail && row.Batch.Length > 0)
            errors.Add("Lote fabricante: solo se registra para medicamentos.");
        if (stockIntake && validQuantity && unit is not null && product is not null)
        {
            try
            {
                var baseQuantity = ProductUnit.ConvertExactly(quantity, unit.ConversionToBase);
                var baseUnit = product.Units.FirstOrDefault(unit => unit.IsBaseUnit && unit.IsActive)?.Name;
                if (StockIntakeLineRules.InvalidFraction(product.Product.ProductType, baseUnit, nature == "purchase",
                    quantity, baseQuantity, needsDistribution))
                    errors.Add("Cantidad: usa unidades enteras en la presentación o en la unidad base según el producto.");
                if (validCost && cost > 0) _ = ProductUnit.ConvertExactly(quantity, cost);
            }
            catch (Exception error) when (error is ArgumentException or ArithmeticException)
            { errors.Add("Cantidad o costo: el resultado excede la precisión permitida."); }
        }
        var allocations = new Dictionary<Guid, decimal>();
        foreach (var item in row.Destinations.Split(';', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
        {
            var pair = item.Split('=', StringSplitOptions.TrimEntries);
            if (pair.Length != 2 || !Guid.TryParseExact(pair[0], "D", out var id) || !branches.Contains(id) ||
                !Number(pair[1], out var count) || count <= 0 || count > quantity || !allocations.TryAdd(id, count))
                errors.Add("Reparto: usa sedes compatibles y una cantidad positiva por sede.");
        }
        try { if (allocations.Values.Sum() > quantity) errors.Add("Reparto: supera la cantidad de la línea."); }
        catch (OverflowException) { errors.Add("Reparto: cantidad fuera del límite."); }
        return new(row.Row, product?.Product.InternalCode ?? row.Sku, unit?.Name ?? row.Presentation, product?.Product.Id, unit?.Id,
            validQuantity ? quantity.ToString("0.############################", CultureInfo.InvariantCulture) : row.Quantity,
            validCost ? cost.ToString("0.############################", CultureInfo.InvariantCulture) : row.Cost, row.Batch, row.Expiration,
            allocations.Select(value => new PurchaseWorkbookDestination(value.Key, value.Value)).ToArray(), errors, nature);
    }

    private static bool Number(string raw, out decimal value, bool stockIntake = false)
    {
        value = 0;
        if (stockIntake) raw = raw.Replace(',', '.');
        if (raw.Length < 1 || raw.Length > (stockIntake ? 90 : 60) ||
            raw.Any(ch => !char.IsAsciiDigit(ch) && ch != '.') || raw.Count(ch => ch == '.') > 1) return false;
        var parts = raw.Split('.');
        var fraction = parts.Length == 2 ? parts[1].TrimEnd('0') : "";
        if (parts[0].Length == 0 || parts.Length == 2 && parts[1].Length == 0 || fraction.Length > 28) return false;
        if (!stockIntake && parts[0].TrimStart('0').Length + fraction.Length > 28) return false;
        var whole = parts[0].TrimStart('0');
        if (whole.Length == 0) whole = "0";
        var normalized = fraction.Length == 0 ? whole : whole + "." + fraction;
        return decimal.TryParse(normalized, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out value) &&
            value.ToString("0.############################", CultureInfo.InvariantCulture) == normalized;
    }
}
