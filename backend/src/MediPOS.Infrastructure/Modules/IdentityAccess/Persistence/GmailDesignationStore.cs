using MediPOS.Application.Errors;
using MediPOS.Application.Modules.IdentityAccess.Invitations;
using MediPOS.Domain.Modules.AuditSupport;
using MediPOS.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace MediPOS.Infrastructure.Modules.IdentityAccess.Persistence;

internal sealed class GmailDesignationStore(MediPosDbContext context) : IGmailDesignationStore
{
    public Task SetIdentityAsync(Guid actor, string? subject, CancellationToken token)
    {
        RequireTransaction();
        return context.Database.ExecuteSqlInterpolatedAsync($"""
            SELECT set_config('medipos.employee_designation_actor', {actor.ToString("D")}, true),
                   set_config('medipos.employee_designation_subject', {subject ?? ""}, true)
            """, token);
    }

    public async Task<Guid[]> DiscoverAsync(Guid actor, string subject, string email, DateTimeOffset now, CancellationToken token)
    {
        await using var tx = await context.Database.BeginTransactionAsync(token).ConfigureAwait(false);
        await context.Database.ExecuteSqlRawAsync("SET TRANSACTION READ ONLY", token).ConfigureAwait(false);
        var result = await DiscoverInRegistrationAsync(actor, subject, email, now, token).ConfigureAwait(false);
        await tx.CommitAsync(token).ConfigureAwait(false);
        return result;
    }

    internal async Task<Guid[]> DiscoverInRegistrationAsync(Guid actor, string subject, string email, DateTimeOffset now, CancellationToken token)
    {
        if (context.SelectedTenantId.HasValue) throw new InvalidOperationException("Gmail designation discovery requires an unselected tenant.");
        await SetIdentityAsync(actor, subject, token).ConfigureAwait(false);
        return await Rows().Where(row => row.Email == email && row.Status == "pending" && (row.ExpiresAt == null || row.ExpiresAt > now))
            .OrderBy(row => row.TenantId).Select(row => row.TenantId).ToArrayAsync(token).ConfigureAwait(false);
    }

    public async Task<IReadOnlyList<GmailDesignationRow>> ListAsync(Guid tenant, Guid actor, Guid? intention, Guid? id, int offset, int limit, CancellationToken token)
    {
        context.SelectTenant(tenant);
        await using var tx = await context.Database.BeginTransactionAsync(token).ConfigureAwait(false);
        await context.Database.ExecuteSqlRawAsync("SET TRANSACTION READ ONLY", token).ConfigureAwait(false);
        await SetIdentityAsync(actor, null, token).ConfigureAwait(false);
        var result = await Rows().Where(row => row.TenantId == tenant && (!intention.HasValue || row.IntentionId == intention) &&
            (!id.HasValue || row.Id == id)).OrderByDescending(row => row.CreatedAt)
            .ThenByDescending(row => row.Id).Skip(offset).Take(limit).ToListAsync(token).ConfigureAwait(false);
        await tx.CommitAsync(token).ConfigureAwait(false);
        return result;
    }

    public Task<GmailDesignationRow?> ReadAsync(Guid tenant, Guid id, CancellationToken token) =>
        Rows().SingleOrDefaultAsync(row => row.TenantId == tenant && row.Id == id, token);

    public async Task<IReadOnlyList<GmailDesignationRow>> ReadManyAsync(Guid tenant, Guid[] ids, CancellationToken token) =>
        await Rows().Where(row => row.TenantId == tenant && ids.Contains(row.Id)).ToListAsync(token);

    public Task<GmailDesignationRow?> FindIntentionAsync(Guid tenant, Guid issuer, Guid intention, CancellationToken token) =>
        Rows().SingleOrDefaultAsync(row => row.TenantId == tenant && row.IssuerId == issuer && row.IntentionId == intention, token);

    public Task<GmailDesignationRow?> FindPendingAsync(Guid tenant, string email, CancellationToken token) =>
        Rows().SingleOrDefaultAsync(row => row.TenantId == tenant && row.Email == email && row.Status == "pending", token);

    public async Task CreateAsync(GmailDesignationRow row, AuditLog audit, CancellationToken token)
    {
        RequireTransaction();
        await WeeklyScheduleGuard.CheckAsync(context, null, row.Email, row.Windows, audit, token).ConfigureAwait(false);
        var conflict = await context.Database.SqlQuery<bool>($"""
            SELECT public.medipos_owner_designation_schedule_conflict({audit.ActorId}, {row.Email},
                CAST({row.Windows} AS jsonb), {audit.OccurredAt}) AS "Value"
            """).SingleAsync(token).ConfigureAwait(false);
        if (conflict) throw new ApplicationErrorException(ApplicationErrors.WorkScheduleConflict);
        await context.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO public.gmail_employee_designations
                (id, tenant_id, issuer_id, intention_id, email, role, branches, windows, created_at, expires_at, given_names, family_names, replaces_id)
            VALUES ({row.Id}, {row.TenantId}, {row.IssuerId}, {row.IntentionId}, {row.Email}, {row.Role},
                {row.Branches}, {row.Windows}, {row.CreatedAt}, {row.ExpiresAt}, {row.GivenNames}, {row.FamilyNames}, {row.ReplacesId})
            """, token).ConfigureAwait(false);
        context.AddAudit(audit, row.TenantId, AuditAction.EmployeeInvitationCreated, row.Id);
        await context.SaveAuditedChangesAsync(token).ConfigureAwait(false);
    }

    public async Task FinishAsync(GmailDesignationRow row, Guid? membership, DateTimeOffset now, AuditLog audit, CancellationToken token)
    {
        RequireTransaction();
        var affected = await context.Database.ExecuteSqlInterpolatedAsync($"""
            UPDATE public.gmail_employee_designations
            SET status = {row.Status}, membership_id = CAST({membership} AS uuid), completed_at = {now}
            WHERE tenant_id = {row.TenantId} AND id = {row.Id} AND status = 'pending'
            """, token).ConfigureAwait(false);
        if (affected != 1) throw new ApplicationErrorException(InvitationErrors.Conflict);
        context.AddAudit(audit, row.TenantId, membership.HasValue ? AuditAction.EmployeeInvitationApproved : AuditAction.EmployeeInvitationRevoked, row.Id);
        await context.SaveAuditedChangesAsync(token).ConfigureAwait(false);
    }

    private IQueryable<GmailDesignationRow> Rows()
    {
        RequireTransaction();
        return context.Database.SqlQuery<GmailDesignationRow>($"""
            SELECT id AS "Id", tenant_id AS "TenantId", issuer_id AS "IssuerId", intention_id AS "IntentionId",
                email AS "Email", role AS "Role", branches AS "Branches", windows AS "Windows", status AS "Status",
                created_at AS "CreatedAt", expires_at AS "ExpiresAt", membership_id AS "MembershipId",
                given_names AS "GivenNames", family_names AS "FamilyNames", replaces_id AS "ReplacesId"
            FROM public.gmail_employee_designations
            """);
    }

    private void RequireTransaction()
    {
        if (context.Database.CurrentTransaction is null) throw new InvalidOperationException("Gmail designations require a transaction.");
    }
}
