using MediPOS.Application.Modules.Purchasing;
using MediPOS.Domain.Modules.AuditSupport;
using MediPOS.Domain.Modules.Inventory;
using MediPOS.Domain.Modules.Purchasing;
using MediPOS.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace MediPOS.Infrastructure.Modules.Purchasing.Persistence;

internal sealed class StockIntakeStore(MediPosDbContext context) : IStockIntakeStore
{
    public async Task<long> LastSequenceAsync(Guid tenant, DateOnly intakeDate, CancellationToken token)
    {
        context.SelectTenant(tenant);
        return await (from line in context.StockIntakeLines.AsNoTracking()
                      join intake in context.StockIntakes.AsNoTracking() on line.IntakeId equals intake.Id
                      where line.TenantId == tenant && intake.IntakeDate == intakeDate
                      select (long?)line.Sequence).MaxAsync(token) ?? 0;
    }

    public Task<StockIntake?> FindAsync(Guid tenant, Guid id, bool tracking, CancellationToken token)
    {
        context.SelectTenant(tenant);
        var query = tracking ? context.StockIntakes.AsTracking() : context.StockIntakes.AsNoTracking();
        return query.Include(row => row.Lines).SingleOrDefaultAsync(row => row.TenantId == tenant && row.Id == id, token);
    }

    public async Task<IReadOnlyList<StockIntake>> HistoryAsync(Guid tenant, int offset, int limit, string search, CancellationToken token)
    {
        context.SelectTenant(tenant);
        var query = context.StockIntakes.AsNoTracking().Where(row => row.TenantId == tenant);
        if (search.Length > 0)
        {
            var pattern = "%" + search.Replace("!", "!!", StringComparison.Ordinal)
                .Replace("%", "!%", StringComparison.Ordinal).Replace("_", "!_", StringComparison.Ordinal) + "%";
            query = query.Where(row => EF.Functions.ILike(row.SupplierName!, pattern, "!") ||
                EF.Functions.ILike(row.DocumentReference!, pattern, "!"));
        }
        return await query.OrderByDescending(row => row.IntakeDate).ThenByDescending(row => row.Id)
            .Skip(offset).Take(limit).Include(row => row.Lines).ToListAsync(token);
    }

    public async Task<IReadOnlyList<StockIntakeDestination>> ReadDestinationsAsync(Guid tenant, Guid id, CancellationToken token)
    {
        context.SelectTenant(tenant);
        return await (from line in context.StockIntakeLines.AsNoTracking()
                      join lot in context.InventoryLots.AsNoTracking() on line.Id equals lot.SourceIntakeLineId
                      join move in context.StockMovements.AsNoTracking() on lot.Id equals move.InventoryLotId
                      where line.TenantId == tenant && line.IntakeId == id && move.MovementType == StockMovementType.Intake
                      orderby line.Sequence, lot.BranchId
                      select new StockIntakeDestination(line.Id, lot.BranchId, move.QuantityDeltaBase)).ToListAsync(token);
    }

    public async Task<bool> ContainsDocumentAsync(Guid tenant, Guid? supplierId, string reference, CancellationToken token)
    {
        context.SelectTenant(tenant);
        return await context.StockIntakes.AnyAsync(row => row.TenantId == tenant && row.SupplierId == supplierId &&
                row.DocumentReference == reference, token) ||
            await context.Purchases.AnyAsync(row => row.TenantId == tenant && row.SupplierId == supplierId &&
                row.DocumentReference == reference, token);
    }

    public Task<StockIntakeCost?> ReadCostAsync(Guid tenant, Guid productId, CancellationToken token)
    {
        context.SelectTenant(tenant);
        return context.Database.SqlQuery<StockIntakeCost>($"""
            SELECT ROUND(line.cost / line.conversion_to_base, 4) AS "LastCostBase",
                ROUND(SUM(line.cost * line.quantity) OVER () / SUM(line.quantity_base) OVER (), 4) AS "AverageCostBase",
                intake.intake_date AS "LastDate",
                LEAD(ROUND(line.cost / line.conversion_to_base, 4)) OVER (
                    ORDER BY intake.intake_date DESC, intake.created_at DESC, line.sequence DESC
                ) AS "PreviousCostBase"
            FROM public.stock_intake_lines line
            JOIN public.stock_intakes intake ON intake.tenant_id = line.tenant_id AND intake.id = line.intake_id
            WHERE line.tenant_id = {tenant} AND line.business_product_id = {productId} AND intake.kind = 'purchase' AND line.cost IS NOT NULL
            ORDER BY intake.intake_date DESC, intake.created_at DESC, line.sequence DESC
            LIMIT 1
            """).SingleOrDefaultAsync(token);
    }

    public void Add(StockIntake intake)
    {
        context.SelectTenant(intake.TenantId);
        context.StockIntakes.Add(intake);
    }

    public void Stage(IReadOnlyList<InventoryLot> lots, IReadOnlyList<StockMovement> movements, AuditLog audit)
    {
        if (context.Database.CurrentTransaction is null)
            throw new InvalidOperationException("Intake allocations require a posting transaction.");
        context.InventoryLots.AddRange(lots);
        context.StockMovements.AddRange(movements);
        Record(audit);
    }

    public void Record(AuditLog audit) => context.AuditLogs.Add(audit);
}
