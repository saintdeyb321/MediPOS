using MediPOS.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace MediPOS.Infrastructure.Modules.IdentityAccess.Persistence.Migrations;

[DbContext(typeof(MediPosDbContext))]
[Migration("20261227090000_GuardWeeklyScheduleConflicts")]
public sealed class GuardWeeklyScheduleConflicts : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        DO $role$
        BEGIN
            IF NOT EXISTS (SELECT FROM pg_catalog.pg_roles WHERE rolname = 'medipos_schedule_guard') THEN
                CREATE ROLE medipos_schedule_guard NOLOGIN NOSUPERUSER NOBYPASSRLS NOCREATEDB NOCREATEROLE NOINHERIT;
            ELSIF EXISTS (SELECT FROM pg_catalog.pg_roles WHERE rolname = 'medipos_schedule_guard'
                AND (rolcanlogin OR rolsuper OR rolbypassrls OR rolcreatedb OR rolcreaterole OR rolinherit))
                OR EXISTS (SELECT FROM pg_catalog.pg_auth_members WHERE
                    roleid = 'medipos_schedule_guard'::regrole OR member = 'medipos_schedule_guard'::regrole) THEN
                RAISE EXCEPTION 'Unexpected weekly schedule guard privileges';
            END IF;
        END $role$;
        GRANT USAGE ON SCHEMA public TO medipos_schedule_guard;
        GRANT SELECT (id, tenant_id, user_id, role, is_active) ON public.memberships TO medipos_schedule_guard;
        GRANT SELECT (tenant_id, membership_id, day_of_week, start_time, end_time) ON public.work_schedules TO medipos_schedule_guard;
        GRANT SELECT (tenant_id, issuer_id, email, status, windows, expires_at) ON public.gmail_employee_designations TO medipos_schedule_guard;
        -- The existing Gmail SELECT policies also resolve the claimant's subject and email.
        GRANT SELECT (id, google_email_verified, google_subject, email) ON public.users TO medipos_schedule_guard;
        CREATE POLICY schedule_guard_memberships ON public.memberships FOR SELECT TO medipos_schedule_guard
            USING (is_active OR tenant_id = nullif(current_setting('medipos.tenant_id', true), '')::uuid);
        CREATE POLICY schedule_guard_windows ON public.work_schedules FOR SELECT TO medipos_schedule_guard USING (true);
        CREATE POLICY schedule_guard_pending ON public.gmail_employee_designations FOR SELECT TO medipos_schedule_guard USING (status = 'pending');

        CREATE FUNCTION public.medipos_weekly_schedule_conflict(actor uuid, target_member uuid, pending_email text,
            requested jsonb, checked_at timestamptz)
        RETURNS boolean LANGUAGE plpgsql VOLATILE SECURITY DEFINER
        SET search_path = pg_catalog, pg_temp
        AS $guard$
        DECLARE
            tenant uuid := nullif(current_setting('medipos.tenant_id', true), '')::uuid;
            worker uuid;
            is_owner boolean;
        BEGIN
            IF tenant IS NULL OR actor IS NULL OR (target_member IS NULL) = (pending_email IS NULL)
                OR jsonb_typeof(requested) <> 'array' OR checked_at IS NULL THEN
                RAISE EXCEPTION 'Invalid schedule check' USING ERRCODE = '42501';
            END IF;
            SELECT EXISTS (SELECT 1 FROM public.memberships m WHERE m.tenant_id = tenant
                AND m.user_id = actor AND m.role = 'owner' AND m.is_active) INTO is_owner;

            IF target_member IS NULL THEN
                IF NOT is_owner OR pending_email <> lower(pending_email) OR pending_email NOT LIKE '%@gmail.com' THEN
                    RAISE EXCEPTION 'Unapproved schedule check' USING ERRCODE = '42501';
                END IF;
                -- Unverified text is only a key for this Owner's pending designations.
                PERFORM pg_advisory_xact_lock(hashtextextended('schedule/pending/' || actor::text || '/' || pending_email, 0));
            ELSE
                -- The application authorizes the writer (Owner or verified claimant). The guard
                -- accepts a membership of the selected tenant, never a caller-provided worker identity.
                SELECT m.user_id INTO worker FROM public.memberships m
                WHERE m.tenant_id = tenant AND m.id = target_member AND m.role IN ('cashier', 'pharmacist');
                IF worker IS NULL THEN
                    RAISE EXCEPTION 'Unapproved schedule check' USING ERRCODE = '42501';
                END IF;
                PERFORM pg_advisory_xact_lock(hashtextextended('schedule/worker/' || worker::text, 0));
                IF NOT EXISTS (SELECT FROM public.users u WHERE u.id = worker AND u.google_email_verified) THEN
                    RETURN false;
                END IF;
            END IF;

            RETURN EXISTS (
                WITH existing(day_number, start_time, end_time) AS (
                    SELECT array_position(ARRAY['sun','mon','tue','wed','thu','fri','sat'], s.day_of_week::text) - 1,
                        s.start_time, s.end_time
                    FROM public.work_schedules s
                    JOIN public.memberships m ON m.tenant_id = s.tenant_id AND m.id = s.membership_id
                    WHERE m.user_id = worker AND m.is_active AND m.role IN ('cashier', 'pharmacist') AND m.id <> target_member
                    UNION ALL
                    SELECT w."DayOfWeek", w."StartTime", w."EndTime"
                    FROM public.gmail_employee_designations d
                    JOIN public.memberships issuer ON issuer.tenant_id = d.tenant_id AND issuer.id = d.issuer_id
                    CROSS JOIN LATERAL jsonb_to_recordset(d.windows::jsonb) AS w("DayOfWeek" int, "StartTime" time, "EndTime" time)
                    WHERE d.email = pending_email AND d.status = 'pending' AND d.tenant_id <> tenant
                        AND (d.expires_at IS NULL OR d.expires_at > checked_at)
                        AND issuer.user_id = actor AND issuer.role = 'owner' AND issuer.is_active
                ),
                occupied AS (
                    SELECT day_number * 86400 + extract(epoch FROM start_time) AS starts,
                        day_number * 86400 + extract(epoch FROM end_time) + CASE WHEN end_time < start_time THEN 86400 ELSE 0 END AS ends
                    FROM existing
                ),
                proposed AS (
                    SELECT w."DayOfWeek" * 86400 + extract(epoch FROM w."StartTime") AS starts,
                        w."DayOfWeek" * 86400 + extract(epoch FROM w."EndTime")
                            + CASE WHEN w."EndTime" < w."StartTime" THEN 86400 ELSE 0 END AS ends
                    FROM jsonb_to_recordset(requested) AS w("DayOfWeek" int, "StartTime" time, "EndTime" time)
                )
                SELECT 1 FROM occupied o CROSS JOIN proposed p CROSS JOIN (VALUES (-604800), (0), (604800)) AS week(delta)
                WHERE p.starts < o.ends + week.delta AND o.starts + week.delta < p.ends
            );
        END $guard$;
        REVOKE ALL ON FUNCTION public.medipos_weekly_schedule_conflict(uuid, uuid, text, jsonb, timestamptz) FROM PUBLIC;
        ALTER FUNCTION public.medipos_weekly_schedule_conflict(uuid, uuid, text, jsonb, timestamptz) OWNER TO medipos_schedule_guard;
        DO $grant$
        BEGIN
            IF EXISTS (SELECT FROM pg_catalog.pg_roles WHERE rolname = 'medipos_runtime') THEN
                GRANT EXECUTE ON FUNCTION public.medipos_weekly_schedule_conflict(uuid, uuid, text, jsonb, timestamptz) TO medipos_runtime;
            END IF;
        END $grant$;
        """);

    protected override void Down(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        DROP FUNCTION public.medipos_weekly_schedule_conflict(uuid, uuid, text, jsonb, timestamptz);
        DROP POLICY schedule_guard_pending ON public.gmail_employee_designations;
        DROP POLICY schedule_guard_windows ON public.work_schedules;
        DROP POLICY schedule_guard_memberships ON public.memberships;
        REVOKE SELECT (id, google_email_verified, google_subject, email) ON public.users FROM medipos_schedule_guard;
        REVOKE SELECT (tenant_id, issuer_id, email, status, windows, expires_at) ON public.gmail_employee_designations FROM medipos_schedule_guard;
        REVOKE SELECT (tenant_id, membership_id, day_of_week, start_time, end_time) ON public.work_schedules FROM medipos_schedule_guard;
        REVOKE SELECT (id, tenant_id, user_id, role, is_active) ON public.memberships FROM medipos_schedule_guard;
        REVOKE USAGE ON SCHEMA public FROM medipos_schedule_guard;
        """);
}
