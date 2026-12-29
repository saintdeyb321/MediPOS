using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MediPOS.Infrastructure.Persistence.Migrations;

/// <inheritdoc />
public partial class AddTransferReceiptDiscrepancies : Migration
{
    private static readonly string[] DiscrepancySessionColumns = ["tenant_id", "destination_branch_id", "discrepancy_cash_session_id"];
    private static readonly string[] SessionKeyColumns = ["tenant_id", "branch_id", "id"];

    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropCheckConstraint(
            name: "ck_transfer_events_reason",
            table: "transfer_events");

        migrationBuilder.DropCheckConstraint(
            name: "ck_audit_logs_codes",
            table: "audit_logs");

        migrationBuilder.AddColumn<Guid>(
            name: "discrepancy_actor_id",
            table: "cash_transfers",
            type: "uuid",
            nullable: true);

        migrationBuilder.AddColumn<DateTimeOffset>(
            name: "discrepancy_at",
            table: "cash_transfers",
            type: "timestamp with time zone",
            nullable: true);

        migrationBuilder.AddColumn<Guid>(
            name: "discrepancy_cash_session_id",
            table: "cash_transfers",
            type: "uuid",
            nullable: true);

        migrationBuilder.AddColumn<decimal>(
            name: "discrepancy_count",
            table: "cash_transfers",
            type: "numeric(18,4)",
            precision: 18,
            scale: 4,
            nullable: true);

        migrationBuilder.AddColumn<decimal>(
            name: "settled_amount",
            table: "cash_transfers",
            type: "numeric(18,4)",
            precision: 18,
            scale: 4,
            nullable: true);

        migrationBuilder.AddCheckConstraint(
            name: "ck_transfer_events_reason",
            table: "transfer_events",
            sql: "(event_type IN ('cancelled','received') AND reason IS NOT NULL AND reason ~ '[^[:space:]]' AND reason = btrim(reason) AND length(reason) <= 512) OR (event_type <> 'cancelled' AND reason IS NULL)");

        migrationBuilder.CreateIndex(
            name: "IX_cash_transfers_tenant_id_destination_branch_id_discrepancy_~",
            table: "cash_transfers",
            columns: DiscrepancySessionColumns);

        migrationBuilder.AddCheckConstraint(
            name: "ck_cash_transfers_discrepancy",
            table: "cash_transfers",
            sql: "(num_nonnulls(discrepancy_count, discrepancy_at, discrepancy_actor_id, discrepancy_cash_session_id) = 0) OR\n(num_nonnulls(discrepancy_count, discrepancy_at, discrepancy_actor_id, discrepancy_cash_session_id) = 4\n    AND discrepancy_count >= 0 AND discrepancy_count = round(discrepancy_count, 2) AND discrepancy_count <> amount\n    AND discrepancy_at >= dispatched_at AND (received_at IS NULL OR received_at >= discrepancy_at)\n    AND discrepancy_cash_session_id <> source_cash_session_id AND discrepancy_actor_id <> '00000000-0000-0000-0000-000000000000'::uuid)");

        migrationBuilder.AddCheckConstraint(
            name: "ck_cash_transfers_settlement",
            table: "cash_transfers",
            sql: "(settled_amount IS NOT NULL) = (status = 'received' AND discrepancy_count IS NOT NULL)\nAND (settled_amount IS NULL OR (settled_amount >= 0 AND settled_amount <= amount AND settled_amount = round(settled_amount, 2)))");

