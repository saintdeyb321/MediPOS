using MediPOS.Application.Modules.IdentityAccess.Authentication;
using MediPOS.Application.Modules.IdentityAccess.Invitations;
using MediPOS.Application.Modules.TenancyLicensing;
using MediPOS.Application.Modules.TenancyLicensing.CreateTenant;
using MediPOS.Domain.Modules.IdentityAccess;
using MediPOS.Domain.Modules.TenancyLicensing;
using MediPOS.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace MediPOS.Infrastructure.Modules.TenancyLicensing.Persistence;

internal sealed class PlatformDirectoryReader(MediPosDbContext context, IServiceScopeFactory scopes, IPlatformAdministration administration, TimeProvider clock, PlatformOverviewSettings settings) : IPlatformDirectoryReader
{
    public async Task<PlatformTenantPage> TenantsAsync(Guid? afterTenantId, int limit, CancellationToken token, string? search = null, bool overview = false, string? scope = null)
    {
        var actor = await PlatformAdministrationAccess.RequireAsync(administration, null, token).ConfigureAwait(false);
        // Resolve the page of platform roots before opening any selected-tenant scope.
        var now = clock.GetUtcNow();
        if (scope is not null && !settings.DirectorySearch)
        {
            return new([], null, now, ScopeAvailable: false);
        }
        var directory = context.Tenants.AsNoTracking();
        var metrics = overview && settings.Enabled
            ? await OverviewAsync(now, token).ConfigureAwait(false) : null;
        int? total = overview && metrics is null ? await directory.CountAsync(token).ConfigureAwait(false) : null;
        List<PlatformTenantSummary> rows;
        if (settings.DirectorySearch && (search is not null || scope is not null))
            rows = await ExpandedSearchAsync(afterTenantId, limit, search, scope ?? "all", now, token).ConfigureAwait(false);
        else
        {
            if (search is not null)
            {
                var pattern = SearchPattern(search);
                directory = directory.Where(tenant => EF.Functions.ILike(tenant.TradingName, pattern, "!"));
            }
            rows = await directory.Where(t => !afterTenantId.HasValue || t.Id.CompareTo(afterTenantId.Value) > 0)
                .OrderBy(t => t.Id).Take(limit + 1).Select(t => new PlatformTenantSummary(t.Id, t.TradingName, t.CreatedAt))
                .ToListAsync(token).ConfigureAwait(false);
        }
        var page = new List<PlatformTenantSummary>();
        foreach (var row in rows.Take(limit))
        {
            page.Add(row with { Administration = await AdministrationAsync(row.TenantId, actor, now, token).ConfigureAwait(false) });
        }
        return new(page, rows.Count > limit ? rows[limit - 1].TenantId : null, now, total, metrics, settings.DirectorySearch);
    }

    private static string SearchPattern(string value) => "%" + value.Replace("!", "!!", StringComparison.Ordinal)
        .Replace("%", "!%", StringComparison.Ordinal).Replace("_", "!_", StringComparison.Ordinal) + "%";

    private static string? StatusFilter(string search) => search.ToUpperInvariant() switch
    {
        "TRIAL" or "PRUEBA" or "PRUEBA GRATUITA" => "trial",
        "ACTIVA" or "ACTIVAS" or "ACTIVE" => "active",
        "GRACIA" or "EN GRACIA" or "GRACE" => "grace",
        "SUSPENDIDA" or "SUSPENDIDAS" or "SUSPENDED" => "suspended",
        "CANCELADA" or "CANCELLED" => "cancelled",
        "VENCIDA" or "VENCIDAS" or "EXPIRED" => "expired",
        "VIGENTE" or "VIGENTES" or "CURRENT" => "current",
        "POR VENCER" or "VENCE PRONTO" => "expiring",
        "INICIO PENDIENTE" or "PROGRAMADA" or "SCHEDULED" => "scheduled",
        "RESTRINGIDA" or "RESTRINGIDAS" or "RESTRICTED" => "restricted",
        "PURGE_PENDING" or "RETIRO PENDIENTE" => "purge_pending",
        "PURGED" or "RETIRADA" => "purged",
        _ => null
    };

