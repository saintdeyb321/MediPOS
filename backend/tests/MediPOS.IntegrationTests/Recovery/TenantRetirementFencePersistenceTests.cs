using System.Data;
using MediPOS.Domain.Modules.IdentityAccess;
using MediPOS.IntegrationTests.Modules.IdentityAccess;
using MediPOS.IntegrationTests.Modules.TenancyLicensing;
using MediPOS.Recovery;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace MediPOS.IntegrationTests.Recovery;

[Collection("PostgreSQL")]
[Trait("Category", "PostgreSql")]
public sealed class TenantRetirementFencePersistenceTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task FreezeWaitsForExistingWritersAndGuardsRealTenantTablesAcrossSessions()
    {
        // Use a dedicated cluster because optional schema objects and roles must not affect other regressions.
        await using var isolated = new PostgreSqlFixture();
        await isolated.InitializeAsync();
        await using var services = IdentityAccessTestSetup.CreateServices(isolated);
        await using var first = services.CreateAsyncScope();
        await using var second = services.CreateAsyncScope();
        var owned = await IdentityAccessTestSetup.CreateAsync(first.ServiceProvider, TenantRole.Owner);
        var other = await IdentityAccessTestSetup.CreateAsync(second.ServiceProvider, TenantRole.Owner);
        await using var admin = isolated.CreateConstraintContext();
        using var script = new StreamReader(typeof(TenantRetirementFencePersistenceTests).Assembly
            .GetManifestResourceStream("tenant-retirement-fence.sql")!);
        var sql = await script.ReadToEndAsync(Token);
        await using (var installation = await admin.Database.BeginTransactionAsync(Token))
        {
            await admin.Database.ExecuteSqlRawAsync(sql, Token);
            await installation.CommitAsync(Token);
        }

        await using var oldWriter = isolated.CreateContext(owned.TenantId);
        var request = Guid.NewGuid();
        await using (var inFlight = await oldWriter.Database.BeginTransactionAsync(Token))
        {
            Assert.Equal(1, await RenameBranchAsync(oldWriter, owned.TenantId, owned.BranchId, "Writer before freeze"));
            var waiting = await Assert.ThrowsAsync<PostgresException>(() => FreezeAsync(owned.TenantId, request, limitedWait: true));
            Assert.Equal(PostgresErrorCodes.LockNotAvailable, waiting.SqlState);
            await inFlight.CommitAsync(Token);
        }

        await using var staleWriter = isolated.CreateContext(owned.TenantId);
        await using (var stale = await staleWriter.Database.BeginTransactionAsync(IsolationLevel.RepeatableRead, Token))
        {
            Assert.Equal("Writer before freeze", await staleWriter.Branches.Where(row => row.Id == owned.BranchId)
                .Select(row => row.Name).SingleAsync(Token));
            Assert.Equal(1L, await FreezeAsync(owned.TenantId, request));
            var denied = await Assert.ThrowsAsync<PostgresException>(() =>
                RenameBranchAsync(staleWriter, owned.TenantId, owned.BranchId, "Outdated transaction"));
            Assert.Equal(PostgresErrorCodes.SerializationFailure, denied.SqlState);
            await stale.RollbackAsync(Token);
        }

        Assert.Equal(1L, await FreezeAsync(owned.TenantId, request));
        var conflicting = await Assert.ThrowsAsync<PostgresException>(() => FreezeAsync(owned.TenantId, Guid.NewGuid()));
        Assert.Equal(PostgresErrorCodes.ObjectNotInPrerequisiteState, conflicting.SqlState);
        await using var runtime = isolated.CreateContext(owned.TenantId);
        await using (var denial = await runtime.Database.BeginTransactionAsync(Token))
        {
            await runtime.Database.ExecuteSqlRawAsync("SELECT set_config('medipos.retirement_enabled','off',true)", Token);
            var rejected = await Assert.ThrowsAsync<PostgresException>(() =>
                RenameBranchAsync(runtime, owned.TenantId, owned.BranchId, "Writer after freeze"));
            Assert.Equal(PostgresErrorCodes.ObjectNotInPrerequisiteState, rejected.SqlState);
            await denial.RollbackAsync(Token);
        }
        var unauthorized = await Assert.ThrowsAsync<PostgresException>(() => runtime.Database.ExecuteSqlInterpolatedAsync(
            $"SELECT public.freeze_tenant_retirement({other.TenantId}, {request})", Token));
        Assert.Equal(PostgresErrorCodes.InsufficientPrivilege, unauthorized.SqlState);
        Assert.Equal("Writer before freeze", await runtime.Branches.Where(row => row.Id == owned.BranchId)
            .Select(row => row.Name).SingleAsync(Token));
        await using var foreign = isolated.CreateContext(other.TenantId);
        Assert.Equal(1, await RenameBranchAsync(foreign, other.TenantId, other.BranchId, "Neighbour remains writable"));

        var inventory = await admin.Database.SqlQuery<bool>(
            $"SELECT public.tenant_retirement_fence_inventory_ok() AS \"Value\"").SingleAsync(Token);
        Assert.True(inventory);
        var connection = (NpgsqlConnection)admin.Database.GetDbConnection();
        await admin.Database.OpenConnectionAsync(Token);
        var snapshot = await RecoveryWorkflow.InspectAsync(connection, current: true, Token);
        Assert.Equal(2L, snapshot.Tables["tenant_retirement_state"].Rows);
        var now = DateTimeOffset.UtcNow;
        var verifiedRegistry = new RetirementRegistrySnapshot(1, new string('a', 64), "synthetic", 1, now, now.AddMinutes(10), []);
        var blocked = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            RetirementRegistry.RequireNoRetiredTenantAsync(connection, verifiedRegistry, Token));
        Assert.Contains("Frozen tenant", blocked.Message, StringComparison.Ordinal);

        await using (var incompatible = await admin.Database.BeginTransactionAsync(Token))
        {
            await admin.Database.ExecuteSqlRawAsync("""
                CREATE TABLE public.synthetic_missing_fence(tenant_id uuid NOT NULL)
                """, Token);
            Assert.False(await admin.Database.SqlQuery<bool>(
                $"SELECT public.tenant_retirement_fence_inventory_ok() AS \"Value\"").SingleAsync(Token));
            await incompatible.RollbackAsync(Token);
        }
        var dropped = await Assert.ThrowsAsync<PostgresException>(() =>
            admin.Database.ExecuteSqlRawAsync("TRUNCATE public.tenant_export_parts", Token));
        Assert.Equal(PostgresErrorCodes.ObjectNotInPrerequisiteState, dropped.SqlState);

        async Task<long> FreezeAsync(Guid tenant, Guid key, bool limitedWait = false)
        {
            await using var controller = isolated.CreateConstraintContext();
            var controllerConnection = (NpgsqlConnection)controller.Database.GetDbConnection();
            await controllerConnection.OpenAsync(Token);
            await using var transaction = await controllerConnection.BeginTransactionAsync(Token);
            await RecoveryInspection.ExecuteAsync(controllerConnection, transaction, "SET LOCAL SESSION AUTHORIZATION medipos_retirement_controller", Token);
            if (limitedWait)
                await RecoveryInspection.ExecuteAsync(controllerConnection, transaction, "SET LOCAL lock_timeout='250ms'", Token);

            // Observe the server SQLSTATE directly, before EF's query execution strategy can wrap it.
            await using var freeze = new NpgsqlCommand("SELECT public.freeze_tenant_retirement(@tenant, @operation)", controllerConnection, transaction);
            freeze.Parameters.AddWithValue("tenant", tenant);
            freeze.Parameters.AddWithValue("operation", key);
            var generation = Assert.IsType<long>(await freeze.ExecuteScalarAsync(Token));
            await transaction.CommitAsync(Token);
            return generation;
        }
    }

    private static Task<int> RenameBranchAsync(MediPOS.Infrastructure.Persistence.MediPosDbContext db, Guid tenant, Guid branch, string name) =>
        db.Database.ExecuteSqlInterpolatedAsync($"UPDATE public.branches SET name={name} WHERE tenant_id={tenant} AND id={branch}", Token);
}
