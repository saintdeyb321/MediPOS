using System.Text.Json;
using MediPOS.Application.Errors;
using MediPOS.Application.Modules.Branches.CreateBranch;
using MediPOS.Application.Modules.Cash.CloseCashSession;
using MediPOS.Application.Modules.Cash.OpenCashSession;
using MediPOS.Application.Modules.Catalog;
using MediPOS.Application.Modules.Catalog.CreateCategory;
using MediPOS.Application.Modules.Catalog.CreateLocalBusinessProduct;
using MediPOS.Application.Modules.Catalog.ProductImport;
using MediPOS.Application.Modules.Catalog.ReplaceProductUnits;
using MediPOS.Application.Modules.Commissions.SetCommissionRule;
using MediPOS.Application.Modules.Commissions.SetTenantCommissionsEnabled;
using MediPOS.Application.Modules.IdentityAccess.Authentication;
using MediPOS.Application.Modules.IdentityAccess.CreateMembership;
using MediPOS.Application.Modules.IdentityAccess.DeactivateMembership;
using MediPOS.Application.Modules.IdentityAccess.OperationalAccess;
using MediPOS.Application.Modules.Inventory;
using MediPOS.Application.Modules.Inventory.AdjustStock;
using MediPOS.Application.Modules.Inventory.SetBranchProductStockThreshold;
using MediPOS.Application.Modules.Purchasing;
using MediPOS.Application.Modules.Purchasing.ConfirmPurchase;
using MediPOS.Application.Modules.Purchasing.CreatePurchase;
using MediPOS.Application.Modules.Purchasing.CreateSupplier;
using MediPOS.Application.Modules.Purchasing.ReplacePurchaseLines;
using MediPOS.Application.Modules.Reporting.GetOwnerCommissionsReport;
using MediPOS.Application.Modules.SalesPos.ConfirmSale;
using MediPOS.Application.Modules.SalesPos.CreateSaleDraft;
using MediPOS.Application.Modules.SalesPos.GetInternalTicket;
using MediPOS.Application.Modules.SalesPos.VoidSale;
using MediPOS.Application.Modules.Transfers.ApproveTransfer;
using MediPOS.Application.Modules.Transfers.DispatchTransfer;
using MediPOS.Application.Modules.Transfers.ReceiveTransfer;
using MediPOS.Application.Modules.Transfers.RequestTransfer;
using MediPOS.Domain.Modules.AuditSupport;
using MediPOS.Domain.Modules.Catalog;
using MediPOS.Domain.Modules.Commissions;
using MediPOS.Domain.Modules.IdentityAccess;
using MediPOS.Domain.Modules.Inventory;
using MediPOS.Domain.Modules.SalesPos;
using MediPOS.Infrastructure;
using MediPOS.Infrastructure.Persistence;
using MediPOS.IntegrationTests.Modules.Cash;
using MediPOS.IntegrationTests.Modules.Catalog;
using MediPOS.IntegrationTests.Modules.IdentityAccess;
using MediPOS.IntegrationTests.Modules.TenancyLicensing;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace MediPOS.IntegrationTests.Modules.Purchasing;

