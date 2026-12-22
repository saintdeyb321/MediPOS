using System.Text;
using System.Text.Json;
using MediPOS.Domain.Modules.Catalog;
using MediPOS.IntegrationTests.Modules.IdentityAccess;
using MediPOS.IntegrationTests.Modules.TenancyLicensing;
using MediPOS.TestFixtures;
using Microsoft.EntityFrameworkCore;
using Microsoft.Playwright;
using static Microsoft.Playwright.Assertions;

namespace MediPOS.E2E;

public sealed partial class CashPilotTests
{
    private async Task RunB03Async(BrowserHost host, PostgreSqlFixture database, IdentityAccessTestSetup.Setup owner,
        IdentityAccessTestSetup.Setup destination, IdentityAccessTestSetup.Setup other, bool b04 = false)
    {
        await using var browser = await host.NewBrowserContextAsync();
        var page = await browser.NewPageAsync();
        await SignInPersonalOwnerAsync(host, database, page, owner.UserId);
        var csrf = await host.CsrfAsync(browser);
        var global = host.Origin + $"/boticas/{owner.TenantId:D}/vista/global";
        var tenant = $"/api/tenants/{owner.TenantId:D}";
        var originBranch = BranchApi(owner);
        var secondBranch = BranchApi(destination);
        var secondUi = host.Origin + Workspace(destination);
        async Task<JsonElement> Write(string path, object data, int expected = 200, string method = "POST", string? key = null)
        {
            var response = await FoundationRequestAsync(page, path, method, data, key, csrfToken: csrf);
            Assert.True(response.GetProperty("status").GetInt32() == expected, response.ToString());
            return response.GetProperty("body");
        }

        await GoToAsync(page, global + "/configuracion?seccion=sucursales");
        await Write(originBranch + "/main-hub", new { });
        var legal = Assert.Single((await FoundationReadAsync(page, tenant + "/legal-entities")).EnumerateArray());
        await Write(tenant + $"/legal-entities/{legal.GetProperty("id").GetGuid():D}", new { legalName = "Botica sintética B03", ruc = "20123456786",
            expectedName = legal.GetProperty("legalName").GetString(), expectedRuc = legal.GetProperty("ruc").GetString() }, method: "PUT");
        var category = await Write(tenant + "/categories", new { name = "Accesorios B03" }, 201);
        var categoryId = category.GetProperty("id").GetGuid();
        await GoToAsync(page, global + "/productos");
        await Button(page, "Añadir producto").ClickAsync();
        var dialog = page.GetByRole(AriaRole.Dialog, new() { Name = "Añadir producto", Exact = true });
        await Expect(dialog.GetByLabel("Sucursal de la constancia")).ToHaveCountAsync(0);
        await Expect(dialog.GetByLabel("Código interno", new() { Exact = true })).ToHaveCountAsync(0);
        await dialog.GetByRole(AriaRole.Button, new() { Name = "Guardar producto" }).ClickAsync();
        await Expect(dialog.GetByLabel("Nombre del producto")).ToBeFocusedAsync();
        await dialog.GetByLabel("Nombre del producto").FillAsync("Cortauñas B03");
        await dialog.GetByLabel("Categoría", new() { Exact = true }).SelectOptionAsync(categoryId.ToString("D"));
        await dialog.GetByLabel("Precio minorista por unidad base (S/)", new() { Exact = true }).FillAsync("3.50");
        await CaptureB03Async(page, dialog, "producto");
        await dialog.GetByRole(AriaRole.Button, new() { Name = "Guardar producto" }).ClickAsync();
        await Expect(dialog.GetByText("Producto guardado ·", new() { Exact = false })).ToBeVisibleAsync();
        await dialog.GetByRole(AriaRole.Button, new() { NameRegex = new("^Cerrar ") }).ClickAsync();
        await Expect(page.GetByRole(AriaRole.Button, new() { Name = "Editar Cortauñas B03" })).ToBeVisibleAsync();
        var retail = Assert.Single((await FoundationReadAsync(page, tenant + "/products?type=retail&q=Cortauñas")).EnumerateArray());
        Assert.Equal("", retail.GetProperty("brandOrLaboratory").GetString());
        var retailId = retail.GetProperty("id").GetGuid();
        var code = retail.GetProperty("internalCode").GetString();
        Assert.False(string.IsNullOrWhiteSpace(code));
        var now = DateTimeOffset.UtcNow;
        var publishedCategory = Category.Create("Referencias sintéticas B03", now);
        var profile = MedicineData.Create([MedicineComponent.Create("Ingrediente sintético B03", "1 mg")], "Tableta", "Oral", "RS-PRUEBA");
        var reference = GlobalProduct.Create(ProductType.Medicine, "Referencia DIGEMID B03", publishedCategory.Id, "Fabricante sintético", null, profile, now);
        await using (var seed = database.CreateContext())
        {
            seed.Categories.Add(publishedCategory);
            seed.GlobalProducts.Add(reference);
            await seed.SaveChangesAsync(Token);
        }
        await page.GetByRole(AriaRole.Tab, new() { Name = "Medicamentos", Exact = true }).ClickAsync();
        await Button(page, "Añadir medicamento").ClickAsync();
        var digemid = page.GetByRole(AriaRole.Dialog, new() { Name = "Añadir medicamento", Exact = true });
        await digemid.GetByLabel("Buscar en DIGEMID", new() { Exact = true }).FillAsync("Referencia DIGEMID B03");
        var useReference = digemid.GetByRole(AriaRole.Button, new() { Name = "Usar Referencia DIGEMID B03", Exact = true });
        await CaptureB03Async(page, useReference, "digemid");
        await page.SetViewportSizeAsync(390, 844);
        Assert.True(await digemid.EvaluateAsync<bool>("node => node.scrollWidth <= node.clientWidth + 1"));
        await useReference.ClickAsync();
        await digemid.GetByLabel("Precio minorista por unidad base (S/)", new() { Exact = true }).FillAsync("9.00");
        await digemid.GetByRole(AriaRole.Button, new() { Name = "Añadir producto", Exact = true }).ClickAsync();
        await Expect(digemid.GetByText("Producto guardado ·", new() { Exact = false })).ToBeVisibleAsync();
        var adopted = Assert.Single((await FoundationReadAsync(page, tenant + "/products?type=medicine&q=Referencia%20DIGEMID%20B03")).EnumerateArray());
        Assert.Equal(reference.Id, adopted.GetProperty("globalProductId").GetGuid());
        await digemid.GetByRole(AriaRole.Button, new() { NameRegex = new("^Cerrar ") }).ClickAsync();
        await page.SetViewportSizeAsync(1366, 844);
        output.WriteLine("B03 C DIGEMID EN TARJETAS, ACCIÓN VISIBLE A 390 PX Y ADOPCIÓN UI PERSISTIDA PASS");
        var intention = Guid.NewGuid().ToString("D");
        var medicineData = new { internalCode = (string?)null, productType = "medicine", name = "Medicamento B03", categoryId,
            brandOrLaboratory = "Fabricante sintético", retailPrice = 7.50m, medicine = new { components = new[]
                { new { ingredient = "Ingrediente de prueba", strengthNormalized = "25 mg" } }, dosageForm = "Tableta" } };
        var medicine = await Write(tenant + "/products/local", medicineData, 201, key: intention);
        Assert.Equal(medicine.GetProperty("id").GetGuid(), (await Write(tenant + "/products/local", medicineData, 201, key: intention)).GetProperty("id").GetGuid());
        Assert.Equal("product-local-v1", (await FoundationReadAsync(page, tenant + "/catalog/operations/" + intention)).GetProperty("kind").GetString());
        var medicineId = medicine.GetProperty("id").GetGuid();
        var medicineCode = medicine.GetProperty("internalCode").GetString();
        Assert.NotEqual(code, medicineCode);
        async Task<(Guid Id, uint Version)> Unit(Guid id)
        {
            var path = tenant + $"/products/{id:D}/unit-configuration";
            var expectedVersion = (await FoundationReadAsync(page, path)).GetProperty("version").GetUInt32();
            var result = await Write(path, new { expectedVersion, units = new[] { new { id = (Guid?)null, name = "Unidad B03", conversionToBase = 1, isBaseUnit = true, isActive = true } } }, method: "PUT");
            return (Assert.Single(result.GetProperty("units").EnumerateArray()).GetProperty("id").GetGuid(), result.GetProperty("version").GetUInt32());
        }
        var retailUnit = await Unit(retailId);
        var medicineUnit = await Unit(medicineId);
        await Write(secondBranch + "/purchase-receipts", new { supplierId = (Guid?)null, documentReference = "Ingreso B03",
            lines = new[] { new { line = new { businessProductId = retailId, productUnitId = retailUnit.Id, quantity = 3m, unitCost = 1m,
                batchNumber = (string?)null, expirationDate = (string?)null },
                expectedProductVersion = retailUnit.Version } } }, 201, key: Guid.NewGuid().ToString("D"));
        output.WriteLine("B03 C ALTA UI SIN MARCA NI SUCURSAL, SKU, CONSTANCIA Y STOCK POSTERIOR PASS");

        var controlled = await FoundationReadAsync(page, tenant + "/branches?includeInactive=true");
        var secondary = controlled.EnumerateArray().Single(row => row.GetProperty("id").GetGuid() == destination.BranchId);
        var main = controlled.EnumerateArray().Single(row => row.GetProperty("id").GetGuid() == owner.BranchId);
        await Write(originBranch, new { name = main.GetProperty("name").GetString(), isActive = false, expectedRevision = 0 }, 409, "PUT");
        await GoToAsync(page, global + "/configuracion?seccion=sucursales");
        await Button(page, "Editar " + secondary.GetProperty("name").GetString()).ClickAsync();
        var branchEdit = page.GetByRole(AriaRole.Dialog, new() { Name = "Editar sucursal" });
        await branchEdit.GetByLabel("Nombre", new() { Exact = true }).FillAsync("Sede secundaria B03");
        await branchEdit.GetByLabel("Estado").SelectOptionAsync("inactive");
        await branchEdit.GetByRole(AriaRole.Button, new() { Name = "Guardar cambios" }).ClickAsync();
        await Expect(page.GetByText("Sucursal actualizada.", new() { Exact = true }).First).ToBeVisibleAsync();
        var closeToast = Button(page, "Cerrar notificación");
        await closeToast.FocusAsync();
        await Task.Delay(TimeSpan.FromSeconds(3.2), Token);
        await Expect(closeToast).ToBeVisibleAsync();
        await page.GetByLabel("Mostrar inactivas").FocusAsync();
        await Expect(closeToast).ToHaveCountAsync(0);
        output.WriteLine("B03 A TOAST PAUSA AL FOCO Y CADUCIDAD PASS");
        await page.GetByLabel("Mostrar inactivas").CheckAsync();
        await Expect(Button(page, "Editar Sede secundaria B03")).ToBeVisibleAsync();
        Assert.DoesNotContain((await FoundationReadAsync(page, tenant + "/branches")).EnumerateArray(), row => row.GetProperty("id").GetGuid() == destination.BranchId);
        Assert.Equal("access.branch_inactive", (await FoundationReadAsync(page, tenant + $"/access?branchId={destination.BranchId:D}")).GetProperty("code").GetString());
        await Write(secondBranch + "/sync/devices", new { deviceLabel = "Dispositivo de prueba" }, 403);
        Assert.Equal(0m, Assert.Single((await FoundationReadAsync(page, tenant + "/inventory/availability?q=Cortauñas")).GetProperty("products").EnumerateArray()).GetProperty("sellableStockBase").GetDecimal());
        Assert.Equal(1, (await FoundationReadAsync(page, tenant + $"/inventory/movements?productId={retailId:D}")).GetArrayLength());
        await GoToAsync(page, secondUi + "/ventas");
        await Expect(page.GetByText("La sucursal está inactiva.", new() { Exact = false })).ToBeVisibleAsync();
        await Write(secondBranch, new { name = "Sede secundaria B03", isActive = true, expectedRevision = 1 }, method: "PUT");
        await Write(secondBranch, new { name = "Edición desactualizada", isActive = true, expectedRevision = 1 }, 409, "PUT");
        await using var foreign = await host.NewBrowserContextAsync();
        var outsider = await foreign.NewPageAsync();
        await SignInPersonalOwnerAsync(host, database, outsider, other.UserId);
        await FoundationReadAsync(outsider, tenant + "/branches?includeInactive=true", 403);
        await FoundationReadAsync(outsider, tenant + "/catalog/operations/" + intention, 403);
        output.WriteLine("B03 B EDICIÓN, PRINCIPAL, RLS, STOCK OPERATIVO, HISTORIA, URL DIRECTA Y REACTIVACIÓN PASS");

        await GoToAsync(page, global + "/ventas");
        await Expect(page.GetByRole(AriaRole.Article).Filter(new() { HasText = "Cortauñas B03" }).GetByText("S/ 3.50", new() { Exact = false })).ToBeVisibleAsync();
        await Expect(Button(page, "Cobrar")).ToBeDisabledAsync();
        await CaptureB03Async(page, page.GetByRole(AriaRole.Heading, new() { Name = "Punto de venta" }), "pos");
        output.WriteLine("B03 E POS GLOBAL PRECIO, STOCK Y COBRO BLOQUEADO PASS");

        if (b04)
        {
            await GoToAsync(page, secondUi + "/productos");
            await page.GetByRole(AriaRole.Tab, new() { Name = "Categorías", Exact = true }).ClickAsync();
            var categoryCard = page.Locator(".catalog-card").Filter(new() { Has = page.GetByRole(AriaRole.Link, new() { Name = "Accesorios B03", Exact = true }) });
            await Expect(categoryCard.GetByText("2 productos", new() { Exact = true })).ToBeVisibleAsync();
            await page.GetByRole(AriaRole.Tab, new() { Name = "Lotes y existencias", Exact = true }).ClickAsync();
            await CaptureB03Async(page, page.GetByRole(AriaRole.Button, new() { Name = "Próximos a vencer (30 días)", Exact = true }), "b04-lotes", tablet: true);
        }
        var xmlRoute = secondUi + (b04 ? "/abastecimiento?nueva=1" : "/productos?catalogo=medicine&pedido=xml");
        async Task OpenXmlAsync(IPage target)
        {
            await GoToAsync(target, xmlRoute);
            if (b04) await Button(target, "Importar XML").ClickAsync();
        }
        await OpenXmlAsync(page);
        await Expect(page.GetByLabel("Factura XML del proveedor")).ToBeVisibleAsync();
        var buyer = (await FoundationReadAsync(page, tenant + "/legal-entities")).EnumerateArray()
            .Single(row => row.GetProperty("id").GetGuid() == secondary.GetProperty("legalEntityId").GetGuid()).GetProperty("ruc").GetString()!;
        await Write(tenant + "/suppliers", new { name = "Distribuidora de prueba", ruc = SupplierUblSyntheticXml.SupplierRuc }, 201);
        var endpoint = secondBranch + "/supplier-ubl-imports";
        async Task<JsonElement> Upload(IPage uploader, string xml, int expected)
        {
            var file = new FilePayload { Name = "factura-b03.xml", MimeType = "application/xml", Buffer = Encoding.UTF8.GetBytes(xml) };
            await uploader.GetByLabel("Factura XML del proveedor").SetInputFilesAsync(file);
            var response = await uploader.RunAndWaitForResponseAsync(() => Button(uploader, "Cargar y revisar").ClickAsync(),
                observed => observed.Request.Method == "POST" && new Uri(observed.Url).AbsolutePath == endpoint);
            var body = await response.TextAsync();
            Assert.True(response.Status == expected, body);
            using var json = JsonDocument.Parse(body);
            return json.RootElement.Clone();
        }
        await using var reviewer = await host.NewBrowserContextAsync();
        var rejectingPage = await reviewer.NewPageAsync();
        await SignInPersonalOwnerAsync(host, database, rejectingPage, destination.UserId);
        await OpenXmlAsync(rejectingPage);
        var wrongBuyer = await Upload(rejectingPage, SupplierUblSyntheticXml.Create("F001-30"), 400);
        Assert.Equal("ubl.buyer_mismatch", wrongBuyer.GetProperty("code").GetString());
        await Upload(rejectingPage, "<!DOCTYPE Invoice><Invoice/>", 400);
        var invoiceXml = b04
            ? SupplierUblSyntheticXml.Create("F001-31", buyer, count: 2, buyerCode: "B04-FIXTURE-")
                .Replace("B04-FIXTURE-1", medicineCode, StringComparison.Ordinal)
                .Replace("B04-FIXTURE-2", code, StringComparison.Ordinal)
            : SupplierUblSyntheticXml.Create("F001-31", buyer, buyerCode: medicineCode);
        var uploaded = await Upload(page, invoiceXml, 201);
        var invoice = uploaded.GetProperty("id").GetGuid();
        await Expect(page.GetByRole(AriaRole.Heading, new() { Name = "F001-31" })).ToBeVisibleAsync();
        await Button(page, "Volver a facturas").ClickAsync();
        Assert.Equal(invoice, (await Upload(page, invoiceXml, 201)).GetProperty("id").GetGuid());
        await Expect(page.GetByRole(AriaRole.Heading, new() { Name = "F001-31" })).ToBeVisibleAsync();
        var docs = (await FoundationReadAsync(page, endpoint)).GetProperty("imports");
        Assert.Equal(invoice, Assert.Single(docs.EnumerateArray()).GetProperty("id").GetGuid());
        var ublPath = endpoint + $"/{invoice:D}";
        var invoiceLines = (await FoundationReadAsync(page, ublPath + "/lines")).GetProperty("lines").EnumerateArray().ToArray();
        Assert.Equal(b04 ? 2 : 1, invoiceLines.Length);
        var line = invoiceLines[0];
        Assert.Equal(medicineId, line.GetProperty("suggestedBusinessProductId").GetGuid());
        await Button(page, "Revisar línea 1").ClickAsync();
        await Button(page, "Consultar coincidencia por código").ClickAsync();
        await Button(page, "Usar producto consultado").ClickAsync();
        await page.GetByLabel("Verifiqué la presentación y su factor de conversión").CheckAsync();
        var lots = new[] { ("B03-A", "2099-10-08"), ("B03-B", "2099-11-08") };
        if (b04)
        {
            await Button(page, "Otro lote").ClickAsync();
            var rows = page.Locator("fieldset.purchase-line");
            for (var index = 0; index < lots.Length; index++)
            {
                var row = rows.Nth(index);
                await row.GetByLabel("Presentación", new() { Exact = true }).SelectOptionAsync(medicineUnit.Id.ToString("D"));
                await row.GetByLabel("Cantidad", new() { Exact = true }).FillAsync("1");
                await row.GetByLabel("Costo por presentación (S/)").FillAsync("2");
                await row.GetByLabel("Lote", new() { Exact = true }).FillAsync(lots[index].Item1);
                await row.GetByLabel("Vencimiento del lote").FillAsync(lots[index].Item2);
            }
            await CaptureB03Async(page, Button(page, "Guardar revisión de esta línea"), "b04-xml", tablet: true);
            await Button(page, "Guardar revisión de esta línea").ClickAsync();
            await Button(page, "Revisar línea 2").ClickAsync();
            await Button(page, "Consultar coincidencia por código").ClickAsync();
            await Button(page, "Usar producto consultado").ClickAsync();
            await page.GetByLabel("Verifiqué la presentación y su factor de conversión").CheckAsync();
            var retailRow = page.Locator("fieldset.purchase-line");
            await retailRow.GetByLabel("Presentación", new() { Exact = true }).SelectOptionAsync(retailUnit.Id.ToString("D"));
            await retailRow.GetByLabel("Cantidad", new() { Exact = true }).FillAsync("2");
            await retailRow.GetByLabel("Costo por presentación (S/)").FillAsync("2");
            await Expect(retailRow.GetByLabel("Lote", new() { Exact = true })).ToHaveCountAsync(0);
            await Button(page, "Guardar revisión de esta línea").ClickAsync();
        }
        else
        {
            await page.GetByLabel("Presentación de compra").SelectOptionAsync(medicineUnit.Id.ToString("D"));
            foreach (var (batch, expiry) in lots)
            {
                await page.GetByLabel("Cantidad de presentaciones").FillAsync("1");
                await page.GetByLabel("Costo por presentación (S/)").FillAsync("2");
                await page.GetByLabel("Número de lote").FillAsync(batch);
                await page.GetByLabel("Vencimiento del lote").FillAsync(expiry);
                await Button(page, "Agregar línea a la recepción").ClickAsync();
            }
            await Button(page, "Guardar líneas y revisar recepción").ClickAsync();
        }
        await Expect(page.GetByText("Revisada", new() { Exact = true })).ToBeVisibleAsync();
        await Button(page, "Cerrar revisión de factura").ClickAsync();
        await Expect(Button(page, "Preparar recepción")).ToBeVisibleAsync();
        var reviewed = await FoundationReadAsync(page, ublPath);
        await Button(page, "Preparar recepción").ClickAsync();
        await Expect(Button(page, "Abrir recepción de la factura")).ToBeVisibleAsync();
        var draft = await FoundationReadAsync(page, ublPath);
        var purchase = draft.GetProperty("relatedPurchaseId").GetGuid();
        var repeat = await Write(ublPath + "/purchase-draft", new { expectedVersion = reviewed.GetProperty("version").GetInt64() });
        Assert.Equal(purchase, repeat.GetProperty("relatedPurchaseId").GetGuid());
        var purchaseView = await FoundationReadAsync(page, secondBranch + $"/purchases/{purchase:D}");
        Assert.True(purchaseView.GetProperty("fromSupplierInvoice").GetBoolean());
        Assert.Equal(b04 ? 3 : 2, purchaseView.GetProperty("lines").GetArrayLength());
        await using var verify = database.CreateContext(owner.TenantId);
        Assert.False(await verify.InventoryLots.AnyAsync(row => row.BusinessProductId == medicineId, Token));
        await Button(page, "Abrir recepción de la factura").ClickAsync();
        await Button(page, "Confirmar recepción de mercadería").ClickAsync();
        await Expect(page.GetByText("Confirmada", new() { Exact = true }).First).ToBeVisibleAsync();
        Assert.Equal(2m, await verify.InventoryLots.Where(row => row.BusinessProductId == medicineId).SumAsync(row => row.QuantityAvailableBase, Token));
        Assert.Equal(b04 ? 3 : 2, await verify.SupplierUblPurchaseLineLinks.CountAsync(row => row.PurchaseId == purchase, Token));
        Assert.Equal(1, await verify.SupplierUblImports.CountAsync(Token));
        if (b04)
        {
            Assert.Equal(5m, await verify.InventoryLots.Where(row => row.BusinessProductId == retailId).SumAsync(row => row.QuantityAvailableBase, Token));
            output.WriteLine("B04 C5 FACTURA MIXTA: DOS LOTES DE MEDICAMENTO Y VENTA GENERAL SIN LOTE PASS");
        }
        await GoToAsync(page, secondUi + "/productos?catalogo=medicine&pedido=manual");
        await page.GetByLabel("Referencia del comprobante (opcional)").FillAsync("Pedido manual B03");
        await page.GetByLabel("Buscar producto por nombre, ingrediente o código").FillAsync("Medicamento B03");
        await Button(page, "Consultar Medicamento B03").ClickAsync();
        await Button(page, "Usar producto consultado").ClickAsync();
        await page.GetByLabel("Presentación de compra").SelectOptionAsync(medicineUnit.Id.ToString("D"));
        foreach (var batch in new[] { "B03-MANUAL-A", "B03-MANUAL-B" })
        {
            await page.GetByLabel("Cantidad de presentaciones").FillAsync("1");
            await page.GetByLabel("Costo por presentación (S/)").FillAsync("2");
            await page.GetByLabel("Número de lote").FillAsync(batch);
            await page.GetByLabel("Vencimiento del lote").FillAsync("2099-12-08");
            await Button(page, "Agregar línea a la recepción").ClickAsync();
        }
        var manual = await page.RunAndWaitForResponseAsync(() => Button(page, "Confirmar recepción e ingresar stock").ClickAsync(),
            response => response.Request.Method == "POST" && new Uri(response.Url).AbsolutePath == secondBranch + "/purchase-receipts");
        Assert.True(manual.Status == 201, await manual.TextAsync());
        await Expect(Button(page, "Ver recepción confirmada")).ToBeVisibleAsync();
        Assert.Equal(4m, await verify.InventoryLots.Where(row => row.BusinessProductId == medicineId).SumAsync(row => row.QuantityAvailableBase, Token));
        output.WriteLine("B03 D PEDIDO MANUAL UI: DOS LOTES, CONSTANCIA Y SALDO POSTGRESQL PASS");
        await CaptureB03Async(page, Button(page, "Ver recepción confirmada"), "pedido-manual");
        await Write(secondBranch + "/cash-sessions", new { openingAmount = 10m }, 201);
        await Write(secondBranch, new { name = "Sede secundaria B03", isActive = false, expectedRevision = 2 }, 409, "PUT");
        output.WriteLine("B03 D XML UI: RECEPTOR Y DTD RECHAZADOS, DUPLICADO IDEMPOTENTE, REVISIÓN, DOS LOTES, CONFIRMACIÓN Y STOCK POSTGRESQL PASS");
    }

