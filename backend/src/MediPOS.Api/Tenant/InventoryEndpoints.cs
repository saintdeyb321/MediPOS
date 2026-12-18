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
        tenants.MapGet("/inventory/movements", async (HttpContext c, InventoryDirectoryQueries queries) =>
            TenantHttp.Response(await queries.MovementsAsync(TenantHttp.Tenant(c), TenantHttp.OptionalId(c, "branchId"),
                TenantHttp.OptionalId(c, "productId"), TenantHttp.Offset(c), TenantHttp.Limit(c), c.RequestAborted)))
            .Produces<IReadOnlyList<InventoryMovement>>().WithName("tenant.inventory.movements").WithQuery<MovementQuery>();
        tenants.MapGet("/inventory/availability", async (HttpContext c, InventoryDirectoryQueries queries) =>
        {
            var input = TenantHttp.Query(c, "productIds");
            if (input is { Length: > 1849 }) throw new HttpBoundaryException(400, "api.invalid_query");
            var ids = input is null ? [] : input.Split(',').Select(TenantHttp.ParseId).ToArray();
            return TenantHttp.Response(await queries.AvailabilityAsync(TenantHttp.Tenant(c), TenantHttp.OptionalId(c, "branchId"),
                ids, TenantHttp.Query(c, "q") ?? "", TenantHttp.Offset(c), TenantHttp.BoundedCount(c, "limit", 50, 1, 50),
                TenantHttp.Query(c, "activeOnly") == "true", c.RequestAborted));
        }).Produces<InventoryAvailability>().WithName("tenant.inventory.availability").WithQuery<AvailabilityQuery>();
        const string openings = "/branches/{branchId}/inventory/openings";
        tenants.MapGet(openings, async (HttpContext c, InventoryDirectoryQueries queries) =>
            TenantHttp.Response(await queries.OpeningsAsync(TenantHttp.Tenant(c), TenantHttp.Branch(c), TenantHttp.Offset(c),
                TenantHttp.BoundedCount(c, "limit", 20, 1, 50), c.RequestAborted)))
            .Produces<IReadOnlyList<OpeningSummary>>().WithName("tenant.inventory.openings");
        tenants.MapGet(openings + "/{openingId:guid}", async (HttpContext c, InventoryDirectoryQueries queries) =>
            TenantHttp.Response(await queries.OpeningAsync(TenantHttp.Tenant(c), TenantHttp.Branch(c), TenantHttp.Id(c, "openingId"), c.RequestAborted)))
            .Produces<OpeningDetails>().WithName("tenant.inventory.opening_detail");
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
        tenants.MapPost(openings + "/reviewed", async (HttpContext c, InventoryOpeningHandler handler) =>
        {
            var key = TenantHttp.ParseId(c.Request.Headers["Idempotency-Key"].ToString());
            var input = await TenantHttp.Read<ReviewedOpeningInput>(c);
            return TenantHttp.Response(await handler.ReceiveReviewedAsync(TenantHttp.Tenant(c), TenantHttp.Branch(c), TenantHttp.Actor(c), key, input, c.RequestAborted), 201);
        }).Accepts<ReviewedOpeningInput>("application/json").Produces<PostedDocument>(201).WithName("tenant.inventory.reviewed_opening");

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
    public sealed record AvailabilityQuery(Guid? BranchId, string? ProductIds, string? Q, int Offset = 0, int Limit = 50, bool ActiveOnly = false);
    public sealed record MovementQuery(Guid? BranchId, Guid? ProductId, int Offset = 0, int Limit = 50);
}
