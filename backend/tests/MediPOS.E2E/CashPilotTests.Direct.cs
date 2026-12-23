using MediPOS.Domain.Modules.AuditSupport;
using MediPOS.Domain.Modules.Inventory;
using MediPOS.Domain.Modules.Purchasing;
using MediPOS.Domain.Modules.SalesPos;
using MediPOS.IntegrationTests.Modules.IdentityAccess;
using MediPOS.IntegrationTests.Modules.TenancyLicensing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Playwright;
using static Microsoft.Playwright.Assertions;

namespace MediPOS.E2E;

public sealed partial class CashPilotTests
{
    private async Task RunDirectAsync(BrowserHost host, IBrowserContext ownerBrowser, IPage purchasePage,
        PostgreSqlFixture database, IdentityAccessTestSetup.Setup owner, IBrowserContext outsideTenant)
    {
        var (actor, product, pack, originalLot) = await SeedPosAsync(database, owner);
        var tenantApi = $"/api/tenants/{owner.TenantId:D}";
        var workspace = host.Origin + Workspace(owner) + "/abastecimiento";
        output.WriteLine("B02 DIRECT RECEIPT START");
        await GoToAsync(purchasePage, workspace);
        await Button(purchasePage, "Nuevo ingreso").ClickAsync();
        await Button(purchasePage, "Siguiente").ClickAsync();
        await purchasePage.GetByLabel("Identificador de ingreso").FillAsync("B02-RECEIPT");
        await Button(purchasePage, "Siguiente").ClickAsync();
        await ChooseIntakeProductAsync(purchasePage, "POS-B02", PosProduct);
        var editor = purchasePage.GetByRole(AriaRole.Dialog, new() { Name = "Editar partida", Exact = true });
        await editor.GetByLabel("Presentación de ingreso").SelectOptionAsync(pack.ToString("D"));
        await editor.GetByLabel("Cantidad", new() { Exact = true }).FillAsync("0.2");
        await editor.GetByLabel("Costo por presentación (S/)").FillAsync("6.25");
        await editor.GetByRole(AriaRole.Button, new() { Name = "Guardar", Exact = true }).ClickAsync();
        Guid intakeId = default;
        var receipts = await LosePostAfterCommitAsync(purchasePage, host.Origin + tenantApi + "/stock-intakes/v2",
            Button(purchasePage, "Guardar ingreso"), result => intakeId = result.GetProperty("id").GetGuid(), 201);
        Assert.NotEqual(Guid.Empty, intakeId);
        await Expect(Button(purchasePage, "Consultar constancia original")).ToBeEnabledAsync();
        await GoToAsync(purchasePage, workspace);
        await Button(purchasePage, "Ver ingreso confirmado").ClickAsync();
        var entry = purchasePage.GetByRole(AriaRole.Row).Filter(new() { HasText = "B02-RECEIPT" });
        await Expect(entry).ToBeVisibleAsync();
        await GetAsync(host, outsideTenant, tenantApi + $"/stock-intakes/{intakeId:D}", 403);
        string lotCode;
        await using (var pending = database.CreateContext(owner.TenantId))
        {
            var intake = await pending.StockIntakes.SingleAsync(row => row.Id == intakeId, Token);
            Assert.Null(intake.DistributedAt);
            var line = await pending.StockIntakeLines.SingleAsync(row => row.IntakeId == intakeId, Token);
            Assert.Equal((product, pack, 2m, 6.25m),
                (line.BusinessProductId, line.ProductUnitId, line.QuantityBase, line.Cost!.Value));
            lotCode = line.LotCode;
            Assert.False(await pending.InventoryLots.AnyAsync(row => row.SourceIntakeLineId == line.Id, Token));
        }
        await entry.GetByRole(AriaRole.Button, new() { Name = "Distribuir", Exact = true }).ClickAsync();
        await purchasePage.GetByRole(AriaRole.Button, new() { NameRegex = new("^Repartir .* en unidades de venta$") }).ClickAsync();
        string ownerBranch;
        await using (var directory = database.CreateContext(owner.TenantId))
            ownerBranch = await directory.Branches.Where(row => row.Id == owner.BranchId).Select(row => row.Name).SingleAsync(Token);
        await purchasePage.GetByLabel($"{lotCode} en {ownerBranch}", new() { Exact = true }).FillAsync("2");
        await purchasePage.GetByLabel("Mercadería disponible en las sucursales indicadas").CheckAsync();
        await Button(purchasePage, "Confirmar distribución").ClickAsync();
        await Button(purchasePage, "Ver ingreso confirmado").ClickAsync();
        await Expect(purchasePage.GetByText("Ingresado", new() { Exact = true })).ToBeVisibleAsync();
        await using (var observed = database.CreateContext(owner.TenantId))
        {
            var line = await observed.StockIntakeLines.SingleAsync(row => row.IntakeId == intakeId, Token);
            var lot = await observed.InventoryLots.SingleAsync(row => row.SourceIntakeLineId == line.Id, Token);
            Assert.Equal(lotCode, line.LotCode);
            Assert.Matches(@"^\d{8}-LOT-001$", line.LotCode);
            Assert.Equal((product, owner.BranchId, 2m), (lot.BusinessProductId, lot.BranchId, lot.QuantityAvailableBase));
            Assert.Null(lot.BatchNumber);
            Assert.Equal(2m, await observed.StockMovements.Where(row => row.InventoryLotId == lot.Id).Select(row => row.QuantityDeltaBase).SingleAsync(Token));
            Assert.Equal(owner.UserId, await observed.AuditLogs.Where(row => row.EntityId == intakeId && row.Action == AuditAction.StockIntakeReceived).Select(row => row.ActorId).SingleAsync(Token));
            Assert.Equal(owner.UserId, await observed.AuditLogs.Where(row => row.EntityId == intakeId && row.Action == AuditAction.StockIntakeDistributed).Select(row => row.ActorId).SingleAsync(Token));
        }
        Assert.Equal(1, receipts());
        output.WriteLine("B02 DIRECT RECEIPT PASS");

        await RunDirectCheckoutAsync(host, database, actor, product, pack, originalLot, outsideTenant);
    }

