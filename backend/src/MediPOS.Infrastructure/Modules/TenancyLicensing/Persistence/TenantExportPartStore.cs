using MediPOS.Application.Errors;
using MediPOS.Application.Modules.TenancyLicensing;
using MediPOS.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace MediPOS.Infrastructure.Modules.TenancyLicensing.Persistence;

internal sealed class TenantExportPartStore(MediPosDbContext db) : ITenantExportPartStore
{
    private static readonly ApplicationError Busy = new("export.capacity", ErrorCategory.Conflict, "A multipart export is still available or in progress.");

    public async Task ReserveAsync(Guid tenantId, CancellationToken token)
    {
        RequireReceipt(tenantId);
        var acquired = await db.Database.SqlQuery<bool>($"""
            SELECT pg_try_advisory_xact_lock(hashtextextended({tenantId.ToString("D")}, 391813)) AS "Value"
            """).SingleAsync(token).ConfigureAwait(false);
        if (!acquired || await db.Database.SqlQuery<bool>($"""
            SELECT EXISTS (SELECT 1 FROM public.tenant_export_parts
                WHERE tenant_id={tenantId} AND part=1 AND expires_at>statement_timestamp()) AS "Value"
            """).SingleAsync(token).ConfigureAwait(false))
            throw new ApplicationErrorException(Busy);
    }

    public async Task SaveAsync(TenantExportKey key, int part, TenantExportArtifact artifact, CancellationToken token)
    {
        RequireReceipt(key.TenantId);
        var changed = await db.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO public.tenant_export_parts(tenant_id, part, branch_id, actor_id, request_id, expires_at, protected_content)
            VALUES ({key.TenantId}, {part}, {key.BranchId}, {key.ActorId}, {key.RequestId}, {artifact.ExpiresAt}, {artifact.ProtectedContent})
            ON CONFLICT (tenant_id, part) DO UPDATE SET branch_id=EXCLUDED.branch_id, actor_id=EXCLUDED.actor_id,
                request_id=EXCLUDED.request_id, expires_at=EXCLUDED.expires_at, protected_content=EXCLUDED.protected_content
            WHERE public.tenant_export_parts.expires_at<=statement_timestamp()
            """, token).ConfigureAwait(false);
        if (changed != 1) throw new ApplicationErrorException(Busy);
    }

    public Task<TenantExportArtifact?> ReadAsync(TenantExportKey key, int part, DateTimeOffset at, CancellationToken token)
    {
        db.SelectTenant(key.TenantId);
        return db.Database.SqlQuery<TenantExportArtifact>($"""
            SELECT expires_at AS "ExpiresAt", protected_content AS "ProtectedContent"
            FROM public.tenant_export_parts WHERE tenant_id={key.TenantId} AND branch_id={key.BranchId}
                AND actor_id={key.ActorId} AND request_id={key.RequestId} AND part={part} AND expires_at>{at}
            """).SingleOrDefaultAsync(token);
    }

    private void RequireReceipt(Guid tenantId)
    {
        db.SelectTenant(tenantId);
        if (db.Database.CurrentTransaction is null || db.RecoverableWriteKind != TenantExportParts.ReceiptKind)
            throw new InvalidOperationException("Export parts require their receipt transaction.");
    }
}
