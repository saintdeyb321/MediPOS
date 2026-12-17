using System.Text.Json;
using MediPOS.Application.Modules.OfflineSync;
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
    private async Task RunB04DistributionAsync(BrowserHost host, PostgreSqlFixture database, IdentityAccessTestSetup.Setup owner,
        IdentityAccessTestSetup.Setup destination, IdentityAccessTestSetup.Setup other)
    {
        await using var browser = await host.NewBrowserContextAsync();
        var page = await browser.NewPageAsync();
        await SignInPersonalOwnerAsync(host, database, page, owner.UserId);
        var csrf = await host.CsrfAsync(browser);
        var tenant = $"/api/tenants/{owner.TenantId:D}";
        var branch = BranchApi(owner);
        async Task<JsonElement> Write(string route, object body, int expected = 201, string verb = "POST")
        {
            var result = await FoundationRequestAsync(page, route, verb, body, Guid.NewGuid().ToString("D"), csrfToken: csrf);
            Assert.True(result.GetProperty("status").GetInt32() == expected, result.ToString());
            return result.GetProperty("body");
        }
        var category = await Write(tenant + "/categories", new { name = "Reparto B04" });
        var product = await Write(tenant + "/products/local", new { internalCode = (string?)null, productType = "retail", name = "Producto reparto B04",
            categoryId = category.GetProperty("id").GetGuid(), brandOrLaboratory = "", retailPrice = 5m,
            initialUnits = new[] { new { name = "Unidad", conversionToBase = 1, isBaseUnit = true }, new { name = "Caja", conversionToBase = 100, isBaseUnit = false } } });
        var productId = product.GetProperty("id").GetGuid();
        var config = await FoundationReadAsync(page, tenant + $"/products/{productId:D}/unit-configuration");
        var unitId = Assert.Single(config.GetProperty("units").EnumerateArray(), row => row.GetProperty("name").GetString() == "Caja").GetProperty("id").GetGuid();
        var lines = new[] { new { line = new { businessProductId = productId, productUnitId = unitId, quantity = 10m, unitCost = 100m,
            batchNumber = (string?)null, expirationDate = (string?)null }, expectedProductVersion = config.GetProperty("version").GetUInt32() } };
        var plan = new { supplierId = (Guid?)null, documentReference = "Reparto B04", lines,
            distribution = new[] { new { lineIndex = 0, destinationBranchId = destination.BranchId, quantity = 4m } } };
        var created = await Write(branch + "/purchase-receipts", plan);
        var purchaseId = created.GetProperty("id").GetGuid();
        var detail = await FoundationReadAsync(page, branch + $"/purchases/{purchaseId:D}");
        var transferId = Assert.Single(detail.GetProperty("distribution").EnumerateArray()).GetProperty("transferId").GetGuid();
        var transfer = tenant + $"/transfers/{transferId:D}";
        var initial = await FoundationReadAsync(page, branch + $"/inventory/lots?productId={productId:D}");
        var lot = Assert.Single(initial.EnumerateArray());
        var lotId = lot.GetProperty("inventoryLotId").GetGuid();
        Assert.Equal(1000m, lot.GetProperty("quantityAvailableBase").GetDecimal());
        Assert.Equal(400m, lot.GetProperty("reservedQuantityBase").GetDecimal());
        Assert.Equal(600m, lot.GetProperty("sellableQuantityBase").GetDecimal());
        var stock = Assert.Single((await FoundationReadAsync(page, branch + $"/inventory/stock?productId={productId:D}")).EnumerateArray());
        Assert.Equal(600m, stock.GetProperty("quantityAvailableBase").GetDecimal());
        var cash = await Write(branch + "/cash-sessions", new { openingAmount = 10m });
        var checkedOut = await FoundationRequestAsync(page, branch + "/checkout", "POST", new {
            expectedCashSessionId = cash.GetProperty("cashSessionId").GetGuid(),
            lines = new[] { new { line = new { businessProductId = productId, productUnitId = unitId, quantity = 7m, priceKind = "retail" },
                expectedBasePrice = 5m, expectedConversion = 100m } },
            payments = new[] { new { method = "cash", amount = 3500m } }
        }, Guid.NewGuid().ToString("D"), csrfToken: csrf);
        Assert.Equal(409, checkedOut.GetProperty("status").GetInt32());
        Assert.Equal("inventory.insufficient_stock", checkedOut.GetProperty("body").GetProperty("code").GetString());
        var adjustment = await FoundationRequestAsync(page, tenant + $"/inventory/lots/{lotId:D}/adjustments", "POST",
            new { quantityDeltaBase = -601m, reason = "Ajuste sintético B04" }, Guid.NewGuid().ToString("D"), owner.BranchId, csrf);
        Assert.Equal(409, adjustment.GetProperty("status").GetInt32());
        var device = await Write(branch + "/sync/devices", new { deviceLabel = "Contingencia de reparto B04" });
        var deviceId = device.GetProperty("deviceId").GetGuid();
        var recorded = SyncEvent.ServerTime(DateTimeOffset.UtcNow);
        var payload = JsonSerializer.Serialize(new OfflineSalePayload(owner.BranchId, cash.GetProperty("cashSessionId").GetGuid(),
            [new(productId, unitId, 7m, 100m, 5m, "retail")], [new("cash", 3500m)], 3500m), new JsonSerializerOptions(JsonSerializerDefaults.Web));
        var localDate = DateOnly.FromDateTime(recorded.ToOffset(TimeSpan.FromHours(-5)).DateTime);
        var offline = new SyncEventEnvelope(Guid.CreateVersion7(), deviceId, SyncEvent.OfflineSaleV1, 1, recorded, localDate,
            "America/Lima", payload, SyncPayload.Canonicalize(payload).Hash);
        // This endpoint uses the established same JSON envelope as the offline pricing pilot.
        var sync = await PostAsync(host, browser, tenant + "/sync/batches", new { deviceId, protocolVersion = 1, events = new[] { offline } });
        Assert.Equal(200, sync.Status);
        var syncResult = Assert.Single(sync.Json.GetProperty("results").EnumerateArray());
        Assert.Equal("conflict", syncResult.GetProperty("status").GetString());
        Assert.Equal("sync.sale_insufficient_stock", syncResult.GetProperty("resultCode").GetString());
        await using (var db = database.CreateContext(owner.TenantId))
        {
            Assert.Equal(600m, await db.Database.SqlQuery<decimal>($"""
                SELECT (projection->'stockBuckets'->0->>'quantityBase')::numeric AS "Value"
                FROM public.branch_catalog_projections({owner.TenantId}, {owner.BranchId}, ARRAY[{productId}]::uuid[])
                """).SingleAsync(Token));
        }
        var foreignPlan = plan with { distribution = new[] { new { lineIndex = 0, destinationBranchId = other.BranchId, quantity = 4m } } };
        await Write(branch + "/purchase-receipts", foreignPlan, 403);
        var branchDetails = (await FoundationReadAsync(page, tenant + "/branches?includeInactive=true")).EnumerateArray()
            .Single(row => row.GetProperty("id").GetGuid() == destination.BranchId);
        await Write(BranchApi(destination), new { name = branchDetails.GetProperty("name").GetString(), isActive = false,
            expectedRevision = branchDetails.GetProperty("revision").GetUInt32() }, 409, "PUT");
        await Write(transfer + "/approve", new { }, 200);
        await Write(transfer + "/dispatch", new { allocations = new[] { new { transferLineId = Guid.NewGuid(), inventoryLotId = lotId, quantityBase = 400m } } }, 400);
        var dispatched = await Write(transfer + "/dispatch", new { allocations = Array.Empty<object>() }, 200);
        var allocation = Assert.Single(dispatched.GetProperty("allocations").EnumerateArray());
        Assert.Equal(lotId, allocation.GetProperty("sourceInventoryLotId").GetGuid());
        Assert.Equal("in_transit", dispatched.GetProperty("status").GetString());
        var remaining = Assert.Single((await FoundationReadAsync(page, branch + $"/inventory/lots?productId={productId:D}")).EnumerateArray());
        Assert.Equal(600m, remaining.GetProperty("quantityAvailableBase").GetDecimal());
        Assert.Equal(0m, remaining.GetProperty("reservedQuantityBase").GetDecimal());
        Assert.Empty((await FoundationReadAsync(page, BranchApi(destination) + $"/inventory/lots?productId={productId:D}")).EnumerateArray());
        var received = await Write(transfer + "/receive", new { quantities = new[] { new { allocationId = allocation.GetProperty("id").GetGuid(), quantityBase = 400m } } }, 200);
        Assert.Equal("received", received.GetProperty("status").GetString());
        var destinationLot = Assert.Single((await FoundationReadAsync(page, BranchApi(destination) + $"/inventory/lots?productId={productId:D}")).EnumerateArray());
        Assert.Equal(400m, destinationLot.GetProperty("sellableQuantityBase").GetDecimal());

        var cancelledPurchase = await Write(branch + "/purchase-receipts", plan);
        var cancelledDetail = await FoundationReadAsync(page, branch + $"/purchases/{cancelledPurchase.GetProperty("id").GetGuid():D}");
        var cancelledId = Assert.Single(cancelledDetail.GetProperty("distribution").EnumerateArray()).GetProperty("transferId").GetGuid();
        await Write(tenant + $"/transfers/{cancelledId:D}/cancel", new { reason = "Simulación de cancelación B04" }, 200);
        await using var persisted = database.CreateContext(owner.TenantId);
        Assert.Equal(2, await persisted.PurchaseTransferReservations.CountAsync(Token));
        Assert.Equal(0m, await persisted.InventoryLots.Where(row => row.BusinessProductId == productId).SumAsync(row => row.ReservedQuantityBase, Token));
        Assert.Equal(2000m, await persisted.InventoryLots.Where(row => row.BusinessProductId == productId).SumAsync(row => row.QuantityAvailableBase, Token));
        var dispatchedPurchase = await Write(branch + "/purchase-receipts", new { plan.supplierId, plan.documentReference, plan.lines, plan.distribution, dispatchNow = true });
        var immediateDetail = await FoundationReadAsync(page, branch + $"/purchases/{dispatchedPurchase.GetProperty("id").GetGuid():D}");
        var immediatePlan = Assert.Single(immediateDetail.GetProperty("distribution").EnumerateArray());
        Assert.Equal("in_transit", immediatePlan.GetProperty("status").GetString());
        var immediatePath = tenant + $"/transfers/{immediatePlan.GetProperty("transferId").GetGuid():D}";
        var immediateTransfer = await FoundationReadAsync(page, immediatePath);
        var immediateAllocation = Assert.Single(immediateTransfer.GetProperty("allocations").EnumerateArray());
        var discrepancy = await Write(immediatePath + "/receive", new {
            quantities = new[] { new { allocationId = immediateAllocation.GetProperty("id").GetGuid(), quantityBase = 350m } } }, 200);
        Assert.Equal(50m, Assert.Single(discrepancy.GetProperty("allocations").EnumerateArray()).GetProperty("differenceBase").GetDecimal());
        output.WriteLine("B04 C4 LOTE EXACTO, FÍSICO 1000 / RESERVADO 400 / VENDIBLE 600, PROYECCIÓN OFFLINE, DESPACHO, RECEPCIÓN Y CANCELACIÓN PASS");
    }

    private async Task RunB04GridAsync(BrowserHost host, PostgreSqlFixture database, IdentityAccessTestSetup.Setup owner)
    {
        var now = DateTimeOffset.UtcNow;
        var category = Category.Create("Medicamentos sintéticos B04", now);
        var profile = MedicineData.Create([MedicineComponent.Create("Ingrediente sintético B04", "1 mg")], "Tableta", "Oral", "RS-B04");
        var reference = GlobalProduct.Create(ProductType.Medicine, "Referencia sintética B04", category.Id, "Fabricante de prueba", null, profile, now);
        await using (var seed = database.CreateContext())
        {
            seed.Categories.Add(category);
            seed.GlobalProducts.Add(reference);
            await seed.SaveChangesAsync(Token);
        }
        await using var browser = await host.NewBrowserContextAsync();
        var page = await browser.NewPageAsync();
        await SignInPersonalOwnerAsync(host, database, page, owner.UserId);
        await GoToAsync(page, host.Origin + Workspace(owner) + "/abastecimiento?nueva=1");
        await Button(page, "Incorporar a catálogo").ClickAsync();
        var dialog = page.GetByRole(AriaRole.Dialog, new() { Name = "Incorporar producto al catálogo" });
        await dialog.GetByLabel("Buscar referencias DIGEMID no incorporadas").FillAsync(reference.Name);
        await dialog.GetByRole(AriaRole.Button, new() { Name = $"Elegir {reference.Name}", Exact = true }).ClickAsync();
        await dialog.GetByLabel("Precio minorista por unidad base (S/)", new() { Exact = true }).FillAsync("3.00");
        await dialog.GetByLabel("Nombre de la unidad base").FillAsync("Tableta");
        await dialog.GetByRole(AriaRole.Button, new() { Name = "Añadir producto", Exact = true }).ClickAsync();
        await dialog.GetByRole(AriaRole.Button, new() { Name = "Usar en la compra" }).ClickAsync();
        await using var db = database.CreateContext(owner.TenantId);
        var product = await db.BusinessProducts.SingleAsync(row => row.GlobalProductId == reference.Id, Token);
        Assert.Single(await db.ProductUnits.Where(row => row.BusinessProductId == product.Id).ToListAsync(Token));
        Assert.Empty(await db.InventoryLots.Where(row => row.BusinessProductId == product.Id).ToListAsync(Token));
        var grid = page.GetByRole(AriaRole.Region, new() { Name = "Líneas de compra" });
        await grid.GetByRole(AriaRole.Button, new() { Name = "Otro lote", Exact = true }).ClickAsync();
        var rows = grid.Locator("fieldset.purchase-line");
        await Expect(rows).ToHaveCountAsync(2);
        for (var index = 0; index < 2; index++)
        {
            var row = rows.Nth(index);
            await row.GetByLabel("Cantidad", new() { Exact = true }).FillAsync((index + 2).ToString(System.Globalization.CultureInfo.InvariantCulture));
            await row.GetByLabel("Costo por presentación (S/)").FillAsync("1.00");
            await row.GetByLabel("Lote", new() { Exact = true }).FillAsync($"B04-{index + 1}");
            await row.GetByLabel("Vencimiento del lote").FillAsync(DateOnly.FromDateTime(now.UtcDateTime.AddYears(1)).ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture));
        }
        await CaptureB03Async(page, grid.GetByRole(AriaRole.Button, new() { Name = "Confirmar recepción e ingresar stock" }), "b04-grilla");
        await Button(page, "Confirmar recepción e ingresar stock").ClickAsync();
        await Button(page, "Ver recepción confirmada").ClickAsync();
        Assert.Equal(2, await db.InventoryLots.CountAsync(row => row.BusinessProductId == product.Id, Token));
        Assert.Equal(5m, await db.InventoryLots.Where(row => row.BusinessProductId == product.Id).SumAsync(row => row.QuantityAvailableBase, Token));
        output.WriteLine("B04 C2 ALTA CONTEXTUAL DIGEMID CON PRESENTACIÓN, CERO STOCK PREVIO, DOS LOTES Y SALDO CONFIRMADO PASS");
    }

    private async Task RunB04CommercialAsync(BrowserHost host, PostgreSqlFixture database, IdentityAccessTestSetup.Setup owner,
        IdentityAccessTestSetup.Setup destination, IdentityAccessTestSetup.Setup other)
    {
        await using var browser = await host.NewBrowserContextAsync();
        var page = await browser.NewPageAsync();
        await SignInPersonalOwnerAsync(host, database, page, owner.UserId);
        var csrf = await host.CsrfAsync(browser);
        var tenant = $"/api/tenants/{owner.TenantId:D}";
        var branch = BranchApi(owner);
        async Task<JsonElement> Write(string path, object body, int status = 201, string method = "POST", string? key = null)
        {
            var response = await FoundationRequestAsync(page, path, method, body, key ?? Guid.NewGuid().ToString("D"),
                branch: owner.BranchId, csrfToken: csrf);
            Assert.True(status == response.GetProperty("status").GetInt32(), response.ToString());
            return response.GetProperty("body");
        }
        var legal = Assert.Single((await FoundationReadAsync(page, tenant + "/legal-entities")).EnumerateArray());
        await Write(tenant + $"/legal-entities/{legal.GetProperty("id").GetGuid():D}", new { legalName = "Botica B04 Comercial", ruc = "20123456786",
            expectedName = legal.GetProperty("legalName").GetString(), expectedRuc = legal.GetProperty("ruc").GetString() }, 200, "PUT");
        var supplier = await Write(tenant + "/suppliers", new { name = "Proveedor comercial B04", ruc = "20512345678" });
        var supplierId = supplier.GetProperty("id").GetGuid();
        var category = await Write(tenant + "/categories", new { name = "Categoría comercial B04" });
        var product = await Write(tenant + "/products/local", new { productType = "retail", name = "Cortauñas comercial B04",
            internalCode = (string?)null, brandOrLaboratory = "", categoryId = category.GetProperty("id").GetGuid(), retailPrice = 5m, wholesalePrice = 4m });
        var productId = product.GetProperty("id").GetGuid();
        var unitsPath = tenant + $"/products/{productId:D}/unit-configuration";
        var version = (await FoundationReadAsync(page, unitsPath)).GetProperty("version").GetUInt32();
        var units = await Write(unitsPath, new { expectedVersion = version, units = new[] { new { id = (Guid?)null, name = "Unidad B04", conversionToBase = 1,
            isBaseUnit = true, isActive = true } } }, 200, "PUT");
        var unitId = Assert.Single(units.GetProperty("units").EnumerateArray()).GetProperty("id").GetGuid();
        var lines = new[] { new { line = new { businessProductId = productId, productUnitId = unitId, quantity = 10m, unitCost = 2m,
            batchNumber = (string?)null, expirationDate = (string?)null, netCostConfirmed = true }, expectedProductVersion = units.GetProperty("version").GetUInt32() } };
        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        var intent = Guid.NewGuid().ToString("D");
        var credit = new { supplierId, lines, documentReference = (string?)null, terms = new { commercialDate = today, paymentCondition = "credit", dueDate = today.AddDays(30),
            documentaryTotal = 20m, document = new { type = "01", series = " f001 ", number = "00001" } } };
        var saved = await Write(branch + "/purchase-receipts", credit, key: intent);
        var purchaseId = saved.GetProperty("id").GetGuid();
        Assert.Equal(purchaseId, (await Write(branch + "/purchase-receipts", credit, key: intent)).GetProperty("id").GetGuid());
        await Write(BranchApi(destination) + "/purchase-receipts", credit with { terms = credit.terms with { document = new { type = "01", series = "F001", number = "1" } } }, 409);
        var costsPath = tenant + $"/purchases/costs?products={productId:D}&supplierId={supplierId:D}";
        var previousCost = Assert.Single((await FoundationReadAsync(page, costsPath)).EnumerateArray());
        Assert.Equal(purchaseId, previousCost.GetProperty("purchaseId").GetGuid());
        Assert.Equal(2m, previousCost.GetProperty("unitCost").GetDecimal());
        var cashLines = lines.Select(row => row with { line = row.line with { unitCost = 3m } }).ToArray();
        var cash = await Write(branch + "/purchase-receipts", new { supplierId, lines = cashLines, documentReference = (string?)null,
            terms = new { commercialDate = today, paymentCondition = "cash", dueDate = (DateOnly?)null, documentaryTotal = 30m },
            priceChanges = new[] { new { lineIndex = 0, retailPrice = 7.50m } } });
        var currentCost = Assert.Single((await FoundationReadAsync(page, costsPath)).EnumerateArray());
        Assert.Equal(3m, currentCost.GetProperty("unitCost").GetDecimal());
        var price = (await FoundationReadAsync(page, tenant + $"/products/{productId:D}")).GetProperty("product");
        Assert.Equal(7.50m, price.GetProperty("retailPrice").GetDecimal());
        Assert.Equal(4m, price.GetProperty("wholesalePrice").GetDecimal());
        await Write(branch + "/purchase-receipts", new { supplierId, lines, documentReference = (string?)null }, 409);
        await Write(tenant + $"/purchases/{cash.GetProperty("id").GetGuid():D}/payments", new { amount = 1, reference = "Contado" }, 409);
        var path = tenant + $"/purchases/{purchaseId:D}/payments";
        var payment = new { amount = 5m, reference = "Comprobante administrativo sintético" };
        var paymentKey = Guid.NewGuid().ToString("D");
        var first = await Write(path, payment, key: paymentKey);
        Assert.Equal(first.GetProperty("id").GetGuid(), (await Write(path, payment, key: paymentKey)).GetProperty("id").GetGuid());
        await Write(path, payment with { amount = 6m }, 409, key: paymentKey);
        var attempted = await Task.WhenAll(Enumerable.Range(0, 2).Select(index => FoundationRequestAsync(page, path, "POST",
            new { amount = 15m, reference = $"Cierre {index}" }, Guid.NewGuid().ToString("D"), csrfToken: csrf)));
        Assert.Single(attempted, row => row.GetProperty("status").GetInt32() == 201);
        Assert.Single(attempted, row => row.GetProperty("status").GetInt32() == 409);
        var paid = await FoundationReadAsync(page, path);
        Assert.Equal("paid", paid.GetProperty("status").GetString());
        Assert.Equal(0m, paid.GetProperty("balance").GetDecimal());
        var reversal = new { amount = (decimal?)null, reversesPaymentId = first.GetProperty("id").GetGuid(), reference = "Corrección administrativa" };
        await Write(path, reversal);
        await Write(path, reversal, 409);
        var partial = await FoundationReadAsync(page, path);
        Assert.Equal("partial", partial.GetProperty("status").GetString());
        Assert.Equal(5m, partial.GetProperty("balance").GetDecimal());
        var denied = await FoundationRequestAsync(page, $"/api/tenants/{other.TenantId:D}/purchases/{purchaseId:D}/payments");
        Assert.Equal(403, denied.GetProperty("status").GetInt32());
        await GoToAsync(page, host.Origin + Workspace(owner) + $"/compras?purchase={purchaseId:D}");
        await Expect(page.GetByRole(AriaRole.Region, new() { Name = "Pagos de la compra" }).GetByText("Saldo S/ 5.00", new() { Exact = false })).ToBeVisibleAsync();
        await using var persisted = database.CreateContext(owner.TenantId);
        Assert.Equal(3, await persisted.PurchasePayments.CountAsync(Token));
        Assert.Equal(2, await persisted.InventoryLots.CountAsync(row => row.BusinessProductId == productId, Token));
        Assert.Equal("Proveedor comercial B04", (await persisted.Purchases.SingleAsync(row => row.Id == purchaseId, Token)).SupplierNameSnapshot);
        Assert.Equal(2m, (await persisted.PurchaseLines.SingleAsync(row => row.PurchaseId == purchaseId, Token)).UnitCost);
        await using var foreign = database.CreateContext(other.TenantId);
        Assert.Empty(await foreign.PurchasePayments.IgnoreQueryFilters().ToListAsync(Token));
        output.WriteLine("B04 C1 COMERCIAL: DOCUMENTO, CONTADO Y CRÉDITO; REPLAY, SOBRE PAGO CONCURRENTE, REVERSIÓN, SALDO, UI Y RLS PASS");
    }

    private async Task RunB04SupplierDirectoryAsync(BrowserHost host, PostgreSqlFixture database,
        IdentityAccessTestSetup.Setup owner, IdentityAccessTestSetup.Setup other)
    {
        await using var browser = await host.NewBrowserContextAsync();
        var page = await browser.NewPageAsync();
        await SignInPersonalOwnerAsync(host, database, page, owner.UserId);
        var csrf = await host.CsrfAsync(browser);
        var tenant = $"/api/tenants/{owner.TenantId:D}";
        var directory = tenant + "/suppliers";
        var input = new { name = "Distribuidora B04 100%", ruc = "20123456786" };
        var first = await FoundationRequestAsync(page, directory, "POST", input, csrfToken: csrf);
        Assert.Equal(201, first.GetProperty("status").GetInt32());
        var id = first.GetProperty("body").GetProperty("id").GetGuid();
        var reuse = await FoundationRequestAsync(page, directory, "POST", input, csrfToken: csrf);
        Assert.Equal(201, reuse.GetProperty("status").GetInt32());
        Assert.Equal(id, reuse.GetProperty("body").GetProperty("id").GetGuid());
        var conflict = await FoundationRequestAsync(page, directory, "POST", new { name = "Otro nombre", input.ruc }, csrfToken: csrf);
        Assert.Equal(409, conflict.GetProperty("status").GetInt32());
        var denied = await FoundationRequestAsync(page, $"/api/tenants/{other.TenantId:D}/suppliers?q={input.ruc}");
        Assert.Equal(403, denied.GetProperty("status").GetInt32());
        Assert.Single((await FoundationReadAsync(page, directory + "?q=%25&limit=1")).EnumerateArray());
        Assert.Empty((await FoundationReadAsync(page, directory + "?q=_&limit=1")).EnumerateArray());

        var draft = await FoundationRequestAsync(page, BranchApi(owner) + "/purchases", "POST",
            new { supplierId = id, documentReference = "B04-001" }, csrfToken: csrf);
        Assert.Equal(201, draft.GetProperty("status").GetInt32());
        await GoToAsync(page, host.Origin + Workspace(owner) + "/compras");
        await page.GetByRole(AriaRole.Tab, new() { Name = "Historial", Exact = true }).ClickAsync();
        var search = page.GetByLabel("Buscar por proveedor o referencia");
        var filtered = await page.RunAndWaitForResponseAsync(() => search.FillAsync(input.ruc),
            response => response.Url.Contains("/purchases/history?", StringComparison.Ordinal) &&
                response.Url.Contains($"q={input.ruc}", StringComparison.Ordinal));
        Assert.Equal(200, filtered.Status);
        await Expect(page.GetByRole(AriaRole.Region, new() { Name = "Historial de ingresos" })
            .GetByText("B04-001", new() { Exact = true })).ToBeVisibleAsync();
        await search.FillAsync("OTRO-DOCUMENTO");
        await Expect(page.GetByText("Sin ingresos que coincidan.")).ToBeVisibleAsync();
        await using var persisted = database.CreateContext(owner.TenantId);
        Assert.Equal(id, (await persisted.Suppliers.SingleAsync(row => row.Ruc == input.ruc, Token)).Id);
        Assert.Equal(1, await persisted.Purchases.CountAsync(row => row.SupplierId == id, Token));
        output.WriteLine("B04 C1 PROVEEDOR REUTILIZADO, CONFLICTO POR IDENTIDAD, HISTORIAL FILTRADO Y AISLAMIENTO PASS");
    }
}
