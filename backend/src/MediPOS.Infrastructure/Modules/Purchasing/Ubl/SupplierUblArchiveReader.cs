using MediPOS.Application.Modules.Purchasing.Ubl;
using MediPOS.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace MediPOS.Infrastructure.Modules.Purchasing.Ubl;

internal sealed class SupplierUblArchiveReader(MediPosDbContext context) : ISupplierUblArchiveReader
{
    public Task<SupplierUblImportDetails?> GetAsync(GetSupplierUblImportCommand command, CancellationToken token)
    {
        context.SelectTenant(command.TenantId);
        return context.SupplierUblImports.AsNoTracking().Where(v => v.Id == command.ImportId && v.BranchId == command.BranchId).Select(SupplierUblImportQueries.Details).SingleOrDefaultAsync(token);
    }
    public async Task<SupplierUblLinePage> PageLinesAsync(GetSupplierUblImportLinesCommand command, CancellationToken token)
    {
        context.SelectTenant(command.TenantId);
        var rows = await context.SupplierUblImportLines.AsNoTracking().Where(v => v.ImportId == command.ImportId).OrderBy(v => v.LineNumber)
            .Skip(command.Offset).Take(command.Limit + 1).ToArrayAsync(token).ConfigureAwait(false);
        return new(rows.Take(command.Limit).Select(SupplierUblImportLineDetails.From).ToArray(), rows.Length > command.Limit);
    }
    public async Task<SupplierUblImportPage> SearchAsync(SearchSupplierUblImportsCommand command, CancellationToken token)
    {
        context.SelectTenant(command.TenantId);
        var rows = await SupplierUblImportQueries.Search(context.SupplierUblImports.AsNoTracking(), command).ToArrayAsync(token).ConfigureAwait(false);
        return new(rows.Take(command.Limit).ToArray(), rows.Length > command.Limit);
    }
}
