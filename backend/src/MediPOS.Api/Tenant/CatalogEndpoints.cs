using System.Text.Json.Serialization;
using MediPOS.Application.Modules.Catalog;
using MediPOS.Application.Modules.Catalog.CreateBusinessProductFromGlobal;
using MediPOS.Application.Modules.Catalog.CreateLocalBusinessProduct;
using MediPOS.Application.Modules.Catalog.ProductImport;
using MediPOS.Application.Modules.Catalog.ReplaceProductUnits;
using MediPOS.Application.Modules.Catalog.SearchProducts;
using MediPOS.Application.Modules.Catalog.SetBusinessProductStatus;
using MediPOS.Application.Modules.Catalog.UpdateBusinessProductPrices;
using MediPOS.Domain.Modules.Catalog;

namespace MediPOS.Api.Tenant;

public static partial class TenantEndpoints
{
    private static void MapCatalog(RouteGroupBuilder tenants)
    {
        tenants.MapGet("/branches/{branchId}/operational-products", async (HttpContext c, OperationalCatalogQueries queries) =>
            TenantHttp.Response((await queries.ReadAsync(TenantHttp.Tenant(c), TenantHttp.Branch(c), TenantHttp.Query(c, "q") ?? "", TenantHttp.OptionalId(c, "categoryId"), TenantHttp.Offset(c), TenantHttp.Limit(c), c.RequestAborted)).Select(ProductResponse.From).ToArray()))
            .WithName("tenant.operational_products.list").WithQuery<OperationalCatalogFilter>();
        tenants.MapGet("/branches/{branchId}/operational-categories", async (HttpContext c, OperationalCatalogQueries queries) =>
            TenantHttp.Response(await queries.CategoriesAsync(TenantHttp.Tenant(c), TenantHttp.Branch(c), TenantHttp.Offset(c), TenantHttp.Limit(c), c.RequestAborted)))
            .WithName("tenant.operational_categories.list").WithQuery<TenantOpenApi.Page>();
        tenants.MapGet("/branches/{branchId}/pos-products", async (HttpContext c, OperationalCatalogQueries queries) =>
            TenantHttp.Response(await queries.ReadPosAsync(TenantHttp.Tenant(c), TenantHttp.Branch(c), TenantHttp.OptionalId(c, "categoryId"),
                TenantHttp.OptionalId(c, "productId"), TenantHttp.Offset(c), TenantHttp.Limit(c), c.RequestAborted)))
            .Produces<IReadOnlyList<PosProductMatch>>().WithName("tenant.pos_products.list").WithQuery<PosCatalogFilter>();
        tenants.MapPut("/products/{productId}/local-data", async (HttpContext c, UpdateLocalProductHandler handler) =>
        {
            var input = await TenantHttp.Read<LocalDataRequest>(c);
            return TenantHttp.Response(ProductResponse.From(await handler.HandleAsync(new(TenantHttp.Tenant(c), TenantHttp.Id(c, "productId"), input.ExpectedRevision, input.Name, input.CategoryId, input.BrandOrLaboratory, input.Barcode, input.Medicine, TenantHttp.Actor(c)), c.RequestAborted)));
        }).Accepts<LocalDataRequest>("application/json").WithName("tenant.local_product.correct");
        tenants.MapGet("/categories", async (HttpContext c, CatalogDirectoryQueries queries) => TenantHttp.Response(await queries.CategoriesAsync(TenantHttp.Tenant(c), TenantHttp.Offset(c), TenantHttp.Limit(c), c.RequestAborted,
            TenantHttp.Query(c, "estado") == "todos", TenantHttp.Query(c, "q") ?? "", TenantHttp.Query(c, "estado") == "inactivos")))
            .Produces<IReadOnlyList<CategoryDetails>>().WithName("tenant.categories.list").WithQuery<CategoryDirectoryFilter>();
        tenants.MapPost("/categories", async (HttpContext c, TenantCategoryMaintenance maintenance) =>
        {
            var input = await TenantHttp.Read<NewCategoryRequest>(c);
            return TenantHttp.Response(await maintenance.SaveAsync(TenantHttp.Tenant(c), null, input.Name, true, null, TenantHttp.Actor(c), c.RequestAborted), 201);
        }).Accepts<NewCategoryRequest>("application/json").Produces<CategoryDetails>(201).WithName("tenant.categories.create");
        tenants.MapPut("/categories/{categoryId}", async (HttpContext c, TenantCategoryMaintenance maintenance) =>
        {
            var input = await TenantHttp.Read<EditCategoryRequest>(c);
            return TenantHttp.Response(await maintenance.SaveAsync(TenantHttp.Tenant(c), TenantHttp.Id(c, "categoryId"), input.Name,
                input.IsActive, input.Expected, TenantHttp.Actor(c), c.RequestAborted));
        }).Accepts<EditCategoryRequest>("application/json").Produces<CategoryDetails>().WithName("tenant.categories.update");
        tenants.MapGet("/global-products", async (HttpContext c, CatalogDirectoryQueries queries) => TenantHttp.Response((await queries.GlobalProductsAsync(TenantHttp.Tenant(c),
            TenantHttp.BoundedCount(c, "offset", 0, 0, PlatformGlobalCatalogQueries.MaximumOffset), TenantHttp.Limit(c), c.RequestAborted, TenantHttp.Query(c, "q") ?? "", TenantHttp.Query(c, "unadopted") == "true", TenantHttp.Query(c, "adoption") == "true")).Select(GlobalProductResponse.From).ToArray()))
            .Produces<GlobalProductResponse[]>().WithName("tenant.global_products.list").WithQuery<GlobalCatalogFilter>();
        tenants.MapGet("/catalog/capabilities", async (HttpContext c, CatalogDirectoryQueries queries) =>
            TenantHttp.Response(await queries.CapabilitiesAsync(TenantHttp.Tenant(c), c.RequestAborted)))
            .Produces<CatalogCapabilities>().WithName("tenant.catalog.capabilities");
        tenants.MapGet("/products", async (HttpContext c, CatalogDirectoryQueries queries) =>
        {
            var filters = new CatalogProductFilters(TenantHttp.Query(c, "q") ?? "", TenantHttp.OptionalId(c, "categoryId"),
                TenantHttp.Choice(c, "status", CatalogProductStatus.All),
                TenantHttp.Query(c, "type") is null ? null : TenantHttp.Choice(c, "type", ProductType.Retail));
            var products = await queries.ProductsAsync(TenantHttp.Tenant(c), TenantHttp.Offset(c), TenantHttp.Limit(c), c.RequestAborted, filters);
            return TenantHttp.Response(products.Select(ProductResponse.From).ToArray());
        }).Produces<ProductResponse[]>().WithName("tenant.products.list").WithQuery<TenantOpenApi.CatalogProducts>();
        tenants.MapGet("/products/{productId}", async (HttpContext c, CatalogDirectoryQueries queries) =>
        {
            var result = await queries.OwnerProductAsync(TenantHttp.Tenant(c), TenantHttp.Id(c, "productId"), c.RequestAborted);
            return TenantHttp.Response(new ProductWithUnitsResponse(ProductResponse.From(result.Product), result.Units, result.Revision));
        }).Produces<ProductWithUnitsResponse>().WithName("tenant.products.owner_read");
        tenants.MapGet("/branches/{branchId}/products/{productId}", async (HttpContext c, CatalogDirectoryQueries queries) =>
        {
            var result = await queries.ProductAsync(TenantHttp.Tenant(c), TenantHttp.Branch(c), TenantHttp.Id(c, "productId"), c.RequestAborted);
            return TenantHttp.Response(new ProductWithUnitsResponse(ProductResponse.From(result.Product), result.Units, result.Revision));
        }).Produces<ProductWithUnitsResponse>().WithName("tenant.products.read");
        tenants.MapGet("/branches/{branchId}/products/search", async (HttpContext c, SearchProductsHandler handler) =>
            TenantHttp.Response(await handler.HandleAsync(new(TenantHttp.Tenant(c), TenantHttp.Branch(c), TenantHttp.Query(c, "q") ?? "", TenantHttp.BoundedCount(c, "limit", 20, 1, 50)), c.RequestAborted)))
            .Produces<SearchProductsResult>().WithName("tenant.products.search").WithQuery<TenantOpenApi.Search>();
        tenants.MapPost("/products/local", async (HttpContext c, CreateLocalBusinessProductHandler handler) =>
        {
            var input = await TenantHttp.Read<LocalProductRequest>(c);
            if (input.InternalCode is null && !c.Request.Headers.ContainsKey("Idempotency-Key"))
                throw new MediPOS.Application.Errors.ApplicationErrorException(MediPOS.Application.Errors.ApplicationErrors.InvalidRequest);
            return TenantHttp.Response(ProductResponse.From(await handler.HandleAsync(new(TenantHttp.Tenant(c), input.InternalCode, input.ProductType, input.Name, input.CategoryId,
                input.BrandOrLaboratory, input.Barcode, input.Medicine, input.RetailPrice, input.WholesalePrice, TenantHttp.Actor(c), input.IsActive,
                input.Traceability, input.InitialUnits, input.StockIntake), c.RequestAborted)), 201);
        }).Accepts<LocalProductRequest>("application/json").Produces<ProductResponse>(201).WithName("tenant.products.create_local")
            .AddEndpointFilter(new RecoverableWriteFilter(CreateLocalBusinessProductHandler.ReceiptKind));
        tenants.MapPost("/products/from-global", async (HttpContext c, CreateBusinessProductFromGlobalHandler handler) =>
        {
            var input = await TenantHttp.Read<GlobalProductRequest>(c);
            if (input.InternalCode is null && !c.Request.Headers.ContainsKey("Idempotency-Key"))
                throw new MediPOS.Application.Errors.ApplicationErrorException(MediPOS.Application.Errors.ApplicationErrors.InvalidRequest);
            return TenantHttp.Response(ProductResponse.From(await handler.HandleAsync(new(TenantHttp.Tenant(c), input.GlobalProductId, input.InternalCode, input.RetailPrice, input.WholesalePrice, TenantHttp.Actor(c), input.IsActive, input.Barcode, input.Traceability, input.InitialUnits), c.RequestAborted)), 201);
        }).Accepts<GlobalProductRequest>("application/json").Produces<ProductResponse>(201).WithName("tenant.products.create_from_global")
            .AddEndpointFilter(new RecoverableWriteFilter(CreateBusinessProductFromGlobalHandler.ReceiptKind));
        tenants.MapPut("/products/{productId}/prices", async (HttpContext c, UpdateBusinessProductPricesHandler handler) =>
        {
            var input = await TenantHttp.Read<PricesRequest>(c);
            return TenantHttp.Response(ProductResponse.From(await handler.HandleAsync(new(TenantHttp.Tenant(c), TenantHttp.Id(c, "productId"), input.RetailPrice, input.WholesalePrice, TenantHttp.Actor(c), ExpectedVersion: input.ExpectedVersion), c.RequestAborted)));
        }).Accepts<PricesRequest>("application/json").Produces<ProductResponse>().WithName("tenant.products.prices");
        tenants.MapPut("/products/{productId}/status", async (HttpContext c, SetBusinessProductStatusHandler handler) =>
        {
            var input = await TenantHttp.Read<ProductStatusRequest>(c);
            return TenantHttp.Response(ProductResponse.From(await handler.HandleAsync(new(TenantHttp.Tenant(c), TenantHttp.Id(c, "productId"), input.IsActive, TenantHttp.Actor(c)), c.RequestAborted)));
        }).Accepts<ProductStatusRequest>("application/json").Produces<ProductResponse>().WithName("tenant.products.status");
        tenants.MapGet("/products/{productId}/unit-configuration", async (HttpContext c, ProductUnitConfigurationHandler handler) =>
            TenantHttp.Response(await handler.ReadAsync(TenantHttp.Tenant(c), TenantHttp.Id(c, "productId"), c.RequestAborted)))
            .Produces<ProductUnitConfigurationDetails>().WithName("tenant.products.unit_configuration.read");
        tenants.MapPut("/products/{productId}/unit-configuration", async (HttpContext c, ProductUnitConfigurationHandler handler) =>
        {
            var input = await TenantHttp.Read<UnitConfigurationRequest>(c);
            var enabled = c.RequestServices.GetService<PresentationPricingOptions>()?.Enabled == true;
            if (input.PresentationPrices is { Count: > 0 } && !enabled)
                throw new MediPOS.Application.Errors.ApplicationErrorException(MediPOS.Application.Errors.ApplicationErrors.InvalidRequest);
            IReadOnlyList<ProductUnitPriceChange>? prices;
            try
            {
                prices = input.PresentationPrices?.Select(row => row?.Prices is { } value
                    ? new ProductUnitPriceChange(row.UnitId, new(value.Retail, value.WholesaleMode, value.Wholesale))
                    : throw new ArgumentException("A complete presentation price is required.")).ToArray();
            }
            catch (ArgumentException)
            {
                throw new MediPOS.Application.Errors.ApplicationErrorException(MediPOS.Application.Errors.ApplicationErrors.InvalidRequest);
            }
            return TenantHttp.Response(await handler.HandleAsync(new(TenantHttp.Tenant(c), TenantHttp.Id(c, "productId"), input.ExpectedVersion, input.Units, TenantHttp.Actor(c), prices), c.RequestAborted));
        }).Accepts<UnitConfigurationRequest>("application/json").Produces<ProductUnitConfigurationDetails>().WithName("tenant.products.unit_configuration.write");

    }