    private async Task<List<PlatformTenantSummary>> ExpandedSearchAsync(Guid? after, int limit, string? search, string scope, DateTimeOffset now, CancellationToken token)
    {
        await using var connection = new NpgsqlConnection(settings.ConnectionString);
        await connection.OpenAsync(token).ConfigureAwait(false);
        await using var command = new NpgsqlCommand("SELECT * FROM public.platform_directory_search(@pattern, @status, @at, @operational, @after, @limit, @scope)", connection);
        command.Parameters.AddWithValue("pattern", NpgsqlTypes.NpgsqlDbType.Text, search is null ? DBNull.Value : SearchPattern(search));
        command.Parameters.AddWithValue("status", NpgsqlTypes.NpgsqlDbType.Text, (object?)(search is null ? null : StatusFilter(search)) ?? DBNull.Value);
        command.Parameters.AddWithValue("at", now);
        command.Parameters.AddWithValue("operational", OperationalStatuses(now));
        command.Parameters.AddWithValue("after", NpgsqlTypes.NpgsqlDbType.Uuid, (object?)after ?? DBNull.Value);
        command.Parameters.AddWithValue("limit", limit);
        command.Parameters.AddWithValue("scope", scope);
        await using var reader = await command.ExecuteReaderAsync(token).ConfigureAwait(false);
        var rows = new List<PlatformTenantSummary>();
        while (await reader.ReadAsync(token).ConfigureAwait(false))
            rows.Add(new(reader.GetGuid(0), reader.GetString(1), reader.GetFieldValue<DateTimeOffset>(2)));
        return rows;
    }

    private static string[] OperationalStatuses(DateTimeOffset now) => Enum.GetValues<LicenseStatus>()
        .Where(status => License.ValidityAt(status, now, now.AddTicks(1), now) == LicenseValidity.Current)
        .Select(Configurations.LicenseCodes.StatusToCode).ToArray();

    private async Task<PlatformOverview> OverviewAsync(DateTimeOffset now, CancellationToken token)
    {
        await using var connection = new NpgsqlConnection(settings.ConnectionString);
        await connection.OpenAsync(token).ConfigureAwait(false);
        await using var command = new NpgsqlCommand("SELECT * FROM public.platform_global_overview(@at, @operational)", connection);
        command.Parameters.AddWithValue("at", now);
        command.Parameters.AddWithValue("operational", OperationalStatuses(now));
        await using var reader = await command.ExecuteReaderAsync(token).ConfigureAwait(false);
        if (!await reader.ReadAsync(token).ConfigureAwait(false))
            throw new InvalidOperationException("Platform aggregate database identity rejected.");
        return new(reader.GetInt64(0), reader.GetInt64(1), reader.GetInt64(2), reader.GetInt64(3), reader.GetInt64(4), reader.GetInt64(5));
    }

    private async Task<PlatformTenantAdministration?> AdministrationAsync(Guid tenantId, Guid actor, DateTimeOffset now, CancellationToken token)
    {
        // TenantDataContext permits one selected tenant for its entire lifetime.
        await using var scope = scopes.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<MediPosDbContext>();
        db.SelectTenant(tenantId);
        var entry = await db.Licenses.AsNoTracking().Where(license => license.TenantId == tenantId)
            .Select(license => new
            {
                license.Status,
                license.StartsAt,
                license.ExpiresAt,
                license.MaxBranches,
                Owner = (from membership in db.Memberships.AsNoTracking()
                         join user in db.Users.AsNoTracking() on membership.UserId equals user.Id
                         where membership.TenantId == license.TenantId && membership.Role == TenantRole.Owner
                         orderby membership.CreatedAt, membership.Id
                         select new { user.Email, user.DisplayName, membership.IsActive }).FirstOrDefault()
            }).SingleOrDefaultAsync(token).ConfigureAwait(false);
        if (entry is null) return null;
        var invitation = entry.Owner is null
            ? await scope.ServiceProvider.GetRequiredService<IInitialOwnerInvitationStore>().ReadAsync(tenantId, actor, token).ConfigureAwait(false)
            : null;
        return new(Configurations.LicenseCodes.StatusToCode(entry.Status), entry.ExpiresAt, entry.MaxBranches,
            entry.Owner is { } owner ? owner.IsActive ? "active" : "inactive" : invitation?.Status ?? "unassigned",
            entry.Owner?.Email ?? invitation?.Email, entry.Owner?.DisplayName, entry.StartsAt, invitation?.CreatedAt,
            License.ValidityAt(entry.Status, entry.StartsAt, entry.ExpiresAt, now).ToString().ToLowerInvariant());
    }

