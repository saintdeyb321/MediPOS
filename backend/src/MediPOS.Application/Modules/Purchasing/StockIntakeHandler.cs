using System.Text.Json;
using System.Globalization;
using MediPOS.Application.Errors;
using MediPOS.Application.Modules.AuditSupport;
using MediPOS.Application.Modules.Branches;
using MediPOS.Application.Modules.Catalog;
using MediPOS.Application.Modules.Catalog.ReplaceProductUnits;
using MediPOS.Application.Modules.IdentityAccess.OperationalAccess;
using MediPOS.Application.Modules.TenancyLicensing;
using MediPOS.Domain.Modules.AuditSupport;
using MediPOS.Domain.Modules.Catalog;
using MediPOS.Domain.Modules.Inventory;
using MediPOS.Domain.Modules.Purchasing;

namespace MediPOS.Application.Modules.Purchasing;

public sealed record StockIntakeInput(string Kind, DateOnly Date, Guid? SupplierId, string? DocumentReference,
    IReadOnlyList<StockIntakeLineInput> Lines);
public sealed record StockIntakeLineInput(Guid ProductId, Guid UnitId, uint ExpectedProductVersion,
    decimal Quantity, decimal? Cost, string? ManufacturerBatch, DateOnly? Expiration);
public sealed record StockIntakeV2Input(DateOnly Date, Guid? SupplierId, string? Identifier, IReadOnlyList<StockIntakeV2LineInput> Lines);
public sealed record StockIntakeV2LineInput(Guid ProductId, Guid UnitId, uint ExpectedProductVersion,
    decimal Quantity, decimal? Cost, string? ManufacturerBatch, DateOnly? Expiration, string Nature);
public sealed record DistributeIntakeInput(int ExpectedVersion, IReadOnlyList<DistributeIntakeRow> Allocations);
public sealed record ReviseIntakeExpirationInput(int ExpectedRevision, DateOnly? Expiration, string Reason);
public sealed record DistributeIntakeRow(Guid LineId, Guid BranchId, decimal Quantity, bool InBaseUnits = false);
public sealed record StockIntakeSummary(Guid Id, string Kind, DateOnly Date, string? SupplierName, string? DocumentReference,
    decimal? Total, bool IsDistributed, int Version, string? Identifier);
public sealed record StockIntakeLineView(Guid Id, Guid ProductId, string ProductName, string UnitName, decimal ConversionToBase,
    decimal Quantity, decimal QuantityBase, decimal? Cost, string LotCode, string? ManufacturerBatch, DateOnly? Expiration,
    int ExpirationRevision, DateOnly? OriginalExpiration, string Nature);
public sealed record StockIntakeDestination(Guid LineId, Guid BranchId, decimal QuantityBase);
public sealed record StockIntakeCost(decimal LastCostBase, decimal AverageCostBase, DateOnly LastDate, decimal? PreviousCostBase);
public sealed record StockIntakeDetail(StockIntakeSummary Intake, IReadOnlyList<StockIntakeLineView> Lines,
    IReadOnlyList<StockIntakeDestination> Destinations);
public sealed record IntakeHistoryRow(Guid Id, string Source, Guid? BranchId, DateOnly Date, string? Identifier,
    string? SupplierName, decimal? Total, string? Currency, string? Distribution, bool HasUnknownCost, string? Nature = null);
public sealed record IntakeHistoryPage(IReadOnlyList<IntakeHistoryRow> Rows, int Total, bool HasArchive = false);