    private static async Task ChooseIntakeProductAsync(IPage page, string lookup, string name)
    {
        await page.GetByRole(AriaRole.Combobox, new() { Name = "Buscar producto", Exact = true }).FillAsync(lookup);
        await page.GetByRole(AriaRole.Option, new() { NameRegex = new(System.Text.RegularExpressions.Regex.Escape(name)) }).ClickAsync();
        await Expect(page.GetByRole(AriaRole.Dialog, new() { Name = "Editar partida", Exact = true })).ToBeVisibleAsync();
    }

    private async Task RunDirectCheckoutAsync(BrowserHost host, PostgreSqlFixture database, IdentityAccessTestSetup.Setup actor,
        Guid product, Guid pack, Guid originalLot, IBrowserContext outsideTenant)
    {
        output.WriteLine("B02 DIRECT CHECKOUT START");
        var phase = DirectCheckoutStep.Drawer;
        output.WriteLine($"B02 DIRECT CHECKOUT PHASE {PhaseCode(phase)} START");
        try
        {
            await CheckoutAsync();
            output.WriteLine($"B02 DIRECT CHECKOUT PHASE {PhaseCode(phase)} PASS");
        }
        catch
        {
            output.WriteLine($"B02 DIRECT CHECKOUT PHASE {PhaseCode(phase)} FAIL");
            throw;
        }
        output.WriteLine("B02 DIRECT CHECKOUT PASS");

        void Enter(DirectCheckoutStep next)
        {
            output.WriteLine($"B02 DIRECT CHECKOUT PHASE {PhaseCode(phase)} PASS");
            phase = next;
            output.WriteLine($"B02 DIRECT CHECKOUT PHASE {PhaseCode(phase)} START");
        }

        async Task CheckoutAsync()
        {
            await using var buyer = await host.NewBrowserContextAsync();
            await host.SignInAsync(buyer, actor.UserId);
            var page = await buyer.NewPageAsync();
            var workspace = host.Origin + Workspace(actor);
            var api = BranchApi(actor);
            await GoToAsync(page, workspace + "/caja");
            var cash = await OpenFromUiAsync(page, actor, "10.01", verifyCentPrecision: true);
            await GoToAsync(page, workspace + "/ventas");
            Enter(DirectCheckoutStep.Choice);
            await AddPackAsync();
            var navigation = page.GetByRole(AriaRole.Navigation, new() { Name = "Navegación principal", Exact = true });
            Enter(DirectCheckoutStep.NavToCash);
            await navigation.GetByRole(AriaRole.Link, new() { Name = "Arqueos y cajas", Exact = true }).ClickAsync();
            await Expect(page).ToHaveURLAsync(workspace + "/caja");
            Enter(DirectCheckoutStep.NavToPos);
            await navigation.GetByRole(AriaRole.Link, new() { Name = "Punto de venta", Exact = true }).ClickAsync();
            await Expect(page).ToHaveURLAsync(workspace + "/ventas");
            Enter(DirectCheckoutStep.CartRetained);
            await Expect(page.GetByText("Ver carrito · 1 líneas", new() { Exact = true })).ToBeAttachedAsync();
            Enter(DirectCheckoutStep.UnsentReload);
            await page.ReloadAsync();
            await Expect(page.GetByText("Ver carrito · 0 líneas", new() { Exact = true })).ToBeAttachedAsync();
            await using (var before = database.CreateContext(actor.TenantId))
                Assert.False(await before.Sales.AnyAsync(Token));

            Enter(DirectCheckoutStep.Payment);
            await AddPackAsync();
            await page.GetByLabel("Efectivo (S/)").FillAsync("5.00");
            await page.GetByLabel("Yape (S/)").FillAsync("16.20");
            Enter(DirectCheckoutStep.LostAck);
            Guid sale = default;
            var checkout = await LosePostAfterCommitAsync(page, host.Origin + api + "/checkout",
                Button(page, "Confirmar venta y registrar pagos"), result => sale = result.GetProperty("id").GetGuid(), 201);
            Assert.NotEqual(Guid.Empty, sale);
            await Expect(Button(page, "Consultar constancia del cobro original")).ToBeEnabledAsync();
            Enter(DirectCheckoutStep.Recovery);
            await page.ReloadAsync();
            var ticketResponse = await page.RunAndWaitForResponseAsync(
                () => Button(page, "Ver venta confirmada y ticket").ClickAsync(),
                response => response.Request.Method == "GET" && new Uri(response.Url).AbsolutePath == api + $"/sales/{sale:D}/ticket");
            Assert.Equal(200, ticketResponse.Status);
            Enter(DirectCheckoutStep.Ticket);
            var ticket = page.GetByRole(AriaRole.Article, new() { Name = "Ticket interno" });
            await Expect(ticket).ToContainTextAsync("CONFIRMADA");
            Enter(DirectCheckoutStep.Persistence);
            await using (var persisted = database.CreateContext(actor.TenantId))
            {
                Assert.Equal(sale, await persisted.Sales.Select(row => row.Id).SingleAsync(Token));
                Assert.Equal(17m, await persisted.InventoryLots.Where(row => row.BusinessProductId == product).SumAsync(row => row.QuantityAvailableBase, Token));
                var payments = await persisted.SalePayments.Where(row => row.SaleId == sale).ToListAsync(Token);
                Assert.Equal(5.00m, Assert.Single(payments, row => row.Method == PaymentMethod.Cash).Amount);
                Assert.Equal(16.20m, Assert.Single(payments, row => row.Method == PaymentMethod.Yape).Amount);
            }
            Enter(DirectCheckoutStep.Denial);
            await GetAsync(host, outsideTenant, api + $"/sales/{sale:D}", 403);
            Enter(DirectCheckoutStep.VoidClose);
            var closing = await CloseViaApiAsyncAfterVoid(host, buyer, page, actor, cash, api + $"/sales/{sale:D}");
            await Expect(ticket).ToContainTextAsync("ANULADA");
            Assert.Equal(10.01m, closing.GetProperty("expectedCashAmount").GetDecimal());
            Enter(DirectCheckoutStep.Reversed);
            await using var after = database.CreateContext(actor.TenantId);
            Assert.Equal(27m, await after.InventoryLots.Where(row => row.BusinessProductId == product).SumAsync(row => row.QuantityAvailableBase, Token));
            Assert.Equal(25m, await after.InventoryLots.Where(row => row.Id == originalLot).Select(row => row.QuantityAvailableBase).SingleAsync(Token));
            Assert.Equal(2, await after.SalePaymentReversals.CountAsync(row => row.SaleId == sale, Token));
            var debit = await after.StockMovements.SingleAsync(row => row.BusinessProductId == product && row.MovementType == StockMovementType.Sale, Token);
            var credit = await after.StockMovements.SingleAsync(row => row.ReversesStockMovementId == debit.Id, Token);
            credit.ValidateSaleReversal(debit);
            Assert.Equal(1, await after.AuditLogs.CountAsync(row => row.EntityId == sale && row.Action == AuditAction.SaleVoided && row.ActorId == actor.UserId, Token));
            Assert.Equal(1, checkout());

            async Task AddPackAsync()
            {
                await page.GetByRole(AriaRole.Searchbox).FillAsync("POS-B02");
                await Button(page, "Agregar " + PosProduct).ClickAsync();
                var chooser = page.GetByRole(AriaRole.Dialog, new() { Name = "Agregar al ticket" });
                await chooser.GetByRole(AriaRole.Combobox, new() { Name = "Presentación de " + PosProduct, Exact = true }).SelectOptionAsync(pack.ToString("D"));
                await chooser.GetByRole(AriaRole.Textbox, new() { NameRegex = new("Cantidad a agregar") }).FillAsync("1");
                await chooser.GetByRole(AriaRole.Button, new() { Name = "Agregar al ticket: " + PosProduct, Exact = true }).ClickAsync();
            }
        }
    }

    private enum DirectCheckoutStep { Drawer, Choice, NavToCash, NavToPos, CartRetained, UnsentReload, Payment, LostAck, Recovery, Ticket, Persistence, Denial, VoidClose, Reversed }
    private static string PhaseCode(DirectCheckoutStep phase) => phase.ToString().ToUpperInvariant();
}