        migrationBuilder.AddCheckConstraint(
            name: "ck_audit_logs_codes",
            table: "audit_logs",
            sql: "(entity_type = 'electronic_series' AND action = 'cpe.series_configured') OR\n(entity_type = 'electronic_document' AND action IN ('cpe.requested','cpe.reviewed','cpe.delivery_changed')) OR\n(entity_type = 'supplier_ubl_import' AND action IN ('supplier_ubl.imported','supplier_ubl.reviewed','supplier_ubl.rejected','supplier_ubl.converted','supplier_ubl.file_rejected')) OR\n(entity_type = 'tenant' AND action IN ('tenant.created', 'tenant.purge_requested')) OR\n(entity_type = 'initial_owner_invitation' AND action IN ('initial_owner.invited', 'initial_owner.claimed', 'initial_owner.revoked')) OR\n(entity_type = 'license' AND action IN ('license.renewed', 'license.suspended', 'license.reactivated')) OR\n(entity_type = 'legal_entity' AND action IN ('legal_entity.created', 'legal_entity.corrected')) OR\n(entity_type = 'category' AND action = 'category.maintained') OR\n(entity_type = 'supplier' AND action = 'supplier.maintained') OR\n(entity_type = 'branch' AND action IN ('branch.created', 'branch.main_hub_changed', 'branch.maintained')) OR\n(entity_type = 'membership' AND action IN ('membership.created', 'membership.branches_replaced', 'membership.schedule_replaced', 'membership.deactivated', 'membership.worker_updated')) OR\n(entity_type = 'employee_invitation' AND action IN ('employee_invitation.created','employee_invitation.accepted','employee_invitation.approved','employee_invitation.revoked')) OR\n(entity_type = 'business_product' AND action IN ('business_product.data_corrected', 'business_product.created', 'business_product.price_changed', 'business_product.status_changed', 'business_product.units_changed')) OR\n(entity_type = 'purchase' AND action IN ('purchase.confirmed', 'purchase.payment_recorded', 'purchase.payment_reversed')) OR\n(entity_type = 'inventory_lot' AND action = 'inventory.adjusted') OR\n(entity_type = 'inventory_opening' AND action = 'inventory.opened') OR\n(entity_type = 'stock_intake' AND action IN ('stock_intake.received', 'stock_intake.distributed', 'stock_intake.expiration_revised')) OR\n(entity_type = 'import_job' AND action IN ('catalog.products_imported', 'catalog.product_import_interrupted')) OR\n(entity_type = 'cash_session' AND action IN ('cash_session.opened', 'cash_session.closed')) OR\n(entity_type = 'sale' AND action IN ('sale.confirmed', 'sale.voided')) OR\n(entity_type = 'transfer' AND action IN ('transfer.requested', 'transfer.approved', 'transfer.dispatched', 'transfer.received', 'transfer.cancelled')) OR\n(entity_type = 'cash_transfer' AND action IN ('cash_transfer.dispatched', 'cash_transfer.received', 'cash_transfer.discrepancy_recorded')) OR\n(entity_type = 'tenant_commission_settings' AND action = 'commissions.settings_changed') OR\n(entity_type = 'commission_rule' AND action IN ('commission_rule.created', 'commission_rule.deactivated')) OR\n(entity_type = 'branch_stock_threshold' AND action = 'stock_threshold.changed') OR\n(entity_type = 'sync_device' AND action IN ('sync_device.registered', 'sync_device.revoked')) OR\n(entity_type = 'offline_sale_conflict' AND action = 'offline_sale_conflict.resolved')");

