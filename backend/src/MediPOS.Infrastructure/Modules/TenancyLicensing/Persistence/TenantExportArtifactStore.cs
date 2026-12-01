using MediPOS.Application.Errors;
using MediPOS.Application.Modules.TenancyLicensing;
using MediPOS.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace MediPOS.Infrastructure.Modules.TenancyLicensing.Persistence;

internal sealed class TenantExportArtifactStore(MediPosDbContext db) : ITenantExportArtifactStore
{
    public async Task SaveAsync(TenantExportKey key, TenantExportArtifact artifact, DateTimeOffset now, CancellationToken token)
    {
        db.SelectTenant(key.TenantId);
        if (db.Database.CurrentTransaction is null || db.RecoverableWriteKind != TenantCommercialExport.ReceiptKind)
            throw new InvalidOperationException("Export custody requires its receipt transaction.");
        // Serialize slot allocation for this tenant without widening the receipt lock or RLS scope.
        await db.Database.ExecuteSqlInterpolatedAsync(
            $"SELECT pg_advisory_xact_lock(hashtextextended({'t' + key.TenantId.ToString("D")}, 391812))", token).ConfigureAwait(false);
        var inserted = await db.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO public.tenant_export_artifacts(tenant_id, slot, branch_id, actor_id, request_id, expires_at, protected_content)
            SELECT {key.TenantId}, slots.n, {key.BranchId}, {key.ActorId}, {key.RequestId}, {artifact.ExpiresAt}, {artifact.ProtectedContent}
            FROM generate_series(1, 8) slots(n)
            LEFT JOIN public.tenant_export_artifacts a ON a.tenant_id={key.TenantId} AND a.slot=slots.n
            WHERE a.slot IS NULL OR a.expires_at<=LEAST({now}, statement_timestamp())
            ORDER BY slots.n LIMIT 1
            ON CONFLICT (tenant_id, slot) DO UPDATE SET branch_id=EXCLUDED.branch_id, actor_id=EXCLUDED.actor_id,
                request_id=EXCLUDED.request_id, expires_at=EXCLUDED.expires_at, protected_content=EXCLUDED.protected_content
            """, token).ConfigureAwait(false);
        if (inserted != 1)
            throw new ApplicationErrorException(new("export.capacity", ErrorCategory.Conflict, "All export slots are in use."));
    }

    public Task<TenantExportArtifact?> ReadAsync(TenantExportKey key, DateTimeOffset now, CancellationToken token)
    {
        db.SelectTenant(key.TenantId);
        return db.Database.SqlQuery<TenantExportArtifact>($"""
            SELECT expires_at AS "ExpiresAt", protected_content AS "ProtectedContent"
            FROM public.tenant_export_artifacts WHERE tenant_id={key.TenantId} AND branch_id={key.BranchId}
                AND actor_id={key.ActorId} AND request_id={key.RequestId} AND expires_at>{now}
            """).SingleOrDefaultAsync(token);
    }
}