public interface IStockIntakeStore
{
    Task<long> LastSequenceAsync(Guid tenant, DateOnly intakeDate, CancellationToken token);
    Task<long> LastIdentifierSequenceAsync(Guid tenant, DateOnly intakeDate, CancellationToken token);
    Task<bool> ContainsIdentifierAsync(Guid tenant, string identifier, CancellationToken token);
    Task<StockIntake?> FindAsync(Guid tenant, Guid id, bool tracking, CancellationToken token);
    Task<IReadOnlyList<StockIntake>> HistoryAsync(Guid tenant, int offset, int limit, string search, CancellationToken token);
    Task<IntakeHistoryPage> UnifiedHistoryAsync(Guid tenant, int offset, int limit, string search, DateOnly? from, DateOnly? through, CancellationToken token);
    Task<IReadOnlyList<StockIntakeDestination>> ReadDestinationsAsync(Guid tenant, Guid id, CancellationToken token);
    Task<bool> ContainsDocumentAsync(Guid tenant, Guid? supplierId, string reference, CancellationToken token);
    Task<StockIntakeCost?> ReadCostAsync(Guid tenant, Guid productId, CancellationToken token);
    void Add(StockIntake intake);
    void Stage(IReadOnlyList<InventoryLot> lots, IReadOnlyList<StockMovement> movements, AuditLog audit);
    void Record(AuditLog audit);
}