        migrationBuilder.AddForeignKey(
            name: "FK_cash_transfers_cash_sessions_tenant_id_destination_branch_~1",
            table: "cash_transfers",
            columns: DiscrepancySessionColumns,
            principalTable: "cash_sessions",
            principalColumns: SessionKeyColumns,
            onDelete: ReferentialAction.Restrict);
        migrationBuilder.Sql("""
            CREATE OR REPLACE FUNCTION public.guard_cash_transfer_history() RETURNS trigger LANGUAGE plpgsql AS $history$
            BEGIN
                IF TG_OP = 'INSERT' AND NEW.status = 'in_transit' AND NEW.discrepancy_count IS NULL THEN
                    RETURN NEW;
                ELSIF TG_OP = 'UPDATE' AND OLD.status = 'in_transit' THEN
                    IF NEW.status = 'in_transit' AND OLD.discrepancy_count IS NULL AND NEW.discrepancy_count IS NOT NULL
                        AND (to_jsonb(OLD) - ARRAY['discrepancy_count','discrepancy_at','discrepancy_actor_id','discrepancy_cash_session_id'])
                          = (to_jsonb(NEW) - ARRAY['discrepancy_count','discrepancy_at','discrepancy_actor_id','discrepancy_cash_session_id']) THEN
                        RETURN NEW;
                    ELSIF NEW.status = 'received'
                        AND (to_jsonb(OLD) - ARRAY['status','destination_cash_session_id','received_at','received_by_actor_id','settled_amount'])
                          = (to_jsonb(NEW) - ARRAY['status','destination_cash_session_id','received_at','received_by_actor_id','settled_amount']) THEN
                        RETURN NEW;
                    END IF;
                END IF;
                RAISE EXCEPTION 'Cash transfer history permits one discrepancy and one receipt.'
                    USING ERRCODE = '23514', CONSTRAINT = 'ck_cash_transfer_history';
            END
            $history$;
            """);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("""
            DO $transfer_rollback$
            BEGIN
                IF EXISTS (SELECT 1 FROM public.cash_transfers WHERE discrepancy_count IS NOT NULL)
                    OR EXISTS (SELECT 1 FROM public.transfer_events WHERE event_type = 'received' AND reason IS NOT NULL)
                    OR EXISTS (
                        SELECT 1 FROM public.transfer_events dispatched
                        WHERE dispatched.event_type = 'dispatched' AND NOT EXISTS (
                            SELECT 1 FROM public.transfer_events requested
                            WHERE requested.tenant_id = dispatched.tenant_id
                                AND requested.transfer_id = dispatched.transfer_id AND requested.event_type = 'requested'
                        )
                    )
                THEN RAISE EXCEPTION 'Transfer history requires this schema. Preserve recorded operations.';
                END IF;
            END
            $transfer_rollback$;
            """);

        migrationBuilder.Sql("""
            CREATE OR REPLACE FUNCTION public.guard_cash_transfer_history() RETURNS trigger LANGUAGE plpgsql AS $$
            BEGIN
                IF TG_OP = 'DELETE' THEN
                    RAISE EXCEPTION 'Cash transfer history cannot be deleted.'
                        USING ERRCODE = '23514', CONSTRAINT = 'ck_cash_transfer_history';
                ELSIF TG_OP = 'INSERT' THEN
                    IF NEW.status <> 'in_transit' THEN
                        RAISE EXCEPTION 'Cash transfers start in transit.'
                            USING ERRCODE = '23514', CONSTRAINT = 'ck_cash_transfer_history';
                    END IF;
                ELSIF OLD.status <> 'in_transit' OR NEW.status <> 'received'
                    OR (to_jsonb(OLD) - ARRAY['status','destination_cash_session_id','received_at','received_by_actor_id'])
                        <> (to_jsonb(NEW) - ARRAY['status','destination_cash_session_id','received_at','received_by_actor_id']) THEN
                    RAISE EXCEPTION 'Only one immutable cash transfer receipt is permitted.'
                        USING ERRCODE = '23514', CONSTRAINT = 'ck_cash_transfer_history';
                END IF;
                RETURN NEW;
            END $$;
            """);

        migrationBuilder.DropForeignKey(
            name: "FK_cash_transfers_cash_sessions_tenant_id_destination_branch_~1",
            table: "cash_transfers");

        migrationBuilder.DropCheckConstraint(
            name: "ck_transfer_events_reason",
            table: "transfer_events");

        migrationBuilder.DropIndex(
            name: "IX_cash_transfers_tenant_id_destination_branch_id_discrepancy_~",
            table: "cash_transfers");

        migrationBuilder.DropCheckConstraint(
            name: "ck_cash_transfers_discrepancy",
            table: "cash_transfers");

        migrationBuilder.DropCheckConstraint(
            name: "ck_cash_transfers_settlement",
            table: "cash_transfers");

        migrationBuilder.DropCheckConstraint(
            name: "ck_audit_logs_codes",
            table: "audit_logs");

        migrationBuilder.DropColumn(
            name: "discrepancy_actor_id",
            table: "cash_transfers");

        migrationBuilder.DropColumn(
            name: "discrepancy_at",
            table: "cash_transfers");

        migrationBuilder.DropColumn(
            name: "discrepancy_cash_session_id",
            table: "cash_transfers");

