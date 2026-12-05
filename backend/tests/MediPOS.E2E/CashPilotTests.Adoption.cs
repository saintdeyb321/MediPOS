using System.Text.Json;
using MediPOS.Domain.Modules.AuditSupport;
using MediPOS.Domain.Modules.Catalog;
using MediPOS.IntegrationTests.Modules.TenancyLicensing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Playwright;
using static Microsoft.Playwright.Assertions;

namespace MediPOS.E2E;

public sealed partial class CashPilotTests
{
    private async Task RunAdoptionAsync(BrowserHost host, PostgreSqlFixture database, IPage page, IPage worker,
        Guid tenant, Guid branch, Guid secondBranch)
    {
        var now = DateTimeOffset.UtcNow;
        var category = Category.Create("Medicamentos RFA", now);
        var medicine = MedicineData.Create([MedicineComponent.Create("Ingrediente sintético RFA", "1 mg")], "Tableta", "Oral", "RS-PRUEBA");
        var reference = GlobalProduct.Create(ProductType.Medicine, "Referencia RFA", category.Id, "Laboratorio sintético RFA", null, medicine, now);
        await using (var seed = database.CreateContext(tenant))
        {
            seed.Categories.Add(category); seed.GlobalProducts.Add(reference);
            await seed.SaveChangesAsync(Token);
        }
        var api = $"/api/tenants/{tenant:D}";
        var endpoint = api + "/products/from-global";
        var workspace = $"/boticas/{tenant:D}/sucursales/{branch:D}";
        var posts = 0;
        string? key = null;
        JsonElement payload = default;
        void Observe(object? sender, IRequest request)
        {
            if (request.Method != "POST" || new Uri(request.Url).AbsolutePath != endpoint) return;
            Interlocked.Increment(ref posts); key = request.Headers["idempotency-key"];
            using var body = JsonDocument.Parse(request.PostData!); payload = body.RootElement.Clone();
        }
        page.Request += Observe;
        await page.Context.Tracing.StartAsync(new() { Screenshots = true, Snapshots = true, Sources = true });
        try
        {
            await GoToAsync(page, host.Origin + workspace + "/productos");
            await Button(page, "Catálogo global").ClickAsync();
            var form = await AdoptionFormAsync(page);
            await Expect(form.GetByLabel("Código interno", new() { Exact = true })).ToHaveCountAsync(0);
            await Expect(form.GetByText("Categoría: Medicamentos RFA · Laboratorio sintético RFA", new() { Exact = true })).ToBeVisibleAsync();
            var retail = form.GetByLabel("Precio minorista por unidad base (S/)", new() { Exact = true });
            await retail.FillAsync("-0.0001");
            await Expect(form.GetByRole(AriaRole.Button, new() { Name = "Continuar", Exact = true })).ToBeDisabledAsync();
            await retail.FillAsync("1.2345");
            await form.GetByRole(AriaRole.Button, new() { Name = "Continuar", Exact = true }).ClickAsync();
            var created = await ResponseAsync(page, endpoint, form.GetByRole(AriaRole.Button, new() { Name = "Asociar al negocio", Exact = true }).ClickAsync);
            Assert.Equal(201, created.Status);
            var minimal = (await created.JsonAsync())!.Value;
            var firstId = minimal.GetProperty("id").GetGuid();
            var firstCode = minimal.GetProperty("internalCode").GetString()!;
            Assert.Matches("^MP-[a-f0-9]{32}$", firstCode);
            Assert.Equal(JsonValueKind.Null, payload.GetProperty("internalCode").ValueKind);
            Assert.Equal(JsonValueKind.Null, minimal.GetProperty("barcode").ValueKind);
            Assert.Equal(JsonValueKind.Null, minimal.GetProperty("wholesalePrice").ValueKind);
            Assert.Equal(1.2345m, minimal.GetProperty("retailPrice").GetDecimal());
            Assert.Equal("Oral", minimal.GetProperty("medicine").GetProperty("route").GetString());
            await Expect(form.GetByRole(AriaRole.Button, new() { Name = "Producto guardado", Exact = true })).ToBeDisabledAsync();
            var firstKey = key!; var firstPayload = payload;
            await Button(page, "Configurar presentaciones del producto guardado").ClickAsync();
            var units = page.GetByRole(AriaRole.Form, new() { Name = "Guardar configuración de presentaciones", Exact = true });
            await units.GetByLabel("Nombre de presentación 1", new() { Exact = true }).FillAsync("Tableta de prueba");
            await units.GetByRole(AriaRole.Button, new() { Name = "Agregar presentación", Exact = true }).ClickAsync();
            await units.GetByLabel("Nombre de presentación 2", new() { Exact = true }).FillAsync("Caja de prueba");
            await units.GetByLabel("Conversión a base 2", new() { Exact = true }).FillAsync("10");
            var put = await page.RunAndWaitForResponseAsync(() => units.GetByRole(AriaRole.Button, new() { Name = "Guardar presentaciones", Exact = true }).ClickAsync(),
                response => response.Request.Method == "PUT" && new Uri(response.Url).AbsolutePath == api + $"/products/{firstId:D}/unit-configuration");
            Assert.Equal(200, put.Status);
            var versioned = (await put.JsonAsync())!.Value;
            var detail = await FoundationReadAsync(page, api + $"/branches/{branch:D}/products/{firstId:D}");
            Assert.Equal(2, detail.GetProperty("units").GetArrayLength());
            var stale = await FoundationRequestAsync(page, api + $"/products/{firstId:D}/unit-configuration", "PUT",
                new { expectedVersion = versioned.GetProperty("version").GetUInt32() - 1, units = Array.Empty<object>() });
            Assert.Equal(409, stale.GetProperty("status").GetInt32());
            var replay = await FoundationRequestAsync(page, endpoint, "POST", firstPayload, firstKey, branch);
            Assert.Equal(201, replay.GetProperty("status").GetInt32());
            Assert.Equal(firstId, replay.GetProperty("body").GetProperty("id").GetGuid());
            var wrongBranch = await FoundationRequestAsync(page, endpoint, "POST", firstPayload, firstKey, secondBranch);
            Assert.Equal(409, wrongBranch.GetProperty("status").GetInt32());
            await GoToAsync(page, host.Origin + workspace + "/productos?catalogo=global");
            form = await AdoptionFormAsync(page);
            await form.GetByLabel("Precio minorista por unidad base (S/)", new() { Exact = true }).FillAsync("2.3456");
            await form.GetByLabel("Precio mayorista por unidad base (S/, opcional)", new() { Exact = true }).FillAsync("1.2345");
            await form.GetByLabel("Código de barras (opcional)", new() { Exact = true }).FillAsync("SCANNER-RFA-TEST");
            await form.GetByRole(AriaRole.Button, new() { Name = "Continuar", Exact = true }).ClickAsync();
            JsonElement lostProduct = default;
            await page.RouteAsync(host.Origin + endpoint, async route =>
            {
                var upstream = await route.FetchAsync();
                Assert.Equal(201, upstream.Status);
                lostProduct = (await upstream.JsonAsync())!.Value.Clone();
                await upstream.DisposeAsync();
                await route.AbortAsync("failed");
            });
            await form.GetByRole(AriaRole.Button, new() { Name = "Asociar al negocio", Exact = true }).ClickAsync();
            await Expect(page.GetByText("No pudimos completar la operación de catálogo", new() { Exact = true })).ToBeVisibleAsync();
            await page.UnrouteAsync(host.Origin + endpoint);
            Assert.NotEqual(firstCode, lostProduct.GetProperty("internalCode").GetString());
            Assert.Equal("SCANNER-RFA-TEST", lostProduct.GetProperty("barcode").GetString());
            var lostKey = key!;
            var beforeRecovery = Volatile.Read(ref posts);
            Assert.Equal(4, beforeRecovery); // Two UI submissions, one explicit replay and one denied branch change.
            await page.ReloadAsync();
            await Button(page, "Consultar producto de la operación").ClickAsync();
            await Expect(page.GetByText("Producto consultado: Referencia RFA · Código " + lostProduct.GetProperty("internalCode").GetString() + ". Revisa sus atributos contra la solicitud original.", new() { Exact = true })).ToBeVisibleAsync();
            Assert.Equal(beforeRecovery, Volatile.Read(ref posts));
            var receipt = await FoundationReadAsync(page, api + $"/branches/{branch:D}/operations/{lostKey}");
            Assert.Equal("product-adoption-v1", receipt.GetProperty("kind").GetString());
            await page.GetByLabel("Código interno de la solicitud original", new() { Exact = true }).FillAsync(lostProduct.GetProperty("internalCode").GetString()!);
            await page.GetByRole(AriaRole.Checkbox, new() { NameRegex = new("^Verifiqué el código y los atributos") }).CheckAsync();
            await Button(page, "Continuar tras conciliación verificada").ClickAsync();
            var search = await FoundationReadAsync(page, api + $"/branches/{branch:D}/products/search?q={firstCode}");
            var match = Assert.Single(search.GetProperty("directMatches").EnumerateArray());
            Assert.Equal(0m, match.GetProperty("quantityAvailableBase").GetDecimal());
            Assert.Equal(2, match.GetProperty("units").GetArrayLength());
            await FoundationReadAsync(worker, api + "/products", 403);
            var concurrentKey = Guid.NewGuid().ToString("D");
            var concurrent = await Task.WhenAll(
                FoundationRequestAsync(page, endpoint, "POST", firstPayload, concurrentKey, branch),
                FoundationRequestAsync(page, endpoint, "POST", firstPayload, concurrentKey, branch));
            Assert.Contains(concurrent, row => row.GetProperty("status").GetInt32() == 201);
            Assert.All(concurrent, row => Assert.True(row.GetProperty("status").GetInt32() is 201 or 409));
            var concurrentReceipt = await FoundationReadAsync(page, api + $"/branches/{branch:D}/operations/{concurrentKey}");
            using var concurrentProduct = JsonDocument.Parse(concurrentReceipt.GetProperty("resultJson").GetString()!);
            var concurrentId = concurrentProduct.RootElement.GetProperty("id").GetGuid();
            var changed = await FoundationRequestAsync(page, endpoint, "POST", new { globalProductId = reference.Id, retailPrice = 99m }, firstKey, branch);
            Assert.Equal(409, changed.GetProperty("status").GetInt32());
            await using (var verify = database.CreateContext(tenant))
            {
                var products = await verify.BusinessProducts.ToListAsync(Token);
                Assert.Equal(3, products.Count);
                Assert.Single(products, row => row.Id == concurrentId);
                Assert.Equal(3, products.Select(row => row.InternalCode).Distinct(StringComparer.Ordinal).Count());
                Assert.All(products, row => { Assert.Equal(reference.Id, row.GlobalProductId); Assert.Equal(category.Id, row.CategoryId); Assert.Equal("RS-PRUEBA", row.Medicine!.SanitaryRegistration); });
                Assert.Equal(3, await verify.AuditLogs.CountAsync(row => row.Action == AuditAction.BusinessProductCreated, Token));
                Assert.Empty(await verify.InventoryLots.ToListAsync(Token)); Assert.Empty(await verify.StockMovements.ToListAsync(Token)); Assert.Empty(await verify.Purchases.ToListAsync(Token));
                Assert.Null((await verify.GlobalProducts.SingleAsync(Token)).Barcode);
            }
            foreach (var width in new[] { 320, 390, 768, 1366 })
            {
                await page.SetViewportSizeAsync(width, 844);
                Assert.True(await page.EvaluateAsync<bool>("document.documentElement.scrollWidth <= innerWidth"));
            }
            output.WriteLine("RFA F03 PASS AUTO_SKU_INHERITANCE_PRICES_BARCODE_UNITS_RECEIPT_RELOAD_SCOPE_NO_STOCK");
        }
        catch
        {
            var evidence = Environment.GetEnvironmentVariable("MEDIPOS_E2E_EVIDENCE");
            if (evidence is not null)
            {
                await page.ScreenshotAsync(new() { Path = Path.Combine(evidence, "f03-failure.png"), FullPage = true });
                await page.Context.Tracing.StopAsync(new() { Path = Path.Combine(evidence, "f03-failure.zip") });
            }
            output.WriteLine(await page.Locator("body").InnerTextAsync());
            throw;
        }
        finally { page.Request -= Observe; }
    }

    private static async Task<ILocator> AdoptionFormAsync(IPage page)
    {
        await Button(page, "Añadir Referencia RFA a mi botica").ClickAsync();
        return page.GetByRole(AriaRole.Form, new() { Name = "Asociar producto global", Exact = true });
    }
}
