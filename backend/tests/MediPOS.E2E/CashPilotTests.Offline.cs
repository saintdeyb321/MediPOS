using System.Text.Json;
using MediPOS.Domain.Modules.AuditSupport;
using MediPOS.Domain.Modules.Inventory;
using MediPOS.Domain.Modules.SalesPos;
using MediPOS.IntegrationTests.Modules.IdentityAccess;
using MediPOS.IntegrationTests.Modules.TenancyLicensing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Playwright;
using static Microsoft.Playwright.Assertions;

namespace MediPOS.E2E;

public sealed partial class CashPilotTests
{
    private async Task RunIntegratedOfflinePosAsync(BrowserHost host, PostgreSqlFixture database, PilotTrace trace)
    {
        output.WriteLine("B02 PWA POS START");
        trace.Enter("PWA_POS_PREPARE");
        var (owner, _, other) = await SeedAsync(database);
        var (cashier, product, _, lot) = await SeedPosAsync(database, owner);
        var workspace = host.Origin + Workspace(cashier);
        var pos = workspace + "/ventas";
        await using var browser = await host.NewBrowserContextAsync(serviceWorkers: true);
        var page = await ClientAsync(browser);
        var cash = await OpenFromUiAsync(page, cashier, "10");
        await GoToAsync(page, pos);
        await Expect(page.GetByText("Contingencia preparada", new() { Exact = true })).ToBeVisibleAsync();

        // An independent installation keeps its own valid download before the first one consumes the last stock.
        await using var second = await host.NewBrowserContextAsync(serviceWorkers: true);
        var conflicting = await ClientAsync(second);
        await GoToAsync(conflicting, pos);
        await Expect(conflicting.GetByText("Contingencia preparada", new() { Exact = true })).ToBeVisibleAsync();

        trace.Enter("PWA_POS_QUEUE");
        await browser.SetOfflineAsync(true);
        await Expect(page.GetByRole(AriaRole.Heading, new() { Name = "Punto de venta sin conexión", Exact = true })).ToBeVisibleAsync();
        await AddLineAsync(page, "25");
        var shell = await page.ReloadAsync();
        Assert.NotNull(shell);
        Assert.True(shell.FromServiceWorker);
        await Expect(page).ToHaveURLAsync(pos);
        await Expect(page.GetByLabel("Cantidad 1", new() { Exact = true })).ToHaveCountAsync(0);
        await AddLineAsync(page, "25");
        await QueueAsync(page, "53.125");
        await page.ReloadAsync();
        await Expect(page.GetByRole(AriaRole.Cell, new() { Name = "Pendiente: sin confirmar", Exact = true })).ToHaveCountAsync(1);
        await using (var before = database.CreateContext(cashier.TenantId))
            Assert.Empty(await before.Sales.ToArrayAsync(Token));

        await second.SetOfflineAsync(true);
        await AddLineAsync(conflicting, "1");
        await QueueAsync(conflicting, "2.125");
        await conflicting.GotoAsync(host.Origin + Workspace(other) + "/ventas");
        await Expect(conflicting.GetByText("No hay una preparación vigente", new() { Exact = true })).ToBeVisibleAsync();
        await Expect(conflicting.GetByLabel("Buscar en catálogo descargado")).ToHaveCountAsync(0);
        await conflicting.GotoAsync(host.Origin + Workspace(other) + "/inventario");
        await Expect(Button(conflicting, "Guardar una vez en outbox local")).ToHaveCountAsync(0);

        trace.Enter("PWA_POS_REPLAY");
        var endpoint = host.Origin + $"/api/tenants/{cashier.TenantId:D}/sync/batches";
        var attempts = new System.Collections.Concurrent.ConcurrentQueue<(Guid Id, string Hash)>();
        page.Request += (_, request) =>
        {
            if (request.Url != endpoint || request.Method != "POST") return;
            using var body = JsonDocument.Parse(request.PostData!);
            var envelope = Assert.Single(body.RootElement.GetProperty("events").EnumerateArray());
            Assert.Equal(2, envelope.GetProperty("schemaVersion").GetInt32());
            attempts.Enqueue((envelope.GetProperty("eventId").GetGuid(), envelope.GetProperty("payloadHash").GetString()!));
        };
        // Keep the real browser/TLS/proxy transport. Suppress only delivery of the first successful response to React.
        await page.EvaluateAsync("""
            endpoint => {
              const send = window.fetch.bind(window);
              let lost = false;
              window.fetch = async (input, init) => {
                const response = await send(input, init);
                if (!lost && response.status === 200 && (init?.method === 'POST' || input?.method === 'POST') &&
                    new URL(input?.url ?? input, location.origin).href === endpoint) {
                  lost = true;
                  sessionStorage.setItem('b02-offline-ack-lost', 'true');
                  throw new TypeError('Synthetic loss after real server response');
                }
                return response;
              };
            }
            """, endpoint);
        var responseTask = page.WaitForResponseAsync(response => response.Url == endpoint && response.Request.Method == "POST");
        await browser.SetOfflineAsync(false);
        var upstream = await responseTask;
        Assert.Equal(200, upstream.Status);
        var accept = Assert.Single((await upstream.JsonAsync())!.Value.GetProperty("results").EnumerateArray());
        Assert.Equal("accepted", accept.GetProperty("status").GetString());
        var saleId = accept.GetProperty("resultReferenceId").GetGuid();
        await page.WaitForFunctionAsync("() => sessionStorage.getItem('b02-offline-ack-lost') === 'true'");
        await GoToAsync(page, workspace + "/sincronizacion");
        // A manual consultation is also safe if the automatic backoff has not finished.
        await Button(page, "Conciliar pendientes originales").ClickAsync();
        await Expect(page.GetByRole(AriaRole.Cell, new() { Name = "Aceptada por el servidor", Exact = true })).ToBeVisibleAsync(new() { Timeout = 20_000 });
        Assert.True(attempts.Count >= 2);
        Assert.True(attempts.TryPeek(out var original));
        Assert.All(attempts, attempt => Assert.Equal(original, attempt));
        await page.GetByRole(AriaRole.Link, new() { Name = "Consultar venta y ticket con conexión", Exact = true }).ClickAsync();
        await Expect(page.GetByRole(AriaRole.Article, new() { Name = "Ticket interno" })).ToContainTextAsync("CONFIRMADA");

        trace.Enter("PWA_POS_CONFLICT");
        await second.SetOfflineAsync(false);
        await GoToAsync(conflicting, workspace + "/sincronizacion");
        await Expect(conflicting.GetByRole(AriaRole.Cell, new() { Name = "Conflicto: no se registró venta", Exact = true })).ToBeVisibleAsync(new() { Timeout = 20_000 });

        trace.Enter("PWA_POS_REVOCATION");
        await GoToAsync(page, workspace + "/sincronizacion");
        await Button(page, "Revocar este dispositivo").ClickAsync();
        await Expect(page.GetByText("Dispositivo revocado.", new() { Exact = false })).ToBeVisibleAsync();
        await browser.SetOfflineAsync(true);
        await page.GotoAsync(pos);
        await Expect(page.GetByText("No hay una preparación vigente", new() { Exact = true })).ToBeVisibleAsync();
        await Expect(Button(page, "Guardar una vez en outbox local")).ToHaveCountAsync(0);
        await browser.SetOfflineAsync(false);

        trace.Enter("PWA_POS_PERSISTENCE");
        await using var persisted = database.CreateContext(cashier.TenantId);
        var sale = Assert.Single(await persisted.Sales.ToArrayAsync(Token));
        Assert.Equal((saleId, cash, 53.125m), (sale.Id, sale.CashSessionId, sale.TotalAmount));
        var payment = Assert.Single(await persisted.SalePayments.Where(row => row.SaleId == saleId).ToArrayAsync(Token));
        Assert.Equal((PaymentMethod.Cash, 53.125m), (payment.Method, payment.Amount));
        Assert.Equal(0m, await persisted.InventoryLots.Where(row => row.Id == lot).Select(row => row.QuantityAvailableBase).SingleAsync(Token));
        Assert.Equal(-25m, (await persisted.StockMovements.SingleAsync(row => row.BusinessProductId == product && row.MovementType == StockMovementType.Sale, Token)).QuantityDeltaBase);
        Assert.Single(await persisted.AuditLogs.Where(row => row.EntityId == saleId && row.Action == AuditAction.SaleConfirmed && row.ActorId == cashier.UserId).ToArrayAsync(Token));
        Assert.Equal(2, await persisted.SyncEvents.CountAsync(Token));
        output.WriteLine("B02 PWA POS PASS");

        async Task<IPage> ClientAsync(IBrowserContext context)
        {
            var client = await context.NewPageAsync();
            await GoToAsync(client, host.Origin + "/");
            await client.WaitForFunctionAsync("() => navigator.serviceWorker.getRegistration('/').then(r => r?.active?.state === 'activated')");
            await client.ReloadAsync();
            Assert.True(await client.EvaluateAsync<bool>("() => navigator.serviceWorker.controller !== null"));
            await host.SignInPageAsync(client, cashier.UserId);
            await GoToAsync(client, workspace + "/caja");
            return client;
        }
    }

    private static async Task AddLineAsync(IPage page, string quantity)
    {
        await page.GetByLabel("Buscar en catálogo descargado", new() { Exact = true }).FillAsync("POS-B02");
        await page.GetByRole(AriaRole.Button, new() { NameRegex = new("^Unidad · minorista") }).ClickAsync();
        await page.GetByLabel("Cantidad 1", new() { Exact = true }).FillAsync(quantity);
    }

    private static async Task QueueAsync(IPage page, string amount)
    {
        await page.GetByLabel("Importe declarado, sin procesamiento externo", new() { Exact = true }).FillAsync(amount);
        await page.GetByRole(AriaRole.Checkbox, new() { NameRegex = new("autorizo guardar este evento") }).CheckAsync();
        await Button(page, "Guardar una vez en outbox local").ClickAsync();
        await Expect(page.GetByRole(AriaRole.Cell, new() { Name = "Pendiente: sin confirmar", Exact = true })).ToHaveCountAsync(1);
    }
}
