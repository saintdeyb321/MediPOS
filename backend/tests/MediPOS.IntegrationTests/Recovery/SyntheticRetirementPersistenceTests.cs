using MediPOS.Domain.Modules.TenancyLicensing;
using MediPOS.IntegrationTests.Modules.TenancyLicensing;
using Npgsql;

namespace MediPOS.IntegrationTests.Recovery;

[Collection("PostgreSQL")]
[Trait("Category", "PostgreSql")]
public sealed class SyntheticRetirementPersistenceTests(PostgreSqlFixture fixture)
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task FenceDrainAndRevocationPrecedeResumableRemovalWithoutTouchingHistoryOrNeighbours()
    {
        var sandbox = new SyntheticRetirement(fixture);
        await sandbox.InitializeAsync(Token);
        var tenant = Guid.NewGuid();
        var other = Guid.NewGuid();
        var actor = Guid.NewGuid();
        var reviewer = Guid.NewGuid();
        await using (var db = await sandbox.ConnectAsync(Token))
        {
            await RunAsync(db, """
                INSERT INTO retirement_fixture.principals VALUES (@actor), (@reviewer);
                INSERT INTO retirement_fixture.tenants VALUES (@tenant), (@other);
                INSERT INTO retirement_fixture.state(tenant,generation,requested_by) VALUES(@tenant,1,@actor);
                INSERT INTO retirement_fixture.access(tenant,principal) VALUES(@tenant,@actor),(@other,@actor);
                INSERT INTO retirement_fixture.discardable SELECT @tenant,gen_random_uuid() FROM generate_series(1,3);
                INSERT INTO retirement_fixture.discardable VALUES(@other,gen_random_uuid());
                INSERT INTO retirement_fixture.ledger VALUES(@tenant,gen_random_uuid()),(@other,gen_random_uuid());
                INSERT INTO retirement_fixture.clients(tenant,id) VALUES(@tenant,gen_random_uuid())
                """);
            await using (var writer = await db.BeginTransactionAsync(Token))
            {
                await RunAsync(db, "INSERT INTO retirement_fixture.work(tenant,id) VALUES(@tenant,gen_random_uuid())", writer);
                await using var contender = await sandbox.ConnectAsync(Token);
                Assert.False(Assert.IsType<bool>(await RunAsync(contender,
                    "SELECT pg_try_advisory_xact_lock(hashtextextended(@tenant::text,926413))")));
                await writer.CommitAsync(Token);
            }

            Assert.True(await AdvanceAsync(db, TenantRetirementStage.Frozen));
            var denied = await Assert.ThrowsAsync<PostgresException>(() => RunAsync(db,
                "INSERT INTO retirement_fixture.work(tenant,id) VALUES(@tenant,gen_random_uuid())"));
            Assert.Equal(PostgresErrorCodes.CheckViolation, denied.SqlState);
            await RunAsync(db, "INSERT INTO retirement_fixture.work(tenant,id) VALUES(@other,gen_random_uuid())");
            Assert.False(await AdvanceAsync(db, TenantRetirementStage.Drained));
            await using (var premature = await db.BeginTransactionAsync(Token))
            {
                Assert.Null(await SyntheticRetirement.PrepareFinalSnapshotAsync(premature, tenant, Token));
                await premature.CommitAsync(Token);
            }
            await RunAsync(db, "UPDATE retirement_fixture.work SET settled=true WHERE tenant=@tenant");
            Assert.False(await AdvanceAsync(db, TenantRetirementStage.Drained));
            await RunAsync(db, "UPDATE retirement_fixture.clients SET acknowledged_generation=1 WHERE tenant=@tenant");
            Assert.True(await AdvanceAsync(db, TenantRetirementStage.Drained));
            Assert.False(await AdvanceAsync(db, TenantRetirementStage.Revoked));
            await using (var deliver = await db.BeginTransactionAsync(Token))
            {
                var hash = Assert.IsType<string>(await SyntheticRetirement.PrepareFinalSnapshotAsync(deliver, tenant, Token));
                Assert.Equal(hash, await SyntheticRetirement.PrepareFinalSnapshotAsync(deliver, tenant, Token));
                Assert.False(await SyntheticRetirement.ConfirmDeliveryAsync(deliver, tenant, 2, hash, reviewer, Token));
                Assert.False(await SyntheticRetirement.ConfirmDeliveryAsync(deliver, tenant, 1, new string('0', 64), reviewer, Token));
                Assert.False(await SyntheticRetirement.ConfirmDeliveryAsync(deliver, tenant, 1, hash, actor, Token));
                Assert.False(await SyntheticRetirement.ConfirmDeliveryAsync(deliver, other, 1, hash, reviewer, Token));
                Assert.True(await SyntheticRetirement.ConfirmDeliveryAsync(deliver, tenant, 1, hash, reviewer, Token));
                Assert.True(await SyntheticRetirement.ConfirmDeliveryAsync(deliver, tenant, 1, hash, reviewer, Token));
                await deliver.CommitAsync(Token);
            }
            Assert.True(await AdvanceAsync(db, TenantRetirementStage.Revoked));
            Assert.True(Assert.IsType<bool>(await RunAsync(db, """
                SELECT bool_and(revoked = (tenant=@tenant)) FROM retirement_fixture.access
                """)));
            Assert.False(await AdvanceAsync(db, TenantRetirementStage.RetentionReview));

            await RunAsync(db, """
                UPDATE retirement_fixture.state SET retain_until=statement_timestamp()+interval '1 day',
                  hold=true, approved_by=@reviewer, tombstone_generation=1 WHERE tenant=@tenant
                """);
            Assert.True(await AdvanceAsync(db, TenantRetirementStage.RetentionReview));
            await Assert.ThrowsAsync<InvalidOperationException>(() => PurgeAsync(db, commit: false));
            await RunAsync(db, "UPDATE retirement_fixture.state SET hold=false WHERE tenant=@tenant");
            await Assert.ThrowsAsync<InvalidOperationException>(() => PurgeAsync(db, commit: false));
            await RunAsync(db, """
                UPDATE retirement_fixture.state SET retain_until=statement_timestamp()-interval '1 day', hold=true WHERE tenant=@tenant
                """);
            await Assert.ThrowsAsync<InvalidOperationException>(() => PurgeAsync(db, commit: false));
            await RunAsync(db, "UPDATE retirement_fixture.state SET hold=false WHERE tenant=@tenant");
            Assert.Equal(2, await PurgeAsync(db, commit: false));
            Assert.Equal(3L, await RunAsync(db, "SELECT count(*) FROM retirement_fixture.discardable WHERE tenant=@tenant"));
            Assert.Equal(2, await PurgeAsync(db, commit: true));
        }

        await using (var resumed = await sandbox.ConnectAsync(Token))
        {
            Assert.Equal(1, await PurgeAsync(resumed, commit: true));
            Assert.Equal(0, await PurgeAsync(resumed, commit: true));
            Assert.Equal(0L, await RunAsync(resumed, "SELECT count(*) FROM retirement_fixture.discardable WHERE tenant=@tenant"));
            Assert.Equal(1L, await RunAsync(resumed, "SELECT count(*) FROM retirement_fixture.discardable WHERE tenant=@other"));
            Assert.Equal(2L, await RunAsync(resumed, "SELECT count(*) FROM retirement_fixture.ledger"));
            Assert.Equal(2L, await RunAsync(resumed, "SELECT count(*) FROM retirement_fixture.principals"));
            Assert.Equal(3L, await RunAsync(resumed, "SELECT purged FROM retirement_fixture.state WHERE tenant=@tenant AND complete"));
        }

        async Task<bool> AdvanceAsync(NpgsqlConnection db, TenantRetirementStage next)
        {
            await using var tx = await db.BeginTransactionAsync(Token);
            var advanced = await SyntheticRetirement.AdvanceAsync(tx, tenant, next, Token);
            if (advanced) await tx.CommitAsync(Token);
            return advanced;
        }

        async Task<int> PurgeAsync(NpgsqlConnection db, bool commit)
        {
            await using var tx = await db.BeginTransactionAsync(Token);
            var count = await SyntheticRetirement.PurgeBatchAsync(tx, tenant, Token);
            if (commit) await tx.CommitAsync(Token);
            return count;
        }

        async Task<object?> RunAsync(NpgsqlConnection db, string sql, NpgsqlTransaction? tx = null)
        {
            await using var cmd = new NpgsqlCommand(sql, db, tx);
            cmd.Parameters.AddWithValue("tenant", tenant);
            cmd.Parameters.AddWithValue("other", other);
            cmd.Parameters.AddWithValue("actor", actor);
            cmd.Parameters.AddWithValue("reviewer", reviewer);
            return await cmd.ExecuteScalarAsync(Token);
        }
    }
}
