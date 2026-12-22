using System.Text.Json;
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
public sealed record DistributeIntakeInput(int ExpectedVersion, IReadOnlyList<DistributeIntakeRow> Allocations);
public sealed record ReviseIntakeExpirationInput(int ExpectedRevision, DateOnly? Expiration, string Reason);
public sealed record DistributeIntakeRow(Guid LineId, Guid BranchId, decimal Quantity, bool InBaseUnits = false);
public sealed record StockIntakeSummary(Guid Id, string Kind, DateOnly Date, string? SupplierName, string? DocumentReference,
    decimal? Total, bool IsDistributed, int Version);
public sealed record StockIntakeLineView(Guid Id, Guid ProductId, string ProductName, string UnitName, decimal ConversionToBase,
    decimal Quantity, decimal QuantityBase, decimal? Cost, string LotCode, string? ManufacturerBatch, DateOnly? Expiration,
    int ExpirationRevision, DateOnly? OriginalExpiration);
public sealed record StockIntakeDestination(Guid LineId, Guid BranchId, decimal QuantityBase);
public sealed record StockIntakeCost(decimal LastCostBase, decimal AverageCostBase, DateOnly LastDate, decimal? PreviousCostBase);
public sealed record StockIntakeDetail(StockIntakeSummary Intake, IReadOnlyList<StockIntakeLineView> Lines,
    IReadOnlyList<StockIntakeDestination> Destinations);

public interface IStockIntakeStore
{
    Task<long> LastSequenceAsync(Guid tenant, DateOnly intakeDate, CancellationToken token);
    Task<StockIntake?> FindAsync(Guid tenant, Guid id, bool tracking, CancellationToken token);
    Task<IReadOnlyList<StockIntake>> HistoryAsync(Guid tenant, int offset, int limit, string search, CancellationToken token);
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

    public Task<PostedDocument> ReceiveAsync(Guid tenant, Guid actor, Guid request, StockIntakeInput input, CancellationToken token)
    {
        var kind = input.Kind switch
        {
            "purchase" => StockIntakeKind.Purchase,
            "existing" => StockIntakeKind.ExistingMerchandise,
            _ => throw new ApplicationErrorException(ApplicationErrors.InvalidRequest)
        };
        if (input.Lines is not { Count: > 0 and <= StockIntake.MaximumLines } ||
            input.Lines.Any(row => row is null || row.ProductId == Guid.Empty || row.UnitId == Guid.Empty || row.ExpectedProductVersion == 0) ||
            input.SupplierId == Guid.Empty || input.DocumentReference?.Length > 256)
            throw new ApplicationErrorException(ApplicationErrors.InvalidRequest);

        return RecoverablePosting.ExecuteTenantAsync(receipts, tenant, request, ReceiptKind, input, async ct =>
        {
            await using var scope = await PurchasingValidation.BeginAsync(tenant, licensing, clock, ct).ConfigureAwait(false);
            await OwnerAsync(tenant, null, actor, ct).ConfigureAwait(false);
            var active = await branches.BranchesAsync(tenant, null, 0, 2, ct).ConfigureAwait(false);
            if (active.Count == 0) throw new ApplicationErrorException(ApplicationErrors.BranchNotFound);

            Supplier? supplier = null;
            if (input.SupplierId is { } supplierId)
            {
                supplier = await purchasing.FindSupplierAsync(tenant, supplierId, ct).ConfigureAwait(false)
                    ?? throw new ApplicationErrorException(PurchasingErrors.SupplierNotFound);
                if (!supplier.IsActive) throw new ApplicationErrorException(PurchasingErrors.SupplierInactive);
            }
            var reference = string.IsNullOrWhiteSpace(input.DocumentReference) ? null : input.DocumentReference.Trim();
            if (reference is not null && await intakeStore.ContainsDocumentAsync(tenant, input.SupplierId, reference, ct).ConfigureAwait(false))
                throw new ApplicationErrorException(PurchasingErrors.DocumentExists);

            var versions = new Dictionary<Guid, ProductUnitState>();
            foreach (var id in input.Lines.Select(row => row.ProductId).Distinct().Order())
                versions.Add(id, await units.LockAsync(tenant, id, ct).ConfigureAwait(false)
                    ?? throw new ApplicationErrorException(CatalogErrors.ConcurrentChange));

            var catalog = await products.ReadByIdsAsync(tenant, versions.Keys.ToArray(), ct).ConfigureAwait(false);
            var sequence = await intakeStore.LastSequenceAsync(tenant, input.Date, ct).ConfigureAwait(false);
            var now = clock.GetUtcNow();
            StockIntake intake;
            try
            {
                intake = StockIntake.Create(tenant, kind, input.Date, supplier, reference, actor, now);
                foreach (var row in input.Lines)
                {
                    var state = versions[row.ProductId];
                    if (state.Version != row.ExpectedProductVersion)
                        throw new ApplicationErrorException(CatalogErrors.ConcurrentChange);
                    if (!catalog.TryGetValue(row.ProductId, out var product))
                        throw new ApplicationErrorException(CatalogErrors.BusinessProductNotFound);
                    var unit = state.Units.SingleOrDefault(item => item.Id == row.UnitId)
                        ?? throw new ApplicationErrorException(CatalogErrors.ConcurrentChange);
                    intake.AddLine(product, unit, row.Quantity, row.Cost, row.ManufacturerBatch, row.Expiration, checked(++sequence));
                }
                _ = intake.Total;
            }
            catch (Exception error) when (error is ArgumentException or ArithmeticException)
            {
                throw new ApplicationErrorException(ApplicationErrors.InvalidRequest);
            }
            intakeStore.Add(intake);
            intakeStore.Record(AuditTrail.Record(tenant, actor, AuditAction.StockIntakeReceived, intake.Id, now, null,
                JsonSerializer.Serialize(new { date = intake.IntakeDate, count = intake.Lines.Count })));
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
            line.Cost, line.LotCode, line.ManufacturerBatch, line.EffectiveExpiration, line.ExpirationRevision, line.Expiration)).ToArray(), destinations);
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

    private static StockIntakeSummary Summary(StockIntake row) => new(row.Id, row.Kind == StockIntakeKind.Purchase ? "purchase" : "existing",
        row.IntakeDate, row.SupplierName, row.DocumentReference, row.Total, row.DistributedAt.HasValue, row.Version);
}
