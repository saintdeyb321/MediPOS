using System.Diagnostics;
using System.Text.Json.Serialization;
using MediPOS.Application.Errors;
using MediPOS.Application.Modules.Catalog;
using MediPOS.Application.Modules.Catalog.OfficialCuration;
using MediPOS.Application.Modules.Catalog.OfficialImport;
using MediPOS.Domain.Modules.Catalog.OfficialCuration;
using MediPOS.Domain.Modules.Catalog.OfficialImport;

namespace MediPOS.Api.Platform;

internal sealed record DevReferencePageRequest([property: JsonRequired] Guid BatchId, [property: JsonRequired] int Offset);
internal sealed record DevReferencePageResult(int Scanned, int Published, int PreviouslyPublished, int Exceptions, int? NextOffset);

internal sealed class DevReferenceCatalogPage(OfficialCatalogWeb settings, SessionOfficialCatalog authority,
    PlatformCategoryQueries categories, GetOfficialCatalogStagingRowsHandler staging, IOfficialCatalogPublicationHistory history,
    PrepareOfficialCatalogCandidateHandler prepare, ReviewOfficialCatalogCandidateHandler review, PublishApprovedOfficialCatalogCandidateHandler publish)
{
    private const int PageSize = 100;
    private const int PagesPerRequest = 5;
    private static readonly TimeSpan PageBudget = TimeSpan.FromSeconds(25);
    private const string CorrectionNote = "DEV referencial: campos factuales de un solo principio activo copiados de la fila XLSX, sin equivalencia ni conversión comercial.";
    private const string ApprovalNote = "DEV referencial: revisión acotada de código, registro, principio activo, concentración y forma de la fuente aprobada.";

    public async Task<DevReferencePageResult> RunAsync(DevReferencePageRequest request, CancellationToken token)
    {
        if (request.BatchId == Guid.Empty || request.Offset is < 0 or > 100_000)
            throw OfficialCatalogErrors.Error("dev_reference_cursor_invalid");
        var startedAt = Stopwatch.GetTimestamp();
        var supervisor = await OfficialCurationAccess.RequireAsync(authority, true, token);
        var reviewer = await OfficialCurationAccess.RequireAsync(authority, false, token);
        if (supervisor.ActorId != reviewer.ActorId || !settings.CanImport(supervisor.ActorId))
            throw OfficialCatalogErrors.Error("platform_denied", ErrorCategory.Forbidden);

        var first = await staging.HandleAsync(new(request.BatchId, Offset: request.Offset, Limit: PageSize), token);
        var batch = first.Batch;
        var input = settings.Inputs.SingleOrDefault(item => item.DevReferenceOnly && item.Source.Code == batch.SourceCode &&
            item.Version == batch.SourceVersion && item.Sha256 == batch.SourceChecksumSha256 && item.SourcePublishedAtUtc == batch.SourcePublishedAtUtc);
        if (input is null || batch.Status != OfficialCatalogStates.Staged)
            throw OfficialCatalogErrors.Error("source_checksum_unapproved", ErrorCategory.Forbidden);
        if ((await history.ReadAsync([batch.SourceCode], token)).Any(version => version.SourceVersion != batch.SourceVersion))
            throw OfficialCatalogErrors.Error("dev_reference_initial_only", ErrorCategory.Conflict);
        var medicineCategory = (await categories.ReadAsync(100, token)).SingleOrDefault(category =>
            category.IsActive && category.Name.Equals("Medicamentos", StringComparison.OrdinalIgnoreCase));
        if (medicineCategory is null) throw OfficialCatalogErrors.Error("dev_reference_category_required", ErrorCategory.Conflict);

        var scanned = 0;
        var published = 0;
        var previouslyPublished = 0;
        var exceptions = 0;
        var offset = request.Offset;
        for (var index = 0; index < PagesPerRequest; index++)
        {
            var page = index == 0 ? first : await staging.HandleAsync(new(request.BatchId, Offset: offset, Limit: PageSize), token);
            foreach (var row in page.Rows)
            {
                token.ThrowIfCancellationRequested();
                if (scanned > 0 && Stopwatch.GetElapsedTime(startedAt) >= PageBudget)
                    return new(scanned, published, previouslyPublished, exceptions, request.Offset + scanned);
                scanned++;
                var proposal = OfficialCatalogInput.DevReferenceProposal(row, input.OriginalWorkbookSha256!, medicineCategory.Id);
                if (proposal is null) { exceptions++; continue; }
                try
                {
                    var result = await PublishRowAsync(row.Id, proposal, token);
                    if (result is null) exceptions++;
                    else if (result.AlreadyPublished) previouslyPublished++;
                    else published++;
                }
                catch (ApplicationErrorException error) when (error.Error.Code is "official_catalog.curation_duplicate_conflict" or
                    "official_catalog.curation_duplicate_unresolved" or "official_catalog.curation_identity_conflict" or
                    "official_catalog.curation_duplicate_evidence_changed" or "official_catalog.curation_duplicate_review_limit")
                { exceptions++; }
            }
            if (!page.HasMore) return new(scanned, published, previouslyPublished, exceptions, null);
            offset += page.Rows.Count;
        }
        return new(scanned, published, previouslyPublished, exceptions, offset);
    }

    private async Task<OfficialCatalogPublishResult?> PublishRowAsync(Guid row, OfficialCatalogProposal proposal, CancellationToken token)
    {
        var candidate = await prepare.HandleAsync(new(row), token);
        if (candidate.Status == OfficialCurationStates.Published)
            return await publish.HandleAsync(new(candidate.Id, candidate.ApprovedVersion!.Value), token);
        if (candidate.DuplicateEvidence.Any(evidence => evidence.Kind != "pharmaceutically_similar")) return null;
        if (candidate is { Status: OfficialCurationStates.NeedsCorrection, Version: 1 })
            candidate = await review.HandleAsync(new(candidate.Id, candidate.Version, "save_correction", CorrectionNote, proposal), token);
        if (candidate.Status == OfficialCurationStates.PendingReview && candidate.ReviewNotes == CorrectionNote &&
            candidate.Proposal.Fingerprint() == proposal.Fingerprint() && candidate.Errors.Length == 0)
            candidate = await review.HandleAsync(new(candidate.Id, candidate.Version, "approve", ApprovalNote), token);
        if (candidate is { Status: OfficialCurationStates.Approved, ApprovedVersion: { } version, ReviewNotes: ApprovalNote } &&
            candidate.Proposal.Fingerprint() == proposal.Fingerprint())
            return await publish.HandleAsync(new(candidate.Id, version), token);
        return null;
    }

}
