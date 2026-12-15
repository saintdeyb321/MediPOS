using MediPOS.Domain.Modules.AuditSupport;
using MediPOS.Domain.Modules.Inventory;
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
        var (actor, product, _, _) = await SeedPosAsync(database, owner);
        var path = BranchApi(owner) + "/inventory/openings";
        var workspace = host.Origin + Workspace(owner) + "/inventario";
        trace.Enter("OPENING_AUTH");
        await GetAsync(host, outsideTenant, path + "/template", 403, trace.Http);
        await using var employee = await host.NewBrowserContextAsync();
        await host.SignInAsync(employee, actor.UserId);
        await GetAsync(host, employee, path + "/template", 403, trace.Http);
        trace.Enter("OPENING_FORM");
        await GoToAsync(page, workspace);
        await Expect(page.GetByRole(AriaRole.Tab, new() { Name = "Existencias", Exact = true, Selected = true })).ToBeVisibleAsync();
        await Expect(page).ToHaveURLAsync(workspace);
        var openingDialog = page.GetByRole(AriaRole.Dialog, new() { Name = "Apertura de existencias", Exact = true });
        var pendingOpening = Button(page, "Revisar apertura pendiente");
        await Button(page, "Registrar existencias iniciales").ClickAsync();
        await Expect(openingDialog).ToBeVisibleAsync();
        await openingDialog.GetByText("Agregar filas manualmente", new() { Exact = true }).ClickAsync();
        await openingDialog.GetByLabel("Código del producto").FillAsync("POS-B02");
        await openingDialog.GetByLabel("Cantidad inicial en unidades base").FillAsync("12.125000000001");
        await openingDialog.GetByLabel("Costo por unidad base").FillAsync("0.5");
        await openingDialog.GetByLabel("Lote de apertura", new() { Exact = true }).FillAsync("B02-OPENING");
        await openingDialog.GetByLabel("Vencimiento del lote de apertura", new() { Exact = true }).FillAsync("2099-12-31");
        await openingDialog.GetByRole(AriaRole.Button, new() { Name = "Agregar al conteo", Exact = true }).ClickAsync();
        trace.Enter("OPENING_DECIMAL");
        var review = openingDialog.GetByRole(AriaRole.Table, new() { Name = "Filas revisadas antes de registrar existencias", Exact = true });
        foreach (var value in new[] { "12.125000000001", "0.5000", "B02-OPENING", "2099-12-31" })
            await Expect(review.GetByRole(AriaRole.Cell, new() { Name = value, Exact = true })).ToBeVisibleAsync();
        await using (var before = database.CreateContext(owner.TenantId))
            Assert.False(await before.InventoryOpenings.AnyAsync(Token));
        await openingDialog.GetByLabel("Referencia del conteo o documento de apertura").FillAsync("B02 conteo inicial");
        trace.Enter("OPENING_SUBMIT");
        Guid document = default;
        var confirmOpening = openingDialog.GetByRole(AriaRole.Button, new() { Name = "Confirmar ingreso de existencias iniciales", Exact = true });
        var posts = await LosePostAfterCommitAsync(page, host.Origin + path, confirmOpening,
            result => document = result.GetProperty("id").GetGuid(), 201);
        Assert.NotEqual(Guid.Empty, document);
        await Expect(Button(page, "Consultar constancia de apertura")).ToBeEnabledAsync();
        trace.Enter("OPENING_RECOVERY");
        await page.ReloadAsync();
        await Expect(pendingOpening).ToBeVisibleAsync();
        await pendingOpening.ClickAsync();
        await Expect(openingDialog).ToBeVisibleAsync();
        await Button(page, "Actualizar inventario con la apertura confirmada").ClickAsync();
        await Expect(openingDialog).ToBeHiddenAsync();
        await Expect(Button(page, "Consultar constancia de apertura")).ToHaveCountAsync(0);
        await Expect(pendingOpening).ToHaveCountAsync(0);
        await Expect(Button(page, "Registrar existencias iniciales")).ToBeEnabledAsync();
        Assert.Equal(1, posts());

        trace.Enter("OPENING_PERSISTENCE");
        await using var after = database.CreateContext(owner.TenantId);
        var opening = await after.InventoryOpenings.SingleAsync(Token);
        Assert.Equal((document, owner.UserId, owner.BranchId), (opening.Id, opening.ActorId, opening.BranchId));
        var line = await after.InventoryOpeningLines.SingleAsync(row => row.OpeningId == document, Token);
        Assert.Equal(0.5m, line.UnitCostBase);
        var lot = await after.InventoryLots.SingleAsync(row => row.SourceOpeningLineId == line.Id, Token);
        Assert.Equal((product, "B02-OPENING", new DateOnly(2099, 12, 31), 12.125000000001m),
            (lot.BusinessProductId, lot.BatchNumber, lot.ExpirationDate!.Value, lot.QuantityAvailableBase));
        Assert.Null(lot.SourcePurchaseLineId);
        Assert.Equal(1, await after.Purchases.CountAsync(Token));
        var movement = await after.StockMovements.SingleAsync(row => row.InventoryLotId == lot.Id, Token);
        Assert.Equal((StockMovementType.Opening, owner.UserId, 12.125000000001m), (movement.MovementType, movement.ActorId, movement.QuantityDeltaBase));
        Assert.Equal(1, await after.AuditLogs.CountAsync(row => row.EntityId == document && row.Action == AuditAction.InventoryOpened, Token));
        output.WriteLine("B02 OPENING PASS");
    }
}
