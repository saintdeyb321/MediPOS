using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;
using MediPOS.Api.Errors;
using MediPOS.Application.Modules.Catalog.OfficialCuration;
using MediPOS.Application.Modules.Catalog.OfficialImport;
using MediPOS.Domain.Modules.Catalog.OfficialCuration;
using Microsoft.Net.Http.Headers;

namespace MediPOS.Api.Platform;

public static partial class PlatformLicenseEndpoints
{
    private static readonly JsonSerializerOptions OfficialReviewJson = PlatformJson(8);

    internal static void MapOfficialCatalogWeb(this WebApplication app)
    {
        var group = app.MapGroup("/platform/official-catalog").RequireAuthorization();
        MapRead(group, "/sources", context => CatalogRead(context, [], async () =>
        {
            var actor = await CatalogActor(context);
            var settings = context.RequestServices.GetRequiredService<OfficialCatalogWeb>();
            return Results.Ok(new
            {
                CanImport = settings.CanImport(actor),
                CanReview = settings.CanReview(actor),
                CanPublish = settings.CanPublish(actor),
                Inputs = settings.Inputs.Select(input => new { input.Source, input.Version, input.Sha256 })
            });
        })).WithName("medipos.platform.official.sources");
        group.MapPost("/imports", StageOfficial).WithName("medipos.platform.official.import");
        MapRead(group, "/imports/{batchId}", context => CatalogRead(context, ["offset"], async () =>
            Results.Ok(await context.RequestServices.GetRequiredService<GetOfficialCatalogStagingRowsHandler>()
                .HandleAsync(new(Id(context, "batchId"), Offset: Offset(context), Limit: 25), context.RequestAborted))))
            .WithName("medipos.platform.official.rows");
        MapRead(group, "/candidates", context => CatalogRead(context, ["batchId", "offset"], async () =>
            Results.Ok(await context.RequestServices.GetRequiredService<GetOfficialCatalogCurationQueueHandler>()
                .HandleAsync(new(context.Request.Query.TryGetValue("batchId", out var batch) ? BootstrapIdentifier(batch.ToString()) : null,
                    Offset: Offset(context), Limit: 25), context.RequestAborted))))
            .WithName("medipos.platform.official.candidates");
        MapRead(group, "/candidates/{candidateId}", context => CatalogRead(context, [], async () =>
            Results.Ok(await context.RequestServices.GetRequiredService<GetOfficialCatalogCandidateHandler>()
                .HandleAsync(new(Id(context, "candidateId"), RevisionLimit: 25, AuditLimit: 25), context.RequestAborted))))
            .WithName("medipos.platform.official.candidate");
        group.MapPost("/rows/{rowId}/prepare", (HttpContext context, PrepareOfficialCatalogCandidateHandler handler) =>
            CatalogWrite<OfficialEmpty, OfficialCatalogCuration>(context, false, (_, token) => handler.HandleAsync(new(Id(context, "rowId")), token)))
            .WithName("medipos.platform.official.prepare");
        group.MapPost("/candidates/{candidateId}/review", (HttpContext context, ReviewOfficialCatalogCandidateHandler handler) =>
            CatalogWrite<OfficialReview, OfficialCatalogCuration>(context, false, (request, token) => handler.HandleAsync(new(
                Id(context, "candidateId"), request.ExpectedVersion, request.Action, request.Reason,
                request.CorrectedProposal, request.DuplicateResolution, request.ExistingGlobalProductId), token)))
            .WithName("medipos.platform.official.review");
        group.MapPost("/candidates/{candidateId}/publish", (HttpContext context, PublishApprovedOfficialCatalogCandidateHandler handler) =>
            CatalogWrite<OfficialPublish, OfficialCatalogPublishResult>(context, true, (request, token) =>
                handler.HandleAsync(new(Id(context, "candidateId"), request.ApprovedVersion), token)))
            .WithName("medipos.platform.official.publish");
    }

