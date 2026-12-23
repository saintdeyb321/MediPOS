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

    public async Task<long> LastIdentifierSequenceAsync(Guid tenant, DateOnly intakeDate, CancellationToken token)
    {
        context.SelectTenant(tenant);
        return await context.StockIntakes.Where(row => row.TenantId == tenant && row.IntakeDate == intakeDate)
            .MaxAsync(row => row.IdentifierSequence, token) ?? 0;
    }

    public Task<bool> ContainsIdentifierAsync(Guid tenant, string identifier, CancellationToken token)
    {
        context.SelectTenant(tenant);
        return context.StockIntakes.AnyAsync(row => row.TenantId == tenant && row.Identifier == identifier, token);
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

    public async Task<IntakeHistoryPage> UnifiedHistoryAsync(Guid tenant, int offset, int limit, string search,
        DateOnly? from, DateOnly? through, CancellationToken token)
    {
        context.SelectTenant(tenant);
        var pattern = "%" + search.Replace("!", "!!", StringComparison.Ordinal)
            .Replace("%", "!%", StringComparison.Ordinal).Replace("_", "!_", StringComparison.Ordinal) + "%";
        var rows = await context.Database.SqlQuery<HistoryResult>($"""
            WITH documents AS (
                SELECT i.id, 'intake' AS source, NULL::uuid AS branch_id, i.intake_date AS date,
                    COALESCE(i.identifier, i.document_reference) AS identifier, i.supplier_name, i.document_reference AS reference,
                    CASE WHEN i.distributed_at IS NULL THEN 'pending' ELSE 'distributed' END AS distribution, i.kind AS nature
                FROM public.stock_intakes i WHERE i.tenant_id = {tenant}
                UNION ALL
                SELECT p.id, 'purchase', p.branch_id,
                    COALESCE(p.commercial_date, (COALESCE(p.confirmed_at, p.created_at) AT TIME ZONE 'America/Lima')::date),
                    p.document_reference, COALESCE(p.supplier_name_snapshot, s.name), p.document_reference, NULL, 'purchase'
                FROM public.purchases p
                LEFT JOIN public.suppliers s ON s.tenant_id = p.tenant_id AND s.id = p.supplier_id
                WHERE p.tenant_id = {tenant}
                  AND NOT EXISTS (SELECT 1 FROM public.stock_intakes i WHERE i.tenant_id = p.tenant_id AND i.id = p.id)
                UNION ALL
                SELECT o.id, 'opening', o.branch_id, (o.created_at AT TIME ZONE 'America/Lima')::date,
                    o.reference, NULL, o.reference, NULL, 'existing'
                FROM public.inventory_openings o WHERE o.tenant_id = {tenant}
            ), filtered AS (
                SELECT * FROM documents
                WHERE (CAST({from} AS date) IS NULL OR date >= {from})
                  AND (CAST({through} AS date) IS NULL OR date <= {through})
                  AND ({search} = '' OR supplier_name ILIKE {pattern} ESCAPE '!' OR identifier ILIKE {pattern} ESCAPE '!'
                       OR reference ILIKE {pattern} ESCAPE '!' OR id::text ILIKE {pattern} ESCAPE '!')
            )
            SELECT counts.total AS "Count", page.id AS "Id", page.source AS "Source", page.branch_id AS "BranchId",
                page.date AS "Date", page.identifier AS "Identifier", page.supplier_name AS "SupplierName",
                page.distribution AS "Distribution", page.nature AS "Nature",
                EXISTS (SELECT 1 FROM documents WHERE source <> 'intake') AS "HasArchive",
                CASE WHEN page.source = 'intake' THEN intake_cost.total ELSE p.documentary_total END AS "Total",
                CASE WHEN page.source = 'intake' THEN 'PEN' ELSE p.currency_code END AS "Currency",
                COALESCE(intake_cost.has_unknown, false) AS "HasUnknownCost"
            FROM (SELECT count(*)::integer AS total FROM filtered) counts
            LEFT JOIN LATERAL (
                SELECT * FROM filtered ORDER BY date DESC, id DESC, source OFFSET {offset} LIMIT {limit}
            ) page ON true
            LEFT JOIN public.purchases p ON page.source = 'purchase' AND p.tenant_id = {tenant} AND p.id = page.id
            LEFT JOIN LATERAL (
                SELECT sum(l.cost * l.quantity) AS total, count(*) > count(l.cost) AS has_unknown
                FROM public.stock_intake_lines l
                WHERE page.source = 'intake' AND l.tenant_id = {tenant} AND l.intake_id = page.id
            ) intake_cost ON true
            ORDER BY page.date DESC, page.id DESC, page.source
            """).ToListAsync(token);
        return new(rows.Where(row => row.Id.HasValue).Select(row => new IntakeHistoryRow(
            row.Id!.Value, row.Source!, row.BranchId, row.Date!.Value, row.Identifier, row.SupplierName,
            row.Total, row.Currency, row.Distribution, row.HasUnknownCost, row.Nature)).ToArray(), rows[0].Count, rows[0].HasArchive);
    }

    private sealed record HistoryResult(int Count, Guid? Id, string? Source, Guid? BranchId, DateOnly? Date,
        string? Identifier, string? SupplierName, string? Distribution, decimal? Total, string? Currency, bool HasUnknownCost,
        string? Nature, bool HasArchive);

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
            WHERE line.tenant_id = {tenant} AND line.business_product_id = {productId} AND line.kind = 'purchase' AND line.cost IS NOT NULL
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
