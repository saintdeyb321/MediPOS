using System.Text.Json;
using MediPOS.Application.Modules.Cash.DispatchCashTransfer;
using MediPOS.Application.Modules.IdentityAccess.OperationalAccess;
using MediPOS.Application.Errors;
using MediPOS.Application.Modules.Cash;
using MediPOS.Application.Modules.Cash.CloseCashSession;
using MediPOS.Application.Modules.Cash.GetCashSessionReconciliation;
using MediPOS.Application.Modules.Cash.GetCashTransfer;
using MediPOS.Application.Modules.Cash.GetPendingCashTransfers;
using MediPOS.Application.Modules.Cash.ReceiveCashTransfer;
using MediPOS.Application.Modules.SalesPos.ConfirmSale;
using MediPOS.Application.Modules.SalesPos.CreateSaleDraft;
using MediPOS.Application.Modules.SalesPos.ReplaceSaleLines;
using MediPOS.Domain.Modules.AuditSupport;
using MediPOS.Domain.Modules.Cash;
using MediPOS.Domain.Modules.SalesPos;
using MediPOS.Infrastructure.Persistence;
using MediPOS.IntegrationTests.Modules.IdentityAccess;
using MediPOS.IntegrationTests.Modules.SalesPos;
using MediPOS.IntegrationTests.Modules.TenancyLicensing;
using MediPOS.IntegrationTests.Tenancy;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace MediPOS.IntegrationTests.Modules.Cash;