        migrationBuilder.DropColumn(
            name: "discrepancy_count",
            table: "cash_transfers");

        migrationBuilder.DropColumn(
            name: "settled_amount",
            table: "cash_transfers");

        migrationBuilder.AddCheckConstraint(
            name: "ck_transfer_events_reason",
            table: "transfer_events",
            sql: "(event_type = 'cancelled' AND reason IS NOT NULL AND reason ~ '[^[:space:]]' AND reason = btrim(reason) AND length(reason) <= 512) OR (event_type <> 'cancelled' AND reason IS NULL)");

        migrationBuilder.AddCheckConstraint(
            name: "ck_audit_logs_codes",
            table: "audit_logs",
            sql: "(entity_type = 'electronic_series' AND action = 'cpe.series_configured') OR\n(entity_type = 'electronic_document' AND action IN ('cpe.requested','cpe.reviewed','cpe.delivery_changed')) OR\n(entity_type = 'supplier_ubl_import' AND action IN ('supplier_ubl.imported','supplier_ubl.reviewed','supplier_ubl.rejected','supplier_ubl.converted','supplier_ubl.file_rejected')) OR\n(entity_type = 'tenant' AND action IN ('tenant.created', 'tenant.purge_requested')) OR\n(entity_type = 'initial_owner_invitation' AND action IN ('initial_owner.invited', 'initial_owner.claimed', 'initial_owner.revoked')) OR\n(entity_type = 'license' AND action IN ('license.renewed', 'license.suspended', 'license.reactivated')) OR\n(entity_type = 'legal_entity' AND action IN ('legal_entity.created', 'legal_entity.corrected')) OR\n(entity_type = 'category' AND action = 'category.maintained') OR\n(entity_type = 'supplier' AND action = 'supplier.maintained') OR\n(entity_type = 'branch' AND action IN ('branch.created', 'branch.main_hub_changed', 'branch.maintained')) OR\n(entity_type = 'membership' AND action IN ('membership.created', 'membership.branches_replaced', 'membership.schedule_replaced', 'membership.deactivated', 'membership.worker_updated')) OR\n(entity_type = 'employee_invitation' AND action IN ('employee_invitation.created','employee_invitation.accepted','employee_invitation.approved','employee_invitation.revoked')) OR\n(entity_type = 'business_product' AND action IN ('business_product.data_corrected', 'business_product.created', 'business_product.price_changed', 'business_product.status_changed', 'business_product.units_changed')) OR\n(entity_type = 'purchase' AND action IN ('purchase.confirmed', 'purchase.payment_recorded', 'purchase.payment_reversed')) OR\n(entity_type = 'inventory_lot' AND action = 'inventory.adjusted') OR\n(entity_type = 'inventory_opening' AND action = 'inventory.opened') OR\n(entity_type = 'stock_intake' AND action IN ('stock_intake.received', 'stock_intake.distributed', 'stock_intake.expiration_revised')) OR\n(entity_type = 'import_job' AND action IN ('catalog.products_imported', 'catalog.product_import_interrupted')) OR\n(entity_type = 'cash_session' AND action IN ('cash_session.opened', 'cash_session.closed')) OR\n(entity_type = 'sale' AND action IN ('sale.confirmed', 'sale.voided')) OR\n(entity_type = 'transfer' AND action IN ('transfer.requested', 'transfer.approved', 'transfer.dispatched', 'transfer.received', 'transfer.cancelled')) OR\n(entity_type = 'cash_transfer' AND action IN ('cash_transfer.dispatched', 'cash_transfer.received')) OR\n(entity_type = 'tenant_commission_settings' AND action = 'commissions.settings_changed') OR\n(entity_type = 'commission_rule' AND action IN ('commission_rule.created', 'commission_rule.deactivated')) OR\n(entity_type = 'branch_stock_threshold' AND action = 'stock_threshold.changed') OR\n(entity_type = 'sync_device' AND action IN ('sync_device.registered', 'sync_device.revoked')) OR\n(entity_type = 'offline_sale_conflict' AND action = 'offline_sale_conflict.resolved')");
    }
}
