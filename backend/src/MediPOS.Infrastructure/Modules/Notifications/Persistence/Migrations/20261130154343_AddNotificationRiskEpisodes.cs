using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MediPOS.Infrastructure.Modules.Notifications.Persistence.Migrations;

/// <inheritdoc />
public partial class AddNotificationRiskEpisodes : Migration
{
    private static readonly string[] ExpirationKey = ["tenant_id", "branch_id", "inventory_lot_id"];
    private static readonly string[] StockKey = ["tenant_id", "branch_id", "business_product_id"];
    private static readonly string[] LegacyExpirationKey = ["tenant_id", "inventory_lot_id", "type", "expiration_date"];

    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropIndex(
            name: "ux_notifications_expiration",
            table: "notifications");

        migrationBuilder.DropCheckConstraint(
            name: "ck_notifications_type",
            table: "notifications");

        migrationBuilder.AlterColumn<Guid>(
            name: "inventory_lot_id",
            table: "notifications",
            type: "uuid",
            nullable: true,
            oldClrType: typeof(Guid),
            oldType: "uuid");

        migrationBuilder.AlterColumn<DateOnly>(
            name: "expiration_date",
            table: "notifications",
            type: "date",
            nullable: true,
            oldClrType: typeof(DateOnly),
            oldType: "date");

        migrationBuilder.AddColumn<DateTimeOffset>(
            name: "resolved_at",
            table: "notifications",
            type: "timestamp with time zone",
            nullable: true);

        migrationBuilder.Sql("""
            CREATE FUNCTION public.protect_notification_episode() RETURNS trigger LANGUAGE plpgsql AS $$
            BEGIN
                IF TG_OP = 'INSERT' THEN
                    IF NEW.resolved_at IS NULL THEN RETURN NEW; END IF;
                ELSIF TG_OP = 'UPDATE' THEN
                    IF OLD.resolved_at IS NULL AND NEW.resolved_at IS NOT NULL
                        AND (to_jsonb(NEW) - 'resolved_at') = (to_jsonb(OLD) - 'resolved_at') THEN
                        RETURN NEW;
                    END IF;
                END IF;
                RAISE EXCEPTION 'Only the resolution of an active notification episode may be recorded.' USING ERRCODE = '42501';
            END $$;
            DROP TRIGGER notifications_append_only ON public.notifications;
            CREATE TRIGGER notifications_append_only BEFORE INSERT OR UPDATE OR DELETE ON public.notifications
                FOR EACH ROW EXECUTE FUNCTION public.protect_notification_episode();

            -- An older notice for a changed date is historical. Preserve its ID and reads.
            -- Fail closed if the migration role cannot see all tenants under FORCE RLS.
            SET LOCAL row_security = off;
            UPDATE public.notifications n
            SET resolved_at = GREATEST(transaction_timestamp(), n.created_at)
            WHERE NOT EXISTS (
                SELECT 1 FROM public.inventory_lots l
                WHERE l.tenant_id = n.tenant_id AND l.branch_id = n.branch_id
                    AND l.id = n.inventory_lot_id AND l.expiration_date = n.expiration_date
            );
            SET LOCAL row_security = on;

            DO $$ DECLARE runtime_role record; BEGIN
                FOR runtime_role IN SELECT oid, rolname FROM pg_roles
                    WHERE rolcanlogin AND NOT rolsuper AND NOT rolbypassrls
                        AND has_table_privilege(oid, 'public.notifications', 'SELECT')
                        AND has_table_privilege(oid, 'public.notifications', 'INSERT')
                        AND has_table_privilege(oid, 'public.inventory_lots', 'SELECT')
                        AND has_table_privilege(oid, 'public.inventory_lots', 'INSERT') LOOP
                    EXECUTE format('GRANT UPDATE (resolved_at) ON public.notifications TO %I', runtime_role.rolname);
                END LOOP;
            END $$;
            """);

        migrationBuilder.CreateIndex(
            name: "ux_notification_active_expiration",
            table: "notifications",
            columns: ExpirationKey,
            unique: true,
            filter: "resolved_at IS NULL AND type = 'lot_expiring_30d'");

        migrationBuilder.CreateIndex(
            name: "ux_notification_active_stock",
            table: "notifications",
            columns: StockKey,
            unique: true,
            filter: "resolved_at IS NULL AND type = 'branch_stock_critical'");

        migrationBuilder.AddCheckConstraint(
            name: "ck_notifications_resolution",
            table: "notifications",
            sql: "resolved_at IS NULL OR resolved_at >= created_at");

        migrationBuilder.AddCheckConstraint(
            name: "ck_notifications_type",
            table: "notifications",
            sql: "(type = 'lot_expiring_30d' AND inventory_lot_id IS NOT NULL AND expiration_date IS NOT NULL)\nOR (type = 'branch_stock_critical' AND inventory_lot_id IS NULL AND expiration_date IS NULL)");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("""
            LOCK TABLE public.notifications IN ACCESS EXCLUSIVE MODE;
            SET LOCAL row_security = off;
            DO $$ BEGIN
                IF EXISTS (SELECT 1 FROM public.notifications WHERE resolved_at IS NOT NULL OR type <> 'lot_expiring_30d') THEN
                    RAISE EXCEPTION 'Cannot remove notification episode history.';
                END IF;
            END $$;
            SET LOCAL row_security = on;
            DROP TRIGGER notifications_append_only ON public.notifications;
            DROP FUNCTION public.protect_notification_episode();
            CREATE TRIGGER notifications_append_only BEFORE UPDATE OR DELETE ON public.notifications
                FOR EACH ROW EXECUTE FUNCTION public.protect_notification_history();
            """);

        migrationBuilder.DropIndex(
            name: "ux_notification_active_expiration",
            table: "notifications");

        migrationBuilder.DropIndex(
            name: "ux_notification_active_stock",
            table: "notifications");

        migrationBuilder.DropCheckConstraint(
            name: "ck_notifications_resolution",
            table: "notifications");

        migrationBuilder.DropCheckConstraint(
            name: "ck_notifications_type",
            table: "notifications");

        migrationBuilder.DropColumn(
            name: "resolved_at",
            table: "notifications");

        migrationBuilder.AlterColumn<Guid>(
            name: "inventory_lot_id",
            table: "notifications",
            type: "uuid",
            nullable: false,
            defaultValue: new Guid("00000000-0000-0000-0000-000000000000"),
            oldClrType: typeof(Guid),
            oldType: "uuid",
            oldNullable: true);

        migrationBuilder.AlterColumn<DateOnly>(
            name: "expiration_date",
            table: "notifications",
            type: "date",
            nullable: false,
            defaultValue: new DateOnly(1, 1, 1),
            oldClrType: typeof(DateOnly),
            oldType: "date",
            oldNullable: true);

        migrationBuilder.CreateIndex(
            name: "ux_notifications_expiration",
            table: "notifications",
            columns: LegacyExpirationKey,
            unique: true);

        migrationBuilder.AddCheckConstraint(
            name: "ck_notifications_type",
            table: "notifications",
            sql: "type = 'lot_expiring_30d'");
    }
}
