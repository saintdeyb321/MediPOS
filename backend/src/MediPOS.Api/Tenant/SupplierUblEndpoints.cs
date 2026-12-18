using MediPOS.Application.Modules.Purchasing.Ubl;

namespace MediPOS.Api.Tenant;

public static partial class TenantEndpoints
{
    private static void MapSupplierUbl(RouteGroupBuilder tenants)
    {
        var group = tenants.MapGroup("/branches/{branchId}/supplier-ubl-imports");
        group.MapGet("", async (HttpContext c, SearchSupplierUblImportsHandler handler) =>
            TenantHttp.Response(await handler.HandleAsync(new(TenantHttp.Tenant(c), TenantHttp.Branch(c),
                Document: TenantHttp.Query(c, "document"), Offset: TenantHttp.Offset(c), Limit: TenantHttp.Limit(c)), c.RequestAborted)))
            .Produces<SupplierUblImportPage>().WithName("tenant.purchasing.ubl_search").WithQuery<UblDirectoryPage>();
        group.MapGet("/{importId}", async (HttpContext c, GetSupplierUblImportHandler handler) =>
            TenantHttp.Response(await handler.HandleAsync(new(TenantHttp.Tenant(c), TenantHttp.Branch(c), TenantHttp.Id(c, "importId")), c.RequestAborted)))
            .Produces<SupplierUblImportDetails>().WithName("tenant.purchasing.ubl_read");
        group.MapGet("/{importId}/lines", async (HttpContext c, GetSupplierUblImportLinesHandler handler) =>
            TenantHttp.Response(await handler.HandleAsync(new(TenantHttp.Tenant(c), TenantHttp.Branch(c), TenantHttp.Id(c, "importId"),
                TenantHttp.Offset(c), TenantHttp.Limit(c)), c.RequestAborted)))
            .Produces<SupplierUblLinePage>().WithName("tenant.purchasing.ubl_lines").WithQuery<TenantOpenApi.Page>();
    }

    public sealed class UblDirectoryPage : TenantOpenApi.Page { public string? Document { get; init; } }
}
