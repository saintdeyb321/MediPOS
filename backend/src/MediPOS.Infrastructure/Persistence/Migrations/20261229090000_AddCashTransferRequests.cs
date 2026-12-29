using MediPOS.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace MediPOS.Infrastructure.Persistence.Migrations;

[DbContext(typeof(MediPosDbContext))]
[Migration("20261229090000_AddCashTransferRequests")]
public sealed class AddCashTransferRequests : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        CREATE TABLE public.cash_transfer_requests (
            id uuid PRIMARY KEY,
            tenant_id uuid NOT NULL,
            source_branch_id uuid NOT NULL,
            destination_branch_id uuid NOT NULL,
            amount numeric(18,2) NOT NULL CHECK (amount > 0),
            requested_at timestamptz NOT NULL,
            requested_by uuid NOT NULL,
            status varchar(12) NOT NULL DEFAULT 'requested',
            decided_at timestamptz,
            decided_by uuid,
            rejection_reason varchar(512),
            transfer_id uuid UNIQUE REFERENCES public.cash_transfers(id) ON DELETE RESTRICT,
            FOREIGN KEY (tenant_id, source_branch_id) REFERENCES public.branches(tenant_id,id) ON DELETE RESTRICT,
            FOREIGN KEY (tenant_id, destination_branch_id) REFERENCES public.branches(tenant_id,id) ON DELETE RESTRICT,
            CHECK (source_branch_id <> destination_branch_id),
            CHECK (
                (status = 'requested' AND decided_at IS NULL AND decided_by IS NULL AND rejection_reason IS NULL AND transfer_id IS NULL) OR
                (status = 'approved' AND decided_at IS NOT NULL AND decided_at >= requested_at AND decided_by IS NOT NULL AND rejection_reason IS NULL) OR
                (status = 'rejected' AND decided_at IS NOT NULL AND decided_at >= requested_at AND decided_by IS NOT NULL
                    AND rejection_reason IS NOT NULL AND rejection_reason ~ '[^[:space:]]' AND transfer_id IS NULL)
            )
        );
        CREATE INDEX cash_transfer_requests_source ON public.cash_transfer_requests(tenant_id,source_branch_id,requested_at DESC);
        CREATE INDEX cash_transfer_requests_destination ON public.cash_transfer_requests(tenant_id,destination_branch_id,requested_at DESC);
        ALTER TABLE public.cash_transfer_requests ENABLE ROW LEVEL SECURITY;
        ALTER TABLE public.cash_transfer_requests FORCE ROW LEVEL SECURITY;
        CREATE POLICY cash_transfer_requests_tenant ON public.cash_transfer_requests
            USING (tenant_id = NULLIF(current_setting('medipos.tenant_id',true),'')::uuid)
            WITH CHECK (tenant_id = NULLIF(current_setting('medipos.tenant_id',true),'')::uuid);
        CREATE FUNCTION public.guard_cash_transfer_request() RETURNS trigger LANGUAGE plpgsql AS $history$
        BEGIN
          IF TG_OP='INSERT' THEN
            IF NEW.status='requested' THEN RETURN NEW; END IF;
          ELSIF TG_OP='UPDATE' THEN
            IF OLD.status='requested' AND NEW.status IN ('approved','rejected')
                AND (to_jsonb(OLD) - ARRAY['status','decided_at','decided_by','rejection_reason']) =
                    (to_jsonb(NEW) - ARRAY['status','decided_at','decided_by','rejection_reason']) THEN RETURN NEW;
            ELSIF OLD.status='approved' AND OLD.transfer_id IS NULL AND NEW.transfer_id IS NOT NULL
                AND (to_jsonb(OLD) - 'transfer_id') = (to_jsonb(NEW) - 'transfer_id')
                AND EXISTS (SELECT 1 FROM public.cash_transfers t WHERE t.id=NEW.transfer_id
                    AND t.tenant_id=NEW.tenant_id AND t.source_branch_id=NEW.source_branch_id
                    AND t.destination_branch_id=NEW.destination_branch_id AND t.amount=NEW.amount
                    AND t.status='in_transit' AND t.dispatched_at>=NEW.decided_at) THEN RETURN NEW;
            END IF;
          END IF;
          RAISE EXCEPTION 'Cash transfer request history is immutable.' USING ERRCODE='23514', CONSTRAINT='ck_cash_transfer_request_history';
        END
        $history$;
        CREATE TRIGGER cash_transfer_request_history BEFORE INSERT OR UPDATE OR DELETE ON public.cash_transfer_requests
            FOR EACH ROW EXECUTE FUNCTION public.guard_cash_transfer_request();
        """);

    protected override void Down(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        DO $rollback$
        BEGIN
          SET LOCAL row_security = off;
          IF EXISTS (SELECT 1 FROM public.cash_transfer_requests)
          THEN RAISE EXCEPTION 'Recorded cash requests require this schema.'; END IF;
        END
        $rollback$;
        DROP TABLE public.cash_transfer_requests;
        DROP FUNCTION public.guard_cash_transfer_request();
        """);
}
