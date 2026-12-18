using MediPOS.Recovery;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace MediPOS.UnitTests.Recovery;

public sealed class RecoveryMigrationIntegrityTests
{
    [Fact]
    public void ReviewedUpgradePreservesEveryExistingTableAndAddsOnlyEmptyInvitations()
    {
        var (before, after) = Snapshots();
        Assert.Equal("ALL_EXISTING_TABLES_34_TO_37", RecoveryMigrationIntegrity.Verify(before, after));
        Assert.NotEqual(before.Tables["__EFMigrationsHistory"], after.Tables["__EFMigrationsHistory"]);
    }

    [Theory]
    [InlineData("license_changes")]
    [InlineData("transfer_events")]
    [InlineData("electronic_document_attempts")]
    [InlineData("sales")]
    [InlineData("purchases")]
    [InlineData("inventory_lots")]
    [InlineData("cash_sessions")]
    [InlineData("supplier_ubl_imports")]
    [InlineData("sync_events")]
    [InlineData("platform_tenant_creation_requests")]
    public void ReviewedUpgradeRejectsChangedRowsEvenWhenCountsAreUnchanged(string table)
    {
        var (before, after) = Snapshots();
        before.Tables[table] = new(2, new string('A', 64));
        after.Tables[table] = new(2, new string('B', 64));
        Assert.Throws<InvalidOperationException>(() => RecoveryMigrationIntegrity.Verify(before, after));
    }

    [Theory]
    [InlineData("missing-table")]
    [InlineData("lost-row")]
    [InlineData("extra-table")]
    [InlineData("missing-invitations")]
    [InlineData("populated-invitations")]
    [InlineData("invitations-before-35")]
    public void ReviewedUpgradeRejectsUnexpectedStorageOrRowLoss(string fault)
    {
        var (before, after) = Snapshots();
        switch (fault)
        {
            case "missing-table": after.Tables.Remove("sales"); break;
            case "lost-row": after.Tables["sales"] = new(0, new string('A', 64)); break;
            case "extra-table": after.Tables["unexpected"] = new(0, new string('A', 64)); break;
            case "missing-invitations": after.Tables.Remove("employee_invitations"); break;
            case "populated-invitations": after.Tables["employee_invitations"] = new(1, new string('A', 64)); break;
            case "invitations-before-35": before.Tables["employee_invitations"] = new(0, new string('A', 64)); break;
        }
        Assert.Throws<InvalidOperationException>(() => RecoveryMigrationIntegrity.Verify(before, after));
    }

    [Theory]
    [InlineData("license_changes")]
    [InlineData("transfer_events")]
    [InlineData("electronic_document_attempts")]
    [InlineData("official_catalog_publications")]
    [InlineData("notification_read_states")]
    [InlineData("supplier_ubl_purchase_line_links")]
    [InlineData("tenant_operation_receipts")]
    public void OtherUpgradePathsStillProtectPreviouslyOmittedHistories(string table)
    {
        var (before, after) = Snapshots();
        before = before with { Migrations = before.Migrations[..33] };
        before.Tables[table] = new(1, new string('A', 64));
        after.Tables[table] = new(1, new string('B', 64));
        Assert.Throws<InvalidOperationException>(() => RecoveryMigrationIntegrity.Verify(before, after));
    }

    [Fact]
    public void OtherPathsDoNotPretendThatAllMutableDataHasBeenCompared()
    {
        var (before, after) = Snapshots();
        before = before with { Migrations = before.Migrations[..33] };
        after.Tables["sales"] = new(1, new string('B', 64));
        Assert.Equal("APPEND_ONLY_HISTORIES_ONLY", RecoveryMigrationIntegrity.Verify(before, after));
        Assert.Throws<InvalidOperationException>(() => RecoveryMigrationIntegrity.Verify(after, before));
    }