    public async Task<PlatformTenantDetails?> TenantAsync(Guid tenantId, CancellationToken token)
    {
        context.SelectTenant(tenantId);
        var tenant = await context.Tenants.AsNoTracking().Where(t => t.Id == tenantId)
            .Select(t => new PlatformTenantSummary(t.Id, t.TradingName, t.CreatedAt)).SingleOrDefaultAsync(token).ConfigureAwait(false);
        var license = await context.Licenses.AsNoTracking().SingleOrDefaultAsync(token).ConfigureAwait(false);
        var initialOwner = await context.Memberships.AsNoTracking().Where(m => m.Role == TenantRole.Owner)
            .OrderBy(m => m.CreatedAt).ThenBy(m => m.Id).Select(m => (Guid?)m.UserId).FirstOrDefaultAsync(token).ConfigureAwait(false);
        return tenant is null || license is null ? null : new(tenant, new(license.TenantId, license.Id, license.Status, license.StartsAt, license.ExpiresAt, license.MaxBranches), initialOwner);
    }

    public Task<PlatformGoogleIdentity?> GoogleIdentityAsync(Guid userId, CancellationToken token) =>
        context.Users.AsNoTracking().Where(u => u.Id == userId && u.GoogleSubject != "")
            .Select(u => new PlatformGoogleIdentity(u.Id, u.DisplayName, u.Email)).SingleOrDefaultAsync(token);

    public async Task<LicenseDetails?> CreationResultAsync(Guid actorId, Guid requestKey, CancellationToken token)
    {
        await using var transaction = await context.Database.BeginTransactionAsync(token).ConfigureAwait(false);
        // Establish read-only before EF's tenant interceptor issues its own set_config SELECT.
        await using (var command = context.Database.GetDbConnection().CreateCommand())
        {
            command.Transaction = transaction.GetDbTransaction(); command.CommandText = "SET TRANSACTION READ ONLY";
            await command.ExecuteNonQueryAsync(token).ConfigureAwait(false);
        }
        await context.Database.ExecuteSqlInterpolatedAsync($"SELECT set_config('medipos.platform_actor_id', {actorId.ToString("D")}, true)", token).ConfigureAwait(false);
        var receipt = await context.Set<TenantCreationReceipt>().AsNoTracking().SingleOrDefaultAsync(r =>
            r.ActorId == actorId && r.RequestKey == requestKey && r.Operation == CreateTenantIdempotentlyHandler.Operation, token).ConfigureAwait(false);
        await transaction.RollbackAsync(token).ConfigureAwait(false);
        return receipt?.Result();
    }
}

internal sealed class PlatformOverviewSettings
{
    private PlatformOverviewSettings(string? connectionString, bool directorySearch = false)
    {
        ConnectionString = connectionString;
        DirectorySearch = directorySearch;
    }
    internal string? ConnectionString { get; }
    internal bool DirectorySearch { get; }
    internal bool Enabled => ConnectionString is not null;

    internal static PlatformOverviewSettings Create(bool enabled, string runtime, string? configured, bool directorySearch = false)
    {
        if (!enabled)
        {
            if (directorySearch) throw new InvalidOperationException("Expanded directory requires the dedicated platform reader.");
            return new(null);
        }
        try
        {
            var operational = new NpgsqlConnectionStringBuilder(runtime);
            var reader = new NpgsqlConnectionStringBuilder(configured ?? string.Empty);
            if (reader.Username == "medipos_platform_overview_reader" &&
                operational.Username != reader.Username && reader.SslMode == SslMode.VerifyFull &&
                !string.IsNullOrEmpty(reader.Host) && !string.IsNullOrEmpty(reader.Database) &&
                reader.Host == operational.Host && reader.Port == operational.Port && reader.Database == operational.Database)
                return new(reader.ConnectionString, directorySearch);
        }
        catch (ArgumentException) { /* Never relay connection string parse details. */ }
        throw new InvalidOperationException("Global overview requires its dedicated reader on the same PostgreSQL target with TLS verify-full.");
    }
}
