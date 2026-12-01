using System.Data;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using MediPOS.Application.Errors;
using MediPOS.Application.Modules.TenancyLicensing;
using MediPOS.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace MediPOS.Infrastructure.Modules.TenancyLicensing.Persistence;

internal sealed partial class TenantStructureSnapshotReader
{
    // Every projection is explicitly approved here. Never export whole EF entities, raw JSON, XML or auth tables.
    internal static IReadOnlyDictionary<string, string[]> CommercialTables { get; } = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["tenants"] = "tenant_id created_at trading_name",
        ["licenses"] = "id tenant_id created_at expires_at max_branches starts_at status",
        ["license_changes"] = "id tenant_id kind license_id occurred_at new_expires_at new_max_branches new_starts_at new_status previous_expires_at previous_max_branches previous_starts_at previous_status",
        ["legal_entities"] = "id tenant_id created_at legal_name ruc",
        ["memberships"] = "id tenant_id created_at is_active role",
        ["branches"] = "id tenant_id created_at is_main_hub legal_entity_id name",
        ["business_products"] = "id tenant_id barcode brand_or_laboratory category_id created_at global_product_id internal_code is_active name product_type retail_price wholesale_price",
        ["product_units"] = "id tenant_id business_product_id conversion_to_base is_active is_base_unit name retail_price_per_presentation wholesale_price_mode wholesale_price_per_presentation",
        ["suppliers"] = "id tenant_id created_at is_active name ruc",
        ["purchases"] = "id tenant_id branch_id confirmed_at created_at document_reference status supplier_id",
        ["purchase_lines"] = "id tenant_id base_quantity batch_number business_product_id conversion_to_base_snapshot expiration_date purchase_id quantity unit_cost unit_name_snapshot",
        ["inventory_openings"] = "id tenant_id branch_id created_at reference",
        ["inventory_opening_lines"] = "id tenant_id batch_number branch_id business_product_id expiration_date opening_id quantity_base unit_cost_base",
        ["inventory_lots"] = "id tenant_id batch_number branch_id business_product_id created_at expiration_date quantity_available_base source_opening_line_id source_purchase_line_id source_transfer_lot_allocation_id",
        ["stock_movements"] = "id tenant_id branch_id business_product_id inventory_lot_id movement_type occurred_at quantity_delta_base reverses_stock_movement_id source_purchase_line_id source_sale_line_id source_transfer_lot_allocation_id",
        ["branch_product_stock_thresholds"] = "id tenant_id branch_id business_product_id minimum_stock_base updated_at",
        ["cash_sessions"] = "id tenant_id branch_id cash_difference closed_at counted_cash_amount expected_cash_amount membership_id opened_at opening_amount status",
        ["cash_transfers"] = "id tenant_id amount destination_branch_id destination_cash_session_id dispatched_at received_at source_branch_id source_cash_session_id status",
        ["sales"] = "id tenant_id branch_id cash_session_id commission_entry_count confirmed_at created_at seller_membership_id status total_amount updated_at voided_at",
        ["sale_lines"] = "id tenant_id base_quantity business_product_id conversion_to_base_snapshot line_total presentation_price_version price_kind product_name_snapshot product_unit_id_snapshot quantity sale_id unit_name_snapshot unit_price_snapshot",
        ["sale_payments"] = "id tenant_id amount method sale_id",
        ["sale_payment_reversals"] = "id tenant_id amount method occurred_at sale_id sale_payment_id",
        ["transfers"] = "id tenant_id destination_branch_id requested_at source_branch_id status updated_at",
        ["transfer_events"] = "id tenant_id event_type occurred_at transfer_id",
        ["transfer_lines"] = "id tenant_id business_product_id conversion_to_base_snapshot product_unit_id_snapshot requested_base_quantity requested_quantity transfer_id unit_name_snapshot",
        ["transfer_lot_allocations"] = "id tenant_id batch_number_snapshot business_product_id created_at destination_branch_id dispatched_quantity_base expiration_date_snapshot received_quantity_base source_branch_id source_inventory_lot_id source_opening_line_id source_purchase_line_id transfer_id transfer_line_id",
        ["commission_rules"] = "id tenant_id business_product_id created_at deactivated_at is_active rule_type valid_from valid_until value",
        ["commission_entries"] = "id tenant_id amount business_product_id commission_rule_id entry_type occurred_at reverses_commission_entry_id rule_type_snapshot rule_value_snapshot sale_id sale_line_id seller_membership_id",
        ["tenant_commission_settings"] = "tenant_id is_enabled updated_at",
        ["audit_logs"] = "id tenant_id action entity_id entity_type occurred_at",
        ["electronic_document_series"] = "id tenant_id code created_at_utc document_type is_active legal_entity_id next_number profile updated_at_utc",
        ["electronic_documents"] = "id tenant_id branch_id created_at_utc currency document_number document_type legal_entity_id requested_by_membership_id sale_id seller_membership_id sequential_number series_code series_id status submitted_at_utc total updated_at_utc",
        ["electronic_document_attempts"] = "id tenant_id document_id error_code finished_at_utc number outcome phase started_at_utc",
        ["supplier_ubl_imports"] = "id tenant_id branch_id correlative currency_code declared_total document_type imported_at_utc issue_date legal_entity_id original_document_id original_line_count related_purchase_id review_completed_at_utc series status supplier_approved supplier_id supplier_ruc xml_checksum_sha256",
        ["supplier_ubl_import_lines"] = "id tenant_id approved_conversion_to_base approved_unit_cost approved_unit_name business_product_id documentary_quantity documentary_unit import_id line_amount line_number product_unit_id received_quantity review_status tax unit_price",
        ["supplier_ubl_purchase_line_links"] = "id tenant_id import_id import_line_id purchase_id purchase_line_id",
    }.ToDictionary(entry => entry.Key, entry => entry.Value.Split(' '), StringComparer.Ordinal);
    private const int MaxRowsPerCommercialTable = 10_000;
    private const int ByteBudget = TenantCommercialExport.MaximumArchiveBytes - 256 * 1024;
    private static readonly byte[] Newline = [(byte)'\n'];
    private static ApplicationErrorException ArchiveTooLarge() =>
        new(new("export.too_large", ErrorCategory.Validation, "The export exceeds its size limit."));

    private static readonly JsonSerializerOptions ManifestJson = new(JsonSerializerDefaults.Web);
    private static readonly string[] Exclusions =
        ["global_identities", "authentication_material", "private_contact_fields", "raw_audit_payloads", "raw_fiscal_documents",
         "sync_transport", "internal_receipts_and_custody"];

    public async Task<byte[]> ReadCommercialAsync(TenantExportKey key, CancellationToken token)
    {
        using var output = new MemoryStream();
        await WriteCommercialAsync(key, output, multipart: false, token).ConfigureAwait(false);
        return output.ToArray();
    }

    public Task WriteCommercialPartsAsync(TenantExportKey key, Stream destination, CancellationToken token) =>
        WriteCommercialAsync(key, destination, multipart: true, token);

    private async Task WriteCommercialAsync(TenantExportKey key, Stream destination, bool multipart, CancellationToken token)
    {
        await using var scope = scopes.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<MediPosDbContext>();
        db.SelectTenant(key.TenantId);
        await using var snapshot = await db.Database.BeginTransactionAsync(IsolationLevel.RepeatableRead, token).ConfigureAwait(false);
        var connection = (NpgsqlConnection)db.Database.GetDbConnection();
        var transaction = (NpgsqlTransaction)snapshot.GetDbTransaction();
        await using (var initialization = new NpgsqlCommand(
            "SET TRANSACTION READ ONLY; SET LOCAL TIME ZONE 'UTC'; SET LOCAL DateStyle = 'ISO, YMD'; SET LOCAL row_security = on", connection, transaction))
            await initialization.ExecuteNonQueryAsync(token).ConfigureAwait(false);

        var schema = db.GetService<IDesignTimeModel>().Model.GetRelationalModel();
        var relations = ResolveRelations(schema);
        var digests = new List<TableDigest>(CommercialTables.Count);
        long bytes = 0;
        const long multipartUncompressedLimit = 512L * 1024 * 1024;
        await using (var archive = await ZipArchive.CreateAsync(destination, ZipArchiveMode.Create, leaveOpen: true,
            entryNameEncoding: null, cancellationToken: token).ConfigureAwait(false))
        {
            foreach (var pair in CommercialTables)
            {
                var table = schema.FindTable(pair.Key, "public") ?? schema.FindTable(pair.Key, null) ??
                    throw new InvalidOperationException("Export table missing from the current schema.");
                if (table.PrimaryKey is null || table.PrimaryKey.Columns.Any(column => !pair.Value.Contains(column.Name, StringComparer.Ordinal)) ||
                    pair.Value.Any(column => table.FindColumn(column) is null))
                    throw new InvalidOperationException("Export projection differs from the current schema.");
                var fields = string.Join(", ", pair.Value.Select(Quote));
                var order = string.Join(", ", table.PrimaryKey.Columns.Select(column => Quote(column.Name)));
                await using var command = new NpgsqlCommand($"""
                    SELECT CASE WHEN octet_length(encoded.payload) < @row_limit THEN encoded.payload END FROM (
                        SELECT row_to_json(projected)::text AS payload FROM (
                            SELECT {fields}{ActorMembershipField(pair.Key)} FROM public.{Quote(pair.Key)}
                            WHERE tenant_id=@tenant ORDER BY {order} LIMIT {(multipart ? 1_000_001 : MaxRowsPerCommercialTable + 1)}
                        ) projected
                    ) encoded
                    """, connection, transaction);
                command.Parameters.AddWithValue("tenant", key.TenantId);
                command.Parameters.AddWithValue("row_limit", multipart ? TenantExportParts.PartBytes : ByteBudget);
                await using var rows = await command.ExecuteReaderAsync(CommandBehavior.SequentialAccess, token).ConfigureAwait(false);
                var filename = pair.Key + ".jsonl";
                await using var member = await Entry(archive, filename).OpenAsync(token).ConfigureAwait(false);
                using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
                var count = 0;
                while (await rows.ReadAsync(token).ConfigureAwait(false))
                {
                    if (await rows.IsDBNullAsync(0, token).ConfigureAwait(false)) throw ArchiveTooLarge();
                    var row = await rows.GetFieldValueAsync<string>(0, token).ConfigureAwait(false);
                    var rowBytes = Encoding.UTF8.GetByteCount(row) + 1L;
                    if (++count > (multipart ? 1_000_000 : MaxRowsPerCommercialTable) ||
                        rowBytes > (multipart ? TenantExportParts.PartBytes : ByteBudget) ||
                        rowBytes > (multipart ? multipartUncompressedLimit : ByteBudget) - bytes)
                        throw ArchiveTooLarge();
                    var encoded = Encoding.UTF8.GetBytes(row);
                    bytes += encoded.Length + 1;
                    hash.AppendData(encoded);
                    hash.AppendData(Newline);
                    await member.WriteAsync(encoded, token).ConfigureAwait(false);
                    await member.WriteAsync(Newline, token).ConfigureAwait(false);
                }
                var columns = pair.Key == "audit_logs" ? [.. pair.Value, "actor_membership_id"] : pair.Value;
                digests.Add(new(filename, count, Convert.ToHexString(hash.GetHashAndReset()), columns));
            }

            if (digests[0].Rows != 1) throw new InvalidOperationException("Export tenant root is absent.");
            await ValidateRelationsAsync(relations, key.TenantId, connection, transaction, token).ConfigureAwait(false);
            using var totals = await ReadLedgerTotalsAsync(key.TenantId, connection, transaction, token).ConfigureAwait(false);
            await using var manifest = await Entry(archive, "manifest.json").OpenAsync(token).ConfigureAwait(false);
            await JsonSerializer.SerializeAsync(manifest, new
            {
                format = "medipos.tenant.commercial",
                version = 2,
                key.TenantId,
                key.RequestId,
                numericEncoding = "exact PostgreSQL JSON numeric",
                tables = digests,
                reconciliation = totals.RootElement,
                relations = relations.Append(new("audit_logs", ["tenant_id", "actor_membership_id"], "memberships", ["tenant_id", "id"])),
                externalReferences = new[]
                {
                    new { table = "business_products", column = "category_id", target = "categories" },
                    new { table = "business_products", column = "global_product_id", target = "global_products" },
                },
                exclusions = Exclusions
            }, ManifestJson, token).ConfigureAwait(false);
        }
        await snapshot.CommitAsync(token).ConfigureAwait(false);
    }

    private static ZipArchiveEntry Entry(ZipArchive archive, string name)
    {
        var entry = archive.CreateEntry(name, CompressionLevel.NoCompression);
        entry.LastWriteTime = new DateTimeOffset(2000, 1, 1, 0, 0, 0, TimeSpan.Zero);
        return entry;
    }

    private static RelationalExportLink[] ResolveRelations(IRelationalModel schema) =>
        schema.Tables.Where(table => CommercialTables.ContainsKey(table.Name)).SelectMany(table => table.ForeignKeyConstraints)
            .Where(fk => CommercialTables.TryGetValue(fk.PrincipalTable.Name, out var target) &&
                fk.Columns.All(column => CommercialTables[fk.Table.Name].Contains(column.Name, StringComparer.Ordinal)) &&
                fk.PrincipalColumns.All(column => target.Contains(column.Name, StringComparer.Ordinal)))
            .OrderBy(fk => fk.Name, StringComparer.Ordinal)
            .Select(fk => new RelationalExportLink(fk.Table.Name, fk.Columns.Select(column => column.Name).ToArray(),
                fk.PrincipalTable.Name, fk.PrincipalColumns.Select(column => column.Name).ToArray())).ToArray();

    private static async Task ValidateRelationsAsync(RelationalExportLink[] relations, Guid tenantId, NpgsqlConnection connection,
        NpgsqlTransaction transaction, CancellationToken token)
    {
        if (relations.Length == 0) throw new InvalidOperationException("Export relationship inventory is empty.");
        var checks = relations.Select(link =>
        {
            var present = string.Join(" AND ", link.SourceColumns.Select(column => $"s.{Quote(column)} IS NOT NULL"));
            var match = string.Join(" AND ", link.SourceColumns.Zip(link.TargetColumns,
                (source, target) => $"s.{Quote(source)} = p.{Quote(target)}"));
            return $"SELECT 1 FROM public.{Quote(link.Source)} s WHERE s.tenant_id=@tenant AND {present} AND NOT EXISTS " +
                $"(SELECT 1 FROM public.{Quote(link.Target)} p WHERE p.tenant_id=@tenant AND {match})";
        });
        await using var command = new NpgsqlCommand($"SELECT NOT EXISTS ({string.Join(" UNION ALL ", checks)})", connection, transaction);
        command.Parameters.AddWithValue("tenant", tenantId);
        if (await command.ExecuteScalarAsync(token).ConfigureAwait(false) is not true)
            throw new ApplicationErrorException(new("export.snapshot_invalid", ErrorCategory.Conflict, "Export relations are inconsistent."));
    }

    private static async Task<JsonDocument> ReadLedgerTotalsAsync(Guid tenantId, NpgsqlConnection connection,
        NpgsqlTransaction transaction, CancellationToken token)
    {
        await using var command = new NpgsqlCommand("""
            SELECT json_build_object(
                'confirmedSales', (SELECT coalesce(sum(total_amount),0) FROM public.sales WHERE tenant_id=@tenant AND status='confirmed'),
                'netPayments', (SELECT coalesce(sum(amount),0) FROM public.sale_payments WHERE tenant_id=@tenant)
                    - (SELECT coalesce(sum(amount),0) FROM public.sale_payment_reversals WHERE tenant_id=@tenant),
                'netCommissions', (SELECT coalesce(sum(amount),0) FROM public.commission_entries WHERE tenant_id=@tenant)
            )::text
            """, connection, transaction);
        command.Parameters.AddWithValue("tenant", tenantId);
        var totals = (string?)await command.ExecuteScalarAsync(token).ConfigureAwait(false) ??
            throw new InvalidOperationException("Export ledger totals are absent.");
        return JsonDocument.Parse(totals);
    }

    private static string ActorMembershipField(string table) => table == "audit_logs" ? """
        , (SELECT m.id FROM public.memberships m WHERE m.tenant_id=audit_logs.tenant_id AND m.user_id=audit_logs.actor_id
           ORDER BY m.created_at, m.id LIMIT 1) AS actor_membership_id
        """ : string.Empty;

    private static string Quote(string identifier) => '"' + identifier.Replace(new string('"', 1), new string('"', 2), StringComparison.Ordinal) + '"';
    private sealed record TableDigest(string File, int Rows, string Sha256, string[] Columns);
    private sealed record RelationalExportLink(string Source, string[] SourceColumns, string Target, string[] TargetColumns);
}