[Collection("PostgreSQL")]
[Trait("Category", "PostgreSql")]
public sealed class CashTransferPersistenceTests(PostgreSqlFixture fixture)
{
    [Fact]
    public async Task MigrationMatchesModelAndCashTransferRlsIsEnabledAndForced()
    {
        await using var context = fixture.CreateConstraintContext();
        Assert.False(context.Database.HasPendingModelChanges());
        Assert.Contains(await context.Database.GetAppliedMigrationsAsync(TestContext.Current.CancellationToken), m => m.EndsWith("_AddCashChangeTransfers", StringComparison.Ordinal));
        Assert.True(await context.Database.SqlQueryRaw<bool>("SELECT relrowsecurity AND relforcerowsecurity AS \"Value\" FROM pg_class WHERE oid = 'public.cash_transfers'::regclass")
            .SingleAsync(TestContext.Current.CancellationToken));
    }
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task HighRiskSalesReversalsDispatchSourceCloseReceiptAndDestinationCloseReconcileExactly(bool sameBranch)
    {
        var (tenant, _) = await TenantIsolationTestData.CreatePairAsync(fixture);
        await using var services = IdentityAccessTestSetup.CreateServices(fixture);
        await using var scope = services.CreateAsyncScope();
        var source = scope.ServiceProvider;
        var sale = await SaleVoidTestData.CreateAsync(source, tenant, highRisk: true);
        await SaleVoidTestData.VoidAsync(source, sale);
        var draft = await source.GetRequiredService<CreateSaleDraftHandler>().HandleAsync(new(tenant.TenantId, tenant.Identity.BranchId), TestContext.Current.CancellationToken);
        draft = await source.GetRequiredService<ReplaceSaleLinesHandler>().HandleAsync(new(tenant.TenantId, tenant.Identity.BranchId, draft.SaleId, draft.Version,
            [new(sale.Checkout.ProductId, sale.Checkout.UnitId, 1m, PriceKind.Retail)]), TestContext.Current.CancellationToken);
        await source.GetRequiredService<ConfirmSaleHandler>().HandleAsync(new(tenant.TenantId, tenant.Identity.BranchId, draft.SaleId, draft.Version,
            [new(PaymentMethod.Cash, 1m), new(PaymentMethod.Yape, draft.TotalAmount - 1m)]), TestContext.Current.CancellationToken);
        var rows = await CashTransferTestData.CreateAsync(source, tenant, sameBranch, sale.Checkout.Cash.CashSessionId);
        var sent = await CashTransferTestData.DispatchAsync(source, rows, 50.12m);
        Assert.Null(sent.DestinationCashSessionId);
        var pending = await source.GetRequiredService<GetPendingCashTransfersHandler>().HandleAsync(new(tenant.TenantId, tenant.Identity.BranchId), TestContext.Current.CancellationToken);
        Assert.Equal(sameBranch ? 1 : 0, pending.Items.Count);
        CashSessionTestData.Authenticate(source, rows.Source.UserId);
        var closedSource = await source.GetRequiredService<CloseCashSessionHandler>().HandleAsync(new(tenant.TenantId, rows.Source.BranchId, rows.SourceSessionId, 50m), TestContext.Current.CancellationToken);
        Assert.Equal(50.88m, closedSource.ExpectedCashAmount);
        Assert.Equal(-.88m, closedSource.CashDifference);
        Assert.Equal(new(0m, 50.12m), closedSource.CashTransfers);
        var received = await CashTransferTestData.ReceiveAsync(source, rows, sent.Id, counted: sent.Amount);
        Assert.Equal(sent.Amount, received.Amount);
        Assert.Equal(rows.DestinationSessionId, received.DestinationCashSessionId);
        var closedDestination = await source.GetRequiredService<CloseCashSessionHandler>().HandleAsync(new(tenant.TenantId, rows.Destination.BranchId, rows.DestinationSessionId, 70m), TestContext.Current.CancellationToken);
        Assert.Equal(70.12m, closedDestination.ExpectedCashAmount);
        Assert.Equal(-.12m, closedDestination.CashDifference);
        Assert.Equal(new(50.12m, 0m), closedDestination.CashTransfers);
        CashSessionTestData.Authenticate(source, rows.OwnerId);
        var get = await source.GetRequiredService<GetCashSessionReconciliationHandler>().HandleAsync(new(tenant.TenantId, rows.Source.BranchId, rows.SourceSessionId), TestContext.Current.CancellationToken);
        Assert.Equal(closedSource, get); // Receiving later cannot rewrite the source's closed reconciliation.
        Assert.Equal(received, await source.GetRequiredService<GetCashTransferHandler>().HandleAsync(new(tenant.TenantId, sent.Id), TestContext.Current.CancellationToken));
        Assert.Empty((await source.GetRequiredService<GetPendingCashTransfersHandler>().HandleAsync(new(tenant.TenantId, null), TestContext.Current.CancellationToken)).Items);
        await using var verify = fixture.CreateContext(tenant.TenantId);
        var audits = await verify.AuditLogs.Where(a => a.EntityType == AuditEntityType.CashTransfer).ToListAsync(TestContext.Current.CancellationToken);
        Assert.Equal(2, audits.Count);
        Assert.Equal(rows.Source.UserId, Assert.Single(audits, a => a.Action == AuditAction.CashTransferDispatched).ActorId);
        Assert.Equal(rows.Destination.UserId, Assert.Single(audits, a => a.Action == AuditAction.CashTransferReceived).ActorId);
        Assert.All(audits, a => Assert.Equal(TimeSpan.Zero, a.OccurredAt.Offset));
        using var after = System.Text.Json.JsonDocument.Parse(Assert.Single(audits, a => a.Action == AuditAction.CashTransferReceived).AfterJson!);
        Assert.Equal(4, after.RootElement.EnumerateObject().Count());
    }
    [Fact]
    public async Task CashRequestDoesNotMoveFundsAndOnlyOneApprovedDispatchAppearsInHistory()
    {
        var token = TestContext.Current.CancellationToken;
        var (tenant, unrelated) = await TenantIsolationTestData.CreatePairAsync(fixture);
        await using var setupServices = IdentityAccessTestSetup.CreateServices(fixture);
        await using var setup = setupServices.CreateAsyncScope();
        var destination = await CashTransferTestData.AddCashierAsync(setup.ServiceProvider, tenant.Identity, tenant.SpareBranchId);
        await using var services = IdentityAccessTestSetup.CreateServices(fixture, fixtureAuthorization: false);
        await using var scope = services.CreateAsyncScope();
        var provider = scope.ServiceProvider;
        var handler = provider.GetRequiredService<CashTransferRequestsHandler>();
        var operations = provider.GetRequiredService<IRecoverableOperations>();
        var requestKey = Guid.NewGuid();
        Task<OperationReceipt> Request(Guid key) => operations.ExecuteAsync(tenant.TenantId, tenant.SpareBranchId, key,
            CashTransferRequestsHandler.ReceiptKind, new string('0', 64), async ct =>
                JsonSerializer.Serialize(await handler.CreateAsync(tenant.TenantId, tenant.SpareBranchId, tenant.Identity.BranchId, 35m, ct)), token);
        CashSessionTestData.Authenticate(provider, destination.UserId);
        var submitted = await Request(requestKey);
        Assert.Equal(submitted, await Request(requestKey));
        var request = JsonSerializer.Deserialize<CashTransferRequestDetails>(submitted.ResultJson)!;
        Assert.Equal("requested", request.Status);
        var rejected = JsonSerializer.Deserialize<CashTransferRequestDetails>((await Request(Guid.NewGuid())).ResultJson)!;
        await using var verify = fixture.CreateContext(tenant.TenantId);
        Assert.Empty(await verify.CashSessions.ToArrayAsync(token));
        Assert.Empty(await verify.CashTransfers.ToArrayAsync(token));
        var denied = await Assert.ThrowsAsync<ApplicationErrorException>(() =>
            handler.DecideAsync(tenant.TenantId, tenant.Identity.BranchId, request.Id, true, null, token));
        Assert.NotEqual("cash_request.invalid_state", denied.Error.Code);
        CashSessionTestData.Authenticate(provider, unrelated.Identity.UserId);
        await Assert.ThrowsAsync<ApplicationErrorException>(() => handler.ReadAsync(tenant.TenantId, request.Id, false, token));
        CashSessionTestData.Authenticate(provider, tenant.Identity.UserId);
        Assert.Equal("approved", (await handler.DecideAsync(tenant.TenantId, tenant.Identity.BranchId, request.Id, true, null, token)).Status);
        Assert.Equal("No hay efectivo disponible", (await handler.DecideAsync(tenant.TenantId, tenant.Identity.BranchId,
            rejected.Id, false, "No hay efectivo disponible", token)).RejectionReason);
        Assert.Empty(await verify.CashTransfers.ToArrayAsync(token));
        var cash = await CashSessionTestData.OpenAsync(provider, tenant.Identity);
        var key = Guid.NewGuid();
        Task<OperationReceipt> Dispatch(Guid requestId, Guid intention, Guid session) =>
            operations.ExecuteAsync(tenant.TenantId, tenant.Identity.BranchId, intention, DispatchCashTransferHandler.ReceiptKind,
                new string('1', 64), async ct => JsonSerializer.Serialize(
                    await handler.DispatchAsync(tenant.TenantId, tenant.Identity.BranchId, requestId, session, ct)), token);
        await Assert.ThrowsAsync<ApplicationErrorException>(() => Dispatch(request.Id, Guid.NewGuid(), Guid.NewGuid()));
        Assert.Null((await handler.ReadAsync(tenant.TenantId, request.Id, false, token))!.TransferId);
        Assert.Empty(await verify.CashTransfers.ToArrayAsync(token));
        await Assert.ThrowsAsync<ApplicationErrorException>(() => Dispatch(rejected.Id, Guid.NewGuid(), cash.CashSessionId));
        await using var admin = fixture.CreateConstraintContext();
        await admin.Database.ExecuteSqlRawAsync("""
            ALTER TABLE public.cash_transfer_requests ADD CONSTRAINT test_cash_request_link_failure CHECK (transfer_id IS NULL)
            """, token);
        try
        {
            var failed = await Assert.ThrowsAsync<PostgresException>(() => Dispatch(request.Id, Guid.NewGuid(), cash.CashSessionId));
            Assert.Equal("test_cash_request_link_failure", failed.ConstraintName);
            Assert.Empty(await verify.CashTransfers.ToArrayAsync(token));
            Assert.Null((await handler.ReadAsync(tenant.TenantId, request.Id, false, token))!.TransferId);
        }
        finally
        {
            await admin.Database.ExecuteSqlRawAsync("""
                ALTER TABLE public.cash_transfer_requests DROP CONSTRAINT test_cash_request_link_failure
                """, token);
        }
        var sent = await Dispatch(request.Id, key, cash.CashSessionId);
        Assert.Equal(sent, await Dispatch(request.Id, key, cash.CashSessionId));
        await Assert.ThrowsAsync<ApplicationErrorException>(() => Dispatch(request.Id, Guid.NewGuid(), cash.CashSessionId));
        var written = Assert.Single(await verify.CashTransfers.ToArrayAsync(token));
        Assert.Equal(35m, written.Amount);
        var history = await handler.HistoryAsync(tenant.TenantId, tenant.Identity.BranchId, null, 0, 20, token);
        Assert.True(history.RequestsAvailable);
        var row = Assert.Single(history.Items, item => item.Status == "in_transit");
        Assert.Equal((request.Id, (Guid?)written.Id), (row.RequestId, row.TransferId));
        Assert.Equal(request.Id, (await handler.ReadAsync(tenant.TenantId, written.Id, true, token))!.Id);
        var balance = await provider.GetRequiredService<GetTransferCashBalanceHandler>()
            .HandleAsync(tenant.TenantId, tenant.Identity.BranchId, cash.CashSessionId, token);
        Assert.Equal(65m, balance.ExpectedCash);
    }

