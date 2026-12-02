using System.Globalization;
using MediPOS.Api.Errors;
using MediPOS.Application.Modules.IdentityAccess.OperationalAccess;
using MediPOS.Application.Modules.TenancyLicensing;

namespace MediPOS.Api.Tenant;

public static partial class TenantEndpoints
{
    private static void MapExports(RouteGroupBuilder tenants, IConfiguration configuration)
    {
        var formats = new List<string>(3);
        if (bool.TryParse(configuration["TenantApi:StructureExport"], out var structure) && structure)
        {
            MapStructureExport(tenants);
            formats.Add("structure");
        }
        if (CommercialExportEnabled(configuration))
        {
            MapCommercialExport(tenants);
            formats.Add("commercial");
            if (CommercialPartsEnabled(configuration))
            {
                MapCommercialParts(tenants);
                formats.Add("commercial-parts");
            }
        }

        // The ordinary workspace must pass current license, branch and Owner checks.
        // The separately authorized inactive release is never advertised here.
        tenants.MapGet("/branches/{branchId}/exports/capabilities", async (HttpContext context, ITenantOperationAuthorizer authorization) =>
        {
            context.Response.Headers.CacheControl = "private, no-store";
            var access = await authorization.RequireAsync(TenantHttp.Tenant(context), TenantHttp.Branch(context), TenantHttp.Actor(context),
                TenantOperation.Administration, context.RequestAborted);
            return Results.Ok(new ExportCapabilitiesResponse(access.UserId, access.MembershipId, access.TenantId, TenantHttp.Branch(context), formats.AsReadOnly()));
        }).Produces<ExportCapabilitiesResponse>().WithName("tenant.exports.capabilities").WithMetadata(new TenantRequestPolicy(0, false));
    }

    public sealed record ExportCapabilitiesResponse(Guid UserId, Guid MembershipId, Guid TenantId, Guid BranchId, IReadOnlyList<string> Formats);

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
        if (!CommercialPartsEnabled(configuration)) return;
        services.AddScoped<TenantExportParts>();
        var release = configuration.GetSection("TenantApi:InactiveExportRelease");
        if (release.GetChildren().Any())
        {
            if (!Guid.TryParseExact(release["TenantId"], "D", out var tenantId) || tenantId == Guid.Empty ||
                !Guid.TryParseExact(release["OwnerId"], "D", out var ownerId) || ownerId == Guid.Empty ||
                !DateTimeOffset.TryParseExact(release["ExpiresAt"], "O", CultureInfo.InvariantCulture, DateTimeStyles.None, out var expiry) ||
                expiry.Offset != TimeSpan.Zero)
                throw new InvalidOperationException("Invalid private inactive export release.");
            services.AddSingleton(new MediPOS.Application.Modules.IdentityAccess.OperationalAccess.InactiveExportRelease(tenantId, ownerId, expiry));
        }
    }

    internal static bool CommercialPartsEnabled(IConfiguration configuration) =>
        bool.TryParse(configuration["TenantApi:CommercialParts"], out var enabled) && enabled;

    private static void MapCommercialParts(RouteGroupBuilder tenants)
    {
        const string route = "/branches/{branchId}/exports/commercial-parts";
        tenants.MapPost(route, async (HttpContext context, TenantExportParts export) =>
            await ExportManifestAsync(context, export, await ExportRequestAsync(context), create: true))
            .Produces<ExportPartManifest>().WithName("tenant.commercial_parts.create").WithMetadata(new TenantRequestPolicy(TenantHttp.MaximumBodyBytes, true));
        tenants.MapGet(route + "/{requestId}", (HttpContext context, TenantExportParts export) =>
            ExportManifestAsync(context, export, TenantHttp.Id(context, "requestId"), create: false))
            .Produces<ExportPartManifest>().WithName("tenant.commercial_parts.manifest").WithMetadata(new TenantRequestPolicy(0, true));
        tenants.MapGet(route + "/{requestId}/parts/{part:int}", async (HttpContext context, int part, TenantExportParts export) =>
        {
            context.Response.Headers.CacheControl = "private, no-store";
            var bytes = await export.ReadPartAsync(ExportKey(context, TenantHttp.Id(context, "requestId")), part, context.RequestAborted);
            return Results.File(bytes, "application/octet-stream");
        }).Produces<byte[]>(200, contentType: "application/octet-stream").WithName("tenant.commercial_parts.read").WithMetadata(new TenantRequestPolicy(0, true, ExportPart: true));
    }

    private static async Task<IResult> ExportManifestAsync(HttpContext context, TenantExportParts export, Guid requestId, bool create)
    {
        context.Response.Headers.CacheControl = "private, no-store";
        return Results.Ok(await export.ManifestAsync(ExportKey(context, requestId), create, context.RequestAborted));
    }

    private static TenantExportKey ExportKey(HttpContext context, Guid requestId) =>
        new(TenantHttp.Tenant(context), TenantHttp.Branch(context), TenantHttp.Actor(context), requestId);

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
        var key = ExportKey(context, requestId);
        return Results.File(await export.HandleAsync(key, create, context.RequestAborted), "application/zip", "medipos-commercial-v2.zip");
    }
}
