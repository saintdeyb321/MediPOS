using MediPOS.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace MediPOS.Infrastructure.Modules.IdentityAccess.Persistence.Migrations;

[DbContext(typeof(MediPosDbContext))]
[Migration("20261228090000_BindWorkerSchedulesToBranches")]
public sealed class BindWorkerSchedulesToBranches : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        SET LOCAL row_security = off;
        LOCK TABLE public.work_schedules, public.membership_branches, public.gmail_employee_designations IN SHARE ROW EXCLUSIVE MODE;
        DO $validate$
        BEGIN
            IF EXISTS (
                SELECT FROM public.work_schedules s
                JOIN public.memberships m ON (m.tenant_id, m.id) = (s.tenant_id, s.membership_id)
                WHERE m.role <> 'owner' AND 1 <> (
                    SELECT count(*) FROM public.membership_branches b
                    WHERE (b.tenant_id, b.membership_id) = (s.tenant_id, s.membership_id)))
            THEN
                RAISE EXCEPTION 'Worker schedules require explicit branch assignment before upgrade';
            END IF;
            IF EXISTS (
                SELECT FROM public.gmail_employee_designations d
                CROSS JOIN LATERAL jsonb_array_elements(d.windows::jsonb) w(value)
                WHERE d.status = 'pending' AND (d.expires_at IS NULL OR d.expires_at > CURRENT_TIMESTAMP)
                    AND cardinality(d.branches) <> 1 AND w.value ->> 'BranchId' IS NULL)
            THEN
                RAISE EXCEPTION 'Pending Gmail schedules require explicit branch assignment before upgrade';
            END IF;
        END $validate$;

        ALTER TABLE public.work_schedules ADD COLUMN branch_id uuid;
        UPDATE public.work_schedules s
        SET branch_id = b.branch_id
        FROM public.membership_branches b, public.memberships m
        WHERE (b.tenant_id, b.membership_id) = (s.tenant_id, s.membership_id)
            AND (m.tenant_id, m.id) = (s.tenant_id, s.membership_id) AND m.role <> 'owner';
        ALTER TABLE public.work_schedules
            ADD CONSTRAINT fk_work_schedules_membership_branch
            FOREIGN KEY (tenant_id, membership_id, branch_id)
            REFERENCES public.membership_branches (tenant_id, membership_id, branch_id)
            DEFERRABLE INITIALLY DEFERRED;
        CREATE FUNCTION public.medipos_require_worker_schedule_branch()
        RETURNS trigger LANGUAGE plpgsql SET search_path = pg_catalog, pg_temp AS $require$
        BEGIN
            IF NEW.branch_id IS NULL AND NOT EXISTS (
                SELECT FROM public.memberships m WHERE (m.tenant_id, m.id) = (NEW.tenant_id, NEW.membership_id)
                    AND m.role = 'owner')
            THEN
                RAISE EXCEPTION 'Worker schedule requires a branch'
                    USING ERRCODE = '23514', CONSTRAINT = 'ck_work_schedules_worker_branch';
            END IF;
            RETURN NEW;
        END $require$;
        CREATE TRIGGER work_schedules_require_worker_branch BEFORE INSERT OR UPDATE ON public.work_schedules
            FOR EACH ROW EXECUTE FUNCTION public.medipos_require_worker_schedule_branch();

        ALTER FUNCTION public.medipos_weekly_schedule_conflict(uuid, uuid, text, jsonb, timestamptz)
            RENAME TO medipos_match_weekly_schedule;
        DO $acl$
        DECLARE grantee name;
        BEGIN
            FOR grantee IN
                SELECT r.rolname FROM pg_proc p CROSS JOIN LATERAL aclexplode(p.proacl) a
                JOIN pg_roles r ON r.oid = a.grantee
                WHERE p.oid = 'public.medipos_match_weekly_schedule(uuid,uuid,text,jsonb,timestamptz)'::regprocedure
                    AND a.grantee <> p.proowner AND a.privilege_type = 'EXECUTE'
            LOOP
                EXECUTE format('REVOKE EXECUTE ON FUNCTION public.medipos_match_weekly_schedule(uuid,uuid,text,jsonb,timestamptz) FROM %I', grantee);
            END LOOP;
        END $acl$;
        REVOKE ALL ON FUNCTION public.medipos_match_weekly_schedule(uuid, uuid, text, jsonb, timestamptz) FROM PUBLIC;
        CREATE FUNCTION public.medipos_weekly_schedule_conflict(actor uuid, target_member uuid, pending_email text,
            requested jsonb, checked_at timestamptz)
        RETURNS boolean LANGUAGE plpgsql VOLATILE SECURITY DEFINER
        SET search_path = pg_catalog, pg_temp
        AS $authorize$
        DECLARE
            tenant uuid := nullif(current_setting('medipos.tenant_id', true), '')::uuid;
        BEGIN
            IF actor IS NULL OR tenant IS NULL OR (
                EXISTS (SELECT FROM public.memberships o WHERE o.tenant_id = tenant AND o.user_id = actor
                    AND o.role = 'owner' AND o.is_active)
                OR (target_member IS NOT NULL AND pending_email IS NULL AND
                    actor::text = current_setting('medipos.employee_designation_actor', true) AND EXISTS (
                        SELECT FROM public.memberships m JOIN public.users u ON u.id = m.user_id
                        WHERE m.id = target_member AND m.tenant_id = tenant AND m.user_id = actor AND m.is_active
                            AND u.google_email_verified AND u.google_subject = current_setting('medipos.employee_designation_subject', true)))
                ) IS NOT TRUE
            THEN
                RAISE EXCEPTION 'Unapproved schedule check' USING ERRCODE = '42501';
            END IF;
            RETURN public.medipos_match_weekly_schedule(actor, target_member, pending_email, requested, checked_at);
        END $authorize$;
        REVOKE ALL ON FUNCTION public.medipos_weekly_schedule_conflict(uuid, uuid, text, jsonb, timestamptz) FROM PUBLIC;
        ALTER FUNCTION public.medipos_weekly_schedule_conflict(uuid, uuid, text, jsonb, timestamptz) OWNER TO medipos_schedule_guard;

        GRANT SELECT (tenant_id, status, starts_at, expires_at) ON public.licenses TO medipos_schedule_guard;
        CREATE POLICY schedule_guard_active_licenses ON public.licenses FOR SELECT TO medipos_schedule_guard
            USING (status IN ('trial', 'active', 'grace'));
        CREATE FUNCTION public.medipos_owner_designation_schedule_conflict(actor uuid, employee_email text,
            requested jsonb, checked_at timestamptz)
        RETURNS boolean LANGUAGE plpgsql VOLATILE SECURITY DEFINER
        SET search_path = pg_catalog, pg_temp AS $guard$
        DECLARE
            tenant uuid := nullif(current_setting('medipos.tenant_id', true), '')::uuid;
            worker uuid;
        BEGIN
            IF actor IS NULL OR tenant IS NULL OR checked_at IS NULL OR jsonb_typeof(requested) IS DISTINCT FROM 'array'
                OR employee_email IS NULL OR employee_email <> lower(employee_email) OR employee_email NOT LIKE '%@gmail.com'
                OR actor::text IS DISTINCT FROM current_setting('medipos.employee_designation_actor', true)
                OR NOT EXISTS (
                    SELECT FROM public.memberships o JOIN public.licenses l ON l.tenant_id = o.tenant_id
                    WHERE o.tenant_id = tenant AND o.user_id = actor AND o.is_active AND o.role = 'owner'
                        AND l.status IN ('trial', 'active', 'grace') AND l.starts_at <= checked_at AND checked_at < l.expires_at)
            THEN
                RAISE EXCEPTION 'Unapproved designation schedule check' USING ERRCODE = '42501';
            END IF;
            SELECT (array_agg(u.id))[1] INTO worker FROM public.users u
            WHERE u.google_email_verified AND u.email = employee_email
            HAVING count(*) = 1;
            IF worker IS NULL OR NOT EXISTS (
                SELECT FROM public.memberships m
                JOIN public.memberships o ON o.tenant_id = m.tenant_id
                JOIN public.licenses l ON l.tenant_id = m.tenant_id
                WHERE m.tenant_id <> tenant AND m.user_id = worker AND m.is_active AND m.role IN ('cashier', 'pharmacist')
                    AND o.user_id = actor AND o.role = 'owner' AND o.is_active
                    AND l.status IN ('trial', 'active', 'grace') AND l.starts_at <= checked_at AND checked_at < l.expires_at)
            THEN RETURN false; END IF;
            PERFORM pg_advisory_xact_lock(hashtextextended('schedule/worker/' || worker::text, 0));
            RETURN EXISTS (
                WITH occupied AS (
                    SELECT
                        (array_position(ARRAY['sun','mon','tue','wed','thu','fri','sat'], s.day_of_week::text) - 1) * 86400 AS day_start,
                        extract(epoch FROM s.start_time) AS starts,
                        extract(epoch FROM s.end_time) + CASE WHEN s.end_time < s.start_time THEN 86400 ELSE 0 END AS ends
                    FROM public.work_schedules s
                    JOIN public.memberships m ON (m.tenant_id, m.id) = (s.tenant_id, s.membership_id)
                    JOIN public.memberships o ON o.tenant_id = m.tenant_id
                    JOIN public.licenses l ON l.tenant_id = m.tenant_id
                    WHERE m.tenant_id <> tenant AND m.user_id = worker AND m.is_active AND m.role IN ('cashier', 'pharmacist')
                        AND o.user_id = actor AND o.role = 'owner' AND o.is_active
                        AND l.status IN ('trial', 'active', 'grace') AND l.starts_at <= checked_at AND checked_at < l.expires_at
                        AND EXISTS (SELECT FROM public.users u WHERE u.id = worker AND u.google_email_verified AND u.email = employee_email)
                ),
                proposed AS (
                    SELECT w."DayOfWeek" * 86400 + extract(epoch FROM w."StartTime") AS starts,
                        w."DayOfWeek" * 86400 + extract(epoch FROM w."EndTime")
                            + CASE WHEN w."EndTime" < w."StartTime" THEN 86400 ELSE 0 END AS ends
                    FROM jsonb_to_recordset(requested) AS w("DayOfWeek" int, "StartTime" time, "EndTime" time)
                )
                SELECT FROM occupied o CROSS JOIN proposed p CROSS JOIN (VALUES (-604800), (0), (604800)) AS week(delta)
                WHERE p.starts < o.day_start + o.ends + week.delta AND o.day_start + o.starts + week.delta < p.ends
            );
        END $guard$;
        REVOKE ALL ON FUNCTION public.medipos_owner_designation_schedule_conflict(uuid, text, jsonb, timestamptz) FROM PUBLIC;
        ALTER FUNCTION public.medipos_owner_designation_schedule_conflict(uuid, text, jsonb, timestamptz) OWNER TO medipos_schedule_guard;
        DO $grant$
        BEGIN
            IF EXISTS (SELECT FROM pg_catalog.pg_roles WHERE rolname = 'medipos_runtime') THEN
                GRANT EXECUTE ON FUNCTION public.medipos_owner_designation_schedule_conflict(uuid, text, jsonb, timestamptz) TO medipos_runtime;
                GRANT EXECUTE ON FUNCTION public.medipos_weekly_schedule_conflict(uuid, uuid, text, jsonb, timestamptz) TO medipos_runtime;
            END IF;
        END $grant$;
        """);

    protected override void Down(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        SET LOCAL row_security = off;
        LOCK TABLE public.work_schedules, public.membership_branches, public.gmail_employee_designations IN SHARE ROW EXCLUSIVE MODE;
        DO $validate$
        BEGIN
            IF EXISTS (
                SELECT FROM public.work_schedules s WHERE s.branch_id IS NOT NULL AND 1 <> (
                    SELECT count(*) FROM public.membership_branches b
                    WHERE (b.tenant_id, b.membership_id) = (s.tenant_id, s.membership_id)))
                OR EXISTS (
                    SELECT FROM public.gmail_employee_designations d
                    CROSS JOIN LATERAL jsonb_array_elements(d.windows::jsonb) w(value)
                    WHERE d.status = 'pending' AND (d.expires_at IS NULL OR d.expires_at > CURRENT_TIMESTAMP)
                        AND cardinality(d.branches) <> 1 AND w.value ->> 'BranchId' IS NOT NULL)
            THEN
                RAISE EXCEPTION 'Rollback would discard active branch-specific schedules';
            END IF;
        END $validate$;
        DROP FUNCTION public.medipos_owner_designation_schedule_conflict(uuid, text, jsonb, timestamptz);
        DROP FUNCTION public.medipos_weekly_schedule_conflict(uuid, uuid, text, jsonb, timestamptz);
        ALTER FUNCTION public.medipos_match_weekly_schedule(uuid, uuid, text, jsonb, timestamptz)
            RENAME TO medipos_weekly_schedule_conflict;
        DO $grant$
        BEGIN
            IF EXISTS (SELECT FROM pg_catalog.pg_roles WHERE rolname = 'medipos_runtime') THEN
                GRANT EXECUTE ON FUNCTION public.medipos_weekly_schedule_conflict(uuid, uuid, text, jsonb, timestamptz) TO medipos_runtime;
            END IF;
        END $grant$;
        DROP POLICY schedule_guard_active_licenses ON public.licenses;
        REVOKE SELECT (tenant_id, status, starts_at, expires_at) ON public.licenses FROM medipos_schedule_guard;
        DROP TRIGGER work_schedules_require_worker_branch ON public.work_schedules;
        DROP FUNCTION public.medipos_require_worker_schedule_branch();
        ALTER TABLE public.work_schedules DROP COLUMN branch_id;
        """);
}