    [Fact]
    public async Task CashDiscrepancyDoesNotCreditCashAndOnlyOwnerCanSettleActualCount()
    {
        var token = TestContext.Current.CancellationToken;
        var (tenant, other) = await TenantIsolationTestData.CreatePairAsync(fixture);
        await using var services = IdentityAccessTestSetup.CreateServices(fixture);
        await using var scope = services.CreateAsyncScope();
        var source = scope.ServiceProvider;
        var rows = await CashTransferTestData.CreateAsync(source, tenant);
        CashSessionTestData.Authenticate(source, rows.OwnerId);
        var sent = await source.GetRequiredService<MediPOS.Application.Modules.Cash.DispatchCashTransfer.DispatchCashTransferHandler>()
            .HandleAsync(CashTransferTestData.Command(rows), token);
        var receive = source.GetRequiredService<ReceiveCashTransferHandler>();
        var command = new ReceiveCashTransferCommand(tenant.TenantId, sent.Id, rows.DestinationSessionId, 46.75m);
        await using var verify = fixture.CreateContext(tenant.TenantId);
        CashSessionTestData.Authenticate(source, rows.Destination.UserId);
        var incident = await receive.HandleAsync(command, token);
        Assert.Equal("in_transit", incident.Status);
        Assert.Equal(46.75m, incident.DiscrepancyCount);
        Assert.Null(incident.DestinationCashSessionId);
        Assert.Null(incident.SettledAmount);
        var pending = await verify.CashTransfers.AsNoTracking().SingleAsync(x => x.Id == sent.Id, token);
        Assert.Equal(rows.DestinationSessionId, pending.DiscrepancyCashSessionId);
        Assert.Equal(rows.Destination.UserId, pending.DiscrepancyActorId);
        var overwrite = await Assert.ThrowsAsync<PostgresException>(() => verify.Database.ExecuteSqlInterpolatedAsync(
            $"UPDATE cash_transfers SET discrepancy_count = 41.50 WHERE id = {sent.Id}", token));
        Assert.Equal(PostgresErrorCodes.CheckViolation, overwrite.SqlState);
        Assert.Equal("ck_cash_transfer_history", overwrite.ConstraintName);
        var pendingBalance = await source.GetRequiredService<MediPOS.Application.Modules.Cash.DispatchCashTransfer.GetTransferCashBalanceHandler>()
            .HandleAsync(tenant.TenantId, rows.Destination.BranchId, rows.DestinationSessionId, token);
        Assert.Equal(20m, pendingBalance.ExpectedCash);
        Assert.Equal(incident, await receive.HandleAsync(command, token));
        var denied = await Assert.ThrowsAsync<ApplicationErrorException>(() => receive.HandleAsync(command with { Resolution = "Recuento" }, token));
        Assert.Equal("cash_transfer.discrepancy_pending", denied.Error.Code);
        Assert.Single(await verify.AuditLogs.Where(x => x.Action == AuditAction.CashTransferDiscrepancyRecorded).ToArrayAsync(token));
        CashSessionTestData.Authenticate(source, other.Identity.UserId);
        await Assert.ThrowsAsync<ApplicationErrorException>(() => receive.HandleAsync(command with { Resolution = "Recuento" }, token));
        CashSessionTestData.Authenticate(source, rows.OwnerId);
        var settlement = command with { CountedAmount = 47.25m, Resolution = "Segundo conteo verificado" };
        var missingReason = await Assert.ThrowsAsync<ApplicationErrorException>(() => receive.HandleAsync(settlement, token));
        Assert.Equal("transfer.owner_receipt_reason_required", missingReason.Error.Code);
        var completed = await receive.HandleAsync(settlement with { OwnerExceptionReason = "Dueño a cargo del turno" }, token);
        var audit = await verify.AuditLogs.AsNoTracking().SingleAsync(x => x.EntityId == sent.Id && x.Action == AuditAction.CashTransferReceived, token);
        using var receiptAudit = System.Text.Json.JsonDocument.Parse(audit.AfterJson!);
        Assert.Equal("Dueño a cargo del turno", receiptAudit.RootElement.GetProperty("ownerExceptionReason").GetString());
        Assert.Equal(47.25m, receiptAudit.RootElement.GetProperty("creditedAmount").GetDecimal());
        Assert.Equal("received", completed.Status);
        Assert.Equal(46.75m, completed.DiscrepancyCount);
        Assert.Equal(47.25m, completed.SettledAmount);
        Assert.Equal(rows.DestinationSessionId, completed.DestinationCashSessionId);
        CashSessionTestData.Authenticate(source, rows.Destination.UserId);
        var closed = await source.GetRequiredService<CloseCashSessionHandler>().HandleAsync(
            new(tenant.TenantId, rows.Destination.BranchId, rows.DestinationSessionId, 67.25m), token);
        Assert.Equal(new(47.25m, 0m), closed.CashTransfers);
        Assert.Equal(67.25m, closed.ExpectedCashAmount);
    }

