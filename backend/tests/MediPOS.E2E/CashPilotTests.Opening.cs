using MediPOS.Domain.Modules.AuditSupport;
using MediPOS.Domain.Modules.Inventory;
using MediPOS.Domain.Modules.Catalog;
using MediPOS.Domain.Modules.Purchasing;
using MediPOS.IntegrationTests.Modules.IdentityAccess;
using MediPOS.IntegrationTests.Modules.TenancyLicensing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Playwright;
using static Microsoft.Playwright.Assertions;

namespace MediPOS.E2E;

public sealed partial class CashPilotTests
{
    private async Task RunOpeningAsync(BrowserHost host, IPage page,
        PostgreSqlFixture database, IdentityAccessTestSetup.Setup owner, IBrowserContext outsideTenant, PilotTrace trace)
    {
        output.WriteLine("B02 OPENING START");
        trace.Enter("OPENING_SEED");
        var (actor, _, _, _) = await SeedPosAsync(database, owner);
        var tenant = $"/api/tenants/{owner.TenantId:D}";
        var path = tenant + "/stock-intakes/v2";
        var workspace = host.Origin + Workspace(owner);
        var legacy = BranchApi(owner) + "/inventory/openings";
        var now = DateTimeOffset.UtcNow;
        var category = Category.Create("Medicamentos", now);
        await using (var global = database.CreateContext())
        {
            global.Categories.Add(category);
            await global.SaveChangesAsync(Token);
        }
        const string name = "Medicamento de apertura B02";
        var product = BusinessProduct.CreateLocal(owner.TenantId, "OPENING-B02", ProductType.Medicine, name,
            category.Id, "Laboratorio B02", null, MedicineData.Create([MedicineComponent.Create("Ingrediente", "2 mg")],
                "Jarabe", null, null), 4m, null, now);
        var unit = ProductUnit.Create(owner.TenantId, product.Id, owner.TenantId, "Frasco", 1m, true);
        await using (var fixture = database.CreateContext(owner.TenantId))
        {
            fixture.BusinessProducts.Add(product);
            fixture.ProductUnits.Add(unit);
            await fixture.SaveChangesAsync(Token);
        }
        trace.Enter("OPENING_AUTH");
        await GetAsync(host, outsideTenant, legacy + "/template", 403, trace.Http);
        await GetAsync(host, outsideTenant, tenant + "/stock-intakes/workbook", 403, trace.Http);
        await using var employee = await host.NewBrowserContextAsync();
        await host.SignInAsync(employee, actor.UserId);
        await GetAsync(host, employee, legacy + "/template", 403, trace.Http);
        await GetAsync(host, employee, tenant + "/stock-intakes/workbook", 403, trace.Http);
        trace.Enter("OPENING_FORM");
        await GoToAsync(page, workspace + "/productos");
        await Button(page, "Registrar existencias").ClickAsync();
        var dialog = page.GetByRole(AriaRole.Dialog, new() { Name = "Registrar existencias", Exact = true });
        await Expect(dialog).ToBeVisibleAsync();
        await dialog.GetByLabel("Identificador de ingreso").FillAsync("B02-OPENING");
        await Button(page, "Siguiente").ClickAsync();
        await ChooseIntakeProductAsync(page, "OPENING-B02", name);
        var editor = page.GetByRole(AriaRole.Dialog, new() { Name = "Editar partida", Exact = true });
        await editor.GetByLabel("Cantidad", new() { Exact = true }).FillAsync("12.125000000001");
        await editor.GetByLabel("Costo por presentación (S/)").FillAsync("0.5");
        await editor.GetByLabel("Lote fabricante", new() { Exact = true }).FillAsync("B02-OPENING");
        await editor.GetByLabel("Vencimiento", new() { Exact = true }).FillAsync("2099-12-31");
        await editor.GetByRole(AriaRole.Button, new() { Name = "Guardar", Exact = true }).ClickAsync();
        trace.Enter("OPENING_DECIMAL");
        var review = dialog.Locator(".intake-worksheet tbody tr");
        foreach (var value in new[] { "12.125000000001", "0.50" })
            await Expect(review.GetByRole(AriaRole.Cell, new() { Name = value, Exact = true })).ToBeVisibleAsync();
        await Expect(review.GetByText("Lote B02-OPENING", new() { Exact = true })).ToBeVisibleAsync();
        await using (var before = database.CreateContext(owner.TenantId))
            Assert.False(await before.StockIntakes.AnyAsync(Token));
        trace.Enter("OPENING_SUBMIT");
        Guid document = default;
        var posts = await LosePostAfterCommitAsync(page, host.Origin + path, Button(page, "Guardar ingreso"),
            result => document = result.GetProperty("id").GetGuid(), 201);
        Assert.NotEqual(Guid.Empty, document);
        await Expect(Button(page, "Consultar constancia original")).ToBeEnabledAsync();
        trace.Enter("OPENING_RECOVERY");
        await GoToAsync(page, workspace + "/abastecimiento");
        await Button(page, "Ver ingreso confirmado").ClickAsync();
        await Expect(page.GetByRole(AriaRole.Row).Filter(new() { HasText = "B02-OPENING" })
            .GetByText("Existencias iniciales", new() { Exact = true })).ToBeVisibleAsync();
        Assert.Equal(1, posts());

        trace.Enter("OPENING_PERSISTENCE");
        await using var after = database.CreateContext(owner.TenantId);
        var opening = await after.StockIntakes.SingleAsync(Token);
        Assert.Equal((document, StockIntakeKind.ExistingMerchandise), (opening.Id, opening.Kind));
        Assert.Null(opening.SupplierId);
        Assert.NotNull(opening.DistributedAt);
        var line = await after.StockIntakeLines.SingleAsync(row => row.IntakeId == document, Token);
        Assert.Equal((0.5m, "B02-OPENING", new DateOnly(2099, 12, 31), 12.125000000001m),
            (line.Cost!.Value, line.ManufacturerBatch, line.Expiration!.Value, line.Quantity));
        var lot = await after.InventoryLots.SingleAsync(row => row.SourceIntakeLineId == line.Id, Token);
        Assert.Equal((product.Id, owner.BranchId, new DateOnly(2099, 12, 31), 12.125000000001m),
            (lot.BusinessProductId, lot.BranchId, lot.ExpirationDate!.Value, lot.QuantityAvailableBase));
        Assert.Null(lot.SourcePurchaseLineId);
        Assert.False(await after.InventoryOpenings.AnyAsync(Token));
        Assert.Equal(1, await after.Purchases.CountAsync(Token));
        var movement = await after.StockMovements.SingleAsync(row => row.InventoryLotId == lot.Id, Token);
        Assert.Equal((StockMovementType.Intake, owner.UserId, 12.125000000001m), (movement.MovementType, movement.ActorId, movement.QuantityDeltaBase));
        Assert.Equal(1, await after.AuditLogs.CountAsync(row => row.EntityId == document && row.Action == AuditAction.StockIntakeReceived, Token));
        output.WriteLine("B02 OPENING PASS");
    }
}
