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
    private static readonly decimal[] CutoverSaleTotals = [2.12m, 2.12m, 21.20m];

    private async Task RunIntegratedOfflinePosAsync(BrowserHost host, PostgreSqlFixture database, PilotTrace trace)
    {
        output.WriteLine("B02 PWA POS START");
        trace.Enter("PWA_POS_SEED");
        var (owner, _, other) = await SeedAsync(database);
        var (cashier, product, _, lot) = await SeedPosAsync(database, owner);
        var workspace = host.Origin + Workspace(cashier);
        var pos = workspace + "/ventas";
        await using var browser = await host.NewBrowserContextAsync(serviceWorkers: true);
        trace.Enter("PWA_POS_SESSION");
        var page = await PreparePwaClientAsync(host, database, browser, cashier.UserId, trace);
        await GoToAsync(page, workspace + "/caja");
        trace.Enter("PWA_POS_DRAWER");
        await Expect(page.GetByRole(AriaRole.Heading, new() { Name = "Arqueos y cajas", Exact = true })).ToBeVisibleAsync();
        await Expect(Button(page, "Abrir caja")).ToBeVisibleAsync();
        var cash = await OpenFromUiAsync(page, cashier, "10", trace.Http);
        trace.Enter("PWA_POS_PREPARE");
        var registration = page.WaitForResponseAsync(response => response.Request.Method == "POST" &&
            new Uri(response.Url).AbsolutePath.EndsWith("/sync/devices", StringComparison.Ordinal));
        await GoToAsync(page, pos);
        Assert.True(await page.EvaluateAsync<bool>("() => navigator.serviceWorker.controller !== null"), "The POS document must be controlled by its Service Worker.");
        var registrationResponse = await registration;
        trace.Http(registrationResponse.Status);
        Assert.Equal(201, registrationResponse.Status);
        var registered = (await registrationResponse.JsonAsync())!.Value;
        Assert.Equal(cashier.BranchId, registered.GetProperty("branchId").GetGuid());
        Assert.Equal("active", registered.GetProperty("status").GetString());
        Assert.Equal(JsonValueKind.Null, registered.GetProperty("revokedAtUtc").ValueKind);
        Assert.True(registered.GetProperty("registeredAtUtc").TryGetDateTimeOffset(out _));
        await AwaitOfflinePreparationAsync(page);

        // An independent installation keeps its own valid download before the first one consumes the last stock.
        await using var second = await host.NewBrowserContextAsync(serviceWorkers: true);
        var conflicting = await PreparePwaClientAsync(host, database, second, cashier.UserId, trace);
        trace.Enter("PWA_POS_PREPARE");
        await GoToAsync(conflicting, pos);
        await AwaitOfflinePreparationAsync(conflicting);

        trace.Enter("PWA_POS_QUEUE");
        await browser.SetOfflineAsync(true);
        await Expect(page.GetByRole(AriaRole.Heading, new() { Name = "Punto de venta sin conexión", Exact = true })).ToBeVisibleAsync();
        await AddLineAsync(page, "25");
        await QueueAsync(page, "53.00");
        var shell = await page.ReloadAsync();
        Assert.NotNull(shell);
        Assert.True(shell.FromServiceWorker);
        await Expect(page).ToHaveURLAsync(pos);
        await Expect(page.GetByLabel("Cantidad 1", new() { Exact = true })).ToHaveCountAsync(0);
        await Expect(page.GetByText("Reconecta para verificar la vigencia antes de guardar otra venta.", new() { Exact = false })).ToBeVisibleAsync();
        await Expect(Button(page, "Guardar una vez en outbox local")).ToBeDisabledAsync();
        await Expect(page.GetByRole(AriaRole.Cell, new() { Name = "Pendiente: sin confirmar", Exact = true })).ToHaveCountAsync(1);
        await using (var before = database.CreateContext(cashier.TenantId))
            Assert.Empty(await before.Sales.ToArrayAsync(Token));

        await second.SetOfflineAsync(true);
        await AddLineAsync(conflicting, "1");
        await QueueAsync(conflicting, "2.12");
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
        trace.Enter("PWA_POS_REPLAY_ARM");
        await DropFirstResponseAsync(page, endpoint, 200, "b02-offline-ack-lost");
        var responseTask = page.WaitForResponseAsync(response => response.Url == endpoint && response.Request.Method == "POST");
        trace.Enter("PWA_POS_REPLAY_RECONNECT");
        await browser.SetOfflineAsync(false);
        trace.Enter("PWA_POS_REPLAY_POST");
        var upstream = await responseTask;
        trace.Http(upstream.Status);
        Assert.Equal(200, upstream.Status);
        trace.Enter("PWA_POS_REPLAY_RECEIPT");
        var receipt = await ObserveDroppedResponseAsync(page, "b02-offline-ack-lost");
        var accept = Assert.Single(receipt.GetProperty("results").EnumerateArray());
        Assert.Equal("accepted", accept.GetProperty("status").GetString());
        var saleId = accept.GetProperty("resultReferenceId").GetGuid();
        trace.Enter("PWA_POS_REPLAY_ACK");
        Assert.True(attempts.TryPeek(out var original));
        await using (var committed = database.CreateContext(cashier.TenantId))
        {
            var acceptedEvent = Assert.Single(await committed.SyncEvents.Where(row => row.EventId == original.Id).ToArrayAsync(Token));
            Assert.Equal((original.Hash, "accepted", saleId), (acceptedEvent.PayloadHash, acceptedEvent.ProcessingStatus, acceptedEvent.ResultReferenceId!.Value));
            Assert.Single(await committed.Sales.Where(row => row.Id == saleId).ToArrayAsync(Token));
        }
        trace.Enter("PWA_POS_REPLAY_SYNC_PAGE");
        await GoToAsync(page, workspace + "/sincronizacion", trace.Http);
        // A manual consultation is also safe if the automatic backoff has not finished.
        trace.Enter("PWA_POS_REPLAY_RECONCILE");
        await Button(page, "Conciliar pendientes originales").ClickAsync();
        trace.Enter("PWA_POS_REPLAY_ACCEPTED");
        await Expect(page.GetByRole(AriaRole.Cell, new() { Name = "Aceptada por el servidor", Exact = true })).ToBeVisibleAsync(new() { Timeout = 20_000 });
        trace.Enter("PWA_POS_REPLAY_ATTEMPTS");
        Assert.True(attempts.Count >= 2);
        Assert.All(attempts, attempt => Assert.Equal(original, attempt));
        trace.Enter("PWA_POS_REPLAY_TICKET");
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
        Assert.Equal((saleId, cash, 53m), (sale.Id, sale.CashSessionId, sale.TotalAmount));
        var payment = Assert.Single(await persisted.SalePayments.Where(row => row.SaleId == saleId).ToArrayAsync(Token));
        Assert.Equal((PaymentMethod.Cash, 53m), (payment.Method, payment.Amount));
        Assert.Equal(0m, await persisted.InventoryLots.Where(row => row.Id == lot).Select(row => row.QuantityAvailableBase).SingleAsync(Token));
        Assert.Equal(-25m, (await persisted.StockMovements.SingleAsync(row => row.BusinessProductId == product && row.MovementType == StockMovementType.Sale, Token)).QuantityDeltaBase);
        Assert.Single(await persisted.AuditLogs.Where(row => row.EntityId == saleId && row.Action == AuditAction.SaleConfirmed && row.ActorId == cashier.UserId).ToArrayAsync(Token));
        Assert.Equal(2, await persisted.SyncEvents.CountAsync(Token));
        output.WriteLine("B02 PWA POS PASS");

    }

    private async Task RunOfflineCutoverAsync(BrowserHost host, PostgreSqlFixture database, PilotTrace trace)
    {
        trace.Enter("PWA_POS_RESTART");
        await host.StopApiAsync(Token);
        await host.StartApiAsync(pricing: false, Token);
        var (owner, _, _) = await SeedAsync(database);
        var (cashier, product, pack, lot) = await SeedPosAsync(database, owner, "Categoría POS B02 transición");
        var workspace = host.Origin + Workspace(cashier);
        var pos = workspace + "/ventas";
        var root = $"/api/tenants/{cashier.TenantId:D}/sync";
        await using var browser = await host.NewBrowserContextAsync(serviceWorkers: true);
        var page = await PreparePwaClientAsync(host, database, browser, cashier.UserId, trace);
        await GoToAsync(page, workspace + "/caja");
        var cash = await OpenFromUiAsync(page, cashier, "10", trace.Http);
        await GoToAsync(page, pos);
        await AwaitOfflinePreparationAsync(page);
        await browser.SetOfflineAsync(true);
        await AddLineAsync(page, "1", version: 1);
        await QueueAsync(page, "2.12");
        var before = await InspectLocalOutboxAsync(page);
        var v1 = Assert.Single(before.GetProperty("rows").EnumerateArray());
        var original = v1.GetProperty("envelope");
        Assert.Equal(1, original.GetProperty("schemaVersion").GetInt32());
        var stored = before.GetProperty("lease");
        Assert.Equal(1, stored.GetProperty("catalogVersion").GetInt32());
        var device = stored.GetProperty("device").GetProperty("deviceId").GetGuid();

        await host.StopApiAsync(Token);
        await browser.SetOfflineAsync(false);
        // Chromium has a network interface, but the real loopback listener is stopped.
        Assert.True(await page.EvaluateAsync<bool>("""
            async () => {
              try { await fetch('/health/ready', { cache: 'no-store' }); return false; }
              catch { return true; }
            }
            """));
        var fallback = await page.ReloadAsync();
        Assert.NotNull(fallback);
        Assert.True(fallback.FromServiceWorker);
        await Expect(page.GetByRole(AriaRole.Cell, new() { Name = "Pendiente: sin confirmar", Exact = true })).ToHaveCountAsync(1);
        AssertUnchangedOfflineEnvelope(original,
            Assert.Single((await InspectLocalOutboxAsync(page)).GetProperty("rows").EnumerateArray()).GetProperty("envelope"));
        await using (var stopped = database.CreateContext(cashier.TenantId))
            Assert.Empty(await stopped.Sales.ToArrayAsync(Token));
        output.WriteLine("B02 PWA POS RESTART PASS");

        trace.Enter("PWA_POS_UPGRADE_RESTART");
        await host.StartApiAsync(pricing: true, Token);
        // The in-memory session store is new. Reauthenticate the same actor in the same browser profile.
        await GoToAsync(page, host.Origin + "/");
        trace.Enter("PWA_POS_UPGRADE_SESSION");
        var expired = await page.EvaluateAsync<int>("async () => (await fetch('/auth/me', { cache: 'no-store' })).status");
        trace.Http(expired);
        Assert.Equal(401, expired);
        await SignInPersonalOwnerAsync(host, database, page, cashier.UserId);
        trace.Enter("PWA_POS_UPGRADE_RESYNC");
        var cursor = Uri.EscapeDataString(stored.GetProperty("cursor").GetString()!);
        var changePath = root + $"/devices/{device:D}/catalog/changes?branchId={cashier.BranchId:D}&pageSize=100&catalogVersion=2&cursor={cursor}";
        var change = await page.EvaluateAsync<JsonElement>("""
            async path => {
              const response = await fetch(path, { cache: 'no-store' });
              const { schemaVersion, requiresFullResync } = await response.json();
              return { status: response.status, schemaVersion, requiresFullResync };
            }
            """, changePath);
        var changeStatus = change.GetProperty("status").GetInt32();
        trace.Http(changeStatus);
        Assert.Equal(200, changeStatus);
        trace.Enter("PWA_POS_UPGRADE_SCHEMA");
        Assert.Equal(2, change.GetProperty("schemaVersion").GetInt32());
        trace.Enter("PWA_POS_UPGRADE_RESYNC_REQUIRED");
        Assert.True(change.GetProperty("requiresFullResync").GetBoolean());
        trace.Enter("PWA_POS_UPGRADE_CATALOG_READY");
        await GoToAsync(page, pos);
        await AwaitOfflinePreparationAsync(page);
        trace.Enter("PWA_POS_UPGRADE_CATALOG_VERSION");
        var upgraded = await InspectLocalOutboxAsync(page);
        Assert.Equal(2, upgraded.GetProperty("lease").GetProperty("catalogVersion").GetInt32());
        trace.Enter("PWA_POS_UPGRADE_DEVICE");
        Assert.Equal(device, upgraded.GetProperty("lease").GetProperty("device").GetProperty("deviceId").GetGuid());
        trace.Enter("PWA_POS_UPGRADE_ENVELOPE_V1");
        AssertUnchangedOfflineEnvelope(original, Assert.Single(upgraded.GetProperty("rows").EnumerateArray()).GetProperty("envelope"));
        trace.Enter("PWA_POS_UPGRADE_RECONCILE_V1");
        await GoToAsync(page, workspace + "/sincronizacion");
        var accepted = page.GetByRole(AriaRole.Cell, new() { Name = "Aceptada por el servidor", Exact = true });
        await Expect(accepted).ToHaveCountAsync(1, new() { Timeout = 20_000 });

        trace.Enter("PWA_POS_UPGRADE_QUEUE_V2");
        await GoToAsync(page, pos);
        await AwaitOfflinePreparationAsync(page);
        await browser.SetOfflineAsync(true);
        await AddLineAsync(page, "1");
        await QueueAsync(page, "2.12");
        trace.Enter("PWA_POS_UPGRADE_ENVELOPE_V2");
        var after = (await InspectLocalOutboxAsync(page)).GetProperty("rows").EnumerateArray().Select(row => row.GetProperty("envelope")).ToArray();
        Assert.Equal(2, after.Length);
        var v2 = Assert.Single(after, row => row.GetProperty("schemaVersion").GetInt32() == 2);
        Assert.NotEqual(original.GetProperty("eventId").GetGuid(), v2.GetProperty("eventId").GetGuid());
        trace.Enter("PWA_POS_UPGRADE_ENVELOPE_V1_RETAINED");
        AssertUnchangedOfflineEnvelope(original, Assert.Single(after, row => row.GetProperty("schemaVersion").GetInt32() == 1));
        trace.Enter("PWA_POS_UPGRADE_RECONCILE_V2");
        await browser.SetOfflineAsync(false);
        await GoToAsync(page, workspace + "/sincronizacion");
        await Expect(accepted).ToHaveCountAsync(2, new() { Timeout = 20_000 });
        output.WriteLine("B02 PWA POS UPGRADE PASS");

        trace.Enter("PWA_POS_ONLINE_ACK");
        await GoToAsync(page, pos);
        await AwaitOfflinePreparationAsync(page);
        await AddOnlinePackAsync(page, pack);
        await browser.SetOfflineAsync(true);
        await Expect(page.GetByRole(AriaRole.Heading, new() { Name = "Punto de venta sin conexión", Exact = true })).ToBeVisibleAsync();
        await Expect(page.GetByLabel("Cantidad 1", new() { Exact = true })).ToHaveCountAsync(0);
        Assert.Equal(2, (await InspectLocalOutboxAsync(page)).GetProperty("rows").GetArrayLength());
        await browser.SetOfflineAsync(false);
        await GoToAsync(page, pos);
        await Expect(page.GetByText("Ver carrito · 0 líneas", new() { Exact = true })).ToBeAttachedAsync();
        await AddOnlinePackAsync(page, pack);
        await page.GetByLabel("Efectivo (S/)").FillAsync("21.20");
        var checkoutPath = BranchApi(cashier) + "/checkout";
        var endpoint = host.Origin + checkoutPath;
        var posts = 0;
        page.Request += (_, request) => { if (request.Url == endpoint && request.Method == "POST") Interlocked.Increment(ref posts); };
        await DropFirstResponseAsync(page, endpoint, 201, "b02-online-ack-lost");
        var checkout = await ResponseAsync(page, checkoutPath, Button(page, "Confirmar venta y registrar pagos").ClickAsync);
        Assert.Equal(201, checkout.Status);
        var saleId = (await ObserveDroppedResponseAsync(page, "b02-online-ack-lost")).GetProperty("id").GetGuid();
        await browser.SetOfflineAsync(true);
        await page.ReloadAsync();
        await Expect(page.GetByText("Cobro original por conciliar.", new() { Exact = false })).ToBeVisibleAsync();
        await AddLineAsync(page, "1");
        await page.GetByLabel("Importe declarado, sin procesamiento externo", new() { Exact = true }).FillAsync("2.12");
        await page.GetByRole(AriaRole.Checkbox, new() { NameRegex = new("autorizo guardar este evento") }).CheckAsync();
        await Expect(Button(page, "Guardar una vez en outbox local")).ToBeDisabledAsync();
        Assert.Equal(2, (await InspectLocalOutboxAsync(page)).GetProperty("rows").GetArrayLength());
        await browser.SetOfflineAsync(false);
        await GoToAsync(page, pos);
        await Button(page, "Ver venta confirmada y ticket").ClickAsync();
        await Expect(page.GetByRole(AriaRole.Article, new() { Name = "Ticket interno" })).ToContainTextAsync("CONFIRMADA");
        Assert.Equal(1, posts);

        await using var confirmed = database.CreateContext(cashier.TenantId);
        var sales = await confirmed.Sales.ToArrayAsync(Token);
        Assert.Equal(CutoverSaleTotals, sales.Select(sale => sale.TotalAmount).Order().ToArray());
        Assert.All(sales, sale => Assert.Equal(cash, sale.CashSessionId));
        Assert.Contains(sales, sale => sale.Id == saleId);
        var events = await confirmed.SyncEvents.ToArrayAsync(Token);
        Assert.Equal(2, events.Length);
        foreach (var envelope in new[] { original, v2 })
        {
            var outcome = Assert.Single(events, entry => entry.EventId == envelope.GetProperty("eventId").GetGuid());
            Assert.Equal(envelope.GetProperty("payloadHash").GetString(), outcome.PayloadHash);
            Assert.Equal(envelope.GetProperty("payload").GetString(), outcome.Payload);
            Assert.Equal("accepted", outcome.ProcessingStatus);
            Assert.NotNull(outcome.ResultReferenceId);
            Assert.NotEqual(saleId, outcome.ResultReferenceId.Value);
        }
        Assert.Equal(13m, await confirmed.InventoryLots.Where(row => row.Id == lot).Select(row => row.QuantityAvailableBase).SingleAsync(Token));
        Assert.Equal(-12m, await confirmed.StockMovements.Where(row => row.BusinessProductId == product && row.MovementType == StockMovementType.Sale)
            .SumAsync(row => row.QuantityDeltaBase, Token));
        Assert.Equal(25.44m, await confirmed.SalePayments.SumAsync(row => row.Amount, Token));
        Assert.Equal(3, await confirmed.AuditLogs.CountAsync(row => row.Action == AuditAction.SaleConfirmed && row.ActorId == cashier.UserId, Token));
        output.WriteLine("B02 PWA POS ONLINE_ACK PASS");
    }

    internal static void AssertUnchangedOfflineEnvelope(JsonElement original, JsonElement observed) =>
        Assert.True(JsonElement.DeepEquals(original, observed), "The retained offline envelope differs from the original.");

    private static async Task<JsonElement> InspectLocalOutboxAsync(IPage page)
    {
        // Playwright .NET's object transport adds position-dependent reference metadata ($id).
        // Read browser JSON as text so the assertion sees only the persisted fields.
        var snapshot = await page.EvaluateAsync<string>("""
            () => new Promise((resolve, reject) => {
              const open = indexedDB.open('medipos-contingency-v1', 1);
              open.onupgradeneeded = () => open.transaction.abort();
              open.onerror = () => reject(open.error);
              open.onsuccess = () => {
                const db = open.result;
                const tx = db.transaction(['meta', 'outbox'], 'readonly');
                const lease = tx.objectStore('meta').get('active');
                const rows = tx.objectStore('outbox').getAll();
                tx.onabort = () => { db.close(); reject(tx.error); };
                tx.oncomplete = () => {
                  db.close();
                  try { resolve(JSON.stringify({ lease: lease.result, rows: rows.result })); }
                  catch (error) { reject(error); }
                };
              };
            })
            """);
        using var document = JsonDocument.Parse(snapshot);
        return document.RootElement.Clone();
    }

    private static Task AwaitOfflinePreparationAsync(IPage page) =>
        Expect(page.GetByText("Contingencia preparada", new() { Exact = true })).ToBeVisibleAsync(new() { Timeout = 20_000 });

    private static async Task<IPage> PreparePwaClientAsync(BrowserHost host, PostgreSqlFixture database, IBrowserContext context, Guid userId, PilotTrace trace)
    {
        trace.Enter("PWA_POS_SESSION_PAGE");
        var client = await context.NewPageAsync();
        trace.Enter("PWA_POS_SESSION_NAVIGATION");
        await GoToAsync(client, host.Origin + "/", trace.Http);
        trace.Enter("PWA_POS_SESSION_ACTIVATION");
        await WaitForActivatedWorkerAsync(client);
        trace.Enter("PWA_POS_SESSION_RELOAD");
        await client.ReloadAsync();
        trace.Enter("PWA_POS_SESSION_CONTROL");
        Assert.True(await client.EvaluateAsync<bool>("() => navigator.serviceWorker.controller !== null"));
        await SignInPersonalOwnerAsync(host, database, client, userId);
        trace.Enter("PWA_POS_AUTH_SESSION");
        var authenticated = await client.EvaluateAsync<int>("async () => (await fetch('/auth/me', { cache: 'no-store' })).status");
        trace.Http(authenticated);
        Assert.Equal(200, authenticated);
        return client;
    }

    // The browser makes the real request. Only the first successful response is withheld from React.
    private static Task<JsonElement?> DropFirstResponseAsync(IPage page, string endpoint, int status, string marker) => page.EvaluateAsync("""
        ({ endpoint, status, marker }) => {
          const send = window.fetch.bind(window);
          let lost = false;
          window.fetch = async (input, init) => {
            const response = await send(input, init);
            if (!lost && response.status === status && (init?.method === 'POST' || input?.method === 'POST') &&
                new URL(input?.url ?? input, location.origin).href === endpoint) {
              lost = true;
              try {
                sessionStorage.setItem(marker, JSON.stringify({ body: await response.clone().json() }));
              } catch {
                sessionStorage.setItem(marker, 'capture-failed');
              }
              throw new TypeError('Synthetic loss after real server response');
            }
            return response;
          };
        }
        """, new { endpoint, status, marker });

    private static async Task<JsonElement> ObserveDroppedResponseAsync(IPage page, string marker)
    {
        await page.WaitForFunctionAsync("marker => sessionStorage.getItem(marker) !== null", marker);
        var body = await page.EvaluateAsync<JsonElement>("""
            marker => {
              const capture = sessionStorage.getItem(marker);
              if (capture === 'capture-failed') return null;
              const { body } = JSON.parse(capture);
              return body;
            }
            """, marker);
        Assert.Equal(JsonValueKind.Object, body.ValueKind);
        return body;
    }

    private static async Task AddOnlinePackAsync(IPage page, Guid pack)
    {
        await page.GetByRole(AriaRole.Searchbox).FillAsync("POS-B02");
        await Button(page, "Agregar " + PosProduct).ClickAsync();
        var chooser = page.GetByRole(AriaRole.Dialog, new() { Name = "Agregar al ticket" });
        await chooser.GetByRole(AriaRole.Combobox, new() { Name = "Presentación de " + PosProduct, Exact = true }).SelectOptionAsync(pack.ToString("D"));
        await chooser.GetByRole(AriaRole.Button, new() { Name = "Agregar al ticket: " + PosProduct, Exact = true }).ClickAsync();
    }

    private static async Task AddLineAsync(IPage page, string quantity, int version = 2)
    {
        await page.GetByLabel("Buscar en catálogo descargado", new() { Exact = true }).FillAsync("POS-B02");
        var unit = version == 2 ? page.GetByRole(AriaRole.Button, new() { NameRegex = new("^Unidad · minorista") }) : Button(page, "Unidad");
        await unit.ClickAsync();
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
