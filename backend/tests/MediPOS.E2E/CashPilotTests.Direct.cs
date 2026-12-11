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
        var ownerApi = BranchApi(owner);
        output.WriteLine("B02 DIRECT RECEIPT START");
        await GoToAsync(purchasePage, host.Origin + Workspace(owner) + "/compras");
        await Button(purchasePage, "Nueva recepción").ClickAsync();
        await purchasePage.GetByLabel("Referencia del comprobante (opcional)").FillAsync("B02-RECEIPT");
        await purchasePage.GetByLabel("Buscar producto por nombre, ingrediente o código").FillAsync("POS-B02");
        await Button(purchasePage, "Buscar productos").ClickAsync();
        await Button(purchasePage, "Consultar " + PosProduct).ClickAsync();
        await Button(purchasePage, "Usar producto consultado").ClickAsync();
        await purchasePage.GetByLabel("Presentación de compra").SelectOptionAsync(pack.ToString("D"));
        await purchasePage.GetByLabel("Cantidad de presentaciones").FillAsync("0.2");
        await purchasePage.GetByLabel("Costo por presentación (S/)").FillAsync("6.25");
        await purchasePage.GetByLabel("Número de lote").FillAsync("B02-DIRECT");
        await Button(purchasePage, "Agregar línea a la recepción").ClickAsync();
        Guid purchase = default;
        var receipts = await LosePostAfterCommitAsync(purchasePage, host.Origin + ownerApi + "/purchase-receipts",
            Button(purchasePage, "Confirmar recepción e ingresar stock"), result => purchase = result.GetProperty("id").GetGuid(), 201);
        Assert.NotEqual(Guid.Empty, purchase);
        await Expect(Button(purchasePage, "Consultar constancia de la recepción")).ToBeEnabledAsync();
        await purchasePage.ReloadAsync();
        await Button(purchasePage, "Ver recepción confirmada").ClickAsync();
        await Expect(purchasePage).ToHaveURLAsync(new System.Text.RegularExpressions.Regex($"[?&]purchase={purchase:D}"));
        await GetAsync(host, outsideTenant, ownerApi + $"/purchases/{purchase:D}", 403);
        await using (var observed = database.CreateContext(owner.TenantId))
        {
            Assert.Equal(PurchaseStatus.Confirmed, await observed.Purchases.Where(row => row.Id == purchase).Select(row => row.Status).SingleAsync(Token));
            var line = await observed.PurchaseLines.SingleAsync(row => row.PurchaseId == purchase, Token);
            Assert.Equal((2m, 6.25m), (line.BaseQuantity, line.UnitCost));
            var lot = await observed.InventoryLots.SingleAsync(row => row.SourcePurchaseLineId == line.Id, Token);
            Assert.Equal(("B02-DIRECT", 2m), (lot.BatchNumber, lot.QuantityAvailableBase));
            Assert.Equal(2m, await observed.StockMovements.Where(row => row.InventoryLotId == lot.Id).Select(row => row.QuantityDeltaBase).SingleAsync(Token));
            Assert.Equal(owner.UserId, await observed.AuditLogs.Where(row => row.EntityId == purchase && row.Action == AuditAction.PurchaseConfirmed).Select(row => row.ActorId).SingleAsync(Token));
        }
        Assert.Equal(1, receipts());
        output.WriteLine("B02 DIRECT RECEIPT PASS");

        await RunDirectCheckoutAsync(host, database, actor, product, pack, originalLot, outsideTenant);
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
            var cash = await OpenFromUiAsync(page, actor, "10.0001");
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
            await page.GetByLabel("Efectivo (S/)").FillAsync("5.0001");
            await page.GetByLabel("Yape (S/)").FillAsync("16.2499");
            Enter(DirectCheckoutStep.LostAck);
            Guid sale = default;
            var checkout = await LosePostAfterCommitAsync(page, host.Origin + api + "/checkout",
                Button(page, "Confirmar venta y registrar pagos"), result => sale = result.GetProperty("id").GetGuid(), 201);
            Assert.NotEqual(Guid.Empty, sale);
            await Expect(Button(page, "Consultar constancia del cobro original")).ToBeEnabledAsync();
            Enter(DirectCheckoutStep.Recovery);
            await page.ReloadAsync();
            await Button(page, "Ver venta confirmada y ticket").ClickAsync();
            Enter(DirectCheckoutStep.Ticket);
            var ticket = page.GetByRole(AriaRole.Article, new() { Name = "Ticket interno" });
            await Expect(ticket).ToContainTextAsync("CONFIRMADA");
            Enter(DirectCheckoutStep.Persistence);
            await using (var persisted = database.CreateContext(actor.TenantId))
            {
                Assert.Equal(sale, await persisted.Sales.Select(row => row.Id).SingleAsync(Token));
                Assert.Equal(17m, await persisted.InventoryLots.Where(row => row.BusinessProductId == product).SumAsync(row => row.QuantityAvailableBase, Token));
                var payments = await persisted.SalePayments.Where(row => row.SaleId == sale).ToListAsync(Token);
                Assert.Equal(5.0001m, Assert.Single(payments, row => row.Method == PaymentMethod.Cash).Amount);
                Assert.Equal(16.2499m, Assert.Single(payments, row => row.Method == PaymentMethod.Yape).Amount);
            }
            Enter(DirectCheckoutStep.Denial);
            await GetAsync(host, outsideTenant, api + $"/sales/{sale:D}", 403);
            Enter(DirectCheckoutStep.VoidClose);
            var closing = await CloseViaApiAsyncAfterVoid(host, buyer, page, actor, cash, api + $"/sales/{sale:D}");
            await Expect(ticket).ToContainTextAsync("ANULADA");
            Assert.Equal(10.0001m, closing.GetProperty("expectedCashAmount").GetDecimal());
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
