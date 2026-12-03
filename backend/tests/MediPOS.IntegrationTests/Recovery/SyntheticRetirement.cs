using MediPOS.Domain.Modules.TenancyLicensing;
using MediPOS.IntegrationTests.Modules.TenancyLicensing;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace MediPOS.IntegrationTests.Recovery;

// Only reachable through the Testcontainers fixture; no connection string, schema or table can be supplied by an operator.
internal sealed class SyntheticRetirement(PostgreSqlFixture fixture)
{
    internal async Task<NpgsqlConnection> ConnectAsync(CancellationToken token)
    {
        await using var context = fixture.CreateConstraintContext();
        var connection = new NpgsqlConnection(context.Database.GetConnectionString());
        try
        {
            await connection.OpenAsync(token);
            return connection;
        }
        catch
        {
            await connection.DisposeAsync();
            throw;
        }
    }

    internal async Task InitializeAsync(CancellationToken token)
    {
        await using var db = await ConnectAsync(token);
        await using var command = new NpgsqlCommand("""
            CREATE SCHEMA retirement_fixture;
            CREATE TABLE retirement_fixture.principals (id uuid PRIMARY KEY);
            CREATE TABLE retirement_fixture.tenants (id uuid PRIMARY KEY);
            CREATE TABLE retirement_fixture.state (
              tenant uuid PRIMARY KEY REFERENCES retirement_fixture.tenants(id),
              stage integer NOT NULL DEFAULT 0 CHECK(stage BETWEEN 0 AND 4),
              generation bigint NOT NULL CHECK(generation > 0),
              requested_by uuid NOT NULL REFERENCES retirement_fixture.principals(id),
              approved_by uuid REFERENCES retirement_fixture.principals(id) CHECK(approved_by <> requested_by),
              retain_until timestamptz,
              hold boolean NOT NULL DEFAULT false,
              tombstone_generation bigint,
              purged bigint NOT NULL DEFAULT 0,
              complete boolean NOT NULL DEFAULT false
            );
            CREATE TABLE retirement_fixture.access (
              tenant uuid REFERENCES retirement_fixture.tenants(id),
              principal uuid REFERENCES retirement_fixture.principals(id),
              revoked boolean NOT NULL DEFAULT false,
              PRIMARY KEY(tenant, principal)
            );
            CREATE TABLE retirement_fixture.work (
              tenant uuid REFERENCES retirement_fixture.tenants(id),
              id uuid,
              settled boolean NOT NULL DEFAULT false,
              PRIMARY KEY(tenant, id)
            );
            CREATE TABLE retirement_fixture.clients (
              tenant uuid REFERENCES retirement_fixture.tenants(id),
              id uuid,
              acknowledged_generation bigint NOT NULL DEFAULT 0,
              PRIMARY KEY(tenant, id)
            );
            CREATE TABLE retirement_fixture.ledger (
              tenant uuid REFERENCES retirement_fixture.tenants(id),
              id uuid,
              PRIMARY KEY(tenant, id)
            );
            CREATE TABLE retirement_fixture.discardable (
              tenant uuid REFERENCES retirement_fixture.tenants(id),
              id uuid,
              PRIMARY KEY(tenant, id)
            );
            CREATE TABLE retirement_fixture.delivery (
              tenant uuid REFERENCES retirement_fixture.state(tenant),
              generation bigint NOT NULL CHECK (generation > 0),
              snapshot jsonb NOT NULL,
              snapshot_hash text NOT NULL CHECK (snapshot_hash ~ '^[0-9a-f]{64}$'),
              delivered_hash text CHECK (delivered_hash = snapshot_hash),
              delivered_by uuid REFERENCES retirement_fixture.principals(id),
              delivered_at timestamptz,
              PRIMARY KEY(tenant, generation),
              CHECK ((delivered_hash IS NULL AND delivered_by IS NULL AND delivered_at IS NULL) OR
                     (delivered_hash IS NOT NULL AND delivered_by IS NOT NULL AND delivered_at IS NOT NULL))
            );
            CREATE FUNCTION retirement_fixture.reject_fenced_write() RETURNS trigger
              LANGUAGE plpgsql SET search_path = pg_catalog, pg_temp AS $$
            DECLARE subject uuid;
            BEGIN
              IF TG_OP = 'DELETE' THEN subject := OLD.tenant; ELSE subject := NEW.tenant; END IF;
              IF TG_OP = 'UPDATE' AND OLD.tenant IS DISTINCT FROM NEW.tenant THEN
                RAISE EXCEPTION 'Synthetic tenant reassignment denied' USING ERRCODE='23514';
              END IF;
              PERFORM pg_advisory_xact_lock_shared(hashtextextended(subject::text, 926413));
              IF EXISTS (SELECT 1 FROM retirement_fixture.state WHERE tenant=subject AND stage>=1) THEN
                RAISE EXCEPTION 'Synthetic tenant fenced' USING ERRCODE='23514';
              END IF;
              IF TG_OP = 'DELETE' THEN RETURN OLD; END IF;
              RETURN NEW;
            END;
            $$;
            CREATE TRIGGER fence_work BEFORE INSERT ON retirement_fixture.work
                FOR EACH ROW EXECUTE FUNCTION retirement_fixture.reject_fenced_write();
            CREATE TRIGGER fence_clients BEFORE INSERT ON retirement_fixture.clients
                FOR EACH ROW EXECUTE FUNCTION retirement_fixture.reject_fenced_write();
            CREATE TRIGGER fence_access BEFORE INSERT ON retirement_fixture.access
                FOR EACH ROW EXECUTE FUNCTION retirement_fixture.reject_fenced_write();
            CREATE TRIGGER fence_ledger BEFORE INSERT OR UPDATE OR DELETE ON retirement_fixture.ledger
                FOR EACH ROW EXECUTE FUNCTION retirement_fixture.reject_fenced_write();
            CREATE TRIGGER fence_discardable BEFORE INSERT OR UPDATE ON retirement_fixture.discardable
                FOR EACH ROW EXECUTE FUNCTION retirement_fixture.reject_fenced_write();
            """, db);
        await command.ExecuteNonQueryAsync(token);
    }