    private static Task<IResult> CatalogRead(HttpContext context, string[] query, Func<Task<IResult>> read) =>
        ReadDirectory(context, query, async () =>
        {
            context.Response.Headers.CacheControl = "private, no-store";
            await CatalogActor(context);
            return await read();
        });

    private static Task<Guid> CatalogActor(HttpContext context) =>
        context.RequestServices.GetRequiredService<SessionOfficialCatalog>().RequireMemberAsync(context.RequestAborted);

    private static async Task<IResult> StageOfficial(HttpContext context, StageOfficialCatalogImportHandler handler, OfficialCatalogWeb settings,
        OfficialCatalogImportOptions options)
    {
        var actor = await CatalogActor(context);
        using var lease = context.RequestServices.GetRequiredService<PlatformApiRateLimiter>().Acquire(actor);
        await ValidateCsrf(context);
        string[] fields = ["source", "version", "file"];
        if (context.Request.Query.Count != fields.Length ||
            context.Request.Query.Any(item => !fields.Contains(item.Key, StringComparer.Ordinal) || item.Value.Count != 1))
            throw new HttpBoundaryException(400, "platform.invalid_query");
        var approved = settings.Inputs.SingleOrDefault(input => input.Source.Code == context.Request.Query["source"].ToString() &&
            input.Version == context.Request.Query["version"].ToString()) ?? throw new HttpBoundaryException(403, "official_catalog.source_not_authorized");
        if (context.Request.ContentLength > options.MaximumFileBytes) throw new HttpBoundaryException(413, "platform.body_too_large");
        if (context.Request.Headers.ContentEncoding.Count != 0 || !MediaTypeHeaderValue.TryParse(context.Request.ContentType, out var type) ||
            !string.Equals(type.MediaType.Value, "text/csv", StringComparison.OrdinalIgnoreCase) ||
            type.Charset.HasValue && !string.Equals(type.Charset.Value, "utf-8", StringComparison.OrdinalIgnoreCase))
            throw new HttpBoundaryException(415, "official_catalog.csv_required");
        context.Response.Headers.CacheControl = "private, no-store";
        return Results.Ok(await handler.HandleAsync(new(approved.Source.Code, approved.Version, null, context.Request.Query["file"].ToString(),
            OfficialCatalogInput.Format, context.Request.Body, approved.Sha256), context.RequestAborted));
    }

    private static async Task<IResult> CatalogWrite<T, TResult>(HttpContext context, bool publish, Func<T, CancellationToken, Task<TResult>> write)
    {
        var token = context.RequestAborted;
        var authority = context.RequestServices.GetRequiredService<IOfficialCatalogCurationAdministration>();
        var actor = await OfficialCurationAccess.RequireAsync(authority, publish, token);
        using var lease = context.RequestServices.GetRequiredService<PlatformApiRateLimiter>().Acquire(actor.ActorId);
        await ValidateCsrf(context);
        if (context.Request.Query.Count > 0) throw new HttpBoundaryException(400, "platform.invalid_query");
        var data = await Read<T>(context, 16 * 1024, OfficialReviewJson);
        context.Response.Headers.CacheControl = "private, no-store";
        return Results.Ok(await write(data, token));
    }

    private static Guid Id(HttpContext context, string key) => BootstrapIdentifier(context.Request.RouteValues[key] as string);
    private static int Offset(HttpContext context)
    {
        if (!context.Request.Query.TryGetValue("offset", out var value)) return 0;
        return int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out var result) && result is >= 0 and <= 100_000
            ? result : throw new HttpBoundaryException(400, "platform.invalid_query");
    }

    private sealed record OfficialEmpty;
    private sealed record OfficialPublish([property: JsonRequired] long ApprovedVersion);
    private sealed record OfficialReview([property: JsonRequired] long ExpectedVersion, [property: JsonRequired] string Action,
        [property: JsonRequired] string Reason, OfficialCatalogProposal? CorrectedProposal, string DuplicateResolution = "unresolved", Guid? ExistingGlobalProductId = null);
}
