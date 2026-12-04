using System.Globalization;
using MediPOS.Api.Errors;
using MediPOS.Api.Tenant;
using MediPOS.Application.Modules.Catalog;
using MediPOS.Application.Modules.Catalog.OfficialCuration;
using MediPOS.Application.Modules.IdentityAccess.Authentication;
using MediPOS.Application.Modules.TenancyLicensing;

namespace MediPOS.Api.Platform;

public static partial class PlatformLicenseEndpoints
{
    private static void MapPlatformDirectoryEndpoints(this WebApplication app)
    {
        var group = app.MapGroup("/platform").RequireAuthorization();
        MapRead(group, "/catalog/categories", (HttpContext c) => ReadDirectory(c, ["limit"], async () =>
        {
            var limit = 100;
            if (c.Request.Query.TryGetValue("limit", out var value) &&
                (!int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out limit) || limit is < 1 or > 100))
                throw new HttpBoundaryException(400, "platform.invalid_query");
            return Results.Json(await c.RequestServices.GetRequiredService<MediPOS.Application.Modules.Catalog.PlatformCategoryQueries>()
                .ReadAsync(limit, c.RequestAborted));
        })).WithName("medipos.platform.categories.list");
        MapRead(group, "/catalog/products", c => ReadDirectory(c, ["q", "offset", "limit"], async () =>
        {
            var offset = TenantHttp.BoundedCount(c, "offset", 0, 0, PlatformGlobalCatalogQueries.MaximumOffset);
            var limit = TenantHttp.BoundedCount(c, "limit", 50, 1, 100);
            c.Response.Headers.CacheControl = "private, no-store";
            var rows = await c.RequestServices.GetRequiredService<PlatformGlobalCatalogQueries>()
                .ReadAsync(offset, limit, c.Request.Query["q"].ToString(), c.RequestAborted);
            var history = c.RequestServices.GetService<IOfficialCatalogPublicationHistory>();
            var codes = history is not null && rows.Count > 0
                ? await history.DigemidCodesAsync(rows.Select(row => row.Id).ToArray(), c.RequestAborted) : null;
            return Results.Json(rows.Select(row => TenantEndpoints.GlobalProductResponse.From(row) with
                { DigemidCode = codes?.GetValueOrDefault(row.Id) }).ToArray());
        })).WithName("medipos.platform.products.list");
        MapRead(group, "/session", (HttpContext c) => ReadDirectory(c, [], () => Task.FromResult<IResult>(Results.Json(new { allowed = true })), PlatformRequestKind.Admission))
            .WithName("medipos.platform.session");
        MapRead(group, "/tenants", (HttpContext c) => ReadDirectory(c, ["afterTenantId", "limit", "q", "overview", "scope"], async () =>
        {
            var after = c.Request.Query.TryGetValue("afterTenantId", out var text) ? BootstrapIdentifier(text.ToString()) : (Guid?)null;
            var limit = 20;
            if (c.Request.Query.TryGetValue("limit", out var value) &&
                (!int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out limit) || limit is < 1 or > 100))
                throw new HttpBoundaryException(400, "platform.invalid_query");
            var search = c.Request.Query.TryGetValue("q", out var q) ? q.ToString() : null;
            var overview = c.Request.Query.TryGetValue("overview", out var includeOverview);
            if (overview && includeOverview.ToString() != "true") throw new HttpBoundaryException(400, "platform.invalid_query");
            return Results.Json(await c.RequestServices.GetRequiredService<PlatformDirectoryQueries>()
                .TenantsAsync(after, limit, c.RequestAborted, search, overview,
                    c.Request.Query.TryGetValue("scope", out var scope) ? scope.ToString() : null));
        })).WithName("medipos.platform.tenants.list");
        MapRead(group, "/tenants/{tenantId:guid}/details", (HttpContext c) => ReadDirectory(c, [], async () =>
        {
            var details = await c.RequestServices.GetRequiredService<PlatformDirectoryQueries>().TenantAsync(
                BootstrapIdentifier(c.Request.RouteValues["tenantId"] as string), c.RequestAborted);
            return Results.Json(new { details.Tenant, License = Response(details.License, c), details.InitialOwnerUserId });
        })).WithName("medipos.platform.tenant.read");
        MapRead(group, "/identities/{userId}", (HttpContext c) => ReadDirectory(c, [], async () => Results.Json(
            await c.RequestServices.GetRequiredService<PlatformDirectoryQueries>().GoogleIdentityAsync(
                BootstrapIdentifier(c.Request.RouteValues["userId"] as string), c.RequestAborted))))
            .WithName("medipos.platform.identity.read");
        MapRead(group, "/tenant-requests/{requestKey}", (HttpContext c) => ReadDirectory(c, [], async () => Results.Json(Response(
            await c.RequestServices.GetRequiredService<PlatformDirectoryQueries>().CreationResultAsync(
                BootstrapIdentifier(c.Request.RouteValues["requestKey"] as string), c.RequestAborted), c))))
            .WithName("medipos.platform.tenant_request.read");
    }

    private static RouteHandlerBuilder MapRead(RouteGroupBuilder group, string route, Func<HttpContext, Task<IResult>> handler) =>
        group.MapGet(route, (Delegate)handler);

    private static async Task<IResult> ReadDirectory(HttpContext context, string[] allowedQuery, Func<Task<IResult>> execute, PlatformRequestKind kind = PlatformRequestKind.Read)
    {
        var authority = context.RequestServices.GetRequiredService<IPlatformAdministration>();
        var actor = await PlatformAdministrationAccess.RequireAsync(authority, null, context.RequestAborted);
        using var lease = context.RequestServices.GetRequiredService<PlatformApiRateLimiter>().Acquire(actor, kind);
        if (context.Request.Query.Any(q => !allowedQuery.Contains(q.Key, StringComparer.Ordinal) || q.Value.Count != 1))
            throw new HttpBoundaryException(400, "platform.invalid_query");
        var result = await execute();
        await PlatformAdministrationAccess.RequireAsync(authority, actor, context.RequestAborted);
        return result;
    }
}