    internal static async Task LockAsync(NpgsqlTransaction tx, Guid tenant, CancellationToken token)
    {
        await using var command = new NpgsqlCommand(
            "SELECT pg_advisory_xact_lock(hashtextextended(@tenant::text, 926413))", tx.Connection, tx);
        command.Parameters.AddWithValue("tenant", tenant);
        await command.ExecuteNonQueryAsync(token);
    }

    internal static async Task<bool> AdvanceAsync(NpgsqlTransaction tx, Guid tenant, TenantRetirementStage next, CancellationToken token)
    {
        await LockAsync(tx, tenant, token);
        var state = await ReadEvidenceAsync(tx, tenant, next == TenantRetirementStage.Frozen, token);
        if (state.Stage == next) return true;
        if (next == TenantRetirementStage.Revoked && state.Stage == TenantRetirementStage.Drained &&
            state.Evidence.InFlightAndQueuesEmpty && state.Evidence.ExportDispositionRecorded)
        {
            await ChangeAsync(tx, tenant, "UPDATE retirement_fixture.access SET revoked=true WHERE tenant=@tenant", token);
            state = await ReadEvidenceAsync(tx, tenant, false, token);
        }
        if (!TenantRetirementPolicy.CanAdvance(state.Stage, next, state.Evidence)) return false;
        await using var command = new NpgsqlCommand("UPDATE retirement_fixture.state SET stage=@stage WHERE tenant=@tenant", tx.Connection, tx);
        command.Parameters.AddWithValue("tenant", tenant);
        command.Parameters.AddWithValue("stage", (int)next);
        return await command.ExecuteNonQueryAsync(token) == 1;
    }

    internal static async Task<string?> PrepareFinalSnapshotAsync(NpgsqlTransaction tx, Guid tenant, CancellationToken token)
    {
        await LockAsync(tx, tenant, token);
        var state = await ReadEvidenceAsync(tx, tenant, false, token);
        if (state.Stage != TenantRetirementStage.Drained || !state.Evidence.InFlightAndQueuesEmpty) return null;

        await using (var write = new NpgsqlCommand("""
            WITH final AS (
                SELECT s.tenant, s.generation, jsonb_build_object(
                   'tenant',s.tenant,'generation',s.generation,
                   'ledger',COALESCE((SELECT jsonb_agg(id ORDER BY id) FROM retirement_fixture.ledger WHERE tenant=s.tenant),'[]'::jsonb),
                   'discardable',COALESCE((SELECT jsonb_agg(id ORDER BY id) FROM retirement_fixture.discardable WHERE tenant=s.tenant),'[]'::jsonb)
                ) AS body
                FROM retirement_fixture.state s WHERE s.tenant=@tenant
            )
            INSERT INTO retirement_fixture.delivery(tenant,generation,snapshot,snapshot_hash)
            SELECT tenant,generation,body,encode(sha256(convert_to(body::text,'UTF8')),'hex') FROM final
            ON CONFLICT(tenant,generation) DO NOTHING
            """, tx.Connection, tx))
        {
            write.Parameters.AddWithValue("tenant", tenant);
            await write.ExecuteNonQueryAsync(token);
        }

        await using var read = new NpgsqlCommand(
            "SELECT d.snapshot_hash FROM retirement_fixture.delivery d JOIN retirement_fixture.state s USING(tenant,generation) WHERE d.tenant=@tenant",
            tx.Connection, tx);
        read.Parameters.AddWithValue("tenant", tenant);
        return (string?)await read.ExecuteScalarAsync(token);
    }

