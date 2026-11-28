using System.Text.Json.Serialization;
using MediPOS.Api.Errors;
using MediPOS.Application.Modules.Catalog.ProductImport;
using MediPOS.Application.Modules.IdentityAccess.OperationalAccess;
using MediPOS.Application.Modules.Inventory;
using MediPOS.Application.Modules.Inventory.AdjustStock;
using MediPOS.Application.Modules.Inventory.GetExpiringLots;
using MediPOS.Application.Modules.Inventory.SetBranchProductStockThreshold;

namespace MediPOS.Api.Tenant;

public static partial class TenantEndpoints
{
    private static void MapInventory(RouteGroupBuilder tenants)
    {
        const string openings = "/branches/{branchId}/inventory/openings";
        tenants.MapGet(openings + "/template", async (HttpContext c, IInventoryOpeningWorkbook workbook, ITenantOperationAuthorizer authorization) =>
        {
            await authorization.RequireAsync(TenantHttp.Tenant(c), TenantHttp.Branch(c), TenantHttp.Actor(c), TenantOperation.Administration, c.RequestAborted);
            return Results.File(workbook.Template(), ExcelMediaType, "medipos-existencias-iniciales.xlsx");
        }).Produces<byte[]>(200, contentType: ExcelMediaType).WithName("tenant.inventory.opening_template");
        tenants.MapPost(openings + "/preview", async (HttpContext c, IInventoryOpeningWorkbook workbook, InventoryOpeningHandler handler,
            ITenantOperationAuthorizer authorization) =>
        {
            await authorization.RequireAsync(TenantHttp.Tenant(c), TenantHttp.Branch(c), TenantHttp.Actor(c), TenantOperation.Administration, c.RequestAborted);
            using var file = await ReadExcelAsync(c);
            var rows = workbook.Read(file, c.RequestAborted);
            return TenantHttp.Response(await handler.PreviewAsync(TenantHttp.Tenant(c), TenantHttp.Branch(c), TenantHttp.Actor(c), rows, c.RequestAborted));
        }).Accepts<byte[]>(ExcelMediaType).Produces<IReadOnlyList<InventoryOpeningRow>>()
            .WithMetadata(new TenantRequestPolicy(ProductImportLimits.MaximumFileBytes, true)).WithName("tenant.inventory.opening_preview");
        tenants.MapPost(openings, async (HttpContext c, InventoryOpeningHandler handler) =>
        {
            var key = TenantHttp.ParseId(c.Request.Headers["Idempotency-Key"].ToString());
            var input = await TenantHttp.Read<InventoryOpeningInput>(c);
            return TenantHttp.Response(await handler.ReceiveAsync(TenantHttp.Tenant(c), TenantHttp.Branch(c), TenantHttp.Actor(c), key, input, c.RequestAborted), 201);
        }).Accepts<InventoryOpeningInput>("application/json").Produces<PostedDocument>(201).WithName("tenant.inventory.opening_receive");

        tenants.MapGet("/branches/{branchId}/inventory/expiring-lots", async (HttpContext c, InventoryDirectoryQueries queries) =>
            TenantHttp.Response(await queries.ExpiringAsync(TenantHttp.Tenant(c), TenantHttp.Branch(c), TenantHttp.OptionalId(c, "productId"), TenantHttp.Offset(c), TenantHttp.Limit(c), c.RequestAborted)))
            .Produces<IReadOnlyList<ExpiringLotDetails>>().WithName("tenant.inventory.expiring_lots").WithQuery<TenantOpenApi.ProductPage>();
        tenants.MapPut("/branches/{branchId}/products/{productId}/stock-threshold", async (HttpContext c, SetBranchProductStockThresholdHandler handler) =>
        {
            var input = await TenantHttp.Read<StockThresholdRequest>(c);
            return TenantHttp.Response(await handler.HandleAsync(new(TenantHttp.Tenant(c), TenantHttp.Branch(c), TenantHttp.Id(c, "productId"), input.MinimumStockBase), c.RequestAborted));
        }).Accepts<StockThresholdRequest>("application/json").Produces<BranchStockThresholdDetails>().WithName("tenant.inventory.set_threshold").AddEndpointFilter(new RecoverableWriteFilter("minimum"));
        tenants.MapGet("/branches/{branchId}/inventory/stock", async (HttpContext c, InventoryDirectoryQueries queries) =>
            TenantHttp.Response(await queries.StockAsync(TenantHttp.Tenant(c), TenantHttp.Branch(c), TenantHttp.OptionalId(c, "productId"), TenantHttp.Offset(c), TenantHttp.Limit(c), c.RequestAborted)))
            .Produces<IReadOnlyList<ProductStockDetails>>().WithName("tenant.inventory.stock").WithQuery<TenantOpenApi.ProductPage>();
        tenants.MapGet("/branches/{branchId}/inventory/lots", async (HttpContext c, InventoryDirectoryQueries queries) =>
            TenantHttp.Response(await queries.LotsAsync(TenantHttp.Tenant(c), TenantHttp.Branch(c), TenantHttp.OptionalId(c, "productId"), TenantHttp.Offset(c), TenantHttp.Limit(c), c.RequestAborted)))
            .Produces<IReadOnlyList<LotStockDetails>>().WithName("tenant.inventory.lots").WithQuery<TenantOpenApi.ProductPage>();
        tenants.MapPost("/inventory/lots/{lotId}/adjustments", async (HttpContext c, AdjustStockHandler handler) =>
        {
            var input = await TenantHttp.Read<StockAdjustmentRequest>(c);
            return TenantHttp.Response(await handler.HandleAsync(new(TenantHttp.Tenant(c), TenantHttp.Id(c, "lotId"), input.QuantityDeltaBase, input.Reason, TenantHttp.Actor(c)), c.RequestAborted));
        }).Accepts<StockAdjustmentRequest>("application/json").Produces<AdjustStockResult>().WithName("tenant.inventory.adjust").AddEndpointFilter(new RecoverableWriteFilter("adjustment"));
    }
    public sealed record StockAdjustmentRequest([property: JsonRequired] decimal QuantityDeltaBase, [property: JsonRequired] string Reason);
    public sealed record StockThresholdRequest([property: JsonRequired] decimal MinimumStockBase);
}