    [Fact]
    public void CurrentOfflinePlanPreservesTheHistoricalReviewedPrefixAndIncludesExportCustody()
    {
        var (before, _) = Snapshots();
        var manifest = new BackupManifest(new string('a', 32), DateTimeOffset.UtcNow, "RecoveryLab", "operator", "protected",
            new string('B', 64), 18, "postgresql18-custom-full", 1, new string('C', 64), before);
        using var model = RecoveryInspection.ModelContext();
        Assert.False(model.Database.HasPendingModelChanges());
        var script = RecoveryWorkflow.MigrationPlan(manifest);
        Assert.StartsWith(model.GetService<IMigrator>().GenerateScript(RecoveryMigrationIntegrity.Source34,
            "20261129053314_AddOfflinePresentationPricing"), script, StringComparison.Ordinal);
        Assert.StartsWith(model.GetService<IMigrator>().GenerateScript(RecoveryMigrationIntegrity.Source34,
            RecoveryMigrationIntegrity.NotificationEpisodes46), script, StringComparison.Ordinal);
        Assert.StartsWith(model.GetService<IMigrator>().GenerateScript(RecoveryMigrationIntegrity.Source34,
            RecoveryMigrationIntegrity.NotificationResolutionGrants47), script, StringComparison.Ordinal);
        Assert.Contains("CREATE TABLE public.tenant_export_artifacts", script, StringComparison.Ordinal);
        Assert.Contains("DEFERRABLE INITIALLY DEFERRED", script, StringComparison.Ordinal);
        Assert.Contains("ALTER TABLE public.tenant_export_artifacts FORCE ROW LEVEL SECURITY", script, StringComparison.Ordinal);
        var correction = model.GetService<IMigrator>().GenerateScript(RecoveryMigrationIntegrity.NotificationEpisodes46,
            RecoveryMigrationIntegrity.NotificationResolutionGrants47);
        Assert.Contains("REVOKE UPDATE (resolved_at)", correction, StringComparison.Ordinal);
        Assert.DoesNotContain("GRANT UPDATE (resolved_at)", correction, StringComparison.Ordinal);
        Assert.DoesNotContain("ALTER TABLE", correction, StringComparison.Ordinal);
        Assert.StartsWith(model.GetService<IMigrator>().GenerateScript(RecoveryMigrationIntegrity.Source34, RecoveryMigrationIntegrity.Target37), script, StringComparison.Ordinal);
        Assert.Contains("ALTER TABLE public.tenant_export_parts FORCE ROW LEVEL SECURITY", script, StringComparison.Ordinal);
        var migrations = model.Database.GetMigrations().SkipWhile(id => id != RecoveryMigrationIntegrity.Source34).Skip(1).ToArray();
        var recorded = System.Text.RegularExpressions.Regex.Matches(script,
            "INSERT INTO \"__EFMigrationsHistory\"[^;]+VALUES\\s*\\('([^']+)'", System.Text.RegularExpressions.RegexOptions.CultureInvariant)
            .Select(match => match.Groups[1].Value);
        Assert.Equal(migrations, recorded);
        Assert.Contains("20261218221854_AddSupplierDirectoryMaintenance", migrations);
        Assert.Contains("CREATE TABLE employee_invitations", script, StringComparison.Ordinal);
        Assert.Contains("CREATE OR REPLACE FUNCTION official_refresh_global_guard", script, StringComparison.Ordinal);
        Assert.Contains("CREATE OR REPLACE FUNCTION official_refresh_guard", script, StringComparison.Ordinal);
        Assert.Contains("CREATE TABLE tenant_operation_receipts", script, StringComparison.Ordinal);
        Assert.Contains("CREATE TABLE initial_owner_invitations", script, StringComparison.Ordinal);
        Assert.Contains("catalog.product_import_interrupted", script, StringComparison.Ordinal);
        Assert.Contains("CREATE TABLE inventory_openings", script, StringComparison.Ordinal);
        Assert.Contains("FORCE ROW LEVEL SECURITY", script, StringComparison.Ordinal);
        Assert.Contains("fk_received_opening_origin", script, StringComparison.Ordinal);
        Assert.Contains("start_time <> end_time", script, StringComparison.Ordinal);
        Assert.Contains("CREATE POLICY gmail_designation_redeem", script, StringComparison.Ordinal);
        Assert.Contains("presentation_price_version", script, StringComparison.Ordinal);
        Assert.Contains("offline_sale.v2", script, StringComparison.Ordinal);
        Assert.Contains("ux_notification_active_stock", script, StringComparison.Ordinal);
        Assert.Contains("ux_notification_active_expiration", script, StringComparison.Ordinal);
        Assert.Contains("GRANT UPDATE (resolved_at)", script, StringComparison.Ordinal);
        Assert.Contains("protect_notification_episode", script, StringComparison.Ordinal);
        Assert.Contains("p.xmin::text::bigint AS price_version", script, StringComparison.Ordinal);
        Assert.DoesNotContain("DROP TABLE", script, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(RecoveryWorkflow.PlanHash(script), RecoveryWorkflow.PlanHash(RecoveryWorkflow.MigrationPlan(manifest)));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    public void AlertUpgradeRequiresLegacyPayloadAndExactOriginalReadHistory(int additiveTail)
    {
        var (before, after) = Snapshots();
        after = after with
        {
            Migrations = additiveTail switch
            {
                0 => [.. before.Migrations, RecoveryMigrationIntegrity.NotificationEpisodes46],
                1 => [.. before.Migrations, RecoveryMigrationIntegrity.NotificationEpisodes46, RecoveryMigrationIntegrity.NotificationResolutionGrants47],
                _ => [.. before.Migrations, RecoveryMigrationIntegrity.NotificationEpisodes46, RecoveryMigrationIntegrity.NotificationResolutionGrants47,
                    RecoveryMigrationIntegrity.ExportCustody48],
            },
        };
        var legacy = new TableDigest(2, new string('A', 64));
        before.Tables["notifications"] = legacy;
        after.Tables["notifications"] = new(2, new string('B', 64));
        before.Tables["notification_read_states"] = new(1, new string('C', 64));
        after.Tables["notification_read_states"] = before.Tables["notification_read_states"];
        Assert.Throws<InvalidOperationException>(() => RecoveryMigrationIntegrity.Verify(before, after));
        Assert.Throws<InvalidOperationException>(() => RecoveryMigrationIntegrity.Verify(before, after, after.Tables["notifications"]));
        Assert.Equal("HISTORIES_AND_LEGACY_NOTIFICATION_PAYLOAD", RecoveryMigrationIntegrity.Verify(before, after, legacy));
        after.Tables["notification_read_states"] = new(1, new string('D', 64));
        Assert.Throws<InvalidOperationException>(() => RecoveryMigrationIntegrity.Verify(before, after, legacy));
    }

    [Fact]
    public void CustodyUpgradeRequiresEmptyStorageAndEveryOriginalTableUnchanged()
    {
        var (before, after) = Snapshots();
        before = before with { Migrations = [RecoveryMigrationIntegrity.NotificationResolutionGrants47] };
        after = after with
        {
            Migrations = [.. before.Migrations, RecoveryMigrationIntegrity.ExportCustody48],
            Tables = new(before.Tables, StringComparer.Ordinal),
        };
        after.Tables["tenant_export_artifacts"] = new(0, new string('A', 64));
        Assert.Equal("ALL_EXISTING_TABLES_47_TO_48", RecoveryMigrationIntegrity.Verify(before, after));
        after.Tables["tenant_export_artifacts"] = after.Tables["tenant_export_artifacts"] with { Rows = 1 };
        Assert.Throws<InvalidOperationException>(() => RecoveryMigrationIntegrity.Verify(before, after));
        after.Tables["tenant_export_artifacts"] = after.Tables["tenant_export_artifacts"] with { Rows = 0 };
        before.Tables["business_products"] = new(1, new string('B', 64));
        after.Tables["business_products"] = new(1, new string('C', 64));
        Assert.Throws<InvalidOperationException>(() => RecoveryMigrationIntegrity.Verify(before, after));
    }

    [Fact]
    public void RecoverableMigrationAddsImmutableTenantStorageWithoutRecreatingExtensionsOrChangingBusinessRows()
    {
        using var model = RecoveryInspection.ModelContext();
        var script = model.GetService<IMigrator>().GenerateScript(RecoveryMigrationIntegrity.Target37, "20261027043336_AddRecoverableOperationsAndLocalCorrections");
        Assert.Equal(1, script.Split("INSERT INTO \"__EFMigrationsHistory\"", StringSplitOptions.None).Length - 1);
        Assert.Contains("CREATE TABLE tenant_operation_receipts", script, StringComparison.Ordinal);
        Assert.Contains("FORCE ROW LEVEL SECURITY", script, StringComparison.Ordinal);
        Assert.Contains("BEFORE UPDATE OR DELETE ON tenant_operation_receipts", script, StringComparison.Ordinal);
        Assert.Contains("business_product.data_corrected", script, StringComparison.Ordinal);
        Assert.DoesNotContain("DROP TABLE", script, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("EXTENSION", script, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("UPDATE business_products", script, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("DELETE FROM", script, StringComparison.OrdinalIgnoreCase);
    }

    private static (RecoverySnapshot Before, RecoverySnapshot After) Snapshots()
    {
        using var model = RecoveryInspection.ModelContext();
        // This fixture represents the reviewed historical prefix, not the latest database schema.
        var migrations = model.Database.GetMigrations().Take(37).ToArray();
        Assert.Equal(37, migrations.Length);
        Assert.Equal(RecoveryMigrationIntegrity.Source34, migrations[33]);
        Assert.Equal(RecoveryMigrationIntegrity.Target37, migrations[36]);
        var tables = new Dictionary<string, TableDigest>(StringComparer.Ordinal)
        {
            ["sales"] = new(1, new string('A', 64)),
            ["audit_logs"] = new(1, new string('A', 64)),
            ["__EFMigrationsHistory"] = new(34, new string('A', 64))
        };
        var after = new Dictionary<string, TableDigest>(tables, StringComparer.Ordinal)
        {
            ["__EFMigrationsHistory"] = new(37, new string('B', 64)),
            ["employee_invitations"] = new(0, new string('C', 64))
        };
        return (new(migrations[..34], tables, new string('A', 64)), new(migrations, after, new string('B', 64)));
    }
}