    internal static async Task<bool> ConfirmDeliveryAsync(NpgsqlTransaction tx, Guid tenant, long generation, string hash,
        Guid recipient, CancellationToken token)
    {
        await LockAsync(tx, tenant, token);
        await using var command = new NpgsqlCommand("""
            UPDATE retirement_fixture.delivery d SET
                delivered_hash=@hash, delivered_by=@recipient, delivered_at=COALESCE(d.delivered_at,statement_timestamp())
            FROM retirement_fixture.state s
            WHERE s.tenant=@tenant AND s.stage=2 AND d.tenant=s.tenant AND s.generation=@generation AND d.generation=s.generation
                AND d.snapshot_hash=@hash AND d.snapshot_hash=encode(sha256(convert_to(d.snapshot::text,'UTF8')),'hex')
                AND @recipient<>s.requested_by AND (d.delivered_by IS NULL OR d.delivered_by=@recipient)
            """, tx.Connection, tx);
        command.Parameters.AddWithValue("tenant", tenant);
        command.Parameters.AddWithValue("generation", generation);
        command.Parameters.AddWithValue("hash", hash);
        command.Parameters.AddWithValue("recipient", recipient);
        return await command.ExecuteNonQueryAsync(token) == 1;
    }

    internal static async Task<int> PurgeBatchAsync(NpgsqlTransaction tx, Guid tenant, CancellationToken token)
    {
        await LockAsync(tx, tenant, token);
        var state = await ReadEvidenceAsync(tx, tenant, false, token);
        if (!TenantRetirementPolicy.CanConsiderRemoval(state.Stage, state.Evidence, state.Now))
            throw new InvalidOperationException("Synthetic removal evidence is incomplete.");
        if (state.Complete) return 0;
        // This relation is the entire deletion allowlist. The schema declares no children or cascades.
        var deleted = await ChangeAsync(tx, tenant, """
            WITH batch AS (
                SELECT id FROM retirement_fixture.discardable WHERE tenant=@tenant ORDER BY id LIMIT 2
            )
            DELETE FROM retirement_fixture.discardable d USING batch b WHERE d.tenant=@tenant AND d.id=b.id
            """, token);
        await using var record = new NpgsqlCommand("""
            UPDATE retirement_fixture.state s SET purged=purged+@count,
                complete=NOT EXISTS (SELECT 1 FROM retirement_fixture.discardable WHERE tenant=s.tenant)
            WHERE s.tenant=@tenant
            """, tx.Connection, tx);
        record.Parameters.AddWithValue("tenant", tenant);
        record.Parameters.AddWithValue("count", deleted);
        if (await record.ExecuteNonQueryAsync(token) != 1) throw new InvalidOperationException("Synthetic retirement state disappeared.");
        return deleted;
    }

    private static async Task<int> ChangeAsync(NpgsqlTransaction tx, Guid tenant, string sql, CancellationToken token)
    {
        await using var command = new NpgsqlCommand(sql, tx.Connection, tx);
        command.Parameters.AddWithValue("tenant", tenant);
        return await command.ExecuteNonQueryAsync(token);
    }

    private static async Task<(TenantRetirementStage Stage, TenantRetirementEvidence Evidence, DateTimeOffset Now, bool Complete)> ReadEvidenceAsync(
        NpgsqlTransaction tx, Guid tenant, bool freezing, CancellationToken token)
    {
        await using var command = new NpgsqlCommand("""
            SELECT stage, generation,
                NOT EXISTS (SELECT 1 FROM retirement_fixture.work WHERE tenant=s.tenant AND NOT settled)
                  AND NOT EXISTS (SELECT 1 FROM retirement_fixture.clients WHERE tenant=s.tenant AND acknowledged_generation<>s.generation),
                NOT EXISTS (SELECT 1 FROM retirement_fixture.access WHERE tenant=s.tenant AND NOT revoked),
                EXISTS (SELECT 1 FROM retirement_fixture.delivery d WHERE d.tenant=s.tenant AND d.generation=s.generation
                    AND d.delivered_hash=d.snapshot_hash AND d.delivered_by<>s.requested_by
                    AND d.snapshot_hash=encode(sha256(convert_to(d.snapshot::text,'UTF8')),'hex')),
                retain_until, hold, approved_by IS NOT NULL,
                tombstone_generation IS NOT NULL AND tombstone_generation=generation, statement_timestamp(), complete
            FROM retirement_fixture.state s WHERE tenant=@tenant FOR UPDATE
            """, tx.Connection, tx);
        command.Parameters.AddWithValue("tenant", tenant);
        await using var result = await command.ExecuteReaderAsync(token);
        if (!await result.ReadAsync(token)) throw new InvalidOperationException("Synthetic retirement request required.");
        var stage = (TenantRetirementStage)result.GetInt32(0);
        var generation = result.GetInt64(1);
        var drained = result.GetBoolean(2);
        var revoked = result.GetBoolean(3);
        var retainUntil = result.IsDBNull(5) ? (DateTimeOffset?)null : result.GetFieldValue<DateTimeOffset>(5);
        return (stage, new(generation, drained ? generation : 0, revoked ? generation : 0,
            stage != TenantRetirementStage.Requested || freezing, drained, revoked, result.GetBoolean(4), retainUntil.HasValue,
            retainUntil, true, result.GetBoolean(6), result.GetBoolean(7), result.GetBoolean(8)),
            result.GetFieldValue<DateTimeOffset>(9), result.GetBoolean(10));
    }
}
