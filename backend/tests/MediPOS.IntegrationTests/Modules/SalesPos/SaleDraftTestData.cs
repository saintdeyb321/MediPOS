using MediPOS.Application.Modules.Cash;
using MediPOS.Application.Modules.AuditSupport;
using MediPOS.Application.Modules.Catalog;
using MediPOS.Application.Modules.SalesPos;
using MediPOS.Application.Modules.SalesPos.CreateSaleDraft;
using MediPOS.Application.Modules.SalesPos.ReplaceSaleLines;
using MediPOS.Domain.Modules.SalesPos;
using MediPOS.Domain.Modules.AuditSupport;
using MediPOS.Infrastructure.Persistence;
using MediPOS.IntegrationTests.Modules.Cash;
using MediPOS.IntegrationTests.Tenancy;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace MediPOS.IntegrationTests.Modules.SalesPos;

internal static class SaleDraftTestData
{
    internal static async Task<Rows> CreateAsync(IServiceProvider source, TenantIsolationTestData.TenantRows tenant)
    {
        var token = TestContext.Current.CancellationToken;
        await SeedHistoricalPriceAsync(source, tenant, tenant.BusinessProductId);
        var cash = await CashSessionTestData.OpenAsync(source, tenant.Identity);
        var draft = await source.GetRequiredService<CreateSaleDraftHandler>().HandleAsync(
            new(tenant.TenantId, tenant.Identity.BranchId), token);
        var context = source.GetRequiredService<MediPosDbContext>();
        var unitId = await context.ProductUnits.Where(value => value.BusinessProductId == tenant.BusinessProductId && value.Name == "Blíster")
            .Select(value => value.Id).SingleAsync(token);
        return new(tenant, unitId, cash, draft);
    }

    internal static async Task SeedHistoricalPriceAsync(IServiceProvider source, TenantIsolationTestData.TenantRows tenant, Guid productId)
    {
        var token = TestContext.Current.CancellationToken;
        var context = source.GetRequiredService<MediPosDbContext>();
        var store = source.GetRequiredService<IBusinessProductStore>();
        // Keep the historical price used by snapshot and rounding tests. Current price entry accepts cents.
        await using (var transaction = await context.Database.BeginTransactionAsync(token))
        {
            var product = await store.FindAsync(tenant.TenantId, productId, token)
                ?? throw new InvalidOperationException("Expected a seeded product.");
            var before = CatalogAudit.Prices(product);
            product.UpdatePrices(2.125m, 1.75m);
            await store.SaveAsync(product, AuditTrail.Record(tenant.TenantId, tenant.Identity.ActorId,
                AuditAction.BusinessProductPriceChanged, product.Id, source.GetRequiredService<TimeProvider>().GetUtcNow(),
                before, CatalogAudit.Prices(product)), token);
            await transaction.CommitAsync(token);
        }
    }

    internal static ReplaceSaleLinesCommand Command(Rows rows, SaleDraftDetails? draft = null, decimal quantity = 2m, PriceKind kind = PriceKind.Retail) =>
        new(rows.Tenant.TenantId, rows.Tenant.Identity.BranchId, rows.Draft.SaleId, (draft ?? rows.Draft).Version,
            [new(rows.Tenant.BusinessProductId, rows.UnitId, quantity, kind)]);

    internal sealed record Rows(TenantIsolationTestData.TenantRows Tenant, Guid UnitId, OpenCashSessionDetails Cash, SaleDraftDetails Draft);
}