    public sealed record NewCategoryRequest([property: JsonRequired] string Name);
    public sealed record EditCategoryRequest([property: JsonRequired] string Name, [property: JsonRequired] bool IsActive,
        [property: JsonRequired] CategoryObservation Expected);

    public sealed record GlobalCatalogFilter(string? Q, int Offset = 0, int Limit = 50, bool Unadopted = false, bool Adoption = false);
    public sealed record CategoryDirectoryFilter(string? Q, string? Estado, int Offset = 0, int Limit = 50);
    public sealed record OperationalCatalogFilter(string? Q, Guid? CategoryId, int Offset = 0, int Limit = 50);
    public sealed record PosCatalogFilter(Guid? CategoryId, Guid? ProductId, int Offset = 0, int Limit = 50);
    public sealed record LocalDataRequest([property: JsonRequired] string ExpectedRevision, [property: JsonRequired] string Name,
        [property: JsonRequired] Guid CategoryId, [property: JsonRequired] string BrandOrLaboratory, string? Barcode = null, MedicineInput? Medicine = null);
    public sealed record LocalProductRequest([property: JsonRequired] string? InternalCode, [property: JsonRequired] ProductType ProductType,
        [property: JsonRequired] string Name, [property: JsonRequired] Guid CategoryId, [property: JsonRequired] string BrandOrLaboratory,
        [property: JsonRequired] decimal RetailPrice, string? Barcode = null, MedicineInput? Medicine = null, decimal? WholesalePrice = null,
        bool IsActive = true, string? Traceability = null, IReadOnlyList<ProductUnitDefinition>? InitialUnits = null, bool StockIntake = false);
    public sealed record GlobalProductRequest([property: JsonRequired] Guid GlobalProductId, [property: JsonRequired] decimal RetailPrice,
        string? InternalCode = null, decimal? WholesalePrice = null, bool IsActive = true, string? Barcode = null, string? Traceability = null, IReadOnlyList<ProductUnitDefinition>? InitialUnits = null);
    public sealed record PricesRequest([property: JsonRequired] decimal RetailPrice, decimal? WholesalePrice = null, uint? ExpectedVersion = null);
    public sealed record ProductStatusRequest([property: JsonRequired] bool IsActive);
    public sealed record UnitConfigurationRequest([property: JsonRequired] uint ExpectedVersion, [property: JsonRequired] IReadOnlyList<ProductUnitChange> Units, IReadOnlyList<UnitPriceRequest>? PresentationPrices = null);
    public sealed record UnitPriceRequest([property: JsonRequired] Guid UnitId, [property: JsonRequired] PresentationPricesRequest Prices);
    public sealed record PresentationPricesRequest([property: JsonRequired] decimal? Retail,
        [property: JsonRequired] WholesalePresentationPrice WholesaleMode, [property: JsonRequired] decimal? Wholesale);
    public sealed record MedicineResponse(IReadOnlyList<string> ActiveIngredients, string NormalizedStrength, string DosageForm, string? Route, string? SanitaryRegistration,
        IReadOnlyList<MedicineComponentInput> Components)
    {
        internal static MedicineResponse? From(MedicineData? value) => value is null ? null : new(value.ActiveIngredients, value.NormalizedStrength, value.DosageForm, value.Route, value.SanitaryRegistration,
            value.Components.Select(component => new MedicineComponentInput(component.Ingredient, component.StrengthNormalized)).ToArray());
    }
    public sealed record ProductResponse(Guid Id, Guid TenantId, Guid? GlobalProductId, string InternalCode, string Name, ProductType ProductType, Guid CategoryId,
        string BrandOrLaboratory, string? Barcode, decimal RetailPrice, decimal? WholesalePrice, bool IsActive, DateTimeOffset CreatedAt, MedicineResponse? Medicine, string? Traceability)
    {
        internal static ProductResponse From(BusinessProductDetails value) => new(value.Id, value.TenantId, value.GlobalProductId, value.InternalCode, value.Name, value.ProductType,
            value.CategoryId, value.BrandOrLaboratory, value.Barcode, value.RetailPrice, value.WholesalePrice, value.IsActive, value.CreatedAt, MedicineResponse.From(value.Medicine), value.Traceability);
    }
    public sealed record GlobalProductResponse(Guid Id, ProductType ProductType, string Name, Guid CategoryId, string BrandOrLaboratory, string? Barcode, MedicineResponse? Medicine)
    {
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public string? DigemidCode { get; init; }
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public bool? AdoptedProductActive { get; init; }
        internal static GlobalProductResponse From(GlobalProductDetails value) => new(value.Id, value.ProductType, value.Name, value.CategoryId, value.BrandOrLaboratory, value.Barcode, MedicineResponse.From(value.Medicine))
        { AdoptedProductActive = value.AdoptedProductActive };
    }
    public sealed record ProductWithUnitsResponse(ProductResponse Product, IReadOnlyList<ProductUnitDetails> Units, string Revision);
}