public sealed class StockIntakeHandler(IStockIntakeStore intakeStore, IPurchasingStore purchasing, IBusinessProductStore products,
    IProductUnitConfigurationStore units, IBranchDirectoryReader branches, ITenantLicenseProvisioning licensing,
    ITenantOperationAuthorizer authorization, IRecoverableOperations receipts, TimeProvider clock)
{
    public const string ReceiptKind = "stock-intake-v1";
    public const string DistributionReceiptKind = "stock-intake-distribution-v1";
    public const string ExpirationReceiptKind = "stock-intake-expiration-v1";
    private const int MaximumAllocations = 4_000;
    private static readonly ApplicationError NotFound = new("purchasing.intake_not_found", ErrorCategory.NotFound, "Intake not found.");
    private static readonly ApplicationError InvalidAllocation = new("purchasing.intake_invalid_distribution", ErrorCategory.Validation, "Assign each lot in full to active branches.");
    private static readonly ApplicationError Changed = new("purchasing.intake_changed", ErrorCategory.Conflict, "The intake has already changed.");
    private static readonly ApplicationError IdentifierExists = new("purchasing.intake_identifier_exists", ErrorCategory.Conflict, "This intake identifier is already in use.");
    private static readonly ApplicationError FractionalDistribution = new("purchasing.intake_fractional_distribution", ErrorCategory.Validation,
        "Each multi-branch line requires a whole quantity in its presentation or base unit.");

    public Task<PostedDocument> ReceiveAsync(Guid tenant, Guid actor, Guid request, StockIntakeInput input, CancellationToken token)
    {
        var kind = ReadNature(input.Kind);
        if (input.Lines is not { Count: > 0 and <= StockIntake.MaximumLines } ||
            input.Lines.Any(row => row is null || row.ProductId == Guid.Empty || row.UnitId == Guid.Empty || row.ExpectedProductVersion == 0) ||
            input.SupplierId == Guid.Empty || input.DocumentReference?.Length > 256)
            throw new ApplicationErrorException(ApplicationErrors.InvalidRequest);
        var lines = input.Lines.Select(row => new StockIntakeV2LineInput(row.ProductId, row.UnitId, row.ExpectedProductVersion,
            row.Quantity, row.Cost, row.ManufacturerBatch, row.Expiration, input.Kind)).ToArray();
        return PostAsync(tenant, actor, request, input, input.Date, input.SupplierId, kind, input.DocumentReference, lines, false, null, token);
    }

    public Task<PostedDocument> ReceiveV2Async(Guid tenant, Guid actor, Guid request, StockIntakeV2Input input, CancellationToken token)
    {
        if (input.Lines is not { Count: > 0 and <= StockIntake.MaximumLines } ||
            input.Lines.Any(row => row is null || row.ProductId == Guid.Empty || row.UnitId == Guid.Empty || row.ExpectedProductVersion == 0) ||
            input.SupplierId == Guid.Empty || input.Identifier?.Length > 64)
            throw new ApplicationErrorException(ApplicationErrors.InvalidRequest);
        var identifier = string.IsNullOrWhiteSpace(input.Identifier) ? null : input.Identifier.Trim();
        if (identifier is not null && (!char.IsAsciiLetterOrDigit(identifier[0]) ||
            identifier.Any(ch => !char.IsAsciiLetterOrDigit(ch) && ch is not (' ' or '.' or '-' or '_' or '/'))))
            throw new ApplicationErrorException(ApplicationErrors.InvalidRequest);
        var kinds = input.Lines.Select(row => ReadNature(row.Nature)).Distinct().ToArray();
        var kind = kinds.Length == 1 ? kinds[0] : StockIntakeKind.Mixed;
        return PostAsync(tenant, actor, request, input, input.Date, input.SupplierId, kind, null, input.Lines, true, identifier, token);
    }

    private Task<PostedDocument> PostAsync<T>(Guid tenant, Guid actor, Guid request, T input, DateOnly date, Guid? supplierId,
        StockIntakeKind kind, string? documentReference, IReadOnlyList<StockIntakeV2LineInput> lines, bool requiresIdentifier,
        string? requestedIdentifier, CancellationToken token)
    {
        if (date == DateOnly.MinValue || date == DateOnly.MaxValue)
            throw new ApplicationErrorException(ApplicationErrors.InvalidRequest);
        return RecoverablePosting.ExecuteTenantAsync(receipts, tenant, request, ReceiptKind, input, async ct =>
        {
            await using var scope = await PurchasingValidation.BeginAsync(tenant, licensing, clock, ct).ConfigureAwait(false);
            await OwnerAsync(tenant, null, actor, ct).ConfigureAwait(false);
            var active = await branches.BranchesAsync(tenant, null, 0, 2, ct).ConfigureAwait(false);
            if (active.Count == 0) throw new ApplicationErrorException(ApplicationErrors.BranchNotFound);

            Supplier? supplier = null;
            if (supplierId is { } selectedSupplier)
            {
                supplier = await purchasing.FindSupplierAsync(tenant, selectedSupplier, ct).ConfigureAwait(false)
                    ?? throw new ApplicationErrorException(PurchasingErrors.SupplierNotFound);
                if (!supplier.IsActive) throw new ApplicationErrorException(PurchasingErrors.SupplierInactive);
            }
            var reference = string.IsNullOrWhiteSpace(documentReference) ? null : documentReference.Trim();
            if (reference is not null && await intakeStore.ContainsDocumentAsync(tenant, supplierId, reference, ct).ConfigureAwait(false))
                throw new ApplicationErrorException(PurchasingErrors.DocumentExists);
            var identifier = requestedIdentifier;
            long? identifierSequence = null;
            if (requiresIdentifier && identifier is null)
                (identifier, identifierSequence) = await NextIdentifierAsync(tenant, date, ct).ConfigureAwait(false);
            else if (identifier is not null && await intakeStore.ContainsIdentifierAsync(tenant, identifier, ct).ConfigureAwait(false))
                throw new ApplicationErrorException(IdentifierExists);

            var versions = new Dictionary<Guid, ProductUnitState>();
            foreach (var id in lines.Select(row => row.ProductId).Distinct().Order())
                versions.Add(id, await units.LockAsync(tenant, id, ct).ConfigureAwait(false)
                    ?? throw new ApplicationErrorException(CatalogErrors.ConcurrentChange));

            var catalog = await products.ReadByIdsAsync(tenant, versions.Keys.ToArray(), ct).ConfigureAwait(false);
            var sequence = await intakeStore.LastSequenceAsync(tenant, date, ct).ConfigureAwait(false);
            var now = clock.GetUtcNow();
            StockIntake intake;
            try
            {
                intake = StockIntake.Create(tenant, kind, date, supplier, reference, actor, now, identifier, identifierSequence);
                foreach (var row in lines)
                {
                    var state = versions[row.ProductId];
                    if (state.Version != row.ExpectedProductVersion)
                        throw new ApplicationErrorException(CatalogErrors.ConcurrentChange);
                    if (!catalog.TryGetValue(row.ProductId, out var product))
                        throw new ApplicationErrorException(CatalogErrors.BusinessProductNotFound);
                    var unit = state.Units.SingleOrDefault(item => item.Id == row.UnitId)
                        ?? throw new ApplicationErrorException(CatalogErrors.ConcurrentChange);
                    intake.AddLine(product, unit, row.Quantity, row.Cost, row.ManufacturerBatch, row.Expiration, checked(++sequence), ReadNature(row.Nature));
                    if (requiresIdentifier && StockIntakeLineRules.InvalidFraction(product.ProductType,
                        state.Units.FirstOrDefault(candidate => candidate.IsBaseUnit && candidate.IsActive)?.Name,
                        row.Nature == "purchase", row.Quantity, intake.Lines[^1].QuantityBase, active.Count > 1))
                        throw new ApplicationErrorException(FractionalDistribution);
                }
                _ = intake.Lines.Sum(line => line.Subtotal ?? 0m);
            }
            catch (Exception error) when (error is ArgumentException or ArithmeticException)
            {
                throw new ApplicationErrorException(ApplicationErrors.InvalidRequest);
            }
            intakeStore.Add(intake);
            intakeStore.Record(AuditTrail.Record(tenant, actor, AuditAction.StockIntakeReceived, intake.Id, now, null,
                JsonSerializer.Serialize(new { date = intake.IntakeDate, identifier = intake.Identifier, count = intake.Lines.Count,
                    purchases = intake.Lines.Count(line => line.Kind == StockIntakeKind.Purchase) })));
            if (active.Count == 1)
            {
                var branch = active[0].Id;
                await OwnerAsync(tenant, branch, actor, ct).ConfigureAwait(false);
                Stage(intake, intake.Lines.Select(line => new StockIntakeShare(line.Id, branch, line.QuantityBase)).ToArray(), actor, now);
            }
            await OwnerAsync(tenant, null, actor, ct).ConfigureAwait(false);
            await scope.CompleteAsync(ct).ConfigureAwait(false);
            return intake.Id;
        }, token);
    }

    public async Task<string> SuggestIdentifierAsync(Guid tenant, DateOnly date, CancellationToken token)
    {
        if (date == DateOnly.MinValue || date == DateOnly.MaxValue) throw new ApplicationErrorException(ApplicationErrors.InvalidRequest);
        await OwnerAsync(tenant, null, null, token).ConfigureAwait(false);
        return (await NextIdentifierAsync(tenant, date, token).ConfigureAwait(false)).Identifier;
    }

    private async Task<(string Identifier, long Sequence)> NextIdentifierAsync(Guid tenant, DateOnly date, CancellationToken token)
    {
        var sequence = await intakeStore.LastIdentifierSequenceAsync(tenant, date, token).ConfigureAwait(false);
        var prefix = date.ToString("dd-MM-yyyy", CultureInfo.InvariantCulture) + "-CP";
        string identifier;
        do { identifier = prefix + checked(++sequence).ToString("D4", CultureInfo.InvariantCulture); }
        while (await intakeStore.ContainsIdentifierAsync(tenant, identifier, token).ConfigureAwait(false));
        return (identifier, sequence);
    }

    private static StockIntakeKind ReadNature(string value) => value switch
    {
        "purchase" => StockIntakeKind.Purchase,
        "existing" => StockIntakeKind.ExistingMerchandise,
        _ => throw new ApplicationErrorException(ApplicationErrors.InvalidRequest)
    };

    private static string Nature(StockIntakeKind kind) => kind switch
    {
        StockIntakeKind.Purchase => "purchase",
        StockIntakeKind.ExistingMerchandise => "existing",
        StockIntakeKind.Mixed => "mixed",
        _ => throw new ArgumentOutOfRangeException(nameof(kind))
    };

    public Task<PostedDocument> DistributeAsync(Guid tenant, Guid id, Guid actor, Guid request, DistributeIntakeInput input,
        CancellationToken token)
    {
        if (input.Allocations is not { Count: > 0 and <= MaximumAllocations } || input.ExpectedVersion < 1 ||
            input.Allocations.Any(row => row is null || row.BranchId == Guid.Empty || row.LineId == Guid.Empty ||
                row.Quantity <= 0 || decimal.Truncate(row.Quantity) != row.Quantity))
            throw new ApplicationErrorException(InvalidAllocation);

        return RecoverablePosting.ExecuteTenantAsync(receipts, tenant, request, DistributionReceiptKind, new { id, input }, async ct =>
        {
            await using var scope = await PurchasingValidation.BeginAsync(tenant, licensing, clock, ct).ConfigureAwait(false);
            await OwnerAsync(tenant, null, actor, ct).ConfigureAwait(false);
            var intake = await intakeStore.FindAsync(tenant, id, true, ct).ConfigureAwait(false)
                ?? throw new ApplicationErrorException(NotFound);
            if (intake.Version != input.ExpectedVersion || intake.DistributedAt.HasValue)
                throw new ApplicationErrorException(Changed);
            var lines = intake.Lines.ToDictionary(row => row.Id);
            foreach (var branch in input.Allocations.Select(row => row.BranchId).Distinct().Order())
                await OwnerAsync(tenant, branch, actor, ct).ConfigureAwait(false);

            try
            {
                var shares = input.Allocations.Select(row => lines.TryGetValue(row.LineId, out var line)
                    ? new StockIntakeShare(line.Id, row.BranchId, row.InBaseUnits ? row.Quantity :
                        ProductUnit.ConvertExactly(row.Quantity, line.ConversionToBase))
                    : throw new ApplicationErrorException(InvalidAllocation)).ToArray();
                Stage(intake, shares, actor, clock.GetUtcNow());
            }
            catch (Exception error) when (error is ArgumentException or ArithmeticException)
            {
                throw new ApplicationErrorException(InvalidAllocation);
            }
            await OwnerAsync(tenant, null, actor, ct).ConfigureAwait(false);
            await scope.CompleteAsync(ct).ConfigureAwait(false);
            return id;
        }, token);
    }

    public async Task<IReadOnlyList<StockIntakeSummary>> HistoryAsync(Guid tenant, int offset, int limit, string input, CancellationToken token)
    {
        if (offset is < 0 or > 10_000 || limit is < 1 or > 100 || input.Length > 128 || input.Contains('\0'))
            throw new ApplicationErrorException(ApplicationErrors.InvalidRequest);
        await OwnerAsync(tenant, null, null, token).ConfigureAwait(false);
        var rows = await intakeStore.HistoryAsync(tenant, offset, limit, input.Trim(), token).ConfigureAwait(false);
        await OwnerAsync(tenant, null, null, token).ConfigureAwait(false);
        return rows.Select(Summary).ToArray();
    }

    public async Task<StockIntakeDetail> ReadAsync(Guid tenant, Guid id, CancellationToken token)
    {
        await OwnerAsync(tenant, null, null, token).ConfigureAwait(false);
        var row = await intakeStore.FindAsync(tenant, id, false, token).ConfigureAwait(false)
            ?? throw new ApplicationErrorException(NotFound);
        var destinations = await intakeStore.ReadDestinationsAsync(tenant, id, token).ConfigureAwait(false);
        await OwnerAsync(tenant, null, null, token).ConfigureAwait(false);
        return new(Summary(row), row.Lines.OrderBy(line => line.Sequence).Select(line => new StockIntakeLineView(
            line.Id, line.BusinessProductId, line.ProductName, line.UnitName, line.ConversionToBase, line.Quantity, line.QuantityBase,
            line.Cost, line.LotCode, line.ManufacturerBatch, line.EffectiveExpiration, line.ExpirationRevision, line.Expiration, Nature(line.Kind))).ToArray(), destinations);
    }

    public async Task<IntakeHistoryPage> UnifiedHistoryAsync(Guid tenant, int offset, int limit, string search,
        DateOnly? from, DateOnly? until, CancellationToken token)
    {
        if (offset < 0 || limit is < 1 or > 100 || search.Length > 128 || search.Contains('\0') ||
            until.HasValue && (!from.HasValue || until < from))
            throw new ApplicationErrorException(ApplicationErrors.InvalidRequest);
        await OwnerAsync(tenant, null, null, token).ConfigureAwait(false);
        var page = await intakeStore.UnifiedHistoryAsync(tenant, offset, limit, search.Trim(), from, until ?? from, token).ConfigureAwait(false);
        await OwnerAsync(tenant, null, null, token).ConfigureAwait(false);
        return page;
    }

    public Task<PostedDocument> ReviseExpirationAsync(Guid tenant, Guid intakeId, Guid lineId, Guid actor, Guid request,
        ReviseIntakeExpirationInput input, CancellationToken token)
    {
        if (input.ExpectedRevision < 0 || string.IsNullOrWhiteSpace(input.Reason) ||
            input.Reason.Trim().Length > StockMovement.MaximumReasonLength)
            throw new ApplicationErrorException(ApplicationErrors.InvalidRequest);

        return RecoverablePosting.ExecuteTenantAsync(receipts, tenant, request, ExpirationReceiptKind, new { intakeId, lineId, input }, async ct =>
        {
            await OwnerAsync(tenant, null, actor, ct).ConfigureAwait(false);
            await using var scope = await PurchasingValidation.BeginAsync(tenant, licensing, clock, ct).ConfigureAwait(false);
            var intake = await intakeStore.FindAsync(tenant, intakeId, true, ct).ConfigureAwait(false);
            var line = intake?.Lines.SingleOrDefault(row => row.Id == lineId) ?? throw new ApplicationErrorException(NotFound);
            if (line.ExpirationRevision != input.ExpectedRevision) throw new ApplicationErrorException(Changed);
            var previous = line.EffectiveExpiration;
            try { line.ReviseExpiration(input.Expiration); }
            catch (ArgumentException) { throw new ApplicationErrorException(ApplicationErrors.InvalidRequest); }
            intakeStore.Record(AuditTrail.Record(tenant, actor, AuditAction.StockIntakeExpirationRevised, intakeId, clock.GetUtcNow(),
                JsonSerializer.Serialize(new { lineId, expiration = previous }),
                JsonSerializer.Serialize(new { lineId, expiration = line.EffectiveExpiration, revision = line.ExpirationRevision, reason = input.Reason.Trim() })));
            await OwnerAsync(tenant, null, actor, ct).ConfigureAwait(false);
            await scope.CompleteAsync(ct).ConfigureAwait(false);
            return intakeId;
        }, token);
    }

    public async Task<StockIntakeCost?> ReadCostAsync(Guid tenant, Guid product, CancellationToken token)
    {
        await OwnerAsync(tenant, null, null, token).ConfigureAwait(false);
        var cost = await intakeStore.ReadCostAsync(tenant, product, token).ConfigureAwait(false);
        await OwnerAsync(tenant, null, null, token).ConfigureAwait(false);
        return cost;
    }

    private void Stage(StockIntake intake, StockIntakeShare[] shares, Guid actor, DateTimeOffset now)
    {
        var lots = intake.Distribute(shares, actor, now);
        var audit = AuditTrail.Record(intake.TenantId, actor, AuditAction.StockIntakeDistributed, intake.Id, now, null,
            JsonSerializer.Serialize(new { destinations = shares.Select(share => share.BranchId).Distinct().Count(), allocations = shares.Length }));
        intakeStore.Stage(lots, lots.Select(lot => StockMovement.AssignIntake(lot, actor, now)).ToArray(), audit);
    }

    private Task<AccessContext> OwnerAsync(Guid tenant, Guid? branch, Guid? actor, CancellationToken token) =>
        authorization.RequireAsync(tenant, branch, actor, TenantOperation.Administration, token);

    private static StockIntakeSummary Summary(StockIntake row) => new(row.Id, Nature(row.Kind),
        row.IntakeDate, row.SupplierName, row.DocumentReference, row.Total, row.DistributedAt.HasValue, row.Version, row.Identifier);
}
