using System.Text.Json;
using MediPOS.Application.Modules.Catalog.ReplaceProductUnits;
using MediPOS.Application.Modules.OfflineSync;
using MediPOS.Application.Modules.SalesPos;
using MediPOS.Domain.Modules.AuditSupport;
using MediPOS.Domain.Modules.Catalog;
using MediPOS.Domain.Modules.OfflineSync;
using MediPOS.IntegrationTests.Modules.IdentityAccess;
using MediPOS.IntegrationTests.Modules.TenancyLicensing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Playwright;
using static Microsoft.Playwright.Assertions;

namespace MediPOS.E2E;

public sealed partial class CashPilotTests
{
    private async Task RunPricingAsync(BrowserHost host, IBrowserContext administrator, PostgreSqlFixture database,
        IdentityAccessTestSetup.Setup owner, IBrowserContext outsideTenant)
    {
        output.WriteLine("B02 PRICING START");
        var (actor, product, _, _) = await SeedPosAsync(database, owner);
        var catalog = $"/api/tenants/{owner.TenantId:D}/products/{product:D}/unit-configuration";
        var jsonOptions = new JsonSerializerOptions(JsonSerializerDefaults.Web);
        var initial = await GetAsync(host, administrator, catalog);
        Assert.True(initial.GetProperty("presentationPricingEnabled").GetBoolean());
        await GetAsync(host, outsideTenant, catalog, 403);
        ProductUnitChange[] units = [.. ReadUnits(initial), new(null, "Paquete de 3", 3m, false, true), new(null, "Paquete fraccionario", 10.125m, false, true)];
        await PutCatalogAsync(host, administrator, catalog, new { expectedVersion = Version(initial), units });
        var added = await GetAsync(host, administrator, catalog);
        var published = ReadUnits(added).ToArray();
        var pack = published.Single(unit => unit.ConversionToBase == 3m).Id!.Value;
        var fractional = published.Single(unit => unit.ConversionToBase == 10.125m).Id!.Value;

        await using var buyer = await host.NewBrowserContextAsync();
        await host.SignInAsync(buyer, actor.UserId);
        var page = await buyer.NewPageAsync();
        var branchApi = BranchApi(actor);
        var tenantApi = $"/api/tenants/{actor.TenantId:D}";
        var device = await PostAsync(host, buyer, branchApi + "/sync/devices", new { deviceLabel = "B02 pricing" });
        Assert.Equal(201, device.Status);
        var deviceId = device.Json.GetProperty("deviceId").GetGuid();
        var snapshots = tenantApi + $"/sync/devices/{deviceId:D}/catalog";
        var query = "?catalogVersion=2";
        var beforePricing = await GetAsync(host, buyer, snapshots + "/snapshot" + query);
        var cursor = beforePricing.GetProperty("nextCursor").GetString();
        Assert.False(string.IsNullOrWhiteSpace(cursor));

        var configuration = new
        {
            expectedVersion = Version(added),
            units = published,
            presentationPrices = new[]
            {
                new { unitId = pack, prices = new { retail = 1m, wholesaleMode = "unavailable", wholesale = (decimal?)null } },
                new { unitId = fractional, prices = new { retail = 1.00m, wholesaleMode = "override", wholesale = (decimal?)0.75m } },
            },
        };
        await PutCatalogAsync(host, administrator, catalog, configuration with
        {
            presentationPrices = configuration.presentationPrices.Select(item => item.unitId == fractional
                ? item with { prices = item.prices with { retail = 1.0001m } } : item).ToArray(),
        }, 400, "catalog.price_precision");
        Assert.Equal(configuration.expectedVersion, Version(await GetAsync(host, administrator, catalog)));
        await PutCatalogAsync(host, administrator, catalog, configuration);
        await PutCatalogAsync(host, administrator, catalog, configuration, 409, "catalog.concurrent_change");
        var current = await GetAsync(host, administrator, catalog);
        var revision = Version(current);
        Assert.NotEqual(configuration.expectedVersion, revision);
        var delta = await GetAsync(host, buyer, snapshots + "/changes" + query + "&cursor=" + Uri.EscapeDataString(cursor!));
        Assert.Equal(2, delta.GetProperty("schemaVersion").GetInt32());
        var row = Assert.Single(delta.GetProperty("items").EnumerateArray(), item => item.GetProperty("businessProductId").GetGuid() == product);
        var projected = row.GetProperty("product").GetProperty("units").EnumerateArray().ToArray();
        var priced = Assert.Single(projected, unit => unit.GetProperty("productUnitId").GetGuid() == pack).GetProperty("presentationPrice");
        Assert.Equal(revision, Version(priced));
        Assert.Equal(1m, priced.GetProperty("retail").GetDecimal());
        Assert.Equal("unavailable", priced.GetProperty("wholesaleMode").GetString());
        var fraction = Assert.Single(projected, unit => unit.GetProperty("productUnitId").GetGuid() == fractional);
        Assert.Equal(10.125m, fraction.GetProperty("conversionToBase").GetDecimal());
        Assert.Equal(0.75m, fraction.GetProperty("presentationPrice").GetProperty("wholesale").GetDecimal());
        var legacy = await GetAsync(host, buyer, snapshots + "/snapshot?catalogVersion=1");
        Assert.Equal(1, legacy.GetProperty("schemaVersion").GetInt32());
        var legacyProduct = Assert.Single(legacy.GetProperty("items").EnumerateArray(), item => item.GetProperty("businessProductId").GetGuid() == product)
            .GetProperty("product");
        Assert.Equal(2.12m, legacyProduct.GetProperty("retailPrice").GetDecimal());
        Assert.All(legacyProduct.GetProperty("units").EnumerateArray(), unit => Assert.False(unit.TryGetProperty("presentationPrice", out _)));

        var workspace = host.Origin + Workspace(actor);
        await GoToAsync(page, workspace + "/caja");
        var cash = await OpenFromUiAsync(page, actor, "10.01", verifyCentPrecision: true);
        var stale = await buyer.APIRequest.PostAsync(host.Origin + branchApi + "/checkout", new()
        {
            Headers = new Dictionary<string, string>
            {
                ["Origin"] = host.Origin,
                ["X-CSRF-TOKEN"] = await host.CsrfAsync(buyer),
                ["Idempotency-Key"] = Guid.NewGuid().ToString("D"),
            },
            DataObject = new
            {
                expectedCashSessionId = cash,
                lines = new[]
                {
                    new
                    {
                        line = new
                        {
                            businessProductId = product,
                            productUnitId = pack,
                            quantity = 1m,
                            priceKind = "retail",
                            presentationPrice = new { version = configuration.expectedVersion, amount = 1m, conversion = 3m },
                        },
                        expectedBasePrice = 1m,
                        expectedConversion = 3m,
                    },
                },
                payments = new[] { new { method = "cash", amount = 1m } },
            },
            MaxRedirects = 0,
        });
        Assert.Equal(409, stale.Status);
        Assert.Equal("catalog.concurrent_change", (await stale.JsonAsync())!.Value.GetProperty("code").GetString());
        await stale.DisposeAsync();
        await using (var before = database.CreateContext(actor.TenantId))
        {
            Assert.False(await before.Sales.AnyAsync(Token));
            Assert.Equal(25m, await before.InventoryLots.Where(lot => lot.BusinessProductId == product).SumAsync(lot => lot.QuantityAvailableBase, Token));
        }

        await GoToAsync(page, workspace + "/ventas");
        await page.GetByRole(AriaRole.Searchbox).FillAsync("POS-B02");
        await Button(page, "Agregar " + PosProduct).ClickAsync();
        var chooser = page.GetByRole(AriaRole.Dialog, new() { Name = "Agregar al ticket" });
        await chooser.GetByRole(AriaRole.Combobox, new() { Name = "Presentación de " + PosProduct, Exact = true }).SelectOptionAsync(pack.ToString("D"));
        await chooser.GetByRole(AriaRole.Textbox, new() { NameRegex = new("Cantidad a agregar") }).FillAsync("1");
        await chooser.GetByRole(AriaRole.Button, new() { Name = "Agregar al ticket: " + PosProduct, Exact = true }).ClickAsync();
        await page.GetByLabel("Efectivo (S/)").FillAsync("0.25");
        await page.GetByLabel("Yape (S/)").FillAsync("0.75");
        var onlineResponse = await ResponseAsync(page, branchApi + "/checkout", Button(page, "Confirmar venta y registrar pagos").ClickAsync);
        Assert.Equal(201, onlineResponse.Status);
        var online = (await onlineResponse.JsonAsync())!.Value.GetProperty("id").GetGuid();
        await Button(page, "Ver venta confirmada y ticket").ClickAsync();
        await Expect(page.GetByRole(AriaRole.Article, new() { Name = "Ticket interno" })).ToContainTextAsync("Precio por presentación");

        var offline = await ProcessOfflineAsync(revision);
        Assert.Equal("accepted", offline.Result.GetProperty("status").GetString());
        Assert.False(offline.Result.GetProperty("isReplay").GetBoolean());
        var offlineSale = offline.Result.GetProperty("resultReferenceId").GetGuid();
        var foreignWrite = await PostAsync(host, outsideTenant, tenantApi + "/sync/batches",
            new { deviceId, protocolVersion = 1, events = new[] { offline.Envelope } });
        Assert.Equal(403, foreignWrite.Status);
        var replay = await SyncAsync(offline.Envelope);
        Assert.True(replay.GetProperty("isReplay").GetBoolean());
        Assert.Equal(offlineSale, replay.GetProperty("resultReferenceId").GetGuid());
        var expiredReview = await ProcessOfflineAsync(configuration.expectedVersion);
        Assert.Equal("conflict", expiredReview.Result.GetProperty("status").GetString());
        Assert.Equal("sync.sale_unit_or_price_changed", expiredReview.Result.GetProperty("resultCode").GetString());
        var alteredFactor = await ProcessOfflineAsync(revision, conversion: 3.125m);
        Assert.Equal("conflict", alteredFactor.Result.GetProperty("status").GetString());
        Assert.Equal("sync.sale_unit_or_price_changed", alteredFactor.Result.GetProperty("resultCode").GetString());
        var insufficient = await ProcessOfflineAsync(revision, quantity: 30m);
        Assert.Equal("conflict", insufficient.Result.GetProperty("status").GetString());
        Assert.Equal("sync.sale_insufficient_stock", insufficient.Result.GetProperty("resultCode").GetString());

        await using (var posted = database.CreateContext(actor.TenantId))
        {
            Assert.Equal(2, await posted.Sales.CountAsync(Token));
            Assert.Equal(4, await posted.SalePayments.CountAsync(Token));
            Assert.Equal(19m, await posted.InventoryLots.Where(lot => lot.BusinessProductId == product).SumAsync(lot => lot.QuantityAvailableBase, Token));
            var lines = await posted.SaleLines.Where(line => line.BusinessProductId == product).ToListAsync(Token);
            Assert.Equal(2, lines.Count);
            Assert.All(lines, line => Assert.Equal((3m, 1m, 1m, (long?)revision), (line.BaseQuantity, line.UnitPriceSnapshot, line.LineTotal, line.PresentationPriceVersion)));
        }

        var beforeReprice = await GetAsync(host, administrator, catalog);
        await PutCatalogAsync(host, administrator, catalog, new
        {
            expectedVersion = Version(beforeReprice),
            units = ReadUnits(beforeReprice).ToArray(),
            presentationPrices = new[] { new { unitId = pack, prices = new { retail = 1.25m, wholesaleMode = "unavailable", wholesale = (decimal?)null } } },
        });
        Assert.NotEqual(revision, Version(await GetAsync(host, administrator, catalog)));

        foreach (var sale in new[] { online, offlineSale })
        {
            var salePath = branchApi + $"/sales/{sale:D}";
            await GetAsync(host, outsideTenant, salePath + "/ticket", 403);
            var ticket = await GetAsync(host, buyer, salePath + "/ticket");
            Assert.Equal(1m, ticket.GetProperty("totalAmount").GetDecimal());
            var line = Assert.Single(ticket.GetProperty("lines").EnumerateArray());
            Assert.Equal("PRESENTATION", line.GetProperty("unitPriceBasis").GetString());
            Assert.Equal(revision, line.GetProperty("presentationPriceVersion").GetUInt32());
            Assert.Equal(1m, line.GetProperty("unitPrice").GetDecimal());
            var details = await GetAsync(host, buyer, salePath);
            var reversal = await PostAsync(host, buyer, salePath + "/void", new { expectedVersion = Version(details), reason = "Anulación B02 precios" });
            Assert.Equal(200, reversal.Status);
            var voided = await GetAsync(host, buyer, salePath + "/ticket");
            Assert.True(voided.GetProperty("isVoided").GetBoolean());
            Assert.Equal(1m, voided.GetProperty("totalAmount").GetDecimal());
        }
        var closing = await CloseViaApiAsync(host, buyer, actor, cash, 10.01m);
        Assert.Equal(10.01m, closing.GetProperty("expectedCashAmount").GetDecimal());
        await using var after = database.CreateContext(actor.TenantId);
        Assert.Equal(25m, await after.InventoryLots.Where(lot => lot.BusinessProductId == product).SumAsync(lot => lot.QuantityAvailableBase, Token));
        Assert.Equal(4, await after.SalePaymentReversals.CountAsync(Token));
        Assert.Equal(2, await after.AuditLogs.CountAsync(log => log.Action == AuditAction.SaleConfirmed && log.ActorId == actor.UserId, Token));
        Assert.Equal(2, await after.AuditLogs.CountAsync(log => log.Action == AuditAction.SaleVoided && log.ActorId == actor.UserId, Token));
        output.WriteLine("B02 PRICING PASS");

        async Task<(SyncEventEnvelope Envelope, JsonElement Result)> ProcessOfflineAsync(uint priceVersion, decimal quantity = 1m, decimal conversion = 3m)
        {
            var when = SyncEvent.ServerTime(DateTimeOffset.UtcNow);
            var payload = JsonSerializer.Serialize(new OfflineSalePayload(actor.BranchId, cash,
                [new(product, pack, quantity, conversion, 1m, "retail", priceVersion)],
                [new("cash", quantity * 0.25m), new("yape", quantity * 0.75m)], quantity), jsonOptions);
            var localDate = DateOnly.FromDateTime(when.ToOffset(TimeSpan.FromHours(-5)).DateTime);
            var envelope = new SyncEventEnvelope(Guid.CreateVersion7(), deviceId, SyncEvent.OfflineSaleV2, 2, when, localDate,
                "America/Lima", payload, SyncPayload.Canonicalize(payload).Hash);
            return (envelope, await SyncAsync(envelope));
        }

        async Task<JsonElement> SyncAsync(SyncEventEnvelope envelope)
        {
            var result = await PostAsync(host, buyer, tenantApi + "/sync/batches", new { deviceId, protocolVersion = 1, events = new[] { envelope } });
            Assert.Equal(200, result.Status);
            return Assert.Single(result.Json.GetProperty("results").EnumerateArray());
        }

        static uint Version(JsonElement value) => value.GetProperty("version").GetUInt32();

        static IEnumerable<ProductUnitChange> ReadUnits(JsonElement value) =>
            value.GetProperty("units").EnumerateArray().Select(unit => new ProductUnitChange(
                unit.GetProperty("id").GetGuid(), unit.GetProperty("name").GetString()!, unit.GetProperty("conversionToBase").GetDecimal(),
                unit.GetProperty("isBaseUnit").GetBoolean(), unit.GetProperty("isActive").GetBoolean()));
    }
}
