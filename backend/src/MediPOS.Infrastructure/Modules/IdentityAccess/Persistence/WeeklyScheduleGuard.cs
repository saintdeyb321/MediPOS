using System.Text.Json;
using MediPOS.Application.Errors;
using MediPOS.Application.Modules.IdentityAccess.ReplaceWorkSchedule;
using MediPOS.Domain.Modules.AuditSupport;
using MediPOS.Domain.Modules.IdentityAccess;
using MediPOS.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace MediPOS.Infrastructure.Modules.IdentityAccess.Persistence;

internal static class WeeklyScheduleGuard
{
    internal static Task CheckMemberAsync(MediPosDbContext context, Guid membershipId,
        IReadOnlyList<WorkSchedule> windows, AuditLog audit, CancellationToken token) =>
        CheckAsync(context, membershipId, null, JsonSerializer.Serialize(windows.Select(window =>
            new WorkWindow(window.DayOfWeek, window.StartTime, window.EndTime, window.EndsNextDay))), audit, token);

    internal static async Task CheckAsync(MediPosDbContext context, Guid? membershipId, string? email,
        string windows, AuditLog audit, CancellationToken token)
    {
        if (context.Database.CurrentTransaction is null)
            throw new InvalidOperationException("Schedule checks require the tenant license transaction.");
        // All expanding writes acquire the tenant license lock first. The function never locks another tenant.
        var conflict = await context.Database.SqlQuery<bool>($"""
            SELECT public.medipos_weekly_schedule_conflict({audit.ActorId}, CAST({membershipId} AS uuid),
                CAST({email} AS text), CAST({windows} AS jsonb), {audit.OccurredAt}) AS "Value"
            """).SingleAsync(token).ConfigureAwait(false);
        if (conflict) throw new ApplicationErrorException(ApplicationErrors.WorkScheduleConflict);
    }
}
