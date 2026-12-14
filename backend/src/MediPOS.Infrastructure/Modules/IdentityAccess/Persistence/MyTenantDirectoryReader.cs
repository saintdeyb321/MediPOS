using MediPOS.Application.Modules.IdentityAccess.Directory;
using MediPOS.Application.Modules.IdentityAccess.OperationalAccess;
using MediPOS.Domain.Modules.IdentityAccess;
using MediPOS.Infrastructure.Modules.TenancyLicensing.Persistence.Configurations;
using MediPOS.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Npgsql;

namespace MediPOS.Infrastructure.Modules.IdentityAccess.Persistence;

internal sealed class MyTenantDirectoryReader(MediPosDbContext context, MediPOS.Application.Tenancy.ITenantDataContext tenantContext,
    TimeProvider clock) : IMyTenantDirectoryReader, IActiveOwnerDirectory
{
    public async Task<bool> HasActiveOwnershipAsync(Guid userId, CancellationToken token)
    {
        if (userId == Guid.Empty || context.Database.CurrentTransaction is not null || tenantContext.TenantId.HasValue)
            throw new InvalidOperationException("Invalid active ownership scope.");
        await using var transaction = await context.Database.BeginTransactionAsync(token).ConfigureAwait(false);
        await context.Database.ExecuteSqlInterpolatedAsync($"SELECT set_config('medipos.discovery_user_id', {userId.ToString("D")}, true)", token).ConfigureAwait(false);
        var active = await context.Memberships.IgnoreQueryFilters()
            .AnyAsync(row => row.UserId == userId && row.IsActive && row.Role == TenantRole.Owner, token).ConfigureAwait(false);
        await transaction.CommitAsync(token).ConfigureAwait(false);
        return active;
    }

    public async Task<MyTenantPage> ReadAsync(Guid userId, Guid? afterTenantId, int limit, CancellationToken token)
    {
        if (userId == Guid.Empty || afterTenantId == Guid.Empty || limit is < 1 or > 100 || context.Database.CurrentTransaction is not null || tenantContext.TenantId.HasValue)
            throw new InvalidOperationException("Invalid self-directory scope.");
        await using var transaction = await context.Database.BeginTransactionAsync(token).ConfigureAwait(false);
        var connection = (NpgsqlConnection)context.Database.GetDbConnection();
        // Freeze the authorized page before opening any individual RLS scope. The dependent
        // lateral lookup reads only that membership's license under the existing tenant policy.
        await using var command = new NpgsqlCommand("""
            SELECT set_config('medipos.tenant_id', '', true);
            SELECT set_config('medipos.discovery_user_id', @user_text, true);
            WITH page AS (
                SELECT m.tenant_id, t.trading_name, m.role
                FROM memberships m JOIN tenants t ON t.tenant_id = m.tenant_id
                WHERE m.user_id = @user_id AND m.is_active
                  AND (@after IS NULL OR m.tenant_id > @after)
                ORDER BY m.tenant_id LIMIT @limit
            ), directory AS MATERIALIZED (
                SELECT array_agg(tenant_id ORDER BY tenant_id) AS ids,
                    array_agg(trading_name ORDER BY tenant_id) AS names,
                    array_agg(role ORDER BY tenant_id) AS roles
                FROM page
            )
            SELECT d.tenant_id, d.trading_name, d.role, l.status, l.starts_at, l.expires_at
            FROM directory
            CROSS JOIN LATERAL unnest(ids, names, roles) AS d(tenant_id, trading_name, role)
            CROSS JOIN LATERAL (SELECT set_config('medipos.tenant_id', d.tenant_id::text, true) AS scope) s
            LEFT JOIN LATERAL (
                SELECT status, starts_at, expires_at FROM licenses WHERE tenant_id = s.scope::uuid LIMIT 1
            ) l ON true
            ORDER BY d.tenant_id
            """, connection, (NpgsqlTransaction)transaction.GetDbTransaction());
        command.Parameters.AddWithValue("user_text", userId.ToString("D"));
        command.Parameters.AddWithValue("user_id", userId);
        command.Parameters.AddWithValue("after", NpgsqlTypes.NpgsqlDbType.Uuid, (object?)afterTenantId ?? DBNull.Value);
        command.Parameters.AddWithValue("limit", limit + 1);
        var rows = new List<MyTenantSummary>();
        var at = clock.GetUtcNow();
        await using (var results = await command.ExecuteReaderAsync(token).ConfigureAwait(false))
        {
            await results.NextResultAsync(token).ConfigureAwait(false);
            await results.NextResultAsync(token).ConfigureAwait(false);
            while (await results.ReadAsync(token).ConfigureAwait(false))
                rows.Add(new(results.GetGuid(0), results.GetString(1), TenantRoleCodes.FromCode(results.GetString(2)),
                    results.IsDBNull(3) ? LicenseAccessSummary.From(null, null, null, at) :
                    LicenseAccessSummary.From(LicenseCodes.StatusFromCode(results.GetString(3)),
                        results.GetFieldValue<DateTimeOffset>(4), results.GetFieldValue<DateTimeOffset>(5), at)));
        }
        await transaction.CommitAsync(token).ConfigureAwait(false);
        var more = rows.Count > limit;
        if (more) rows.RemoveAt(rows.Count - 1);
        return new(rows, more ? rows[^1].TenantId : null, at);
    }
}
