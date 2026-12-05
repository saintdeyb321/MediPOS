using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;
using MediPOS.Api.Errors;
using MediPOS.Application.Errors;
using MediPOS.Application.Modules.Catalog.OfficialCuration;
using MediPOS.Application.Modules.Catalog.OfficialImport;
using MediPOS.Application.Modules.Catalog.OfficialRefresh;
using MediPOS.Domain.Modules.Catalog.OfficialCuration;
using MediPOS.Domain.Modules.Catalog.OfficialRefresh;
using MediPOS.Infrastructure.Modules.Catalog.OfficialImport;
using Microsoft.AspNetCore.Http.Features;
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
                Inputs = settings.Inputs.Select(input => new { input.Source, input.Version, input.Sha256, input.OriginalWorkbookSha256, input.SourcePublishedAtUtc, input.DevReferenceOnly })
            });
        })).WithName("medipos.platform.official.sources");
        MapRead(group, "/publications", context => CatalogRead(context, [], async () =>
        {
            var settings = context.RequestServices.GetRequiredService<OfficialCatalogWeb>();
            var sources = settings.Inputs.Select(input => input.Source.Code).Distinct(StringComparer.Ordinal).ToArray();
            var versions = await context.RequestServices.GetRequiredService<IOfficialCatalogPublicationHistory>()
                .ReadAsync(sources, context.RequestAborted);
            await CatalogActor(context);
            return Results.Ok(versions);
        })).WithName("medipos.platform.official.publications");
        group.MapPost("/imports", StageOfficial).WithName("medipos.platform.official.import");
        if (app.Services.GetRequiredService<OfficialCatalogWeb>().Inputs.Any(input => input.DevReferenceOnly))
            group.MapPost("/imports/dev-reference-page", (HttpContext context, DevReferenceCatalogPage processor) =>
                CatalogWrite<DevReferencePageRequest, DevReferencePageResult>(context, true, processor.RunAsync))
                .WithName("medipos.platform.official.dev_reference_page");
        MapRead(group, "/imports/by-source", context => CatalogRead(context, ["source", "version"], async () =>
        {
            var input = ApprovedInput(context.RequestServices.GetRequiredService<OfficialCatalogWeb>(), context);
            return Results.Ok(await context.RequestServices.GetRequiredService<GetOfficialCatalogImportBatchHandler>()
                .FindAsync(input.Source.Code, input.Version, input.Sha256, context.RequestAborted));
        })).WithName("medipos.platform.official.import_by_source");
        MapRead(group, "/imports/comparison", context => CatalogRead(context, ["source", "version", "baseline"], async () =>
        {
            var settings = context.RequestServices.GetRequiredService<OfficialCatalogWeb>();
            var input = ApprovedInput(settings, context);
            ApprovedOfficialInput? baseline = context.Request.Query.TryGetValue("baseline", out var version)
                ? settings.Inputs.SingleOrDefault(item => item.Source.Code == input.Source.Code && item.Version == version.ToString())
                    ?? throw new HttpBoundaryException(403, "official_catalog.source_not_authorized")
                : null;
            return Results.Ok(await context.RequestServices.GetRequiredService<GetOfficialCatalogImportBatchHandler>()
                .CompareAsync(input.Source.Code, input.Version, input.Sha256, baseline?.Version, baseline?.Sha256, context.RequestAborted));
        })).WithName("medipos.platform.official.import_comparison");
        MapRead(group, "/imports/{batchId}", context => CatalogRead(context, ["offset", "exceptions"], async () =>
        {
            var exceptions = context.Request.Query.TryGetValue("exceptions", out var value);
            if (exceptions && value.ToString() != "true") throw new HttpBoundaryException(400, "platform.invalid_query");
            return Results.Ok(await context.RequestServices.GetRequiredService<GetOfficialCatalogStagingRowsHandler>()
                .HandleAsync(new(Id(context, "batchId"), Offset: Offset(context), Limit: 25, ExceptionsOnly: exceptions), context.RequestAborted));
        }))
            .WithName("medipos.platform.official.rows");
        MapRead(group, "/candidates", context => CatalogRead(context, ["batchId", "offset", "queue"], async () =>
        {
            var queue = context.Request.Query.TryGetValue("queue", out var value) ? value.ToString() : null;
            if (queue is not (null or "ready" or "approved")) throw new HttpBoundaryException(400, "platform.invalid_query");
            return Results.Ok(await context.RequestServices.GetRequiredService<GetOfficialCatalogCurationQueueHandler>()
                .HandleAsync(new(context.Request.Query.TryGetValue("batchId", out var batch) ? BootstrapIdentifier(batch.ToString()) : null,
                    Status: queue == "approved" ? OfficialCurationStates.Approved : null,
                    Offset: Offset(context), Limit: 25, ReadyForApproval: queue == "ready"), context.RequestAborted));
        }))
            .WithName("medipos.platform.official.candidates");
        MapRead(group, "/candidates/{candidateId}", context => CatalogRead(context, [], async () =>
            Results.Ok(await context.RequestServices.GetRequiredService<GetOfficialCatalogCandidateHandler>()
                .HandleAsync(new(Id(context, "candidateId"), RevisionLimit: 25, AuditLimit: 25), context.RequestAborted))))
            .WithName("medipos.platform.official.candidate");
        MapRead(group, "/candidates/observed", context => CatalogRead(context, ["ids"], async () =>
        {
            var ids = context.Request.Query["ids"].ToString().Split(',');
            if (ids.Length is < 1 or > 25 || ids.Distinct(StringComparer.Ordinal).Count() != ids.Length)
                throw new HttpBoundaryException(400, "official_catalog.bulk_selection_invalid");
            var handler = context.RequestServices.GetRequiredService<GetOfficialCatalogCandidateHandler>();
            var result = new List<OfficialObservedCandidate>(ids.Length);
            foreach (var id in ids.Select(BootstrapIdentifier))
            {
                var value = await handler.HandleAsync(new(id, RevisionLimit: 1, AuditLimit: 1), context.RequestAborted);
                result.Add(new(id, value.Curation.Version, value.Curation.Status, value.Curation.ApprovedVersion, value.Publication?.ApprovedVersion));
            }
            return Results.Ok(result);
        })).WithName("medipos.platform.official.candidates_observed");
        MapRead(group, "/candidates/{candidateId}/refresh", context => CatalogRead(context, [], async () =>
        {
            var target = await context.RequestServices.GetRequiredService<GetOfficialCatalogRefreshTargetHandler>()
                .HandleAsync(Id(context, "candidateId"), context.RequestAborted);
            return Results.Ok(new
            {
                Target = target is null ? null : new { target.PublicationId, target.ImportBatchId, target.BlockCode,
                    Refresh = target.Refresh is null ? null : RefreshView(target.Refresh) },
            });
        })).WithName("medipos.platform.official.refresh_target");
        group.MapPost("/candidates/{candidateId}/refresh", (HttpContext context, PrepareOfficialCatalogRefreshHandler handler) =>
            CatalogWrite<OfficialRefreshPrepare, OfficialRefreshView>(context, false, async (request, token) =>
                RefreshView(await handler.HandleAsync(new(request.PublicationId, request.ImportBatchId, Id(context, "candidateId")), token))))
            .WithName("medipos.platform.official.refresh_prepare");
        group.MapPost("/refreshes/{refreshId}/review", (HttpContext context, ReviewOfficialCatalogRefreshHandler handler) =>
            CatalogWrite<OfficialRefreshReview, OfficialRefreshView>(context, false, async (request, token) =>
                RefreshView(await handler.HandleAsync(new(Id(context, "refreshId"), request.ExpectedVersion, request.Action,
                    request.Reason, request.CorrectedProposal), token))))
            .WithName("medipos.platform.official.refresh_review");
        group.MapPost("/refreshes/{refreshId}/apply", (HttpContext context, ApplyApprovedOfficialCatalogRefreshHandler handler) =>
            CatalogWrite<OfficialPublish, OfficialCatalogRefreshApplyResult>(context, true, (request, token) =>
                handler.HandleAsync(new(Id(context, "refreshId"), request.ApprovedVersion), token)))
            .WithName("medipos.platform.official.refresh_apply");
        group.MapPost("/rows/{rowId}/prepare", (HttpContext context, PrepareOfficialCatalogCandidateHandler handler) =>
            CatalogWrite<OfficialEmpty, OfficialCatalogCuration>(context, false, (_, token) => handler.HandleAsync(new(Id(context, "rowId")), token)))
            .WithName("medipos.platform.official.prepare");
        group.MapPost("/rows/bulk-prepare", (HttpContext context, PrepareOfficialCatalogCandidateHandler handler) =>
            CatalogWrite<OfficialPrepareRows, IReadOnlyList<OfficialBulkResult>>(context, false, (request, token) =>
            {
                ValidateSelection(request.RowIds);
                // Preparation has a durable unique key on the staging row. The original page can be repeated explicitly.
                return ExecuteBatchAsync(request.RowIds, async (id, cancellation) =>
                {
                    await handler.HandleAsync(new(id), cancellation);
                }, token);
            })).WithName("medipos.platform.official.bulk_prepare");
        group.MapPost("/candidates/{candidateId}/review", (HttpContext context, ReviewOfficialCatalogCandidateHandler handler) =>
            CatalogWrite<OfficialReview, OfficialCatalogCuration>(context, false, (request, token) => handler.HandleAsync(new(
                Id(context, "candidateId"), request.ExpectedVersion, request.Action, request.Reason,
                request.CorrectedProposal, request.DuplicateResolution, request.ExistingGlobalProductId), token)))
            .WithName("medipos.platform.official.review");
        group.MapPost("/candidates/{candidateId}/publish", (HttpContext context, PublishApprovedOfficialCatalogCandidateHandler handler) =>
            CatalogWrite<OfficialPublish, OfficialCatalogPublishResult>(context, true, (request, token) =>
                handler.HandleAsync(new(Id(context, "candidateId"), request.ApprovedVersion), token)))
            .WithName("medipos.platform.official.publish");
        group.MapPost("/candidates/bulk-approve", (HttpContext context, ReviewOfficialCatalogCandidateHandler handler) =>
            CatalogWrite<OfficialBulkDecision, IReadOnlyList<OfficialBulkResult>>(context, false, (request, token) =>
            {
                if (request.Reason is not { Length: > 0 and <= 512 } reason || string.IsNullOrWhiteSpace(reason) || reason.Any(char.IsControl))
                    throw new HttpBoundaryException(400, "official_catalog.bulk_reason_required");
                return DecideBatchAsync(request, async (item, cancellation) =>
                {
                    await handler.HandleAsync(new(item.CandidateId, item.Version, "approve", reason), cancellation);
                }, token);
            }))
            .WithName("medipos.platform.official.bulk_approve");
        group.MapPost("/candidates/bulk-publish", (HttpContext context, PublishApprovedOfficialCatalogCandidateHandler handler) =>
            CatalogWrite<OfficialBulkDecision, IReadOnlyList<OfficialBulkResult>>(context, true, (request, token) =>
                DecideBatchAsync(request, async (item, cancellation) =>
                    { await handler.HandleAsync(new(item.CandidateId, item.Version), cancellation); }, token)))
            .WithName("medipos.platform.official.bulk_publish");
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
        OfficialCatalogImportOptions options, IOfficialCatalogFilePreparer preparer)
    {
        var actor = await CatalogActor(context);
        using var lease = context.RequestServices.GetRequiredService<PlatformApiRateLimiter>().Acquire(actor);
        await ValidateCsrf(context);
        string[] fields = ["source", "version", "file"];
        if (context.Request.Query.Count != fields.Length ||
            context.Request.Query.Any(item => !fields.Contains(item.Key, StringComparer.Ordinal) || item.Value.Count != 1))
            throw new HttpBoundaryException(400, "platform.invalid_query");
        var approved = ApprovedInput(settings, context);
        if (context.Request.ContentLength > options.MaximumFileBytes) throw new HttpBoundaryException(413, "platform.body_too_large");
        var workbook = approved.OriginalWorkbookSha256;
        if (context.Request.Headers.ContentEncoding.Count != 0 || !MediaTypeHeaderValue.TryParse(context.Request.ContentType, out var type) ||
            !string.Equals(type.MediaType.Value, workbook is null ? "text/csv" :
                "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", StringComparison.OrdinalIgnoreCase) ||
            type.Charset.HasValue && (workbook is not null || !string.Equals(type.Charset.Value, "utf-8", StringComparison.OrdinalIgnoreCase)))
            throw new HttpBoundaryException(415, workbook is null ? "official_catalog.csv_required" : "official_catalog.xlsx_required");
        context.Response.Headers.CacheControl = "private, no-store";
        // The platform default is for JSON. Raise the transport cap only on this
        // authenticated, version-bound upload, before the first body read.
        if (context.Features.Get<IHttpMaxRequestBodySizeFeature>() is { IsReadOnly: false } transportLimit)
            transportLimit.MaxRequestBodySize = options.MaximumFileBytes;
        try { return await StageBodyAsync(context, handler, options, preparer, approved, workbook); }
        catch (BadHttpRequestException error) when (error.StatusCode is 400 or 413)
        { throw new HttpBoundaryException(error.StatusCode, error.StatusCode == 413 ? "platform.body_too_large" : "official_catalog.file_unreadable"); }
    }

    private static async Task<IResult> StageBodyAsync(HttpContext context, StageOfficialCatalogImportHandler handler,
        OfficialCatalogImportOptions options, IOfficialCatalogFilePreparer preparer, ApprovedOfficialInput approved, string? workbook)
    {
        var token = context.RequestAborted;
        var command = new StageOfficialCatalogImportCommand(approved.Source.Code, approved.Version, approved.SourcePublishedAtUtc, context.Request.Query["file"].ToString(),
            OfficialCatalogInput.Format, context.Request.Body, approved.Sha256);
        if (workbook is null) return Results.Ok(await handler.HandleAsync(command, token));

        await using var original = await preparer.PrepareAsync(context.Request.Body, options, token);
        if (!string.Equals(original.ChecksumSha256, workbook, StringComparison.Ordinal))
            throw new HttpBoundaryException(403, "official_catalog.source_checksum_unapproved");
        await using var normalized = new FileStream(Path.Combine(options.TemporaryDirectory, Guid.NewGuid().ToString("N") + ".csv"), FileMode.CreateNew,
            FileAccess.ReadWrite, FileShare.None, 65536, FileOptions.Asynchronous | FileOptions.SequentialScan | FileOptions.DeleteOnClose);
        await DigemidWorkbook.NormalizeAsync(original.Content, normalized, original.ChecksumSha256, options, token);
        normalized.Position = 0;
        return Results.Ok(await handler.HandleAsync(command with { InputStream = normalized }, token));
    }

    private static ApprovedOfficialInput ApprovedInput(OfficialCatalogWeb settings, HttpContext context) =>
        settings.Inputs.SingleOrDefault(input => input.Source.Code == context.Request.Query["source"].ToString() &&
            input.Version == context.Request.Query["version"].ToString()) ?? throw new HttpBoundaryException(403, "official_catalog.source_not_authorized");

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

    private static OfficialRefreshView RefreshView(OfficialCatalogRefresh refresh) => new(refresh.Id, refresh.Status, refresh.Version,
        refresh.ApprovedVersion, refresh.ChangeClassification, refresh.SourceVersion, refresh.GlobalProductId,
        Metadata(refresh.Previous.Proposal), refresh.Proposed is { } proposed ? Metadata(proposed.Proposal) : null);
    private static OfficialRefreshMetadata Metadata(OfficialCatalogProposal proposal) => new(proposal.Name, proposal.Laboratory, proposal.CategoryId);
    private sealed record OfficialRefreshMetadata(string Name, string Laboratory, Guid? CategoryId);
    private sealed record OfficialRefreshView(Guid Id, string Status, long Version, long? ApprovedVersion, string ChangeClassification,
        string SourceVersion, Guid GlobalProductId, OfficialRefreshMetadata Previous, OfficialRefreshMetadata? Proposed);
    private sealed record OfficialRefreshPrepare([property: JsonRequired] Guid PublicationId, [property: JsonRequired] Guid ImportBatchId);
    private sealed record OfficialRefreshReview([property: JsonRequired] long ExpectedVersion, [property: JsonRequired] string Action,
        [property: JsonRequired] string Reason, OfficialCatalogProposal? CorrectedProposal = null);
    private sealed record OfficialEmpty;
    private sealed record OfficialPublish([property: JsonRequired] long ApprovedVersion);
    private sealed record OfficialPrepareRows([property: JsonRequired] IReadOnlyList<Guid> RowIds);
    private sealed record OfficialBulkItem([property: JsonRequired] Guid CandidateId, [property: JsonRequired] long Version);
    private sealed record OfficialBulkDecision([property: JsonRequired] IReadOnlyList<OfficialBulkItem> Items, string? Reason);
    private sealed record OfficialBulkResult(Guid CandidateId, bool Confirmed, string? Code);
    private sealed record OfficialObservedCandidate(Guid CandidateId, long Version, string Status, long? ApprovedVersion, long? PublishedVersion);

    private static async Task<IReadOnlyList<OfficialBulkResult>> DecideBatchAsync(OfficialBulkDecision request,
        Func<OfficialBulkItem, CancellationToken, Task> decision, CancellationToken token)
    {
        if (request.Items is not { Count: >= 1 and <= 25 } || request.Items.Any(item => item is null || item.Version < 1))
            throw new HttpBoundaryException(400, "official_catalog.bulk_selection_invalid");
        var ids = request.Items.Select(item => item.CandidateId).ToArray();
        ValidateSelection(ids);
        var byId = request.Items.ToDictionary(item => item.CandidateId);
        return await ExecuteBatchAsync(ids, (id, cancellation) => decision(byId[id], cancellation), token);
    }

    private static void ValidateSelection(IReadOnlyList<Guid>? ids)
    {
        if (ids is not { Count: >= 1 and <= 25 } || ids.Contains(Guid.Empty) || ids.Distinct().Count() != ids.Count)
            throw new HttpBoundaryException(400, "official_catalog.bulk_selection_invalid");
    }

    private static async Task<IReadOnlyList<OfficialBulkResult>> ExecuteBatchAsync(IReadOnlyList<Guid> ids,
        Func<Guid, CancellationToken, Task> action, CancellationToken token)
    {
        // Each entry uses its existing transaction and recovery contract; failure can leave a committed prefix.
        var results = new List<OfficialBulkResult>(ids.Count);
        foreach (var id in ids)
        {
            token.ThrowIfCancellationRequested();
            try
            {
                await action(id, token);
                results.Add(new(id, true, null));
            }
            catch (ApplicationErrorException error) when (error.Error.Category is ErrorCategory.Conflict or ErrorCategory.Validation or ErrorCategory.NotFound)
            {
                results.Add(new(id, false, error.Error.Code));
                // On an indeterminate result, report the committed prefix and stop.
                if (error.Error.Code is "official_catalog.curation_persistence_failed" or "official_catalog.curation_failure_audit_unavailable")
                    break;
            }
        }
        return results;
    }
    private sealed record OfficialReview([property: JsonRequired] long ExpectedVersion, [property: JsonRequired] string Action,
        [property: JsonRequired] string Reason, OfficialCatalogProposal? CorrectedProposal, string DuplicateResolution = "unresolved", Guid? ExistingGlobalProductId = null);
}
