using MediPOS.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace MediPOS.Infrastructure.Modules.IdentityAccess.Persistence.Migrations;

// SQL-owned table. The store uses typed, parameterized projections, outside the tracked EF model.
[DbContext(typeof(MediPosDbContext))]
[Migration("20261129050000_AddGmailEmployeeDesignations")]
public sealed class AddGmailEmployeeDesignations : Migration
{
    private const string Tenant = "NULLIF(current_setting('medipos.tenant_id', true), '')::uuid";
    private const string Actor = "NULLIF(current_setting('medipos.employee_designation_actor', true), '')::uuid";
    private const string Subject = "NULLIF(current_setting('medipos.employee_designation_subject', true), '')";
    private const string Owner = $"""
        tenant_id = {Tenant} AND {Subject} IS NULL AND EXISTS
        (SELECT 1 FROM public.memberships m WHERE m.tenant_id = gmail_employee_designations.tenant_id
            AND m.user_id = {Actor} AND m.role = 'owner' AND m.is_active)
        """;
    private const string Claimant = $"""
        EXISTS (SELECT 1 FROM public.users u WHERE u.id = {Actor} AND u.google_subject = {Subject}
            AND u.google_email_verified AND lower(u.email) = gmail_employee_designations.email)
        """;

    protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql($"""
        CREATE TABLE public.gmail_employee_designations (
            id uuid PRIMARY KEY,
            tenant_id uuid NOT NULL REFERENCES public.tenants (tenant_id),
            issuer_id uuid NOT NULL,
            intention_id uuid NOT NULL,
            email varchar(320) NOT NULL CHECK (email = lower(email) AND email LIKE '%@gmail.com'),
            role varchar(16) NOT NULL CHECK (role IN ('cashier', 'pharmacist')),
            branches uuid[] NOT NULL CHECK (cardinality(branches) BETWEEN 1 AND 5),
            windows text NOT NULL CHECK (octet_length(windows) BETWEEN 2 AND 16000),
            status varchar(16) NOT NULL DEFAULT 'pending',
            created_at timestamptz NOT NULL,
            expires_at timestamptz NOT NULL CHECK (expires_at > created_at),
            completed_at timestamptz,
            membership_id uuid,
            FOREIGN KEY (tenant_id, issuer_id) REFERENCES public.memberships (tenant_id, id),
            FOREIGN KEY (tenant_id, membership_id) REFERENCES public.memberships (tenant_id, id),
            UNIQUE (tenant_id, issuer_id, intention_id),
            CHECK (CASE status
                WHEN 'pending' THEN membership_id IS NULL AND completed_at IS NULL
                WHEN 'revoked' THEN membership_id IS NULL AND completed_at IS NOT NULL AND completed_at >= created_at
                WHEN 'claimed' THEN membership_id IS NOT NULL AND completed_at IS NOT NULL
                    AND completed_at >= created_at AND completed_at < expires_at
                ELSE false END)
        );
        CREATE INDEX ix_gmail_designations_tenant ON public.gmail_employee_designations (tenant_id, created_at DESC, id DESC);
        CREATE UNIQUE INDEX ux_gmail_designations_pending_email ON public.gmail_employee_designations (email, tenant_id) WHERE status = 'pending';
        ALTER TABLE public.gmail_employee_designations ENABLE ROW LEVEL SECURITY;
        ALTER TABLE public.gmail_employee_designations FORCE ROW LEVEL SECURITY;
        CREATE POLICY gmail_designation_owner_read ON public.gmail_employee_designations FOR SELECT USING ({Owner});
        CREATE POLICY gmail_designation_claimant_read ON public.gmail_employee_designations FOR SELECT
            USING (({Tenant} IS NULL OR tenant_id = {Tenant}) AND {Claimant} AND
                (status = 'pending' OR (tenant_id = {Tenant} AND status = 'claimed' AND EXISTS
                    (SELECT 1 FROM public.memberships m WHERE m.tenant_id = gmail_employee_designations.tenant_id
                        AND m.id = membership_id AND m.user_id = {Actor} AND m.is_active))));
        CREATE POLICY gmail_designation_owner_issue ON public.gmail_employee_designations FOR INSERT
            WITH CHECK ({Owner} AND status = 'pending' AND EXISTS
                (SELECT 1 FROM public.memberships m WHERE m.tenant_id = gmail_employee_designations.tenant_id
                    AND m.id = issuer_id AND m.user_id = {Actor} AND m.role = 'owner' AND m.is_active));
        CREATE POLICY gmail_designation_owner_revoke ON public.gmail_employee_designations FOR UPDATE
            USING ({Owner} AND status = 'pending') WITH CHECK ({Owner} AND status = 'revoked');
        CREATE POLICY gmail_designation_redeem ON public.gmail_employee_designations FOR UPDATE
            USING (tenant_id = {Tenant} AND status = 'pending' AND {Claimant})
            WITH CHECK (tenant_id = {Tenant} AND status = 'claimed' AND {Claimant} AND EXISTS
                (SELECT 1 FROM public.memberships m WHERE m.tenant_id = gmail_employee_designations.tenant_id
                    AND m.id = membership_id AND m.user_id = {Actor} AND m.role = gmail_employee_designations.role AND m.is_active)
                AND EXISTS (SELECT 1 FROM public.memberships m WHERE m.tenant_id = gmail_employee_designations.tenant_id
                    AND m.id = issuer_id AND m.role = 'owner' AND m.is_active));
        """);

    protected override void Down(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        SET LOCAL row_security = off;
        DO $gmail_designations$
        BEGIN
            IF EXISTS (SELECT 1 FROM public.gmail_employee_designations) THEN
                RAISE EXCEPTION 'Employee designation history exists; automatic downgrade is forbidden';
            END IF;
        END;
        $gmail_designations$;
        DROP TABLE public.gmail_employee_designations;
        """);
}
