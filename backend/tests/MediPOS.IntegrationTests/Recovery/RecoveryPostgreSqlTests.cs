using System.Data;
using System.Security.Cryptography;
using MediPOS.Application.Errors;
using MediPOS.Application.Modules.AuditSupport;
using MediPOS.Application.Modules.IdentityAccess;
using MediPOS.Application.Modules.IdentityAccess.Authentication;
using MediPOS.Application.Modules.IdentityAccess.Invitations;
using MediPOS.Application.Modules.IdentityAccess.OperationalAccess;
using MediPOS.Application.Modules.SalesPos.VoidSale;
using MediPOS.Application.Modules.TenancyLicensing;
using MediPOS.Domain.Modules.AuditSupport;
using MediPOS.Domain.Modules.IdentityAccess;
using MediPOS.Domain.Modules.OfflineSync;
using MediPOS.Domain.Modules.SalesPos;
using MediPOS.Infrastructure.Persistence;
using MediPOS.IntegrationTests.Modules.TenancyLicensing;
using MediPOS.Performance;
using MediPOS.Recovery;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace MediPOS.IntegrationTests.Recovery;

// External PostgreSQL only. Utility/TLS/two-cluster backup and restore are a separate runbook rehearsal.
// Adversarial mutations use only fresh marked synthetic databases; cross-connection RLS faults are restored in finally.
[Collection("PostgreSQL")]
[Trait("Category", "PostgreSql")]
public sealed class RecoveryPostgreSqlTests(PostgreSqlFixture fixture, ITestOutputHelper output)
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Historical34To37UpgradePreservesTwoTenantCommercialDataAndAddsEmptyInvitationStorage()
    {
        // Real migration regression, not a pg_dump/pg_restore or TLS/two-cluster rehearsal.
        await using var harness = await CreateAsync(tenants: 0, branches: 2, throughMigration: RecoveryMigrationIntegrity.Source34);
        await using var owner = new NpgsqlConnection(harness.OwnerConnection);
        await owner.OpenAsync(Token);
        Assert.Equal(RecoveryMigrationIntegrity.Source34,
            (await RecoveryInspection.StringsAsync(owner, null, """SELECT "MigrationId" FROM "__EFMigrationsHistory" ORDER BY "MigrationId" DESC LIMIT 1""", Token)).Single());
        var (first, second) = await RecoverySchema34Seed.SeedAsync(owner, Token);
        await using (var incompatible = new NpgsqlCommand("SELECT source_opening_line_id FROM public.inventory_lots LIMIT 0", owner))
        {
            var missing = await Assert.ThrowsAsync<PostgresException>(() => incompatible.ExecuteScalarAsync(Token));
            Assert.Equal(PostgresErrorCodes.UndefinedColumn, missing.SqlState);
        }
        var before = await RecoveryWorkflow.InspectAsync(owner, false, Token);
        Assert.Equal(34, before.Migrations.Length);
        Assert.Equal(2, before.Tables["tenants"].Rows); Assert.Equal(4, before.Tables["branches"].Rows);
        Assert.True(before.Tables["sale_payments"].Rows > 0); Assert.True(before.Tables["stock_movements"].Rows > 0);
        Assert.True(before.Tables["sale_payment_reversals"].Rows > 0);
        Assert.True(before.Tables["commission_entries"].Rows > 0); Assert.True(before.Tables["purchases"].Rows > 0);
        Assert.False(before.Tables.ContainsKey("employee_invitations"));
        await MigrateFixtureAsync(harness, RecoveryMigrationIntegrity.Target37);
        // 37 is an intentional historical prefix; current-schema validation belongs to the latest-schema tests.
        var after = await RecoveryWorkflow.InspectAsync(owner, false, Token);
        Assert.Equal(37, after.Migrations.Length);
        Assert.Equal("ALL_EXISTING_TABLES_34_TO_37", RecoveryMigrationIntegrity.Verify(before, after));
        await GrantProbeReadsAsync(harness);
        var runtime = await RuntimeRecoveryProbe.ValidateAsync(harness.Database.RuntimeConnection, owner, Token);
        Assert.Equal("CHECKED", runtime.RuntimeRole);
        Assert.Equal(2, runtime.TenantsExamined);
        Assert.Contains("INVITATION_OWNER_AND_TICKET_RLS", runtime.PendingVerifications);
        // Writes below are post-upgrade authorization regressions, not part of the preservation comparison above.
        await using (var invitations = new NpgsqlCommand(PostgreSqlFixture.EmployeeInvitationRuntimeGrant, owner))
            await invitations.ExecuteNonQueryAsync(Token);
        await CheckUpgradedInvitationAccessAsync(harness, first, second);
    }

    [Fact]
    public async Task Upgrade40To41PreservesPurchaseOriginsAndCommercialHistory()
    {
        const string schema40 = "20261124011936_AddInterruptedProductImportAudit";
        const string schema41 = "20261128213636_AddInventoryOpeningDocuments";
        await using var harness = await CreateAsync(tenants: 0, throughMigration: schema40);
        await using var owner = new NpgsqlConnection(harness.OwnerConnection);
        await owner.OpenAsync(Token);
        await RecoverySchema34Seed.SeedAsync(owner, Token);
        var before = await RecoveryWorkflow.InspectAsync(owner, false, Token);
        Assert.Equal(schema40, before.Migrations[^1]);
        Assert.Equal(2, before.Tables["tenants"].Rows);
        Assert.True(before.Tables["purchases"].Rows > 0);
        Assert.True(before.Tables["sales"].Rows > 0);
        Assert.True(before.Tables["stock_movements"].Rows > 0);
        var lotOrigins = await ReadLotOriginsAsync(owner, upgraded: false);
        Assert.NotEmpty(lotOrigins);

        await MigrateFixtureAsync(harness, schema41);
        var after = await RecoveryWorkflow.InspectAsync(owner, false, Token);
        Assert.Equal(schema41, after.Migrations[^1]);
        foreach (var table in before.Tables.Keys.Except(["__EFMigrationsHistory", "inventory_lots", "transfer_lot_allocations"]))
            Assert.Equal(before.Tables[table], after.Tables[table]);
        Assert.Equal(lotOrigins, await ReadLotOriginsAsync(owner, upgraded: true));
        Assert.Equal(0, after.Tables["inventory_openings"].Rows);
        Assert.Equal(0, after.Tables["inventory_opening_lines"].Rows);
        Assert.Equal(before.Tables["transfer_lot_allocations"].Rows, after.Tables["transfer_lot_allocations"].Rows);
    }

    [Fact]
    public async Task Upgrade43To44KeepsLegacySaleAndCatalogPriceSemantics()
    {
        const string schema43 = "20261129050000_AddGmailEmployeeDesignations";
        const string schema44 = "20261129050340_AddPresentationPriceSnapshots";
        await using var harness = await CreateAsync(tenants: 0, throughMigration: schema43);
        await using var owner = new NpgsqlConnection(harness.OwnerConnection);
        await owner.OpenAsync(Token);
        await RecoverySchema34Seed.SeedAsync(owner, Token);
        const string saleColumns = "SELECT (to_jsonb(r) - 'presentation_price_version')::text FROM public.sale_lines r ORDER BY id";
        const string unitColumns = """
            SELECT (to_jsonb(r) - 'retail_price_per_presentation' - 'wholesale_price_per_presentation' - 'wholesale_price_mode')::text
            FROM public.product_units r ORDER BY id
            """;
        const string prices = """
            SELECT jsonb_build_array(id,retail_price,wholesale_price)::text FROM public.business_products ORDER BY id
            """;
        var sales = await RecoveryInspection.StringsAsync(owner, null, saleColumns, Token);
        var units = await RecoveryInspection.StringsAsync(owner, null, unitColumns, Token);
        var legacyPrices = await RecoveryInspection.StringsAsync(owner, null, prices, Token);
        await RecoveryDatabaseGuard.RequireAsync(owner, """
            SELECT (SELECT count(*) FROM public.product_units WHERE conversion_to_base=0.5 AND NOT is_base_unit)=2
               AND (SELECT count(*) FROM public.product_units WHERE conversion_to_base=10 AND NOT is_base_unit)=2
               AND (SELECT count(*) FROM public.business_products WHERE wholesale_price=9 AND retail_price=10)=2
            """, Token);
        Assert.NotEmpty(sales);
        Assert.NotEmpty(units);
        await MigrateFixtureAsync(harness, schema44);
        Assert.Equal(sales, await RecoveryInspection.StringsAsync(owner, null, saleColumns, Token));
        Assert.Equal(units, await RecoveryInspection.StringsAsync(owner, null, unitColumns, Token));
        Assert.Equal(legacyPrices, await RecoveryInspection.StringsAsync(owner, null, prices, Token));
        await using var check = new NpgsqlCommand("""
            SELECT NOT EXISTS (SELECT 1 FROM public.sale_lines WHERE presentation_price_version IS NOT NULL) AND
                   NOT EXISTS (SELECT 1 FROM public.product_units WHERE wholesale_price_mode <> 0
                       OR retail_price_per_presentation IS NOT NULL OR wholesale_price_per_presentation IS NOT NULL)
            """, owner);
        Assert.Equal(true, await check.ExecuteScalarAsync(Token));
    }

    [Fact]
    public async Task Upgrade44To45PreservesLegacyInboxAndCatalogDeltasAndRejectsLossyDowngrade()
    {
        const string schema44 = "20261129050340_AddPresentationPriceSnapshots";
        const string schema45 = "20261129053314_AddOfflinePresentationPricing";
        await using var harness = await CreateAsync(tenants: 0, throughMigration: schema44);
        await using var owner = new NpgsqlConnection(harness.OwnerConnection);
        await owner.OpenAsync(Token);
        var now = PerformanceDataset.BusinessTime;
        var (historicalTenant, _) = await RecoverySchema34Seed.SeedAsync(owner, Token, now);
        var date = DateOnly.FromDateTime(now.Date);
        var payload = SyncPayload.Canonicalize("""{"quantity":1}""");
        var device = SyncDevice.Register(historicalTenant.Id, historicalTenant.SellerMembership, historicalTenant.FirstBranch, "Historical offline fixture", now);
        await using var context = RecoveryInspection.ModelContext(harness.OwnerConnection);
        context.SelectTenant(historicalTenant.Id);
        var eventId = Guid.CreateVersion7();
        await using (var seed = await context.Database.BeginTransactionAsync(Token))
        {
            context.SyncDevices.Add(device);
            context.AuditLogs.Add(AuditTrail.Record(historicalTenant.Id, historicalTenant.Seller, AuditAction.SyncDeviceRegistered,
                device.Id, device.RegisteredAtUtc, null, """{"status":"active"}"""));
            context.SyncEvents.Add(SyncEvent.Receive(historicalTenant.Id, device.Id, eventId, SyncEvent.OfflineSaleV1, 1,
                payload.Json, payload.Hash, now, date, "America/Lima", now));
            await context.SaveChangesAsync(Token);
            await seed.CommitAsync(Token);
        }

        const string inbox = "SELECT to_jsonb(r)::text FROM public.sync_events r ORDER BY id";
        const string catalog = "SELECT to_jsonb(r)::text FROM public.branch_catalog_changes r ORDER BY tenant_id, branch_id, version";
        var legacy = Assert.Single(await RecoveryInspection.StringsAsync(owner, null, inbox, Token));
        var changes = await RecoveryInspection.StringsAsync(owner, null, catalog, Token);
        Assert.NotEmpty(changes);

        await MigrateFixtureAsync(harness, schema45);
        Assert.Equal(legacy, Assert.Single(await RecoveryInspection.StringsAsync(owner, null, inbox, Token)));
        Assert.Equal(changes, await RecoveryInspection.StringsAsync(owner, null, catalog, Token));
        var history = await context.SyncEvents.AsNoTracking().SingleAsync(row => row.EventId == eventId, Token);
        Assert.Equal((1, payload.Hash, "pending"), (history.SchemaVersion, history.PayloadHash, history.ProcessingStatus));

        await using (var seed = await context.Database.BeginTransactionAsync(Token))
        {
            context.SyncEvents.Add(SyncEvent.Receive(historicalTenant.Id, device.Id, Guid.CreateVersion7(), SyncEvent.OfflineSaleV2, 2,
                payload.Json, payload.Hash, now, date, "America/Lima", now));
            await context.SaveChangesAsync(Token);
            await seed.CommitAsync(Token);
        }
        var refused = await Assert.ThrowsAsync<PostgresException>(() => MigrateFixtureAsync(harness, schema44));
        Assert.Equal(PostgresErrorCodes.RaiseException, refused.SqlState);
        Assert.Contains("downgrade is forbidden", refused.MessageText, StringComparison.Ordinal);
        Assert.Equal(2, (await RecoveryInspection.StringsAsync(owner, null, inbox, Token)).Length);
        Assert.Equal(schema45, (await context.Database.GetAppliedMigrationsAsync(Token)).Last());
    }

    [Fact]
    public async Task Upgrade45To46KeepsNotificationIdentityAndReadHistoryAndRefusesLossyDowngrade()
    {
        const string schema45 = "20261129053314_AddOfflinePresentationPricing";
        const string schema46 = "20261130154343_AddNotificationRiskEpisodes";
        await using var harness = await CreateAsync(tenants: 0, throughMigration: schema45);
        await using var owner = new NpgsqlConnection(harness.OwnerConnection);
        await owner.OpenAsync(Token);
        await RecoverySchema34Seed.SeedAsync(owner, Token);
        await using (var grant = new NpgsqlCommand("""
            GRANT SELECT, INSERT ON public.notifications, public.inventory_lots TO medipos_test_runtime
            """, owner))
            await grant.ExecuteNonQueryAsync(Token);

        var active = Guid.NewGuid();
        var stale = Guid.NewGuid();
        await using (var seed = new NpgsqlCommand("""
            WITH lot AS (
                SELECT tenant_id, branch_id, id, business_product_id, expiration_date
                FROM public.inventory_lots WHERE expiration_date IS NOT NULL ORDER BY id LIMIT 1
            ), notices AS (
                INSERT INTO public.notifications (id, tenant_id, branch_id, type, inventory_lot_id,
                    business_product_id, title, message, expiration_date, created_at)
                SELECT v.id, l.tenant_id, l.branch_id, 'lot_expiring_30d', l.id, l.business_product_id,
                    'Fixture notice', 'Synthetic history', l.expiration_date + v.date_delta, transaction_timestamp()
                FROM lot l CROSS JOIN (VALUES (@active, 0), (@stale, 1)) v(id, date_delta)
                RETURNING id, tenant_id
            )
            INSERT INTO public.notification_read_states (id, tenant_id, notification_id, membership_id, read_at)
            SELECT @read, n.tenant_id, n.id, m.id, transaction_timestamp()
            FROM notices n JOIN LATERAL (SELECT id FROM public.memberships
                WHERE tenant_id = n.tenant_id ORDER BY id LIMIT 1) m ON true WHERE n.id = @stale
            """, owner))
        {
            seed.Parameters.AddWithValue("active", active);
            seed.Parameters.AddWithValue("stale", stale);
            seed.Parameters.AddWithValue("read", Guid.NewGuid());
            Assert.Equal(1, await seed.ExecuteNonQueryAsync(Token));
        }

        const string notices = "SELECT (to_jsonb(n) - 'resolved_at')::text FROM public.notifications n ORDER BY id";
        const string reads = "SELECT to_jsonb(r)::text FROM public.notification_read_states r ORDER BY id";
        var original = await RecoveryInspection.StringsAsync(owner, null, notices, Token);
        var originalReads = await RecoveryInspection.StringsAsync(owner, null, reads, Token);
        Assert.Equal(2, original.Length);
        Assert.Single(originalReads);
        await MigrateFixtureAsync(harness, schema46);
        Assert.Equal(original, await RecoveryInspection.StringsAsync(owner, null, notices, Token));
        Assert.Equal(originalReads, await RecoveryInspection.StringsAsync(owner, null, reads, Token));
        await using (var state = new NpgsqlCommand("""
            SELECT id FROM public.notifications WHERE resolved_at IS NULL
            """, owner))
            Assert.Equal(active, await state.ExecuteScalarAsync(Token));

        var refused = await Assert.ThrowsAsync<PostgresException>(() => MigrateFixtureAsync(harness, schema45));
        Assert.Equal(PostgresErrorCodes.RaiseException, refused.SqlState);
        await using var context = RecoveryInspection.ModelContext(harness.OwnerConnection);
        Assert.Equal(schema46, (await context.Database.GetAppliedMigrationsAsync(Token)).Last());
        Assert.Equal(originalReads, await RecoveryInspection.StringsAsync(owner, null, reads, Token));

        // Matching unrelated ACLs was sufficient to gain the column privilege in 46.
        await using var canResolve = new NpgsqlCommand("""
            SELECT has_column_privilege('medipos_test_runtime', 'public.notifications', 'resolved_at', 'UPDATE')
            """, owner);
        Assert.Equal(true, await canResolve.ExecuteScalarAsync(Token));
        await MigrateFixtureAsync(harness, RecoveryMigrationIntegrity.NotificationResolutionGrants47);
        Assert.Equal(false, await canResolve.ExecuteScalarAsync(Token));
        await using (var unprivileged = await owner.BeginTransactionAsync(Token))
        {
            await using var setRole = new NpgsqlCommand("SET LOCAL ROLE medipos_test_runtime", owner, unprivileged);
            await setRole.ExecuteNonQueryAsync(Token);
            await using var update = new NpgsqlCommand("UPDATE public.notifications SET resolved_at = transaction_timestamp()", owner, unprivileged);
            var denied = await Assert.ThrowsAsync<PostgresException>(() => update.ExecuteNonQueryAsync(Token));
            Assert.Equal(PostgresErrorCodes.InsufficientPrivilege, denied.SqlState);
            await unprivileged.RollbackAsync(Token);
        }
        await using var retained = new NpgsqlCommand("""
            SELECT has_table_privilege('medipos_test_runtime', 'public.notifications', 'SELECT')
                AND has_table_privilege('medipos_test_runtime', 'public.notifications', 'INSERT')
                AND NOT has_table_privilege('medipos_test_runtime', 'public.notifications', 'UPDATE')
            """, owner);
        Assert.Equal(true, await retained.ExecuteScalarAsync(Token));
        Assert.Equal(original, await RecoveryInspection.StringsAsync(owner, null, notices, Token));
        Assert.Equal(originalReads, await RecoveryInspection.StringsAsync(owner, null, reads, Token));
    }

    [Fact]
    public async Task Upgrade47To48PreservesHistoryAndCreatesEmptyCustodyWithoutRuntimeGrants()
    {
        const string source = RecoveryMigrationIntegrity.NotificationResolutionGrants47;
        const string target = RecoveryMigrationIntegrity.ExportCustody48;
        await using var harness = await CreateAsync(0, throughMigration: source);
        await using var owner = new NpgsqlConnection(harness.OwnerConnection);
        await owner.OpenAsync(Token);
        var before = await RecoveryWorkflow.InspectAsync(owner, current: false, Token);
        Assert.Equal(source, before.Migrations.Last());
        await MigrateFixtureAsync(harness, target);
        var upgraded = await RecoveryWorkflow.InspectAsync(owner, current: false, Token);
        Assert.Equal(before.Migrations.Append(target), upgraded.Migrations);
        Assert.Equal("ALL_EXISTING_TABLES_47_TO_48", RecoveryMigrationIntegrity.Verify(before, upgraded));
        Assert.Equal(0L, upgraded.Tables["tenant_export_artifacts"].Rows);
        await RecoveryDatabaseGuard.RequireAsync(owner, """
            SELECT c.relrowsecurity AND c.relforcerowsecurity
                AND NOT has_table_privilege('medipos_test_runtime', c.oid, 'SELECT,INSERT,UPDATE,DELETE,TRUNCATE')
                AND NOT has_any_column_privilege('medipos_test_runtime', c.oid, 'INSERT,UPDATE')
                AND EXISTS (SELECT 1 FROM pg_constraint f WHERE f.conrelid=c.oid AND f.contype='f'
                    AND f.confrelid='public.tenant_operation_receipts'::regclass AND f.condeferrable AND f.condeferred)
            FROM pg_class c WHERE c.oid='public.tenant_export_artifacts'::regclass
            """, Token);
        await Assert.ThrowsAsync<NotSupportedException>(() => MigrateFixtureAsync(harness, source));
        RecoveryInspection.Compare(upgraded, await RecoveryWorkflow.InspectAsync(owner, current: false, Token));
    }

    [Fact]
    public async Task Upgrade48To49PreservesHistoryAndCreatesEmptyCustodyWithoutRuntimeGrants()
    {
        const string source = RecoveryMigrationIntegrity.ExportCustody48;
        const string target = RecoveryMigrationIntegrity.ExportParts49;
        await using var harness = await CreateAsync(0, throughMigration: source);
        await using var owner = new NpgsqlConnection(harness.OwnerConnection);
        await owner.OpenAsync(Token);
        var before = await RecoveryWorkflow.InspectAsync(owner, current: false, Token);
        Assert.Equal(source, before.Migrations.Last());
        await MigrateFixtureAsync(harness, target);
        var upgraded = await RecoveryWorkflow.InspectAsync(owner, current: true, Token);
        Assert.Equal(before.Migrations.Append(target), upgraded.Migrations);
        Assert.Equal("ALL_EXISTING_TABLES_48_TO_49", RecoveryMigrationIntegrity.Verify(before, upgraded));
        Assert.Equal(0L, upgraded.Tables["tenant_export_parts"].Rows);
        await RecoveryDatabaseGuard.RequireAsync(owner, """
            SELECT c.relrowsecurity AND c.relforcerowsecurity
                AND NOT has_table_privilege('medipos_test_runtime', c.oid, 'SELECT,INSERT,UPDATE,DELETE,TRUNCATE')
                AND NOT has_any_column_privilege('medipos_test_runtime', c.oid, 'INSERT,UPDATE')
                AND EXISTS (SELECT 1 FROM pg_constraint f WHERE f.conrelid=c.oid AND f.contype='f'
                    AND f.confrelid='public.tenant_operation_receipts'::regclass AND f.condeferrable AND f.condeferred)
            FROM pg_class c WHERE c.oid='public.tenant_export_parts'::regclass
            """, Token);
        await Assert.ThrowsAsync<NotSupportedException>(() => MigrateFixtureAsync(harness, source));
        RecoveryInspection.Compare(upgraded, await RecoveryWorkflow.InspectAsync(owner, current: true, Token));
    }

    [Fact]
    public async Task RetiredTenantRegistryRejectsRestoredTenantWithoutChangingItsData()
    {
        await using var harness = await CreateAsync(2);
        await using var owner = new NpgsqlConnection(harness.OwnerConnection);
        await owner.OpenAsync(Token);
        var tenantIds = await RecoveryInspection.StringsAsync(owner, null, "SELECT tenant_id::text FROM public.tenants ORDER BY tenant_id", Token);
        var before = await RecoveryWorkflow.InspectAsync(owner, current: true, Token);
        var now = DateTimeOffset.UtcNow;
        var empty = new RetirementRegistrySnapshot(1, new string('A', 64), "synthetic", 1, now, now.AddHours(1), []);
        await RetirementRegistry.RequireNoRetiredTenantAsync(owner, empty, Token);
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            RetirementRegistry.RequireNoRetiredTenantAsync(owner, empty with { RetiredTenants = [Guid.Parse(tenantIds[0])] }, Token));
        RecoveryInspection.Compare(before, await RecoveryWorkflow.InspectAsync(owner, current: true, Token));
    }

    [Fact]
    public async Task RetirementInventoryOnCurrentSyntheticSchemaPreservesGlobalObjectsAndBlocksImmutableHistory()
    {
        await using var harness = await CreateAsync(0);
        await using var owner = new NpgsqlConnection(harness.OwnerConnection);
        await owner.OpenAsync(Token);
        var before = await RecoveryWorkflow.InspectAsync(owner, current: true, Token);
        var scoped = await RecoveryInspection.StringsAsync(owner, null, RecoveryInspection.TenantPrivateTablesQuery, Token);
        string[] preserved = ["__EFMigrationsHistory", "users", "categories", "global_products", "medicine_profiles",
            "official_catalog_curations", "official_catalog_import_batches", "official_catalog_platform_audits",
            "official_catalog_publications", "official_catalog_refreshes", "official_catalog_revisions",
            "official_catalog_staging_rows", "official_catalog_version_history"];
        var references = await RecoveryInspection.StringsAsync(owner, null, """
            SELECT c.relname || ':' || p.relname FROM pg_constraint f
            JOIN pg_class c ON c.oid=f.conrelid JOIN pg_class p ON p.oid=f.confrelid
            JOIN pg_namespace n ON n.oid=c.relnamespace
            WHERE f.contype='f' AND n.nspname='public'
            """, Token);
        var guarded = await RecoveryInspection.StringsAsync(owner, null, """
            SELECT c.relname FROM pg_trigger t JOIN pg_class c ON c.oid=t.tgrelid
            JOIN pg_namespace n ON n.oid=c.relnamespace
            WHERE n.nspname='public' AND NOT t.tgisinternal AND (t.tgtype & 8) <> 0 AND t.tgenabled <> 'D'
            """, Token);
        var review = TenantRetirementDryRun.Inspect(scoped.Concat(["tenants", "platform_tenant_creation_requests"]), preserved,
            before.Tables.Keys, references.Select(value =>
            {
                var edge = value.Split(':', 2);
                return new RetirementForeignKey(edge[0], edge[1]);
            }), guarded);
        Assert.Contains("users", review.Preserved);
        Assert.DoesNotContain("users", review.LeafFirst);
        Assert.Contains("IMMUTABLE_OR_GUARDED:tenant_operation_receipts", review.Blockers);
        Assert.DoesNotContain(review.Blockers, blocker => blocker.StartsWith("UNCLASSIFIED_TABLE:", StringComparison.Ordinal));
        Assert.False(review.ExecutionEnabled);
        RecoveryInspection.Compare(before, await RecoveryWorkflow.InspectAsync(owner, current: true, Token));
    }

    private static Task<string[]> ReadLotOriginsAsync(NpgsqlConnection owner, bool upgraded) =>
        RecoveryInspection.StringsAsync(owner, null, upgraded
            ? "SELECT (to_jsonb(l) - 'source_opening_line_id')::text FROM public.inventory_lots l ORDER BY l.id"
            : "SELECT to_jsonb(l)::text FROM public.inventory_lots l ORDER BY l.id", Token);

    private static async Task MigrateFixtureAsync(Harness harness, string migration)
    {
        await using var context = RecoveryInspection.ModelContext(harness.OwnerConnection);
        await context.GetService<IMigrator>().MigrateAsync(migration, Token);
    }

    private static async Task CheckUpgradedInvitationAccessAsync(Harness harness, RecoverySchema34Seed.Tenant first, RecoverySchema34Seed.Tenant other)
    {
        var hash = SHA256.HashData(RandomNumberGenerator.GetBytes(32));
        Guid invitation;
        await using (var scope = harness.Dataset.Scope(first.Owner))
            invitation = (await InvitationHandler(scope.ServiceProvider).CreateAsync(
                new(first.Id, Guid.NewGuid(), TenantRole.Cashier, hash, first.Owner), Token)).Invitation.Id;
        await using (var scope = harness.Dataset.Scope(other.Owner))
            await InvitationHandler(scope.ServiceProvider).CreateAsync(
                new(other.Id, Guid.NewGuid(), TenantRole.Cashier, SHA256.HashData(RandomNumberGenerator.GetBytes(32)), other.Owner), Token);
        await using (var scope = harness.Dataset.Scope(first.Owner))
        {
            Assert.Equal(invitation, (await InvitationHandler(scope.ServiceProvider).ReadAsync(first.Id, invitation, Token)).Id);
            var context = scope.ServiceProvider.GetRequiredService<MediPosDbContext>(); context.SelectTenant(first.Id);
            await using var transaction = await context.Database.BeginTransactionAsync(Token);
            await context.Database.ExecuteSqlInterpolatedAsync($"SELECT set_config('medipos.invitation_actor_id', {first.Owner.ToString("D")}, true)", Token);
            Assert.Equal(invitation, Assert.Single(await context.EmployeeInvitations.IgnoreQueryFilters().ToListAsync(Token)).Id);
            await transaction.RollbackAsync(Token);
        }
        await using (var scope = harness.Dataset.Scope(other.Owner))
        {
            var handler = InvitationHandler(scope.ServiceProvider);
            await Assert.ThrowsAsync<ApplicationErrorException>(() => handler.AcceptAsync(new(first.Id, invitation, new byte[32]), Token));
            Assert.Equal("accepted_pending_approval", (await handler.AcceptAsync(new(first.Id, invitation, hash), Token)).Status);
            Assert.Equal("accepted_pending_approval", (await handler.AcceptAsync(new(first.Id, invitation, hash), Token)).Status);
        }
        await using (var scope = harness.Dataset.Scope(other.Owner))
        {
            var context = scope.ServiceProvider.GetRequiredService<MediPosDbContext>(); context.SelectTenant(first.Id);
            await using var transaction = await context.Database.BeginTransactionAsync(Token);
            await context.Database.ExecuteSqlInterpolatedAsync($"SELECT set_config('medipos.invitation_actor_id', {other.Owner.ToString("D")}, true), set_config('medipos.invitation_id', {invitation.ToString("D")}, true), set_config('medipos.invitation_hash', {Convert.ToHexString(hash)}, true)", Token);
            Assert.Equal(invitation, Assert.Single(await context.EmployeeInvitations.IgnoreQueryFilters().ToListAsync(Token)).Id);
            Assert.False(await context.Memberships.AnyAsync(row => row.UserId == other.Owner, Token));
            await transaction.RollbackAsync(Token);
        }
    }

    private static EmployeeInvitationHandler InvitationHandler(IServiceProvider services) => new(
        services.GetRequiredService<IEmployeeInvitationStore>(), services.GetRequiredService<IIdentityAccessStore>(),
        services.GetRequiredService<ITenantLicenseProvisioning>(),
        new TenantOperationAuthorizer(services.GetRequiredService<ResolveAccessContextHandler>(), TimeProvider.System),
        services.GetRequiredService<IAuthenticatedMediPosUser>(), TimeProvider.System);

    [Fact]
    public async Task ReadOnlyChecksPreserveConfirmedVoidedPaymentsCommissionsLotsAuditAndPendingJobs()
    {
        await using var harness = await CreateAsync();
        await harness.Dataset.SetCommissionsAsync(true, Token);
        var employee = harness.Dataset.Operators[0];
        var runner = new PerformanceRunner(harness.Options, harness.Dataset);
        await using (var sale = await runner.PrepareSaleAsync(employee, new("recovery-confirmed", Mixed: true, Commissions: true), Token))
        { await sale.ExecuteAsync(Token); await sale.VerifyAsync(Token); }
        await using (var sale = await runner.PrepareSaleAsync(employee, new("recovery-voided", Commissions: true), Token))
        { await sale.ExecuteAsync(Token); await sale.VerifyAsync(Token); }
        await using (var scope = harness.Dataset.Scope(harness.Dataset.Tenants[0].Owner))
        {
            var context = scope.ServiceProvider.GetRequiredService<MediPosDbContext>(); context.SelectTenant(employee.TenantId);
            var target = await context.Sales.AsNoTracking().OrderByDescending(value => value.CreatedAt).ThenByDescending(value => value.Id)
                .Select(value => new { value.Id, Version = EF.Property<uint>(value, "Version") }).FirstAsync(Token);
            await scope.ServiceProvider.GetRequiredService<VoidSaleHandler>().HandleAsync(new(employee.TenantId, employee.BranchId, target.Id,
                target.Version, "Synthetic recovery reversal"), Token);
        }
        await using var owner = new NpgsqlConnection(harness.OwnerConnection); await owner.OpenAsync(Token);
        var before = await RecoveryWorkflow.InspectAsync(owner, true, Token);
        var after = await RecoveryWorkflow.InspectAsync(owner, true, Token);
        RecoveryInspection.Compare(before, after);
        Assert.True(before.Tables["sale_payments"].Rows > 0); Assert.True(before.Tables["sale_payment_reversals"].Rows > 0);
        Assert.True(before.Tables["commission_entries"].Rows > 0); Assert.True(before.Tables["stock_movements"].Rows > 0);
        Assert.Contains("sync_events", before.Tables.Keys); Assert.Contains("import_jobs", before.Tables.Keys);
        foreach (var query in RecoveryRules.PendingQueries.Values)
        { await using var command = new NpgsqlCommand(query, owner); await command.ExecuteScalarAsync(Token); }
    }

    [Theory]
    [InlineData("rls")]
    [InlineData("trigger")]
    [InlineData("constraint")]
    [InlineData("projection")]
    [InlineData("audit-history")]
    public async Task DamagedRestoreIsRejectedWithoutRepairingItsData(string fault)
    {
        await using var harness = await CreateAsync();
        await using var owner = new NpgsqlConnection(harness.OwnerConnection); await owner.OpenAsync(Token);
        var baseline = await RecoveryWorkflow.InspectAsync(owner, true, Token);
        await using (var transaction = await owner.BeginTransactionAsync(IsolationLevel.RepeatableRead, Token))
        {
            var sql = fault switch
            {
                "rls" => "ALTER TABLE inventory_lots DISABLE ROW LEVEL SECURITY",
                "constraint" => "ALTER TABLE inventory_lots DROP CONSTRAINT ck_inventory_lots_available",
                "projection" => "UPDATE inventory_lots SET quantity_available_base=quantity_available_base+1 WHERE id=(SELECT id FROM inventory_lots LIMIT 1)",
                "audit-history" => "ALTER TABLE audit_logs DISABLE TRIGGER USER; DELETE FROM audit_logs WHERE id=(SELECT id FROM audit_logs WHERE action='purchase.confirmed' LIMIT 1)",
                _ => ""
            };
            if (fault == "trigger")
            {
                var trigger = (await RecoveryInspection.StringsAsync(owner, transaction,
                    "SELECT tgname FROM pg_trigger WHERE tgrelid='sales'::regclass AND NOT tgisinternal ORDER BY tgname LIMIT 1", Token)).Single();
                sql = "DROP TRIGGER " + RecoveryInspection.Quote(trigger) + " ON sales";
            }
            await RecoveryInspection.ExecuteAsync(owner, transaction, sql, Token);
            var damaged = await RecoveryInspection.CaptureAsync(owner, transaction, Token);
            Assert.Throws<InvalidOperationException>(() => RecoveryInspection.Compare(baseline, damaged));
            await Assert.ThrowsAsync<InvalidOperationException>(() => RecoveryInspection.ValidateAsync(owner, transaction, damaged, true, Token));
            await transaction.RollbackAsync(Token);
        }
        RecoveryInspection.Compare(baseline, await RecoveryWorkflow.InspectAsync(owner, true, Token));
    }

    [Fact]
    public async Task RuntimeRlsAndPermissionGuardStillRejectAdministrativeConnections()
    {
        await using var harness = await CreateAsync();
        foreach (var tenant in harness.Dataset.Tenants)
        {
            await using var scope = harness.Dataset.Scope();
            var context = scope.ServiceProvider.GetRequiredService<MediPosDbContext>(); context.SelectTenant(tenant.Id);
            Assert.Equal(128, await context.BusinessProducts.CountAsync(Token));
            Assert.False(await context.InventoryLots.AnyAsync(value => value.TenantId != tenant.Id, Token));
        }
        await using var forbidden = new MediPosDbContext(new DbContextOptionsBuilder<MediPosDbContext>()
            .UseNpgsql(harness.OwnerConnection).AddInterceptors(new RuntimeDatabaseRoleInterceptor()).Options,
            new MediPOS.Application.Tenancy.TenantDataContext());
        await Assert.ThrowsAsync<InvalidOperationException>(() => forbidden.Database.OpenConnectionAsync(Token));
    }

    [Theory]
    [InlineData(0, "NOT_DEMONSTRATED_NO_TENANTS")]
    [InlineData(1, "NOT_DEMONSTRATED_SINGLE_TENANT")]
    [InlineData(2, "SELECTED_PAIR_READ_CHECKED_WITH_GAPS")]
    [InlineData(3, "SELECTED_PAIR_READ_CHECKED_WITH_GAPS")]
    public async Task RealRuntimeProbeClassifiesEvidenceWithoutChangingRestoredData(int tenants, string isolation)
    {
        await using var harness = await CreateAsync(tenants);
        await GrantProbeReadsAsync(harness);
        await using var owner = new NpgsqlConnection(harness.OwnerConnection); await owner.OpenAsync(Token);
        var before = await RecoveryWorkflow.InspectAsync(owner, true, Token);
        var evidence = await RuntimeRecoveryProbe.ValidateAsync(harness.Database.RuntimeConnection, owner, Token);
        Assert.Equal(tenants, evidence.TenantsAvailable);
        Assert.Equal(Math.Min(2, tenants), evidence.TenantsExamined);
        Assert.Equal("CHECKED", evidence.RuntimeRole);
        Assert.Equal(isolation, evidence.TenantIsolation);
        var products = Assert.Single(evidence.Tables, table => table.Table == "business_products");
        Assert.All(products.Checks, check => { Assert.Equal(tenants == 0 ? 0 : 128, check.VisibleRows); Assert.Equal(0, check.ForeignRows); });
        if (tenants == 0) Assert.Null(Assert.Single(products.Checks).TenantOrdinal);
        if (tenants >= 2)
        {
            Assert.Equal("SELECTED_PAIR_ROWS_PRESENT", products.CrossTenantCoverage);
            Assert.Equal("SELECTED_PAIR_ROWS_INCOMPLETE", Assert.Single(evidence.Tables, table => table.Table == "sale_payments").CrossTenantCoverage);
            Assert.Contains("PRIVATE_TABLE_ROW_COVERAGE", evidence.PendingVerifications);
        }
        if (tenants > 2) Assert.Contains("ADDITIONAL_TENANTS", evidence.PendingVerifications);
        RecoveryInspection.Compare(before, await RecoveryWorkflow.InspectAsync(owner, true, Token));
    }

    [Fact]
    public async Task StoredInvitationHistoryRemainsIntactWhenActorlessRuntimeMustReadNoInvitations()
    {
        await using var harness = await CreateAsync();
        await GrantProbeReadsAsync(harness);
        await using var owner = new NpgsqlConnection(harness.OwnerConnection);
        await owner.OpenAsync(Token);
        var role = RecoveryInspection.Quote(new NpgsqlConnectionStringBuilder(harness.Database.RuntimeConnection).Username!);
        await using (var grant = new NpgsqlCommand("GRANT INSERT ON employee_invitations TO " + role, owner))
            await grant.ExecuteNonQueryAsync(Token);
        var tenant = harness.Dataset.Tenants[0];
        await using (var scope = harness.Dataset.Scope(tenant.Owner))
            await scope.ServiceProvider.GetRequiredService<EmployeeInvitationHandler>().CreateAsync(
                new(tenant.Id, Guid.NewGuid(), TenantRole.Cashier, SHA256.HashData(RandomNumberGenerator.GetBytes(32)), tenant.Owner), Token);
        var before = await RecoveryWorkflow.InspectAsync(owner, true, Token);
        Assert.Equal(1, before.Tables["employee_invitations"].Rows);
        var evidence = await RuntimeRecoveryProbe.ValidateAsync(harness.Database.RuntimeConnection, owner, Token);
        var invitation = Assert.Single(evidence.Tables, table => table.Table == "employee_invitations");
        Assert.Equal("ACTORLESS_DENIAL_ONLY", invitation.ReadScope);
        Assert.Equal("ACTOR_CONTEXT_NOT_EXERCISED", invitation.CrossTenantCoverage);
        Assert.All(invitation.Checks, check => { Assert.Equal(0, check.VisibleRows); Assert.Equal(0, check.ForeignRows); });
        Assert.Contains("INVITATION_OWNER_AND_TICKET_RLS", evidence.PendingVerifications);
        Assert.Equal("SELECTED_PAIR_READ_CHECKED_WITH_GAPS", evidence.TenantIsolation);
        RecoveryInspection.Compare(before, await RecoveryWorkflow.InspectAsync(owner, true, Token));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    public async Task MissingSecondTenantNeverSkipsPrivilegedRuntimeRejection(int tenants)
    {
        await using var harness = await CreateAsync(tenants);
        await using var owner = new NpgsqlConnection(harness.OwnerConnection); await owner.OpenAsync(Token);
        var before = await RecoveryWorkflow.InspectAsync(owner, true, Token);
        await Assert.ThrowsAsync<InvalidOperationException>(() => RuntimeRecoveryProbe.ValidateAsync(harness.OwnerConnection, owner, Token));
        RecoveryInspection.Compare(before, await RecoveryWorkflow.InspectAsync(owner, true, Token));
    }

    [Fact]
    public async Task CrossTenantVisibilityFaultIsRejectedByTheActualProbe()
    {
        await using var harness = await CreateAsync();
        await GrantProbeReadsAsync(harness);
        await using var owner = new NpgsqlConnection(harness.OwnerConnection); await owner.OpenAsync(Token);
        var before = await RecoveryWorkflow.InspectAsync(owner, true, Token);
        try
        {
            // Commit DDL only inside this disposable database so the separate runtime connection can observe the fault.
            await using (var fault = new NpgsqlCommand("ALTER TABLE business_products DISABLE ROW LEVEL SECURITY", owner))
                await fault.ExecuteNonQueryAsync(Token);
            await Assert.ThrowsAsync<InvalidOperationException>(() => RuntimeRecoveryProbe.ValidateAsync(harness.Database.RuntimeConnection, owner, Token));
        }
        finally
        {
            await using var restore = new NpgsqlCommand("ALTER TABLE business_products ENABLE ROW LEVEL SECURITY; ALTER TABLE business_products FORCE ROW LEVEL SECURITY", owner);
            await restore.ExecuteNonQueryAsync(Token);
        }
        RecoveryInspection.Compare(before, await RecoveryWorkflow.InspectAsync(owner, true, Token));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    public async Task IntegrityFaultRemainsFatalWithFewerThanTwoTenants(int tenants)
    {
        await using var harness = await CreateAsync(tenants);
        await using var owner = new NpgsqlConnection(harness.OwnerConnection); await owner.OpenAsync(Token);
        var before = await RecoveryWorkflow.InspectAsync(owner, true, Token);
        await using (var transaction = await owner.BeginTransactionAsync(IsolationLevel.RepeatableRead, Token))
        {
            await RecoveryInspection.ExecuteAsync(owner, transaction, "ALTER TABLE inventory_lots DISABLE ROW LEVEL SECURITY", Token);
            var damaged = await RecoveryInspection.CaptureAsync(owner, transaction, Token);
            Assert.Throws<InvalidOperationException>(() => RecoveryInspection.Compare(before, damaged));
            await Assert.ThrowsAsync<InvalidOperationException>(() => RecoveryInspection.ValidateAsync(owner, transaction, damaged, true, Token));
            await transaction.RollbackAsync(Token);
        }
        RecoveryInspection.Compare(before, await RecoveryWorkflow.InspectAsync(owner, true, Token));
    }

    [Fact]
    public async Task RecoveryInventoryDistinguishesGlobalReferencesFromTenantOwnership()
    {
        await using var harness = await CreateAsync(0);
        await using var owner = new NpgsqlConnection(harness.OwnerConnection);
        await owner.OpenAsync(Token);
        var tables = await RecoveryInspection.StringsAsync(owner, null, RecoveryInspection.TenantPrivateTablesQuery, Token);
        using var model = RecoveryInspection.ModelContext();
        // Schema-owned tables still belong in the SQL inventory and must have verified RLS.
        var expected = model.Model.GetEntityTypes().Where(entity => !entity.IsOwned() && entity.FindProperty("TenantId") is not null)
            .Select(entity => entity.GetTableName()!).Distinct(StringComparer.Ordinal)
            .Concat(["gmail_employee_designations", "tenant_export_artifacts", "tenant_export_parts"]).Order(StringComparer.Ordinal).ToArray();
        Assert.Equal(expected, tables);
        Assert.DoesNotContain("tenants", tables);
        Assert.DoesNotContain("platform_tenant_creation_requests", tables);
        Assert.Contains("employee_invitations", tables);
        await RecoveryWorkflow.InspectAsync(owner, true, Token);
        await GrantProbeReadsAsync(harness);
        var runtime = await RuntimeRecoveryProbe.ValidateAsync(harness.Database.RuntimeConnection, owner, Token);
        var gmail = Assert.Single(runtime.Tables, row => row.Table == "gmail_employee_designations");
        Assert.Equal("ACTORLESS_DENIAL_ONLY", gmail.ReadScope);
        Assert.Equal("ACTOR_CONTEXT_NOT_EXERCISED", gmail.CrossTenantCoverage);
        Assert.Equal(0, Assert.Single(gmail.Checks).ForeignRows);
    }

    [Fact]
    public async Task UnmappedPrivateTableCannotEscapeRestorationRlsChecks()
    {
        await using var harness = await CreateAsync(0);
        await using var owner = new NpgsqlConnection(harness.OwnerConnection);
        await owner.OpenAsync(Token);
        await using var transaction = await owner.BeginTransactionAsync(Token);
        await RecoveryInspection.ExecuteAsync(owner, transaction, "CREATE TABLE recovery_unmapped_private (tenant_id uuid NOT NULL)", Token);
        var tables = await RecoveryInspection.StringsAsync(owner, transaction, RecoveryInspection.TenantPrivateTablesQuery, Token);
        Assert.Contains("recovery_unmapped_private", tables);
        var snapshot = await RecoveryInspection.CaptureAsync(owner, transaction, Token);
        await Assert.ThrowsAsync<InvalidOperationException>(() => RecoveryInspection.ValidateAsync(owner, transaction, snapshot, true, Token));
        await transaction.RollbackAsync(Token);
    }

    [Fact]
    public async Task BackupReaderGuardRejectsColumnOnlyUpdatePrivilege()
    {
        await using var admin = fixture.CreateConstraintContext();
        var connection = (NpgsqlConnection)admin.Database.GetDbConnection();
        await connection.OpenAsync(Token);
        await using var transaction = await connection.BeginTransactionAsync(Token);
        const string reader = "medipos_test_backup_column";
        output.WriteLine("MEDIPOS_L2_BACKUP_PHASE=SETUP_READER");
        await RecoveryInspection.ExecuteAsync(connection, transaction, $"""
            CREATE ROLE {reader} NOLOGIN NOSUPERUSER BYPASSRLS NOCREATEDB NOCREATEROLE;
            GRANT pg_read_all_data TO {reader};
            SET LOCAL SESSION AUTHORIZATION {reader};
            """, Token);
        output.WriteLine("MEDIPOS_L2_BACKUP_PHASE=VERIFY_INHERITED_WRITES");
        await RecoveryDatabaseGuard.RequireAsync(connection, """
            SELECT has_table_privilege(session_user,'public.offline_sale_conflicts','INSERT')
               AND has_column_privilege(session_user,'public.offline_sale_conflicts','status','UPDATE')
            """, Token, transaction);
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            RecoveryDatabaseGuard.RequireBackupReaderAsync(connection, Token, transaction));

        output.WriteLine("MEDIPOS_L2_BACKUP_PHASE=REPAIR_INHERITED_ACL");
        using var acl = new StreamReader(typeof(RecoveryPostgreSqlTests).Assembly.GetManifestResourceStream("recovery-backup-reader-acl.sql")!);
        await RecoveryInspection.ExecuteAsync(connection, transaction, "RESET SESSION AUTHORIZATION", Token);
        await RecoveryInspection.ExecuteAsync(connection, transaction, await acl.ReadToEndAsync(Token), Token);
        await RecoveryDatabaseGuard.RequireAsync(connection, """
            SELECT has_table_privilege('medipos_test_runtime','public.offline_sale_conflicts','INSERT')
               AND has_column_privilege('medipos_test_runtime','public.offline_sale_conflicts','status','UPDATE')
            """, Token, transaction);
        await RecoveryInspection.ExecuteAsync(connection, transaction, $"SET LOCAL SESSION AUTHORIZATION {reader}", Token);
        output.WriteLine("MEDIPOS_L2_BACKUP_PHASE=VERIFY_READ_ONLY");
        await RecoveryDatabaseGuard.RequireBackupReaderAsync(connection, Token, transaction);
        output.WriteLine("MEDIPOS_L2_BACKUP_PHASE=GRANT_COLUMN");
        await RecoveryInspection.ExecuteAsync(connection, transaction, $"""
            RESET SESSION AUTHORIZATION;
            GRANT UPDATE (status) ON public.licenses TO {reader};
            SET LOCAL SESSION AUTHORIZATION {reader};
            """, Token);
        output.WriteLine("MEDIPOS_L2_BACKUP_PHASE=VERIFY_COLUMN_ONLY");
        Assert.True((await RecoveryInspection.StringsAsync(connection, transaction, """
            SELECT (NOT has_table_privilege('public.licenses','UPDATE')
                AND has_column_privilege('public.licenses','status','UPDATE'))::text
            """, Token)).Single() == "true");
        output.WriteLine("MEDIPOS_L2_BACKUP_PHASE=VERIFY_DENIAL");
        await Assert.ThrowsAsync<InvalidOperationException>(() => RecoveryDatabaseGuard.RequireBackupReaderAsync(connection, Token, transaction));
        await transaction.RollbackAsync(Token);
    }

    private static async Task GrantProbeReadsAsync(Harness harness)
    {
        // The performance harness grants only benchmark tables. Extend SELECT only on this newly created synthetic database.
        await using var owner = new NpgsqlConnection(harness.OwnerConnection); await owner.OpenAsync(Token);
        var tables = await RecoveryInspection.StringsAsync(owner, null, RecoveryInspection.TenantPrivateTablesQuery, Token);
        var role = RecoveryInspection.Quote(new NpgsqlConnectionStringBuilder(harness.Database.RuntimeConnection).Username!);
        await using var grant = new NpgsqlCommand("GRANT SELECT ON " +
            string.Join(",", tables.Select(table => "public." + RecoveryInspection.Quote(table))) + " TO " + role, owner);
        await grant.ExecuteNonQueryAsync(Token);
    }

    private async Task<Harness> CreateAsync(int tenants = 2, int branches = 1, string? throughMigration = null)
    {
        if (throughMigration is not null && tenants != 0)
            throw new InvalidOperationException("Historical recovery fixtures must be seeded by their schema-specific fixture.");
        var options = new PerformanceOptions
        {
            Products = 128,
            StockedProducts = 128,
            Tenants = Math.Max(1, tenants),
            Branches = branches,
            OperatorsPerBranch = 2,
            Samples = 100,
            Warmup = 10,
            Concurrency = [1, 2],
            EnvironmentLabel = "isolated recovery regression",
            ServerHardware = "synthetic test fixture; no benchmark",
            OutputDirectory = Path.Combine(Path.GetTempPath(), "medipos-recovery-postgres-tests")
        };
        await using var migration = fixture.CreateConstraintContext();
        var administrator = new NpgsqlConnectionStringBuilder(migration.Database.GetConnectionString()) { Database = "postgres" };
        var runtime = new NpgsqlConnectionStringBuilder(fixture.ConnectionString) { Database = options.DatabaseName };
        var values = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["MEDIPOS_PERF_OPT_IN"] = "CREATE_DISPOSABLE_DATABASE",
            ["MEDIPOS_ENVIRONMENT"] = "Performance",
            ["MEDIPOS_PERF_CONTROL_CONNECTION"] = administrator.ConnectionString,
            ["MEDIPOS_PERF_RUNTIME_CONNECTION"] = runtime.ConnectionString
        };
        var previous = values.Keys.ToDictionary(key => key, Environment.GetEnvironmentVariable, StringComparer.Ordinal);
        DisposablePerformanceDatabase database;
        try
        { foreach (var pair in values) Environment.SetEnvironmentVariable(pair.Key, pair.Value); database = await DisposablePerformanceDatabase.CreateAsync(options, Token, throughMigration); }
        finally { foreach (var pair in previous) Environment.SetEnvironmentVariable(pair.Key, pair.Value); }
        var observation = new PerformanceObservation(); var dataset = new PerformanceDataset(options, database, observation);
        try
        {
            // A zero-tenant case uses the fresh migrated database without seeding, never deletes preserved tenants.
            if (tenants > 0) await dataset.GenerateAsync(Token);
            administrator.Database = options.DatabaseName;
            return new(options, database, observation, dataset, administrator.ConnectionString);
        }
        catch { await dataset.DisposeAsync(); observation.Dispose(); await database.DisposeAsync(); throw; }
    }

    private sealed record Harness(PerformanceOptions Options, DisposablePerformanceDatabase Database, PerformanceObservation Observation,
        PerformanceDataset Dataset, string OwnerConnection) : IAsyncDisposable
    {
        public async ValueTask DisposeAsync()
        { await Dataset.DisposeAsync(); Observation.Dispose(); await Database.DisposeAsync(); }
    }
}
