using MediPOS.Api.Errors;
using MediPOS.Application.Modules.TenancyLicensing;

namespace MediPOS.Api.Tenant;

public static partial class TenantEndpoints
{
    private static void MapStructureExport(RouteGroupBuilder tenants)
    {
        const string route = "/branches/{branchId}/exports/structure";
        tenants.MapPost(route, async (HttpContext context, TenantStructureExport export) =>
        {
            if (!context.Request.Headers.TryGetValue("Idempotency-Key", out var keys) || keys.Count != 1 ||
                await context.Request.Body.ReadAsync(new byte[1], context.RequestAborted) != 0)
                throw new HttpBoundaryException(400, "api.invalid_request");
            return await DownloadStructureAsync(context, export, TenantHttp.ParseId(keys[0]), create: true);
        }).WithName("tenant.structure_export.create").WithMetadata(new TenantRequestPolicy(TenantHttp.MaximumBodyBytes, true));
        tenants.MapGet(route + "/{requestId}", (HttpContext context, TenantStructureExport export) =>
            DownloadStructureAsync(context, export, TenantHttp.Id(context, "requestId"), create: false))
            .WithName("tenant.structure_export.download").WithMetadata(new TenantRequestPolicy(0, true));
    }

    private static async Task<IResult> DownloadStructureAsync(HttpContext context, TenantStructureExport export, Guid requestId, bool create)
    {
        context.Response.Headers.CacheControl = "private, no-store";
        var content = await export.HandleAsync(TenantHttp.Tenant(context), TenantHttp.Branch(context), TenantHttp.Actor(context),
            requestId, create, context.RequestAborted);
        return Results.File(content, "application/zip", "medipos-structure-v1.zip");
    }
}
