using System.Globalization;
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
            return await DownloadStructureAsync(context, export, await ExportRequestAsync(context), create: true);
        }).Produces<byte[]>(200, contentType: "application/zip").WithName("tenant.structure_export.create").WithMetadata(new TenantRequestPolicy(TenantHttp.MaximumBodyBytes, true));
        tenants.MapGet(route + "/{requestId}", (HttpContext context, TenantStructureExport export) =>
            DownloadStructureAsync(context, export, TenantHttp.Id(context, "requestId"), create: false))
            .Produces<byte[]>(200, contentType: "application/zip").WithName("tenant.structure_export.download").WithMetadata(new TenantRequestPolicy(0, true));
    }

    private static async Task<IResult> DownloadStructureAsync(HttpContext context, TenantStructureExport export, Guid requestId, bool create)
    {
        context.Response.Headers.CacheControl = "private, no-store";
        var content = await export.HandleAsync(TenantHttp.Tenant(context), TenantHttp.Branch(context), TenantHttp.Actor(context),
            requestId, create, context.RequestAborted);
        return Results.File(content, "application/zip", "medipos-structure-v1.zip");
    }
    internal static bool CommercialExportEnabled(IConfiguration configuration) =>
        bool.TryParse(configuration["TenantApi:CommercialExport"], out var enabled) && enabled;

    internal static void AddCommercialExport(IServiceCollection services, IConfiguration configuration)
    {
        if (!int.TryParse(configuration["TenantApi:CommercialExportLifetimeHours"], NumberStyles.None, CultureInfo.InvariantCulture, out var hours) ||
            hours is < 1 or > 168)
            throw new InvalidOperationException("Commercial export requires an explicit technical download lifetime between 1 and 168 hours.");
        services.AddSingleton(new TenantExportSettings(TimeSpan.FromHours(hours)));
        services.AddScoped<ITenantExportProtector, TenantExportProtection>();
        services.AddScoped<TenantCommercialExport>();
    }

    private static void MapCommercialExport(RouteGroupBuilder tenants)
    {
        const string route = "/branches/{branchId}/exports/commercial";
        tenants.MapPost(route, async (HttpContext context, TenantCommercialExport export) =>
            await DownloadCommercialAsync(context, export, await ExportRequestAsync(context), create: true))
            .Produces<byte[]>(200, contentType: "application/zip").WithName("tenant.commercial_export.create").WithMetadata(new TenantRequestPolicy(TenantHttp.MaximumBodyBytes, true));
        tenants.MapGet(route + "/{requestId}", (HttpContext context, TenantCommercialExport export) =>
            DownloadCommercialAsync(context, export, TenantHttp.Id(context, "requestId"), create: false))
            .Produces<byte[]>(200, contentType: "application/zip").WithName("tenant.commercial_export.download").WithMetadata(new TenantRequestPolicy(0, true));
    }

    private static async Task<Guid> ExportRequestAsync(HttpContext context)
    {
        if (!context.Request.Headers.TryGetValue("Idempotency-Key", out var keys) || keys.Count != 1 ||
            await context.Request.Body.ReadAsync(new byte[1], context.RequestAborted) != 0)
            throw new HttpBoundaryException(400, "api.invalid_request");
        return TenantHttp.ParseId(keys[0]);
    }

    private static async Task<IResult> DownloadCommercialAsync(HttpContext context, TenantCommercialExport export, Guid requestId, bool create)
    {
        context.Response.Headers.CacheControl = "private, no-store";
        var key = new TenantExportKey(TenantHttp.Tenant(context), TenantHttp.Branch(context), TenantHttp.Actor(context), requestId);
        return Results.File(await export.HandleAsync(key, create, context.RequestAborted), "application/zip", "medipos-commercial-v2.zip");
    }
}