[Collection("PostgreSQL")]
[Trait("Category", "PostgreSql")]
public sealed class RecoverableOperationPostgreSqlTests(PostgreSqlFixture fixture)
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    private static CancellationToken Token => TestContext.Current.CancellationToken;
    private const string Hash = "AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA";

    [Theory]
    [InlineData("supplier")]
    [InlineData("adjustment")]
    [InlineData("minimum")]
    [InlineData("sale-draft")]
    [InlineData("purchase-draft")]
    public async Task ResponseLossIsRecoveredAndAnIdenticalRetryNeverInvokesTheBusinessWriteAgain(string kind)
    {
        var data = await Prepare();
        await using var services = Runtime();
        await using var db = fixture.CreateContext(data.Owner.TenantId);
        var movementsBefore = kind == "purchase-draft" ? await db.StockMovements.CountAsync(Token) : 0;
        var id = Guid.NewGuid();
        OperationReceipt first;
        await using (var scope = services.CreateAsyncScope())
        {
            var source = Authenticate(scope.ServiceProvider, data.Owner.UserId);
            if (kind == "sale-draft") await source.GetRequiredService<OpenCashSessionHandler>().HandleAsync(new(data.Owner.TenantId, data.Owner.BranchId, 0m), Token);
            first = await source.GetRequiredService<IRecoverableOperations>().ExecuteAsync(data.Owner.TenantId, data.Owner.BranchId, id, kind, Hash, token => Write(source, data, kind, token), Token);
        }
        // The caller lost the response. Recovery uses a new scope and the same intention, not another POST.
        await using var recoveryScope = services.CreateAsyncScope();
        var recovery = Authenticate(recoveryScope.ServiceProvider, data.Owner.UserId).GetRequiredService<IRecoverableOperations>();
        Assert.Equal(first, await recovery.ReadAsync(data.Owner.TenantId, data.Owner.BranchId, id, Token));
        Assert.Equal(first, await recovery.ExecuteAsync(data.Owner.TenantId, data.Owner.BranchId, id, kind, Hash, _ => throw new InvalidOperationException("Duplicate write"), Token));
        var conflict = await Assert.ThrowsAsync<ApplicationErrorException>(() => recovery.ExecuteAsync(data.Owner.TenantId, data.Owner.BranchId, id, kind, new string('B', 64), _ => throw new InvalidOperationException(), Token));
        Assert.Equal("operation.intention_conflict", conflict.Error.Code);
        Assert.Equal(1, await db.Database.SqlQuery<int>($"SELECT count(*)::int AS \"Value\" FROM tenant_operation_receipts WHERE request_id = {id}").SingleAsync(Token));
        if (kind == "adjustment") Assert.Equal(4m, (await db.InventoryLots.SingleAsync(x => x.Id == data.LotId, Token)).QuantityAvailableBase);
        if (kind == "purchase-draft")
        {
            var original = JsonSerializer.Deserialize<PurchaseDetails>(first.ResultJson, Json)!;
            var second = await recovery.ExecuteAsync(data.Owner.TenantId, data.Owner.BranchId, Guid.NewGuid(), kind, Hash, token => Write(recoveryScope.ServiceProvider, data, kind, token), Token);
            var independent = JsonSerializer.Deserialize<PurchaseDetails>(second.ResultJson, Json)!;
            Assert.NotEqual(original.Id, independent.Id);
            Assert.Equal(data.Owner.BranchId, original.BranchId);
            Assert.True(await db.Purchases.AnyAsync(x => x.Id == original.Id && x.BranchId == original.BranchId, Token));
            Assert.Equal(original.DocumentReference, independent.DocumentReference);
            Assert.Equal(2, await db.Purchases.CountAsync(x => x.DocumentReference == original.DocumentReference, Token));
            Assert.False(await db.PurchaseLines.AnyAsync(x => x.PurchaseId == original.Id || x.PurchaseId == independent.Id, Token));
            Assert.Equal(movementsBefore, await db.StockMovements.CountAsync(Token));
            Assert.Equal(5m, (await db.InventoryLots.SingleAsync(x => x.Id == data.LotId, Token)).QuantityAvailableBase);
        }
    }

    [Fact]
    public async Task TransferRequestCommitsOneOriginalAndBindsTheKeyToItsDestination()
    {
        var data = await Prepare(); var owner = data.Owner;
        await using var services = Runtime(); await using var firstScope = services.CreateAsyncScope(); await using var secondScope = services.CreateAsyncScope();
        var firstSource = Authenticate(firstScope.ServiceProvider, owner.UserId);
        var replay = Authenticate(secondScope.ServiceProvider, owner.UserId).GetRequiredService<IRecoverableOperations>();
        var operations = firstSource.GetRequiredService<IRecoverableOperations>();
        await using var db = fixture.CreateContext(owner.TenantId);
        var command = await TransferCommand(firstSource, data, db);
        var entity = await db.Branches.Where(b => b.Id == owner.BranchId).Select(b => b.LegalEntityId).SingleAsync(Token);
        var other = await firstSource.GetRequiredService<CreateBranchHandler>().HandleAsync(new(owner.TenantId, entity, "Alterna", owner.UserId), Token);
        var stockBefore = await db.StockMovements.CountAsync(Token);
        var key = Guid.NewGuid();
        var saved = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        Task<string> Write(CancellationToken token) => WriteTransfer(firstSource, command, token);
        var original = operations.ExecuteAsync(owner.TenantId, command.DestinationBranchId, key, "transfer-request", Hash, async token =>
        {
            var result = await Write(token);
            saved.SetResult(); await release.Task.WaitAsync(token);
            return result;
        }, Token);
        try
        {
            await saved.Task.WaitAsync(TimeSpan.FromSeconds(10), Token);
            Assert.Equal(0, await db.Transfers.CountAsync(Token));
            Assert.Equal("operation.not_observed", (await Assert.ThrowsAsync<ApplicationErrorException>(() => replay.ReadAsync(owner.TenantId, command.DestinationBranchId, key, Token))).Error.Code);
            var busy = await Assert.ThrowsAsync<ApplicationErrorException>(() => replay.ExecuteAsync(owner.TenantId, other.Id, key, "transfer-request", Hash,
                _ => throw new InvalidOperationException("A competing branch cannot write this intention."), Token));
            Assert.Equal("operation.in_progress", busy.Error.Code);
        }
        finally { release.TrySetResult(); await original; }

        var receipt = await original;
        using var result = JsonDocument.Parse(receipt.ResultJson); var transferId = result.RootElement.GetProperty("id").GetGuid();
        Assert.Equal(receipt, await replay.ReadAsync(owner.TenantId, command.DestinationBranchId, key, Token));
        Assert.Equal("operation.not_observed", (await Assert.ThrowsAsync<ApplicationErrorException>(() => replay.ReadAsync(owner.TenantId, other.Id, key, Token))).Error.Code);
        Task<string> UnexpectedWrite(CancellationToken _) => throw new InvalidOperationException("Replay cannot dispatch the write.");
        Assert.Equal(receipt, await replay.ExecuteAsync(owner.TenantId, command.DestinationBranchId, key, "transfer-request", Hash, UnexpectedWrite, Token));
        var branchConflict = await Assert.ThrowsAsync<ApplicationErrorException>(() => replay.ExecuteAsync(owner.TenantId, other.Id, key, "transfer-request", Hash, UnexpectedWrite, Token));
        var payloadConflict = await Assert.ThrowsAsync<ApplicationErrorException>(() => replay.ExecuteAsync(owner.TenantId, command.DestinationBranchId, key, "transfer-request", new string('B', 64), UnexpectedWrite, Token));
        Assert.Equal("operation.intention_conflict", branchConflict.Error.Code); Assert.Equal(branchConflict.Error, payloadConflict.Error);
        var independent = await operations.ExecuteAsync(owner.TenantId, command.DestinationBranchId, Guid.NewGuid(), "transfer-request", Hash, Write, Token);
        Assert.NotEqual(receipt.ResultJson, independent.ResultJson);
        Assert.Equal(2, await db.Transfers.CountAsync(Token));
        Assert.Single(await db.TransferLines.Where(x => x.TransferId == transferId).ToListAsync(Token));
        Assert.Single(await db.TransferEvents.Where(x => x.TransferId == transferId).ToListAsync(Token));
        Assert.Equal(1, await db.AuditLogs.CountAsync(x => x.EntityId == transferId && x.Action == AuditAction.TransferRequested, Token));
        Assert.Equal(stockBefore, await db.StockMovements.CountAsync(Token));
    }

    [Fact]
    public async Task TransferRequestFailureBetweenBusinessSaveAndReceiptRollsBackEverything()
    {
        var data = await Prepare(); var owner = data.Owner;
        await using var services = Runtime(); await using var scope = services.CreateAsyncScope();
        var source = Authenticate(scope.ServiceProvider, owner.UserId); var operations = source.GetRequiredService<IRecoverableOperations>();
        await using var db = fixture.CreateContext(owner.TenantId); var command = await TransferCommand(source, data, db);
        var key = Guid.NewGuid();
        await Assert.ThrowsAsync<IOException>(() => operations.ExecuteAsync(owner.TenantId, command.DestinationBranchId, key, "transfer-request", Hash, async token =>
        {
            await WriteTransfer(source, command, token);
            throw new IOException("Injected after the inner SaveChanges and before the receipt.");
        }, Token));
        Assert.Empty(await db.Transfers.ToListAsync(Token));
        Assert.Empty(await db.TransferLines.ToListAsync(Token));
        Assert.Empty(await db.TransferEvents.ToListAsync(Token));
        Assert.False(await db.AuditLogs.AnyAsync(x => x.Action == AuditAction.TransferRequested, Token));
        Assert.Equal("operation.not_observed", (await Assert.ThrowsAsync<ApplicationErrorException>(() => operations.ReadAsync(owner.TenantId, command.DestinationBranchId, key, Token))).Error.Code);
    }

    private static async Task<RequestTransferCommand> TransferCommand(IServiceProvider source, Data data, MediPosDbContext db)
    {
        var owner = data.Owner;
        var legalEntity = await db.Branches.Where(b => b.Id == owner.BranchId).Select(b => b.LegalEntityId).SingleAsync(Token);
        var destination = await source.GetRequiredService<CreateBranchHandler>().HandleAsync(new(owner.TenantId, legalEntity, "Destino", owner.UserId), Token);
        var unit = await db.ProductUnits.Where(u => u.BusinessProductId == data.ProductId && u.IsBaseUnit).Select(u => u.Id).SingleAsync(Token);
        return new(owner.TenantId, owner.BranchId, destination.Id, [new(data.ProductId, unit, 1m)]);
    }

    private static async Task<string> WriteTransfer(IServiceProvider source, RequestTransferCommand command, CancellationToken token) =>
        JsonSerializer.Serialize(await source.GetRequiredService<RequestTransferHandler>().HandleAsync(command, token), Json);

    [Theory]
    [InlineData("supplier")]
    [InlineData("purchase-draft")]
    public async Task FailureAfterTheInnerSaveRollsBackBothBusinessDataAndReceipt(string kind)
    {
        var data = await Prepare(); await using var services = Runtime();
        await using var scope = services.CreateAsyncScope(); var source = Authenticate(scope.ServiceProvider, data.Owner.UserId);
        var operations = source.GetRequiredService<IRecoverableOperations>(); var id = Guid.NewGuid(); var name = "Rollback-" + id.ToString("N");
        await Assert.ThrowsAsync<OperationCanceledException>(() => operations.ExecuteAsync(data.Owner.TenantId, data.Owner.BranchId, id, kind, Hash, async token =>
        {
            if (kind == "supplier")
                await source.GetRequiredService<CreateSupplierHandler>().HandleAsync(new(data.Owner.TenantId, name, null, null, data.Owner.UserId), token);
            else
                await source.GetRequiredService<CreatePurchaseHandler>().HandleAsync(new(data.Owner.TenantId, data.Owner.BranchId, null, name, data.Owner.UserId), token);
            throw new OperationCanceledException("Injected before the receipt commit.");
        }, Token));
        Assert.Empty(source.GetRequiredService<MediPosDbContext>().ChangeTracker.Entries());
        await using var db = fixture.CreateContext(data.Owner.TenantId);
        if (kind == "supplier") Assert.False(await db.Suppliers.AnyAsync(x => x.Name == name, Token));
        else Assert.False(await db.Purchases.AnyAsync(x => x.DocumentReference == name, Token));
        var missing = await Assert.ThrowsAsync<ApplicationErrorException>(() => operations.ReadAsync(data.Owner.TenantId, data.Owner.BranchId, id, Token));
        Assert.Equal("operation.not_observed", missing.Error.Code);
    }

    [Theory]
    [InlineData("supplier")]
    [InlineData("purchase-draft")]
    public async Task ConcurrentOriginalIntentIsBusyAndBecomesOneImmutableReceipt(string kind)
    {
        var data = await Prepare(); await using var services = Runtime();
        await using var firstScope = services.CreateAsyncScope();
        await using var competingScope = services.CreateAsyncScope();
        var firstSource = Authenticate(firstScope.ServiceProvider, data.Owner.UserId);
        var competing = Authenticate(competingScope.ServiceProvider, data.Owner.UserId).GetRequiredService<IRecoverableOperations>();
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var id = Guid.NewGuid();
        var first = firstSource.GetRequiredService<IRecoverableOperations>().ExecuteAsync(data.Owner.TenantId, data.Owner.BranchId, id, kind, Hash, async token =>
        {
            entered.SetResult();
            await release.Task.WaitAsync(token);
            return await Write(firstSource, data, kind, token);
        }, Token);
        try
        {
            await entered.Task.WaitAsync(TimeSpan.FromSeconds(10), Token);
            var busy = await Assert.ThrowsAsync<ApplicationErrorException>(() => competing.ExecuteAsync(data.Owner.TenantId, data.Owner.BranchId, id, kind, Hash,
                _ => throw new InvalidOperationException("A busy intention must not execute twice."), Token));
            Assert.Equal("operation.in_progress", busy.Error.Code);
            var missing = await Assert.ThrowsAsync<ApplicationErrorException>(() => competing.ReadAsync(data.Owner.TenantId, data.Owner.BranchId, id, Token));
            Assert.Equal("operation.not_observed", missing.Error.Code);
        }
        finally { release.TrySetResult(); await first; }
        var committed = await first;
        Assert.Equal(committed, await competing.ExecuteAsync(data.Owner.TenantId, data.Owner.BranchId, id, kind, Hash,
            _ => throw new InvalidOperationException("A committed intention must replay."), Token));
        await using var db = fixture.CreateContext(data.Owner.TenantId);
        if (kind == "supplier") Assert.Equal(1, await db.Suppliers.CountAsync(x => x.Name == "Synthetic supplier", Token));
        else Assert.Equal(1, await db.Purchases.CountAsync(x => x.DocumentReference == "Synthetic draft", Token));
        var denied = await Assert.ThrowsAsync<PostgresException>(() => db.Database.ExecuteSqlInterpolatedAsync(
            $"UPDATE tenant_operation_receipts SET result_json = '{{}}' WHERE request_id = {id}", Token));
        Assert.Equal(PostgresErrorCodes.InsufficientPrivilege, denied.SqlState);
        await using var constraintContext = fixture.CreateConstraintContext(data.Owner.TenantId);
        var immutable = await Assert.ThrowsAsync<PostgresException>(() => constraintContext.Database.ExecuteSqlInterpolatedAsync(
            $"DELETE FROM tenant_operation_receipts WHERE request_id = {id}", Token));
        Assert.Equal(PostgresErrorCodes.CheckViolation, immutable.SqlState);
        Assert.Equal(1, await db.Database.SqlQuery<int>($"SELECT count(*)::int AS \"Value\" FROM tenant_operation_receipts WHERE request_id = {id}").SingleAsync(Token));
    }

    [Theory]
    [InlineData("supplier")]
    [InlineData("purchase-draft")]
    public async Task ReceiptsAreBoundToMembershipBranchTenantAndCurrentAuthorization(string kind)
    {
        var data = await Prepare(); await using var services = Runtime();
        await using var scope = services.CreateAsyncScope(); var source = Authenticate(scope.ServiceProvider, data.Owner.UserId);
        var id = Guid.NewGuid(); var operations = source.GetRequiredService<IRecoverableOperations>();
        await operations.ExecuteAsync(data.Owner.TenantId, data.Owner.BranchId, id, kind, Hash, token => Write(source, data, kind, token), Token);
        await using var otherScope = services.CreateAsyncScope();
        var other = Authenticate(otherScope.ServiceProvider, data.Owner.ActorId).GetRequiredService<IRecoverableOperations>();
        await Assert.ThrowsAsync<ApplicationErrorException>(() => other.ReadAsync(data.Owner.TenantId, data.Owner.BranchId, id, Token));
        await using var absentScope = fixture.CreateContext(Guid.NewGuid());
        Assert.Equal(0, await absentScope.Database.SqlQuery<int>($"SELECT count(*)::int AS \"Value\" FROM tenant_operation_receipts WHERE request_id = {id}").SingleAsync(Token));
        var error = await Assert.ThrowsAsync<ApplicationErrorException>(() => operations.ReadAsync(data.Owner.TenantId, Guid.NewGuid(), id, Token));
        Assert.NotNull(error);
        if (kind == "purchase-draft")
        {
            var owner = data.Owner;
            var secondOwner = await IdentityAccessTestSetup.CreateUserAsync(source);
            await source.GetRequiredService<CreateMembershipHandler>().CreateTenantMembershipAsync(new(owner.TenantId, secondOwner.Id, TenantRole.Owner, owner.UserId), Token);
            var secondSource = Authenticate(otherScope.ServiceProvider, secondOwner.Id);
            var otherActor = await Assert.ThrowsAsync<ApplicationErrorException>(() => other.ReadAsync(owner.TenantId, owner.BranchId, id, Token));
            Assert.Equal("operation.not_observed", otherActor.Error.Code);

            await secondSource.GetRequiredService<DeactivateMembershipHandler>().HandleAsync(new(owner.TenantId, owner.MembershipId, secondOwner.Id), Token);
            var replacement = await secondSource.GetRequiredService<CreateMembershipHandler>().CreateTenantMembershipAsync(new(owner.TenantId, owner.UserId, TenantRole.Owner, secondOwner.Id), Token);
            Assert.NotEqual(owner.MembershipId, replacement.Id);
            var otherMembership = await Assert.ThrowsAsync<ApplicationErrorException>(() => operations.ReadAsync(owner.TenantId, owner.BranchId, id, Token));
            Assert.Equal("operation.not_observed", otherMembership.Error.Code);
            var replay = await Assert.ThrowsAsync<ApplicationErrorException>(() => operations.ExecuteAsync(owner.TenantId, owner.BranchId, id, kind, Hash,
                _ => throw new InvalidOperationException("A new membership cannot replay an old intention."), Token));
            Assert.Equal("operation.intention_conflict", replay.Error.Code);
        }
    }

    [Fact]
    public async Task ExcelPersistsItsOriginalJobBeforeRowsAndRemainsRecoverableAfterResponseLoss()
    {
        var data = await Prepare(); await using var services = Runtime();
        await using var scope = services.CreateAsyncScope(); var source = Authenticate(scope.ServiceProvider, data.Owner.UserId);
        var bytes = await ProductImportTestData.WorkbookAsync(new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["InternalCode"] = "IMPORT-RECOVERY",
            ["ProductType"] = "retail",
            ["Name"] = "Synthetic import",
            ["CategoryId"] = data.CategoryId.ToString("D"),
            ["BrandOrLaboratory"] = "Documented test brand",
            ["RetailPrice"] = "1.00",
            ["BaseUnitName"] = "Unidad",
        });
        var id = Guid.NewGuid(); var operations = source.GetRequiredService<IRecoverableOperations>();
        await Assert.ThrowsAsync<IOException>(() => operations.ExecuteAsync(data.Owner.TenantId, data.Owner.BranchId, id, "product-import", Hash, async token =>
        {
            using var file = new MemoryStream(bytes);
            await source.GetRequiredService<ImportProductsFromExcelHandler>().HandleAsync(new(data.Owner.TenantId, "synthetic.xlsx", file, data.Owner.UserId), token);
            throw new IOException("Injected response loss after independently committed rows.");
        }, Token));
        var receipt = await operations.ReadAsync(data.Owner.TenantId, data.Owner.BranchId, id, Token);
        using var result = JsonDocument.Parse(receipt.ResultJson); var jobId = result.RootElement.GetProperty("importJobId").GetGuid();
        var job = await source.GetRequiredService<GetImportJobResultHandler>().HandleAsync(new(data.Owner.TenantId, jobId), Token);
        Assert.Equal("completed", job.Status); Assert.Equal(1, job.ImportedRows);
        await operations.ExecuteAsync(data.Owner.TenantId, data.Owner.BranchId, id, "product-import", Hash, _ => throw new InvalidOperationException("Must not re-import"), Token);
        await using var db = fixture.CreateContext(data.Owner.TenantId);
        Assert.Equal(1, await db.BusinessProducts.CountAsync(x => x.InternalCode == "IMPORT-RECOVERY", Token));
    }

    [Fact]
    public async Task LocalMedicineCorrectionUsesLockedVersionAndPreservesOriginalAuditAndStock()
    {
        var data = await Prepare(); await using var services = Runtime(); await using var scope = services.CreateAsyncScope();
        var source = Authenticate(scope.ServiceProvider, data.Owner.UserId);
        var original = await source.GetRequiredService<CreateLocalBusinessProductHandler>().HandleAsync(new(data.Owner.TenantId, "MED-CORRECTION", ProductType.Medicine, "Synthetic medicine", data.CategoryId, "Documented test brand", null,
            new MedicineInput([new("Paracetamol", "500 mg")], "Tableta", "Oral"), 1m, null, data.Owner.UserId), Token);
        var view = await source.GetRequiredService<CatalogDirectoryQueries>().ProductAsync(data.Owner.TenantId, data.Owner.BranchId, original.Id, Token);
        await using var before = fixture.CreateContext(data.Owner.TenantId);
        var originalAudit = await before.AuditLogs.AsNoTracking().SingleAsync(x => x.EntityId == original.Id, Token);
        var lots = await before.InventoryLots.AsNoTracking().Select(x => new { x.Id, x.QuantityAvailableBase }).ToArrayAsync(Token);
        var movements = await before.StockMovements.AsNoTracking().Select(x => x.Id).ToArrayAsync(Token);
        var command = new UpdateLocalProductCommand(data.Owner.TenantId, original.Id, view.Revision, "Corrected synthetic medicine", data.CategoryId, "Documented test brand", null,
            new MedicineInput([new("Paracetamol", "25 µg")], "Tableta", "Oral"), data.Owner.UserId);
        await source.GetRequiredService<UpdateLocalProductHandler>().HandleAsync(command, Token);
        var conflict = await Assert.ThrowsAsync<ApplicationErrorException>(() => source.GetRequiredService<UpdateLocalProductHandler>().HandleAsync(command, Token));
        Assert.Equal(CatalogErrors.ConcurrentChange, conflict.Error);
        await using var db = fixture.CreateContext(data.Owner.TenantId);
        Assert.Equal(originalAudit.AfterJson, (await db.AuditLogs.AsNoTracking().SingleAsync(x => x.Id == originalAudit.Id, Token)).AfterJson);
        Assert.Equal(lots.OrderBy(x => x.Id), (await db.InventoryLots.AsNoTracking().Select(x => new { x.Id, x.QuantityAvailableBase }).ToArrayAsync(Token)).OrderBy(x => x.Id));
        Assert.Equal(movements.Order(), (await db.StockMovements.AsNoTracking().Select(x => x.Id).ToArrayAsync(Token)).Order());
        var current = await db.BusinessProducts.AsNoTracking().SingleAsync(x => x.Id == original.Id, Token);
        Assert.Null(current.GlobalProductId); Assert.Equal(MedicineComponent.Create("Paracetamol", "25 µg").StrengthNormalized, Assert.Single(current.Medicine!.Components).StrengthNormalized);
        // Returning to identical content must not revive the first review (ABA).
        var correctedView = await source.GetRequiredService<CatalogDirectoryQueries>().ProductAsync(data.Owner.TenantId, data.Owner.BranchId, original.Id, Token);
        await source.GetRequiredService<UpdateLocalProductHandler>().HandleAsync(command with
        {
            ExpectedRevision = correctedView.Revision,
            Name = original.Name,
            Medicine = new MedicineInput([new("Paracetamol", "500 mg")], "Tableta", "Oral"),
        }, Token);
        var staleOriginal = await Assert.ThrowsAsync<ApplicationErrorException>(() => source.GetRequiredService<UpdateLocalProductHandler>().HandleAsync(command, Token));
        Assert.Equal(CatalogErrors.ConcurrentChange, staleOriginal.Error);
        Assert.Equal(3, await db.AuditLogs.CountAsync(x => x.EntityId == original.Id, Token));
    }

    [Fact]
    public async Task ConcurrentLineEditorsCannotConfirmAReviewWhoseLinesWereReplaced()
    {
        var (tenant, _) = await MediPOS.IntegrationTests.Tenancy.TenantIsolationTestData.CreatePairAsync(fixture);
        var rows = await PurchaseTestData.CreateAsync(fixture, tenant);
        var revision = PurchaseTestData.Revision(fixture, rows.TenantId, rows.PurchaseId);
        await using var db = fixture.CreateContext(rows.TenantId);
        var unit = await db.ProductUnits.AsNoTracking().FirstAsync(x => x.BusinessProductId == tenant.BusinessProductId, Token);
        await using var services = IdentityAccessTestSetup.CreateServices(fixture);
        var start = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously); var ready = 0;
        async Task<string> Attempt()
        {
            await using var scope = services.CreateAsyncScope();
            if (Interlocked.Increment(ref ready) == 2) start.SetResult();
            await start.Task.WaitAsync(Token);
            try
            {
                await scope.ServiceProvider.GetRequiredService<ReplacePurchaseLinesHandler>().HandleAsync(new(rows.TenantId, rows.PurchaseId,
                    [new(tenant.BusinessProductId, unit.Id, 1m, 1m, null, null)], rows.ActorId, revision), Token);
                return "saved";
            }
            catch (ApplicationErrorException error) { return error.Error.Code; }
        }
        var outcomes = await Task.WhenAll(Attempt(), Attempt());
        Assert.Single(outcomes, x => x == "saved"); Assert.Single(outcomes, x => x == "purchasing.receipt_changed");
        await using var confirmation = services.CreateAsyncScope();
        var stale = await Assert.ThrowsAsync<ApplicationErrorException>(() => confirmation.ServiceProvider.GetRequiredService<ConfirmPurchaseHandler>().HandleAsync(new(rows.TenantId, rows.PurchaseId, rows.ActorId, revision), Token));
        Assert.Equal("purchasing.receipt_changed", stale.Error.Code);
        Assert.Empty(await db.StockMovements.ToArrayAsync(Token)); Assert.Empty(await db.InventoryLots.ToArrayAsync(Token));
    }

    [Fact]
    public async Task DirectReceiptRollsBackStaleCatalogAndReplaysExactlyOneStockEntry()
    {
        var data = await Prepare();
        var owner = data.Owner;
        await using var services = Runtime();
        await using var scope = services.CreateAsyncScope();
        var source = Authenticate(scope.ServiceProvider, owner.UserId);
        var state = await source.GetRequiredService<IProductUnitConfigurationStore>().ReadAsync(owner.TenantId, data.ProductId, Token);
        var row = new ReviewedReceiptLine(new(data.ProductId, Assert.Single(state!.Units).Id, 2.5m, 0.1234m, "BATCH", null), state.Version);
        var input = new DirectPurchaseInput(null, "DIRECT", [row]);
        var key = Guid.NewGuid();
        var handler = source.GetRequiredService<DirectPurchaseHandler>();
        Task<PostedDocument> Post(DirectPurchaseInput body) => handler.HandleAsync(owner.TenantId, owner.BranchId, owner.UserId, key, body, Token);
        await using var db = fixture.CreateContext(owner.TenantId);
        var before = await db.StockMovements.CountAsync(Token);
        var stale = await Assert.ThrowsAsync<ApplicationErrorException>(() => Post(input with { Lines = [row with { ExpectedProductVersion = state.Version + 1 }] }));
        Assert.Equal(CatalogErrors.ConcurrentChange, stale.Error);
        Assert.False(await db.Purchases.AnyAsync(x => x.DocumentReference == "DIRECT", Token));
        Assert.Equal(before, await db.StockMovements.CountAsync(Token));
        var receipts = source.GetRequiredService<IRecoverableOperations>();
        var absent = await Assert.ThrowsAsync<ApplicationErrorException>(() => receipts.ReadAsync(owner.TenantId, owner.BranchId, key, Token));
        Assert.Equal("operation.not_observed", absent.Error.Code);
        var result = await Post(input);
        Assert.Equal(result, await Post(input));
        var conflict = await Assert.ThrowsAsync<ApplicationErrorException>(() => Post(input with { DocumentReference = "DIFFERENT" }));
        Assert.Equal("operation.intention_conflict", conflict.Error.Code);
        var original = await source.GetRequiredService<IRecoverableOperations>().ReadAsync(owner.TenantId, owner.BranchId, key, Token);
        Assert.Equal(result, JsonSerializer.Deserialize<PostedDocument>(original.ResultJson, Json));
        Assert.Equal(before + 1, await db.StockMovements.CountAsync(Token));
        var line = await db.PurchaseLines.SingleAsync(x => x.PurchaseId == result.Id, Token);
        Assert.Equal(0.1234m, line.UnitCost);
        var lot = await db.InventoryLots.SingleAsync(x => x.SourcePurchaseLineId == line.Id, Token);
        Assert.Equal("BATCH", lot.BatchNumber);
        Assert.Equal(owner.BranchId, lot.BranchId);
        Assert.Equal(owner.TenantId, lot.TenantId);
        Assert.Equal(2.5m, lot.QuantityAvailableBase);
        Assert.Equal(1, await db.AuditLogs.CountAsync(x => x.EntityId == result.Id && x.Action == AuditAction.PurchaseConfirmed, Token));

        var legalEntity = await db.Branches.Where(x => x.Id == owner.BranchId).Select(x => x.LegalEntityId).SingleAsync(Token);
        var otherBranch = await source.GetRequiredService<CreateBranchHandler>().HandleAsync(new(owner.TenantId, legalEntity, "Other branch", owner.UserId), Token);
        var outOfScope = await Assert.ThrowsAsync<ApplicationErrorException>(() => receipts.ReadAsync(owner.TenantId, otherBranch.Id, key, Token));
        Assert.Equal("operation.not_observed", outOfScope.Error.Code);
        var duplicate = await Assert.ThrowsAsync<ApplicationErrorException>(() => handler.HandleAsync(owner.TenantId, otherBranch.Id, owner.UserId, key, input, Token));
        Assert.Equal("operation.intention_conflict", duplicate.Error.Code);
        Assert.False(await db.Purchases.AnyAsync(x => x.BranchId == otherBranch.Id, Token));
    }

    [Fact]
    public async Task DirectCheckoutStalePriceAndInsufficientStockLeaveNoDraftThenMixedPaymentReplaysOnce()
    {
        var data = await Prepare();
        var owner = data.Owner;
        await using var services = Runtime();
        await using var scope = services.CreateAsyncScope();
        var source = Authenticate(scope.ServiceProvider, owner.UserId);
        await using var db = fixture.CreateContext(owner.TenantId);
        var cash = await source.GetRequiredService<OpenCashSessionHandler>().HandleAsync(new(owner.TenantId, owner.BranchId, 0m), Token);
        var unit = await db.ProductUnits.AsNoTracking().SingleAsync(x => x.BusinessProductId == data.ProductId, Token);
        var row = new ReviewedSaleLine(new(data.ProductId, unit.Id, 2m, PriceKind.Retail), 1m, 1m);
        await source.GetRequiredService<SetTenantCommissionsEnabledHandler>().HandleAsync(new(owner.TenantId, true), Token);
        await source.GetRequiredService<SetCommissionRuleHandler>().HandleAsync(
            new(owner.TenantId, data.ProductId, CommissionRuleType.Fixed, .1m, IdentityAccessTestSetup.Now.AddHours(-1), null), Token);
        var day = DateOnly.FromDateTime(IdentityAccessTestSetup.Now.DateTime);
        var report = source.GetRequiredService<GetOwnerCommissionsReportHandler>();
        var reportQuery = new GetOwnerCommissionsReportQuery(owner.TenantId, owner.BranchId, owner.MembershipId, data.ProductId, day, day);
        var input = new DirectCheckoutInput(cash.CashSessionId, [row], [new(PaymentMethod.Cash, 1m), new(PaymentMethod.Yape, 1m)]);
        var key = Guid.NewGuid();
        Task<PostedDocument> Post(DirectCheckoutInput body) => source.GetRequiredService<DirectCheckoutHandler>().HandleAsync(owner.TenantId, owner.BranchId, key, body, Token);
        var stale = await Assert.ThrowsAsync<ApplicationErrorException>(() => Post(input with { Lines = [row with { ExpectedBasePrice = 2m }] }));
        Assert.Equal(CatalogErrors.ConcurrentChange, stale.Error);
        var insufficient = await Assert.ThrowsAsync<ApplicationErrorException>(() => Post(input with
        {
            Lines = [row with { Line = row.Line with { Quantity = 6m } }],
            Payments = [new(PaymentMethod.Cash, 6m)]
        }));
        Assert.Equal("inventory.insufficient_stock", insufficient.Error.Code);
        Assert.False(await db.Sales.AnyAsync(Token));
        Assert.False(await db.SalePayments.AnyAsync(Token));
        Assert.False(await db.CommissionEntries.AnyAsync(Token));
        var receipts = source.GetRequiredService<IRecoverableOperations>();
        var absent = await Assert.ThrowsAsync<ApplicationErrorException>(() => receipts.ReadAsync(owner.TenantId, owner.BranchId, key, Token));
        Assert.Equal("operation.not_observed", absent.Error.Code);
        Assert.Equal(5m, await db.InventoryLots.Select(x => x.QuantityAvailableBase).SingleAsync(Token));
        var result = await Post(input);
        Assert.Equal(result, await Post(input));
        var original = await source.GetRequiredService<IRecoverableOperations>().ReadAsync(owner.TenantId, owner.BranchId, key, Token);
        Assert.Equal(result, JsonSerializer.Deserialize<PostedDocument>(original.ResultJson, Json));
        var sale = await db.Sales.SingleAsync(Token);
        Assert.Equal(result.Id, sale.Id);
        Assert.Equal(SaleStatus.Confirmed, sale.Status);
        Assert.Equal(2m, sale.TotalAmount);
        Assert.Equal(2, await db.SalePayments.CountAsync(x => x.SaleId == sale.Id && x.Amount == 1m, Token));
        Assert.Equal(3m, await db.InventoryLots.Select(x => x.QuantityAvailableBase).SingleAsync(Token));
        Assert.Equal(1, await db.AuditLogs.CountAsync(x => x.EntityId == sale.Id && x.Action == AuditAction.SaleConfirmed, Token));

        var postedCommission = await db.CommissionEntries.AsNoTracking().SingleAsync(x => x.SaleId == sale.Id, Token);
        Assert.Equal(.2m, postedCommission.Amount);
        Assert.Equal(new CommissionReportTotals(1, .2m, 0m, .2m), (await report.HandleAsync(reportQuery, Token)).Totals);
        var stock = await db.StockMovements.AsNoTracking().SingleAsync(x => x.MovementType == StockMovementType.Sale, Token);
        var version = db.Entry(sale).Property<uint>("Version").CurrentValue;
        var voiding = new VoidSaleCommand(owner.TenantId, owner.BranchId, sale.Id, version, "Synthetic reversal");
        var handler = source.GetRequiredService<VoidSaleHandler>();
        var reversal = await handler.HandleAsync(voiding, Token);
        Assert.Equal(2, reversal.PaymentReversalCount);
        var originalPayments = await db.SalePayments.AsNoTracking().Where(x => x.SaleId == sale.Id).ToListAsync(Token);
        var reversals = await db.SalePaymentReversals.AsNoTracking().Where(x => x.SaleId == sale.Id).ToListAsync(Token);
        foreach (var payment in originalPayments)
        {
            var reversed = Assert.Single(reversals, x => x.SalePaymentId == payment.Id);
            Assert.Equal(payment.Amount, reversed.Amount);
            Assert.Equal(payment.Method, reversed.Method);
            Assert.Equal(owner.UserId, reversed.ActorId);
        }
        Assert.Equal(5m, await db.InventoryLots.Select(x => x.QuantityAvailableBase).SingleAsync(Token));
        await Assert.ThrowsAsync<ApplicationErrorException>(() => handler.HandleAsync(voiding, Token));
        Assert.Equal(result, await Post(input));
        Assert.Equal(SaleStatus.Voided, await db.Sales.Where(x => x.Id == sale.Id).Select(x => x.Status).SingleAsync(Token));
        Assert.Equal(2, await db.SalePaymentReversals.CountAsync(x => x.SaleId == sale.Id, Token));
        var stockReversal = await db.StockMovements.AsNoTracking().SingleAsync(x => x.ReversesStockMovementId == stock.Id, Token);
        stockReversal.ValidateSaleReversal(stock);
        var commissionReversal = await db.CommissionEntries.AsNoTracking().SingleAsync(x => x.ReversesCommissionEntryId == postedCommission.Id, Token);
        Assert.Equal(-postedCommission.Amount, commissionReversal.Amount);
        Assert.Equal(new CommissionReportTotals(1, .2m, .2m, 0m), (await report.HandleAsync(reportQuery, Token)).Totals);
        Assert.Equal(1, await db.AuditLogs.CountAsync(x => x.EntityId == sale.Id && x.Action == AuditAction.SaleVoided && x.ActorId == owner.UserId, Token));

        var ticket = await source.GetRequiredService<GetInternalTicketHandler>().HandleAsync(new(owner.TenantId, owner.BranchId, sale.Id), Token);
        Assert.True(ticket.IsVoided);
        Assert.Equal(2m, ticket.TotalAmount);
        var closed = await source.GetRequiredService<CloseCashSessionHandler>().HandleAsync(new(owner.TenantId, owner.BranchId, cash.CashSessionId, 0m), Token);
        Assert.Equal(0m, closed.ExpectedCashAmount);
        Assert.Equal(0m, closed.NetSalesAmount);
    }

    [Fact]
    public async Task OpeningCreatesOneDocumentAndLedgerEntryWithoutCreatingAPurchase()
    {
        var data = await Prepare();
        var owner = data.Owner;
        await using var services = Runtime();
        await using var scope = services.CreateAsyncScope();
        var source = Authenticate(scope.ServiceProvider, owner.UserId);
        await using var db = fixture.CreateContext(owner.TenantId);
        var code = await db.BusinessProducts.Where(row => row.Id == data.ProductId).Select(row => row.InternalCode).SingleAsync(Token);
        var count = await db.Purchases.CountAsync(Token);
        var input = new InventoryOpeningInput("Conteo de apertura sintético", [new(code, 12.125m, 0.4321m, "APERTURA", null)]);
        var handler = source.GetRequiredService<InventoryOpeningHandler>();
        var key = Guid.NewGuid();
        await handler.PreviewAsync(owner.TenantId, owner.BranchId, owner.UserId, input.Rows, Token);
        Assert.Empty(await db.InventoryOpenings.ToListAsync(Token));
        var posted = await handler.ReceiveAsync(owner.TenantId, owner.BranchId, owner.UserId, key, input, Token);
        Assert.Equal(posted, await handler.ReceiveAsync(owner.TenantId, owner.BranchId, owner.UserId, key, input, Token));
        var duplicate = await Assert.ThrowsAsync<ApplicationErrorException>(() =>
            handler.ReceiveAsync(owner.TenantId, owner.BranchId, owner.UserId, Guid.NewGuid(), input, Token));
        Assert.Equal("inventory.opening_reference_used", duplicate.Error.Code);
        Assert.Equal(count, await db.Purchases.CountAsync(Token));
        var original = await db.InventoryOpenings.SingleAsync(Token);
        Assert.Equal((posted.Id, owner.UserId), (original.Id, original.ActorId));
        var line = await db.InventoryOpeningLines.SingleAsync(row => row.OpeningId == original.Id, Token);
        Assert.Equal(0.4321m, line.UnitCostBase);
        var lot = await db.InventoryLots.SingleAsync(row => row.SourceOpeningLineId == line.Id, Token);
        Assert.Null(lot.SourcePurchaseLineId);
        Assert.Equal(12.125m, lot.QuantityAvailableBase);
        var movement = await db.StockMovements.SingleAsync(row => row.InventoryLotId == lot.Id, Token);
        Assert.Equal((StockMovementType.Opening, owner.UserId, 12.125m), (movement.MovementType, movement.ActorId, movement.QuantityDeltaBase));
        Assert.Equal(1, await db.AuditLogs.CountAsync(row => row.EntityId == original.Id && row.Action == AuditAction.InventoryOpened, Token));

        var command = await TransferCommand(source, data, db);
        var transfer = await source.GetRequiredService<RequestTransferHandler>().HandleAsync(command, Token);
        await source.GetRequiredService<ApproveTransferHandler>().HandleAsync(new(owner.TenantId, transfer.Id), Token);
        var sent = await source.GetRequiredService<DispatchTransferHandler>().HandleAsync(
            new(owner.TenantId, transfer.Id, [new(Assert.Single(transfer.Lines).Id, lot.Id, 1m)]), Token);
        var allocation = Assert.Single(sent.Allocations);
        Assert.Equal(line.Id, allocation.SourceOpeningLineId);
        await source.GetRequiredService<ReceiveTransferHandler>().HandleAsync(new(owner.TenantId, transfer.Id, [new(allocation.Id, 1m)]), Token);
        var destination = await db.InventoryLots.AsNoTracking().SingleAsync(row => row.SourceTransferLotAllocationId == allocation.Id, Token);
        Assert.Equal((line.Id, command.DestinationBranchId, 1m), (destination.SourceOpeningLineId!.Value, destination.BranchId, destination.QuantityAvailableBase));
        Assert.Null(destination.SourcePurchaseLineId);
        Assert.Equal("APERTURA", destination.BatchNumber);
    }

    [Fact]
    public async Task OpeningRollsBackPersistedRowsAndReceiptWhenSaveAcknowledgementFailsBeforeCommit()
    {
        var data = await Prepare();
        var owner = data.Owner;
        var key = Guid.CreateVersion7();
        var input = new InventoryOpeningInput("Conteo de rollback sintético", [new("RECOVERY", 1.125m, 0.4321m, "ROLLBACK", null)]);
        var fault = new FailAfterOpeningSave();
        await using (var services = Runtime(fault))
        await using (var scope = services.CreateAsyncScope())
        {
            var source = Authenticate(scope.ServiceProvider, owner.UserId);
            await Assert.ThrowsAsync<IOException>(() => source.GetRequiredService<InventoryOpeningHandler>()
                .ReceiveAsync(owner.TenantId, owner.BranchId, owner.UserId, key, input, Token));
            Assert.Equal(1, fault.Observed);
        }

        await using var db = fixture.CreateContext(owner.TenantId);
        Assert.Empty(await db.InventoryOpenings.ToListAsync(Token));
        Assert.Empty(await db.InventoryOpeningLines.ToListAsync(Token));
        Assert.False(await db.InventoryLots.AnyAsync(row => row.SourceOpeningLineId != null, Token));
        Assert.False(await db.StockMovements.AnyAsync(row => row.MovementType == StockMovementType.Opening, Token));
        Assert.False(await db.AuditLogs.AnyAsync(row => row.Action == AuditAction.InventoryOpened, Token));

        await using var healthy = Runtime();
        await using var fresh = healthy.CreateAsyncScope();
        var current = Authenticate(fresh.ServiceProvider, owner.UserId);
        var missing = await Assert.ThrowsAsync<ApplicationErrorException>(() => current.GetRequiredService<IRecoverableOperations>()
            .ReadAsync(owner.TenantId, owner.BranchId, key, Token));
        Assert.Equal(ErrorCategory.NotFound, missing.Error.Category);
        var posted = await current.GetRequiredService<InventoryOpeningHandler>()
            .ReceiveAsync(owner.TenantId, owner.BranchId, owner.UserId, key, input, Token);
        Assert.Equal(posted.Id, (await db.InventoryOpenings.SingleAsync(Token)).Id);
    }

    private sealed class FailAfterOpeningSave : SaveChangesInterceptor
    {
        public int Observed { get; private set; }

        public override ValueTask<int> SavedChangesAsync(SaveChangesCompletedEventData eventData, int result, CancellationToken cancellationToken = default)
        {
            if (eventData.Context!.ChangeTracker.Entries<InventoryOpening>().Any())
            {
                Observed++;
                throw new IOException("Synthetic failure after saving the opening inside the transaction.");
            }
            return ValueTask.FromResult(result);
        }
    }

    [Fact]
    public async Task DirectCheckoutsInDifferentDrawersCannotOversellOrLeaveAnUnconfirmedSale()
    {
        var data = await Prepare();
        var owner = data.Owner;
        await using var services = Runtime();
        await using var openedScope = services.CreateAsyncScope();
        var source = Authenticate(openedScope.ServiceProvider, owner.UserId);
        await using var seeding = IdentityAccessTestSetup.CreateServices(fixture);
        await using var seed = seeding.CreateAsyncScope();
        var cashier = await CashTransferTestData.AddCashierAsync(seed.ServiceProvider, owner, owner.BranchId);
        await using var otherScope = services.CreateAsyncScope();
        var other = Authenticate(otherScope.ServiceProvider, cashier.UserId);
        var otherCash = await other.GetRequiredService<OpenCashSessionHandler>().HandleAsync(new(owner.TenantId, owner.BranchId, 0m), Token);
        var cash = await source.GetRequiredService<OpenCashSessionHandler>().HandleAsync(new(owner.TenantId, owner.BranchId, 0m), Token);
        Assert.NotEqual(cash.CashSessionId, otherCash.CashSessionId);
        await using var db = fixture.CreateContext(owner.TenantId);
        var unit = await db.ProductUnits.AsNoTracking().SingleAsync(x => x.BusinessProductId == data.ProductId, Token);
        var input = new DirectCheckoutInput(cash.CashSessionId,
            [new(new(data.ProductId, unit.Id, 3m, PriceKind.Retail), 1m, 1m)], [new(PaymentMethod.Cash, 3m)]);
        var start = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        async Task<(Guid Actor, Guid Key, PostedDocument? Posted, string? Error)> SendAsync(Guid actor, Guid drawer)
        {
            var key = Guid.NewGuid();
            await using var scope = services.CreateAsyncScope();
            var handler = Authenticate(scope.ServiceProvider, actor).GetRequiredService<DirectCheckoutHandler>();
            await start.Task.WaitAsync(Token);
            try { return (actor, key, await handler.HandleAsync(owner.TenantId, owner.BranchId, key, input with { ExpectedCashSessionId = drawer }, Token), null); }
            catch (ApplicationErrorException error) { return (actor, key, null, error.Error.Code); }
        }
        var first = SendAsync(owner.UserId, cash.CashSessionId);
        var second = SendAsync(cashier.UserId, otherCash.CashSessionId);
        start.SetResult();
        var attempts = await Task.WhenAll(first, second);
        var confirmed = Assert.Single(attempts, attempt => attempt.Posted is not null);
        var rejected = Assert.Single(attempts, attempt => attempt.Posted is null);
        Assert.Equal("inventory.insufficient_stock", rejected.Error);
        var sale = await db.Sales.AsNoTracking().SingleAsync(Token);
        Assert.Equal(confirmed.Posted!.Id, sale.Id);
        Assert.Equal(SaleStatus.Confirmed, sale.Status);
        Assert.Equal(2m, await db.InventoryLots.Where(x => x.Id == data.LotId).Select(x => x.QuantityAvailableBase).SingleAsync(Token));
        Assert.Equal(3m, await db.SalePayments.Select(x => x.Amount).SingleAsync(Token));
        var rejectedReceipts = Authenticate(source, rejected.Actor).GetRequiredService<IRecoverableOperations>();
        var absent = await Assert.ThrowsAsync<ApplicationErrorException>(() => rejectedReceipts.ReadAsync(owner.TenantId, owner.BranchId, rejected.Key, Token));
        Assert.Equal("operation.not_observed", absent.Error.Code);
        var receipts = Authenticate(source, confirmed.Actor).GetRequiredService<IRecoverableOperations>();
        Assert.Equal(confirmed.Posted, JsonSerializer.Deserialize<PostedDocument>((await receipts.ReadAsync(owner.TenantId, owner.BranchId, confirmed.Key, Token)).ResultJson, Json));
    }

    private static IServiceProvider Authenticate(IServiceProvider source, Guid userId)
    {
        ((IdentityAccessTestSetup.TestServerSession)source.GetRequiredService<IAuthenticatedMediPosUser>()).UserId = userId;
        return source;
    }
    private ServiceProvider Runtime(IInterceptor? fault = null)
    {
        var services = new ServiceCollection();
        services.AddSingleton<TimeProvider>(new IdentityAccessTestSetup.Clock());
        services.AddInfrastructure(new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> { ["ConnectionStrings:MediPosDatabase"] = fixture.ConnectionString }).Build());
        services.AddIdentityAuthentication<IdentityAccessTestSetup.TestGoogleIdentitySource, IdentityAccessTestSetup.TestServerSession>();
        if (fault is not null) services.AddDbContext<MediPosDbContext>(builder => builder.AddInterceptors(fault));
        return services.BuildServiceProvider(new ServiceProviderOptions { ValidateOnBuild = true, ValidateScopes = true });
    }
    private async Task<Data> Prepare()
    {
        await using var setup = IdentityAccessTestSetup.CreateServices(fixture); await using var scope = setup.CreateAsyncScope(); var source = scope.ServiceProvider;
        var owner = await IdentityAccessTestSetup.CreateAsync(source, TenantRole.Owner);
        var category = await source.GetRequiredService<CreateCategoryHandler>().HandleAsync(new("Recovery synthetic category"), Token);
        var product = await source.GetRequiredService<CreateLocalBusinessProductHandler>().HandleAsync(new(owner.TenantId, "RECOVERY", ProductType.Retail, "Synthetic item", category.Id, "Documented test brand", null, null, 1m, 0.9m, owner.UserId), Token);
        var units = await source.GetRequiredService<VersionedProductUnitsFixture>().HandleAsync(new(owner.TenantId, product.Id, [new("Unidad", 1m, true)], owner.UserId), Token);
        var purchase = await source.GetRequiredService<CreatePurchaseHandler>().HandleAsync(new(owner.TenantId, owner.BranchId, null, null, owner.UserId), Token);
        var lines = await source.GetRequiredService<ReplacePurchaseLinesHandler>().HandleAsync(new(owner.TenantId, purchase.Id, [new(product.Id, units[0].Id, 5m, 0.5m, null, null)], owner.UserId, PurchaseRevision.For(purchase.Id, [])), Token);
        await source.GetRequiredService<ConfirmPurchaseHandler>().HandleAsync(new(owner.TenantId, purchase.Id, owner.UserId, PurchaseRevision.For(purchase.Id, lines)), Token);
        await using var db = fixture.CreateContext(owner.TenantId);
        var lot = await db.InventoryLots.SingleAsync(x => x.BusinessProductId == product.Id, Token);
        return new(owner, product.Id, category.Id, lot.Id);
    }
    private static async Task<string> Write(IServiceProvider source, Data data, string kind, CancellationToken token)
    {
        object result;
        if (kind == "supplier") result = await source.GetRequiredService<CreateSupplierHandler>().HandleAsync(new(data.Owner.TenantId, "Synthetic supplier", null, null, data.Owner.UserId), token);
        else if (kind == "purchase-draft") result = await source.GetRequiredService<CreatePurchaseHandler>().HandleAsync(new(data.Owner.TenantId, data.Owner.BranchId, null, "Synthetic draft", data.Owner.UserId), token);
        else if (kind == "adjustment") result = await source.GetRequiredService<AdjustStockHandler>().HandleAsync(new(data.Owner.TenantId, data.LotId, -1m, "Synthetic adjustment", data.Owner.UserId), token);
        else if (kind == "minimum") result = await source.GetRequiredService<SetBranchProductStockThresholdHandler>().HandleAsync(new(data.Owner.TenantId, data.Owner.BranchId, data.ProductId, 2m), token);
        else
        {
            result = await source.GetRequiredService<CreateSaleDraftHandler>().HandleAsync(new(data.Owner.TenantId, data.Owner.BranchId), token);
        }
        return JsonSerializer.Serialize(result, Json);
    }
    private sealed record Data(IdentityAccessTestSetup.Setup Owner, Guid ProductId, Guid CategoryId, Guid LotId);
}