    [Fact]
    public async Task ClosedSelectedDestinationLeavesTransferInTransitAndCanBeReplacedByAnotherOpenSession()
    {
        var (tenant, _) = await TenantIsolationTestData.CreatePairAsync(fixture);
        await using var services = IdentityAccessTestSetup.CreateServices(fixture);
        await using var scope = services.CreateAsyncScope(); var source = scope.ServiceProvider;
        var rows = await CashTransferTestData.CreateAsync(source, tenant);
        var sent = await CashTransferTestData.DispatchAsync(source, rows);
        CashSessionTestData.Authenticate(source, rows.Destination.UserId);
        await source.GetRequiredService<CloseCashSessionHandler>().HandleAsync(new(tenant.TenantId, rows.Destination.BranchId, rows.DestinationSessionId, 20m), TestContext.Current.CancellationToken);
        Assert.Equal(CashTransferErrors.DestinationClosed, (await Assert.ThrowsAsync<ApplicationErrorException>(() => CashTransferTestData.ReceiveAsync(source, rows, sent.Id))).Error);
        await using var verify = fixture.CreateContext(tenant.TenantId);
        Assert.Equal(CashTransferStatus.InTransit, await verify.CashTransfers.Select(t => t.Status).SingleAsync(TestContext.Current.CancellationToken));
        var next = await CashSessionTestData.OpenAsync(source, rows.Destination, 0m);
        var received = await CashTransferTestData.ReceiveAsync(source, rows, sent.Id, next.CashSessionId);
        Assert.Equal(next.CashSessionId, received.DestinationCashSessionId);
        var closed = await source.GetRequiredService<CloseCashSessionHandler>().HandleAsync(new(tenant.TenantId, rows.Destination.BranchId, next.CashSessionId, 50m), TestContext.Current.CancellationToken);
        Assert.Equal(50m, closed.ExpectedCashAmount);
    }
    [Fact]
    public async Task SameSessionAndForeignCashierOwnershipAreRejectedBeforeAnyReceipt()
    {
        var (tenant, _) = await TenantIsolationTestData.CreatePairAsync(fixture);
        await using var services = IdentityAccessTestSetup.CreateServices(fixture);
        await using var scope = services.CreateAsyncScope(); var source = scope.ServiceProvider;
        var rows = await CashTransferTestData.CreateAsync(source, tenant, sameBranch: true);
        var sent = await CashTransferTestData.DispatchAsync(source, rows);
        Assert.Equal(CashTransferErrors.SameSession, (await Assert.ThrowsAsync<ApplicationErrorException>(() => CashTransferTestData.ReceiveAsync(source, rows, sent.Id, rows.SourceSessionId))).Error);
        CashSessionTestData.Authenticate(source, rows.Source.UserId);
        Assert.Equal(CashTransferErrors.ForbiddenReceipt, (await Assert.ThrowsAsync<ApplicationErrorException>(() => source.GetRequiredService<ReceiveCashTransferHandler>()
            .HandleAsync(new(tenant.TenantId, sent.Id, rows.DestinationSessionId, sent.Amount), TestContext.Current.CancellationToken))).Error);
        CashSessionTestData.Authenticate(source, rows.Destination.UserId);
        Assert.Equal(CashTransferErrors.ForbiddenSource, (await Assert.ThrowsAsync<ApplicationErrorException>(() => source.GetRequiredService<MediPOS.Application.Modules.Cash.DispatchCashTransfer.DispatchCashTransferHandler>()
            .HandleAsync(CashTransferTestData.Command(rows), TestContext.Current.CancellationToken))).Error);
        CashSessionTestData.Authenticate(source, rows.OwnerId);
        Assert.Equal("received", (await source.GetRequiredService<ReceiveCashTransferHandler>().HandleAsync(new(tenant.TenantId, sent.Id, rows.DestinationSessionId, sent.Amount), TestContext.Current.CancellationToken)).Status);
    }
    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public async Task AuditOrTransferPersistenceFailureRollsBackEntireDispatchOrReceipt(bool receipt, bool auditFailure)
    {
        var (tenant, _) = await TenantIsolationTestData.CreatePairAsync(fixture);
        await using var services = IdentityAccessTestSetup.CreateServices(fixture);
        await using var scope = services.CreateAsyncScope(); var source = scope.ServiceProvider;
        var rows = await CashTransferTestData.CreateAsync(source, tenant);
        var sent = receipt ? await CashTransferTestData.DispatchAsync(source, rows) : null;
        var constraint = "test_cash_transfer_" + Guid.NewGuid().ToString("N");
        await using var admin = fixture.CreateConstraintContext();
        var table = auditFailure ? "audit_logs" : "cash_transfers";
        var condition = auditFailure ? "action" : "status";
        var value = auditFailure ? (receipt ? "cash_transfer.received" : "cash_transfer.dispatched") : (receipt ? "received" : "in_transit");
        var ddl = await admin.Database.SqlQuery<string>($"SELECT format('ALTER TABLE %I ADD CONSTRAINT %I CHECK (%I <> %L OR tenant_id <> %L::uuid)', {table}, {constraint}, {condition}, {value}, {tenant.TenantId.ToString()}) AS \"Value\"")
            .SingleAsync(TestContext.Current.CancellationToken);
        await admin.Database.ExecuteSqlRawAsync(ddl, TestContext.Current.CancellationToken);
        try
        {
            await Assert.ThrowsAsync<DbUpdateException>(() => receipt ? CashTransferTestData.ReceiveAsync(source, rows, sent!.Id) : CashTransferTestData.DispatchAsync(source, rows));
            Assert.Empty(source.GetRequiredService<MediPosDbContext>().ChangeTracker.Entries());
            await using var verify = fixture.CreateContext(tenant.TenantId);
            Assert.Equal(receipt ? 1 : 0, await verify.CashTransfers.CountAsync(TestContext.Current.CancellationToken));
            Assert.Equal(receipt ? 1 : 0, await verify.AuditLogs.CountAsync(a => a.EntityType == AuditEntityType.CashTransfer, TestContext.Current.CancellationToken));
            if (receipt) Assert.Null((await verify.CashTransfers.SingleAsync(TestContext.Current.CancellationToken)).ReceivedAt);
            Assert.All(await verify.CashSessions.ToListAsync(TestContext.Current.CancellationToken), c => Assert.Equal(CashSessionStatus.Open, c.Status));
        }
        finally
        {
            var drop = await admin.Database.SqlQuery<string>($"SELECT format('ALTER TABLE %I DROP CONSTRAINT %I', {table}, {constraint}) AS \"Value\"").SingleAsync(TestContext.Current.CancellationToken);
            await admin.Database.ExecuteSqlRawAsync(drop, TestContext.Current.CancellationToken);
        }
        if (receipt) await CashTransferTestData.ReceiveAsync(source, rows, sent!.Id); else await CashTransferTestData.DispatchAsync(source, rows);
    }
}