    private static async Task CaptureB03Async(IPage page, ILocator visible, string name, bool tablet = false)
    {
        foreach (var width in tablet ? new[] { 1366, 768, 390 } : new[] { 1366, 390 })
        {
            await page.SetViewportSizeAsync(width, tablet ? width == 768 ? 1024 : width == 1366 ? 768 : 844 : 844);
            await Expect(visible).ToBeVisibleAsync();
            await visible.ScrollIntoViewIfNeededAsync();
            if (Environment.GetEnvironmentVariable("MEDIPOS_E2E_EVIDENCE") is { } evidence)
                await page.ScreenshotAsync(new() { Path = Path.Combine(evidence, $"b03-{name}-{width}.png") });
            var overflow = await page.EvaluateAsync<string>("""
                () => document.documentElement.scrollWidth <= innerWidth ? '' : JSON.stringify([...document.querySelectorAll('main, main *')]
                  .filter(node => node.getBoundingClientRect().right > innerWidth + 1 && !node.closest('.data-table'))
                  .slice(0, 12).map(node => [node.tagName, node.getAttribute('class'), Math.round(node.getBoundingClientRect().right)]))
                """);
            Assert.True(overflow.Length == 0, $"{name} at {width}px: {overflow}");
        }
        await page.SetViewportSizeAsync(1366, 844);
    }
}
