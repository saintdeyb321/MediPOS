using System.Data;
using MediPOS.Application.Modules.IdentityAccess.Directory;
using MediPOS.Application.Modules.IdentityAccess.Invitations;
using MediPOS.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace MediPOS.Infrastructure.Modules.IdentityAccess.Persistence;

internal sealed class PersonnelDirectoryReader(MediPosDbContext db, IGmailDesignationStore gmail, TimeProvider clock) : IPersonnelDirectoryReader
{
    private sealed record DirectoryKey(Guid Id, bool Pending);

    public async Task<PersonnelPage> ReadAsync(Guid tenantId, Guid actor, string search, int offset, int limit,
        bool includePending, CancellationToken token)
    {
        db.SelectTenant(tenantId);
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.RepeatableRead, token);
        await db.Database.ExecuteSqlRawAsync("SET TRANSACTION READ ONLY", token);
        if (includePending) await gmail.SetIdentityAsync(actor, null, token);
        var pattern = "%" + search.Replace("\\", "\\\\", StringComparison.Ordinal).Replace("%", "\\%", StringComparison.Ordinal)
            .Replace("_", "\\_", StringComparison.Ordinal) + "%";
        var keys = await db.Database.SqlQuery<DirectoryKey>($"""
            SELECT id AS "Id", pending AS "Pending"
            FROM (
                SELECT m.id, false AS pending, m.created_at
                FROM memberships m JOIN users u ON u.id = m.user_id
                WHERE m.tenant_id = {tenantId} AND m.archived_at IS NULL
                  AND concat_ws(' ', coalesce(m.given_names, u.display_name), m.family_names, u.email) ILIKE {pattern} ESCAPE '\'
                UNION ALL
                SELECT g.id, true AS pending, g.created_at
                FROM gmail_employee_designations g
                WHERE {includePending} AND g.tenant_id = {tenantId} AND g.status = 'pending'
                  AND concat_ws(' ', g.given_names, g.family_names, g.email) ILIKE {pattern} ESCAPE '\'
            ) directory
            ORDER BY pending DESC, created_at DESC, id DESC
            OFFSET {offset} LIMIT {limit + 1}
            """).ToArrayAsync(token);
        var pendingIds = keys.Take(limit).Where(row => row.Pending).Select(row => row.Id).ToArray();
        var employeeIds = keys.Take(limit).Where(row => !row.Pending).Select(row => row.Id).ToArray();
        var employees = await db.Memberships.AsNoTracking().Where(row => employeeIds.Contains(row.Id))
            .OrderByDescending(row => row.CreatedAt).ThenByDescending(row => row.Id).ToListAsync(token);
        var people = await EmployeeDirectoryReader.SummariesAsync(db, employees, token);
        var designations = pendingIds.Length == 0 ? [] : await gmail.ReadManyAsync(tenantId, pendingIds, token);
        var at = clock.GetUtcNow();
        await tx.CommitAsync(token);
        return new(people, designations.OrderByDescending(row => row.CreatedAt).ThenByDescending(row => row.Id)
            .Select(row => GmailDesignation.Details(row, at)).ToArray(), keys.Length > limit);
    }
}
