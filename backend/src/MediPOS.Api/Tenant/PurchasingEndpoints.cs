using System.Text.Json.Serialization;
using MediPOS.Application.Modules.IdentityAccess.OperationalAccess;
using MediPOS.Application.Modules.Purchasing;
using MediPOS.Application.Modules.Purchasing.ConfirmPurchase;
using MediPOS.Application.Modules.Purchasing.CreatePurchase;
using MediPOS.Application.Modules.Purchasing.CreateSupplier;
using MediPOS.Application.Modules.Purchasing.FindPurchasesByDocumentReference;
using MediPOS.Application.Modules.Purchasing.ReplacePurchaseLines;

namespace MediPOS.Api.Tenant;

public static partial class TenantEndpoints
{
    private static void MapPurchasing(RouteGroupBuilder tenants)
    {
        const string workbook = "/branches/{branchId}/purchase-workbook";
        tenants.MapGet(workbook, async (HttpContext c, PurchaseWorkbookService service) =>
            Results.File(await service.TemplateAsync(TenantHttp.Tenant(c), TenantHttp.Branch(c), TenantHttp.Actor(c), c.RequestAborted),
                ExcelMediaType, "medipos-compra.xlsx"))
            .Produces<byte[]>(200, contentType: ExcelMediaType).WithName("tenant.purchases.workbook_template");
        tenants.MapPost(workbook + "/preview", async (HttpContext c, PurchaseWorkbookService service) =>
        {
            using var file = await ReadExcelAsync(c);
            var preview = await service.PreviewAsync(TenantHttp.Tenant(c), TenantHttp.Branch(c), TenantHttp.Actor(c), file, c.RequestAborted);
            return TenantHttp.Response(new PurchaseWorkbookPreviewResponse(preview.Products.Select(product =>
                new ProductWithUnitsResponse(ProductResponse.From(product.Product), product.Units, product.Revision)).ToArray(), preview.Lines));
        }).Accepts<byte[]>(ExcelMediaType).Produces<PurchaseWorkbookPreviewResponse>()
            .WithMetadata(new TenantRequestPolicy(5 * 1024 * 1024, true)).WithName("tenant.purchases.workbook_preview");
        tenants.MapGet("/stock-intakes/workbook", async (HttpContext c, PurchaseWorkbookService service) =>
            Results.File(await service.IntakeTemplateAsync(TenantHttp.Tenant(c), TenantHttp.Actor(c), c.RequestAborted),
                ExcelMediaType, "medipos-ingreso.xlsx"))
            .Produces<byte[]>(200, contentType: ExcelMediaType).WithName("tenant.stock_intakes.workbook_template");
        tenants.MapPost("/stock-intakes/workbook/preview", async (HttpContext c, PurchaseWorkbookService service) =>
        {
            using var file = await ReadExcelAsync(c);
            var preview = await service.IntakePreviewAsync(TenantHttp.Tenant(c), TenantHttp.Actor(c), file,
                TenantHttp.Flag(c, "existing", false), c.RequestAborted);
            return TenantHttp.Response(new PurchaseWorkbookPreviewResponse(preview.Products.Select(product =>
                new ProductWithUnitsResponse(ProductResponse.From(product.Product), product.Units, product.Revision)).ToArray(), preview.Lines));
        }).Accepts<byte[]>(ExcelMediaType).Produces<PurchaseWorkbookPreviewResponse>()
            .WithMetadata(new TenantRequestPolicy(5 * 1024 * 1024, true)).WithName("tenant.stock_intakes.workbook_preview")
            .WithQuery<StockIntakeWorkbookQuery>();
        tenants.MapGet("/purchases/costs", async (HttpContext c, PurchaseCosts costs) =>
        {
            var requested = TenantHttp.Query(c, "products") ?? "";
            if (requested.Length > 7400) throw new MediPOS.Application.Errors.ApplicationErrorException(MediPOS.Application.Errors.ApplicationErrors.InvalidRequest);
            var products = requested.Split(',').Select(TenantHttp.ParseId).ToArray();
            return TenantHttp.Response(await costs.ReadAsync(TenantHttp.Tenant(c), TenantHttp.Actor(c), products,
                TenantHttp.OptionalId(c, "supplierId"), c.RequestAborted));
        }).Produces<IReadOnlyList<PurchaseCostObservation>>().WithName("tenant.purchases.costs").WithQuery<PurchaseCostsQuery>();
        tenants.MapGet("/purchases/costs/{productId}", async (HttpContext c, PurchaseCosts costs) =>
            TenantHttp.Response(await costs.HistoryAsync(TenantHttp.Tenant(c), TenantHttp.Actor(c), TenantHttp.Id(c, "productId"),
                TenantHttp.Offset(c), c.RequestAborted, TenantHttp.OptionalId(c, "supplierId"))))
            .Produces<IReadOnlyList<PurchaseCostObservation>>().WithName("tenant.purchases.cost_history").WithQuery<PurchaseCostHistoryQuery>();
        tenants.MapGet("/purchases/payables", async (HttpContext c, PurchasePayments payments) =>
            TenantHttp.Response(await payments.OutstandingAsync(TenantHttp.Tenant(c), TenantHttp.Actor(c),
                TenantHttp.Offset(c), TenantHttp.Limit(c), c.RequestAborted, TenantHttp.OptionalId(c, "supplierId"))))
            .Produces<IReadOnlyList<OutstandingPurchase>>().WithName("tenant.purchases.payables").WithQuery<PurchaseHistoryQuery>();
        tenants.MapGet("/purchases/{purchaseId}/payments", async (HttpContext c, PurchasePayments payments) =>
            TenantHttp.Response(await payments.ReadAsync(TenantHttp.Tenant(c), TenantHttp.Id(c, "purchaseId"), TenantHttp.Actor(c), c.RequestAborted)))
            .Produces<PurchasePaymentBalance>().WithName("tenant.purchases.payments.read");
        tenants.MapPost("/purchases/{purchaseId}/payments", async (HttpContext c, PurchasePayments payments) =>
        {
            var key = TenantHttp.ParseId(c.Request.Headers["Idempotency-Key"].ToString());
            var input = await TenantHttp.Read<PurchasePaymentInput>(c);
            return TenantHttp.Response(await payments.WriteAsync(TenantHttp.Tenant(c), TenantHttp.Id(c, "purchaseId"), TenantHttp.Actor(c),
                key, input, c.RequestAborted), 201);
        }).Accepts<PurchasePaymentInput>("application/json").Produces<PurchasePaymentDetails>(201).WithName("tenant.purchases.payments.write");
        tenants.MapGet("/purchases/history", async (HttpContext c, PurchaseDirectoryQueries queries) =>
            TenantHttp.Response(await queries.HistoryAsync(TenantHttp.Tenant(c), TenantHttp.OptionalId(c, "branchId"),
                TenantHttp.Offset(c), TenantHttp.Limit(c), c.RequestAborted, TenantHttp.Query(c, "q"), TenantHttp.OptionalId(c, "supplierId"))))
            .Produces<IReadOnlyList<PurchaseDetails>>().WithName("tenant.purchases.history").WithQuery<PurchaseHistoryQuery>();
        tenants.MapGet("/stock-intakes", async (HttpContext c, StockIntakeHandler handler) =>
            TenantHttp.Response(await handler.HistoryAsync(TenantHttp.Tenant(c), TenantHttp.Offset(c), TenantHttp.Limit(c),
                TenantHttp.Query(c, "q") ?? "", c.RequestAborted)))
            .Produces<IReadOnlyList<StockIntakeSummary>>().WithName("tenant.stock_intakes.history").WithQuery<StockIntakeHistoryQuery>();
        tenants.MapGet("/stock-intakes/history", async (HttpContext c, StockIntakeHandler handler) =>
            TenantHttp.Response(await handler.UnifiedHistoryAsync(TenantHttp.Tenant(c),
                TenantHttp.BoundedCount(c, "offset", 0, 0, int.MaxValue), TenantHttp.BoundedCount(c, "limit", 10, 1, 100),
                TenantHttp.Query(c, "q") ?? "",
                TenantHttp.Query(c, "date") is null ? null : TenantHttp.Date(c, "date"),
                TenantHttp.Query(c, "until") is null ? null : TenantHttp.Date(c, "until"), c.RequestAborted)))
            .Produces<IntakeHistoryPage>().WithName("tenant.stock_intakes.unified_history").WithQuery<UnifiedIntakeHistoryQuery>();
        tenants.MapGet("/stock-intakes/{intakeId:guid}", async (HttpContext c, StockIntakeHandler handler) =>
            TenantHttp.Response(await handler.ReadAsync(TenantHttp.Tenant(c), TenantHttp.Id(c, "intakeId"), c.RequestAborted)))
            .Produces<StockIntakeDetail>().WithName("tenant.stock_intakes.detail");
        tenants.MapGet("/stock-intakes/costs/{productId:guid}", async (HttpContext c, StockIntakeHandler handler) =>
            TenantHttp.Response(new { cost = await handler.ReadCostAsync(TenantHttp.Tenant(c), TenantHttp.Id(c, "productId"), c.RequestAborted) }))
            .WithName("tenant.stock_intakes.cost");
        tenants.MapPost("/stock-intakes", async (HttpContext c, StockIntakeHandler handler) =>
        {
            var key = TenantHttp.ParseId(c.Request.Headers["Idempotency-Key"].ToString());
            return TenantHttp.Response(await handler.ReceiveAsync(TenantHttp.Tenant(c), TenantHttp.Actor(c), key,
                await TenantHttp.Read<StockIntakeInput>(c), c.RequestAborted), 201);
        }).Accepts<StockIntakeInput>("application/json").Produces<PostedDocument>(201).WithName("tenant.stock_intakes.receive");
        tenants.MapGet("/stock-intakes/identifier", async (HttpContext c, StockIntakeHandler handler) =>
            TenantHttp.Response(new { identifier = await handler.SuggestIdentifierAsync(TenantHttp.Tenant(c), TenantHttp.Date(c, "date"), c.RequestAborted) }))
            .WithName("tenant.stock_intakes.identifier").WithQuery<IntakeIdentifierQuery>();
        tenants.MapPost("/stock-intakes/v2", async (HttpContext c, StockIntakeHandler handler) =>
        {
            var key = TenantHttp.ParseId(c.Request.Headers["Idempotency-Key"].ToString());
            return TenantHttp.Response(await handler.ReceiveV2Async(TenantHttp.Tenant(c), TenantHttp.Actor(c), key,
                await TenantHttp.Read<StockIntakeV2Input>(c), c.RequestAborted), 201);
        }).Accepts<StockIntakeV2Input>("application/json").Produces<PostedDocument>(201)
            .WithMetadata(new TenantRequestPolicy(256 * 1024, false)).WithName("tenant.stock_intakes.receive_v2");
        tenants.MapPost("/stock-intakes/{intakeId:guid}/distribution", async (HttpContext c, StockIntakeHandler handler) =>
        {
            var key = TenantHttp.ParseId(c.Request.Headers["Idempotency-Key"].ToString());
            return TenantHttp.Response(await handler.DistributeAsync(TenantHttp.Tenant(c), TenantHttp.Id(c, "intakeId"),
                TenantHttp.Actor(c), key, await TenantHttp.Read<DistributeIntakeInput>(c), c.RequestAborted));
        }).Accepts<DistributeIntakeInput>("application/json").Produces<PostedDocument>()
            .WithMetadata(new TenantRequestPolicy(768 * 1024, false)).WithName("tenant.stock_intakes.distribute");
        tenants.MapPost("/stock-intakes/{intakeId:guid}/lots/{lineId:guid}/expiration", async (HttpContext c, StockIntakeHandler handler) =>
        {
            var key = TenantHttp.ParseId(c.Request.Headers["Idempotency-Key"].ToString());
            return TenantHttp.Response(await handler.ReviseExpirationAsync(TenantHttp.Tenant(c), TenantHttp.Id(c, "intakeId"),
                TenantHttp.Id(c, "lineId"), TenantHttp.Actor(c), key, await TenantHttp.Read<ReviseIntakeExpirationInput>(c), c.RequestAborted));
        }).Accepts<ReviseIntakeExpirationInput>("application/json").Produces<PostedDocument>().WithName("tenant.stock_intakes.revise_expiration");
        tenants.MapPost("/branches/{branchId}/purchase-receipts", async (HttpContext c, DirectPurchaseHandler handler) =>
        {
            var key = TenantHttp.ParseId(c.Request.Headers["Idempotency-Key"].ToString());
            var input = await TenantHttp.Read<DirectPurchaseInput>(c);
            return TenantHttp.Response(await handler.HandleAsync(TenantHttp.Tenant(c), TenantHttp.Branch(c), TenantHttp.Actor(c), key, input, c.RequestAborted), 201);
        }).Accepts<DirectPurchaseInput>("application/json").Produces<MediPOS.Application.Modules.IdentityAccess.OperationalAccess.PostedDocument>(201)
            .WithName("tenant.purchases.receive");
        tenants.MapPost("/suppliers", async (HttpContext c, CreateSupplierHandler handler) =>
        {
            var input = await TenantHttp.Read<SupplierRequest>(c);
            return TenantHttp.Response(await handler.HandleAsync(new(TenantHttp.Tenant(c), input.Name, input.Ruc, input.Contact, TenantHttp.Actor(c)), c.RequestAborted), 201);
        }).Accepts<SupplierRequest>("application/json").Produces<SupplierDetails>(201).WithName("tenant.suppliers.create").AddEndpointFilter(new RecoverableWriteFilter("supplier"));
        tenants.MapPost("/branches/{branchId}/suppliers", async (HttpContext c, CreateSupplierHandler handler) =>
        {
            var input = await TenantHttp.Read<SupplierRequest>(c);
            return TenantHttp.Response(await handler.HandleAsync(new(TenantHttp.Tenant(c), input.Name, input.Ruc, input.Contact,
                TenantHttp.Actor(c), TenantHttp.Branch(c)), c.RequestAborted), 201);
        }).Accepts<SupplierRequest>("application/json").Produces<SupplierDetails>(201)
            .WithName("tenant.suppliers.create_contextual").AddEndpointFilter(new RecoverableWriteFilter("supplier-context"));
        tenants.MapGet("/suppliers", async (HttpContext c, PurchaseDirectoryQueries queries) =>
            TenantHttp.Response(await queries.OwnerSuppliersAsync(TenantHttp.Tenant(c), TenantHttp.Offset(c), TenantHttp.Limit(c), c.RequestAborted,
                TenantHttp.Query(c, "q"), TenantHttp.Flag(c, "includeInactive", false))))
            .Produces<IReadOnlyList<SupplierDetails>>().WithName("tenant.suppliers.owner_list").WithQuery<OwnerSupplierSearchQuery>();
        tenants.MapPut("/suppliers/{supplierId}", async (HttpContext c, MaintainSupplierHandler handler) =>
        {
            var input = await TenantHttp.Read<MaintainSupplierRequest>(c);
            return TenantHttp.Response(await handler.HandleAsync(new(TenantHttp.Tenant(c), TenantHttp.Id(c, "supplierId"), TenantHttp.Actor(c),
                input.Name, input.Ruc, input.Contact, input.IsActive, input.ExpectedRevision), c.RequestAborted));
        }).Accepts<MaintainSupplierRequest>("application/json").Produces<SupplierDetails>().WithName("tenant.suppliers.maintain")
            .AddEndpointFilter(new RecoverableWriteFilter("supplier-maintenance"));
        tenants.MapGet("/branches/{branchId}/suppliers", async (HttpContext c, PurchaseDirectoryQueries queries) =>
            TenantHttp.Response(await queries.SuppliersAsync(TenantHttp.Tenant(c), TenantHttp.Branch(c), TenantHttp.Offset(c), TenantHttp.Limit(c), c.RequestAborted, TenantHttp.Query(c, "q"))))
            .Produces<IReadOnlyList<SupplierDetails>>().WithName("tenant.suppliers.list").WithQuery<SupplierSearchQuery>();
        tenants.MapPost("/branches/{branchId}/purchases", async (HttpContext c, CreatePurchaseHandler handler) =>
        {
            var input = await TenantHttp.Read<PurchaseRequest>(c);
            return TenantHttp.Response(await handler.HandleAsync(new(TenantHttp.Tenant(c), TenantHttp.Branch(c), input.SupplierId, input.DocumentReference, TenantHttp.Actor(c)), c.RequestAborted), 201);
        }).Accepts<PurchaseRequest>("application/json").Produces<PurchaseDetails>(201).WithName("tenant.purchases.create").AddEndpointFilter(new RecoverableWriteFilter("purchase-draft"));
        tenants.MapGet("/branches/{branchId}/purchases/{purchaseId}", async (HttpContext c, PurchaseDirectoryQueries queries) =>
            TenantHttp.Response(await queries.PurchaseAsync(TenantHttp.Tenant(c), TenantHttp.Branch(c), TenantHttp.Id(c, "purchaseId"), c.RequestAborted)))
            .Produces<PurchaseView>().WithName("tenant.purchases.read");
        // These existing handlers resolve the persisted branch and authorize it themselves.
        tenants.MapPut("/purchases/{purchaseId}/lines", async (HttpContext c, ReplacePurchaseLinesHandler handler) =>
        {
            var input = await TenantHttp.Read<PurchaseLinesRequest>(c);
            return TenantHttp.Response(await handler.HandleAsync(new(TenantHttp.Tenant(c), TenantHttp.Id(c, "purchaseId"), input.Lines, TenantHttp.Actor(c), input.ExpectedRevision), c.RequestAborted));
        }).Accepts<PurchaseLinesRequest>("application/json").Produces<IReadOnlyList<PurchaseLineDetails>>().WithName("tenant.purchases.lines");
        tenants.MapPost("/purchases/{purchaseId}/confirm", async (HttpContext c, ConfirmPurchaseHandler handler) =>
        {
            var input = await TenantHttp.Read<PurchaseConfirmationRequest>(c);
            return TenantHttp.Response(await handler.HandleAsync(new(TenantHttp.Tenant(c), TenantHttp.Id(c, "purchaseId"), TenantHttp.Actor(c), input.ExpectedRevision), c.RequestAborted));
        }).Accepts<PurchaseConfirmationRequest>("application/json").Produces<PurchaseDetails>().WithName("tenant.purchases.confirm");
        tenants.MapGet("/branches/{branchId}/purchases/search", async (HttpContext c, FindPurchasesByDocumentReferenceHandler handler) =>
            TenantHttp.Response(await handler.HandleAsync(new(TenantHttp.Tenant(c), TenantHttp.Query(c, "reference") ?? "", TenantHttp.Branch(c), TenantHttp.Offset(c), TenantHttp.Limit(c)), c.RequestAborted)))
            .Produces<IReadOnlyList<PurchaseDetails>>().WithName("tenant.purchases.search").WithQuery<TenantOpenApi.PurchaseSearch>();
    }
    public sealed record EmptyRequest;
    public sealed record PurchaseHistoryQuery(Guid? BranchId, int Offset = 0, int Limit = 50, string? Q = null, Guid? SupplierId = null);
    public sealed record StockIntakeHistoryQuery(int Offset = 0, int Limit = 50, string? Q = null);
    public sealed record UnifiedIntakeHistoryQuery(int Offset = 0, int Limit = 10, string? Q = null, DateOnly? Date = null, DateOnly? Until = null);
    public sealed record IntakeIdentifierQuery(DateOnly Date);
    public sealed record StockIntakeWorkbookQuery(bool Existing = false);
    public sealed record PurchaseCostHistoryQuery(int Offset = 0, Guid? SupplierId = null);
    public sealed record PurchaseCostsQuery(string Products, Guid? SupplierId = null);
    public sealed record PurchaseWorkbookPreviewResponse(IReadOnlyList<ProductWithUnitsResponse> Products, IReadOnlyList<PurchaseWorkbookLine> Lines);
    public sealed record SupplierSearchQuery(int Offset = 0, int Limit = 50, string? Q = null);
    public sealed record OwnerSupplierSearchQuery(int Offset = 0, int Limit = 50, string? Q = null, bool IncludeInactive = false);
    public sealed record MaintainSupplierRequest(string Name, string? Ruc, string? Contact, bool IsActive, int ExpectedRevision);
    public sealed record SupplierRequest([property: JsonRequired] string Name, string? Ruc = null, string? Contact = null);
    public sealed record PurchaseRequest(Guid? SupplierId = null, string? DocumentReference = null);
    public sealed record PurchaseLinesRequest([property: JsonRequired] IReadOnlyList<PurchaseLineInput> Lines, [property: JsonRequired] string ExpectedRevision);
    public sealed record PurchaseConfirmationRequest([property: JsonRequired] string ExpectedRevision);
}
