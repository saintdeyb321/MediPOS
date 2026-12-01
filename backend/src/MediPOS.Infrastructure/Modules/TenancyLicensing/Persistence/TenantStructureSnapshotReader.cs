using System.Data;
using MediPOS.Application.Modules.TenancyLicensing;
using MediPOS.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.DependencyInjection;

namespace MediPOS.Infrastructure.Modules.TenancyLicensing.Persistence;

internal sealed partial class TenantStructureSnapshotReader(IServiceScopeFactory scopes) : ITenantStructureSnapshotReader
{
    public async Task<TenantStructureSnapshot> ReadAsync(Guid tenantId, CancellationToken token)
    {
        // The receipt transaction retains its normal isolation and checks live authorization.
        // The selected-tenant read scope sees one snapshot across all projected tables.
        await using var scope = scopes.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<MediPosDbContext>();
        db.SelectTenant(tenantId);
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.RepeatableRead, token).ConfigureAwait(false);
        await using (var command = db.Database.GetDbConnection().CreateCommand())
        {
            command.Transaction = transaction.GetDbTransaction();
            command.CommandText = "SET TRANSACTION READ ONLY";
            await command.ExecuteNonQueryAsync(token).ConfigureAwait(false);
        }
        var tenant = await db.Tenants.AsNoTracking().Where(row => row.Id == tenantId)
            .Select(row => new ExportTenant(row.Id, row.TradingName, row.CreatedAt)).SingleAsync(token).ConfigureAwait(false);
        var license = await db.Licenses.AsNoTracking().Where(row => row.TenantId == tenantId)
            .Select(row => new ExportLicense(row.Id, row.TenantId, row.Status, row.StartsAt, row.ExpiresAt, row.MaxBranches))
            .SingleAsync(token).ConfigureAwait(false);
        var limit = TenantStructureArchive.MaximumRowsPerTable + 1;
        var entities = await db.LegalEntities.AsNoTracking().Where(row => row.TenantId == tenantId)
            .Select(row => new ExportLegalEntity(row.Id, row.TenantId, row.LegalName, row.Ruc, row.CreatedAt))
            .Take(limit).ToArrayAsync(token).ConfigureAwait(false);
        var branches = await db.Branches.AsNoTracking().Where(row => row.TenantId == tenantId)
            .Select(row => new ExportBranch(row.Id, row.TenantId, row.LegalEntityId, row.Name, row.IsMainHub, row.CreatedAt))
            .Take(limit).ToArrayAsync(token).ConfigureAwait(false);
        await transaction.CommitAsync(token).ConfigureAwait(false);
        return new(tenant, license, entities, branches);
    }
}
