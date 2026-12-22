using System.Collections.Concurrent;
using Microsoft.Playwright;
using MediPOS.Application.Modules.IdentityAccess.ReplaceWorkSchedule;
using MediPOS.Domain.Modules.IdentityAccess;
using MediPOS.IntegrationTests.Modules.Cash;
using MediPOS.IntegrationTests.Modules.IdentityAccess;
using MediPOS.IntegrationTests.Modules.TenancyLicensing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using static Microsoft.Playwright.Assertions;

namespace MediPOS.E2E;

public sealed partial class CashPilotTests
{
    private async Task RunMultisiteAsync(BrowserHost host, PostgreSqlFixture database, IdentityAccessTestSetup.Setup owner,
        IdentityAccessTestSetup.Setup destination, IdentityAccessTestSetup.Setup foreign, bool baseline)
    {
        await using var browser = await host.NewBrowserContextAsync();
        var page = await browser.NewPageAsync();
        await SignInPersonalOwnerAsync(host, database, page, owner.UserId);
        var tenant = $"/api/tenants/{owner.TenantId:D}";
        var origin = host.Origin + Workspace(owner);
        var target = host.Origin + Workspace(destination);
        var global = host.Origin + $"/boticas/{owner.TenantId:D}/vista/global";
        if (!baseline)
        {
            await GoToAsync(page, host.Origin + $"/boticas/{owner.TenantId:D}/sucursales");
            await page.WaitForURLAsync(global);
            await VerifyFiscalStructureAsync(page, tenant, global, owner.BranchId);
        }
        var choose = page.GetByRole(AriaRole.Combobox, new() { Name = "Cambiar sucursal" });
        var catalog = await FoundationRequestAsync(page, tenant + "/categories", "POST", new { name = "Categoría multisucursal" });
        Assert.Equal(201, catalog.GetProperty("status").GetInt32());
        var category = catalog.GetProperty("body").GetProperty("id").GetGuid();
        var created = await FoundationRequestAsync(page, tenant + "/products/local", "POST",
            new { internalCode = "MULTI-01", productType = "retail", name = "Bebida multisucursal", categoryId = category, brandOrLaboratory = "Marca sintética", retailPrice = 6.20m });
        Assert.Equal(201, created.GetProperty("status").GetInt32());
        var id = created.GetProperty("body").GetProperty("id").GetGuid();
        foreach (var (scope, amount) in baseline ? [] : new[] { (owner, 1.125000000001m), (destination, 2.5m) })
        {
            var opening = await FoundationRequestAsync(page, BranchApi(scope) + "/inventory/openings", "POST", new
            {
                reference = "Multisucursal sintética",
                rows = new[] { new { productCode = "MULTI-01", quantityBase = amount, unitCostBase = 0.5m, batchNumber = (string?)null, expirationDate = (string?)null } },
            }, Guid.NewGuid().ToString("D"));
            Assert.True(opening.GetProperty("status").GetInt32() == 201, opening.ToString());
        }

        async Task WaitForModuleDataAsync(string module)
        {
            if (module == "productos")
            {
                await Expect(Button(page, "Ver Bebida multisucursal")).ToBeVisibleAsync();
                await Expect(page.GetByRole(AriaRole.Cell, new() { Name = "Categoría multisucursal", Exact = true })).ToBeVisibleAsync();
            }
            if (module == "categorias")
                await Expect(page.GetByRole(AriaRole.Link, new() { Name = "Categoría multisucursal", Exact = true })).ToBeVisibleAsync();
            if (module == "comisiones")
            {
                await Expect(Button(page, "Cambiar habilitación")).ToBeEnabledAsync();
                await Expect(page.GetByText("No hay reglas para esta consulta.", new() { Exact = true })).ToBeVisibleAsync();
            }
        }

        foreach (var (module, label, control) in new[]
        {
            ("productos", "Productos", "Buscar en mis productos"), ("categorias", "Categorías", "Buscar categorías"),
            ("comisiones", "Comisiones", "Buscar producto por nombre, ingrediente o código"),
        })
        {
            var log = new ConcurrentQueue<(string Path, string Type)>();
            void Observe(object? _, IRequest request)
            {
                if (request.Method == "GET") log.Enqueue((new Uri(request.Url).AbsolutePath, request.ResourceType));
            }
            page.Request += Observe;
            try
            {
                var search = !baseline && module == "productos" ? "?q=multisucursal" : "";
                await GoToAsync(page, origin + "/" + module + search);
                var heading = page.GetByRole(AriaRole.Heading, new() { Name = label, Level = 1, Exact = true });
                var input = page.GetByRole(AriaRole.Searchbox, new() { Name = control, Exact = true });
                await Expect(heading).ToBeVisibleAsync();
                await Expect(input).ToBeVisibleAsync();
                await WaitForModuleDataAsync(module);
                var marker = await input.ElementHandleAsync();
                Assert.NotNull(marker);
                var shell = page.GetByRole(AriaRole.Navigation, new() { Name = "Navegación principal" });
                var shellMarker = await shell.ElementHandleAsync();
                Assert.NotNull(shellMarker);
                log.Clear();
                await choose.SelectOptionAsync(destination.BranchId.ToString("D"));
                await page.WaitForURLAsync(target + "/" + module + search);
                await Expect(heading).ToBeVisibleAsync();
                await Expect(page.Locator("main")).ToHaveAttributeAsync("aria-busy", "false");
                await WaitForModuleDataAsync(module);
                if (!baseline && module == "productos")
                    await Expect(page.GetByText("2.5 vendible", new() { Exact = true })).ToBeVisibleAsync();
                Assert.True(await shell.EvaluateAsync<bool>("(node, original) => node === original", shellMarker));
                var remounted = !await input.EvaluateAsync<bool>("(node, original) => node === original", marker);
                var documents = log.Count(request => request.Type == "document");
                var access = log.Count(request => request.Path == tenant + "/access");
                var reads = log.Count(request => request.Path is var path && (path == tenant + "/products" || path == tenant + "/categories" ||
                    path == tenant + "/commissions/settings" || path == tenant + "/commissions/rules"));
                var stock = log.Count(request => request.Path == tenant + "/inventory/availability");
                output.WriteLine($"MULTISITE {(baseline ? "BASE" : "NEW")} {module} GET access={access} tenant={reads} stock={stock} remount={(remounted ? 1 : 0)} document={documents}");
                Assert.Equal(0, documents);
                if (!baseline)
                {
                    Assert.False(remounted);
                    Assert.Equal(0, reads);
                    await choose.SelectOptionAsync("global");
                    await page.WaitForURLAsync(global + "/" + module + search);
                    await Expect(choose).ToHaveValueAsync("global");
                    Assert.True(await input.EvaluateAsync<bool>("(node, original) => node === original", marker));
                    if (module == "productos") await Expect(input).ToHaveValueAsync("multisucursal");
                }
            }
            finally { page.Request -= Observe; }
        }
        if (baseline) return;

        await GoToAsync(page, global + "/inventario");
        await Expect(page.GetByText("3.625000000001", new() { Exact = true }).First).ToBeVisibleAsync();
        var balances = await FoundationReadAsync(page, tenant + $"/inventory/availability?productIds={id:D}");
        var product = Assert.Single(balances.GetProperty("products").EnumerateArray());
        Assert.Equal(3.625000000001m, product.GetProperty("physicalStockBase").GetDecimal());
        Assert.Equal(3.625000000001m, product.GetProperty("sellableStockBase").GetDecimal());
        var branches = product.GetProperty("branches").EnumerateArray().ToDictionary(row => row.GetProperty("branchId").GetGuid(),
            row => row.GetProperty("physicalStockBase").GetDecimal());
        Assert.Equal(1.125000000001m, branches[owner.BranchId]);
        Assert.Equal(2.5m, branches[destination.BranchId]);
        var local = await FoundationReadAsync(page, tenant + $"/inventory/availability?productIds={id:D}&branchId={owner.BranchId:D}");
        Assert.Equal(1.125000000001m, Assert.Single(local.GetProperty("products").EnumerateArray()).GetProperty("physicalStockBase").GetDecimal());
        Assert.Equal(200, (await FoundationRequestAsync(page, tenant + $"/products/{id:D}/status", "PUT", new { isActive = false })).GetProperty("status").GetInt32());
        var inactive = Assert.Single((await FoundationReadAsync(page, tenant + $"/inventory/availability?productIds={id:D}")).GetProperty("products").EnumerateArray());
        Assert.Equal(0m, inactive.GetProperty("sellableStockBase").GetDecimal());
        Assert.Equal(3.625000000001m, inactive.GetProperty("physicalStockBase").GetDecimal());
        Assert.Equal(200, (await FoundationRequestAsync(page, tenant + $"/products/{id:D}/status", "PUT", new { isActive = true })).GetProperty("status").GetInt32());
        Assert.Single((await FoundationReadAsync(page, tenant + "/products")).EnumerateArray());
        await using var second = await host.NewBrowserContextAsync();
        var otherPage = await second.NewPageAsync();
        await SignInPersonalOwnerAsync(host, database, otherPage, foreign.UserId);
        await FoundationReadAsync(otherPage, tenant + "/inventory/availability", 403);
        var foreignInventory = await FoundationReadAsync(otherPage, $"/api/tenants/{foreign.TenantId:D}/inventory/availability?productIds={id:D}");
        Assert.Empty(foreignInventory.GetProperty("products").EnumerateArray());
        await VerifyMultisiteCashierAsync(host, database, owner, target, global, tenant);
        await GoToAsync(page, global + "/ventas");
        await Expect(page.GetByText("Vista global de las sucursales. Selecciona una sucursal para empezar a vender", new() { Exact = true })).ToBeVisibleAsync();
        await Expect(page.GetByRole(AriaRole.Cell, new() { Name = "3.625000000001", Exact = true })).ToBeVisibleAsync();
        await Expect(Button(page, "Cobrar")).ToHaveCountAsync(0);
        var navMarker = await page.GetByRole(AriaRole.Navigation, new() { Name = "Navegación principal" }).ElementHandleAsync();
        await choose.SelectOptionAsync(destination.BranchId.ToString("D"));
        await page.WaitForURLAsync(target + "/ventas");
        await Expect(page.GetByRole(AriaRole.Searchbox, new() { Name = "Buscar producto" })).ToBeVisibleAsync();
        Assert.True(await page.GetByRole(AriaRole.Navigation, new() { Name = "Navegación principal" }).EvaluateAsync<bool>("(current, previous) => current === previous", navMarker));

        await GoToAsync(page, global + "/productos");
        await Button(page, "Ver Bebida multisucursal").ClickAsync();
        await Button(page, "Presentaciones").ClickAsync();
        await Button(page, "Configurar presentaciones").ClickAsync();
        var units = page.GetByRole(AriaRole.Form, new() { Name = "Guardar configuración de presentaciones", Exact = true });
        await units.GetByLabel("Nombre de presentación 1", new() { Exact = true }).FillAsync("Botella sintética");
        var savedUnits = await page.RunAndWaitForResponseAsync(() => Button(page, "Guardar presentaciones").ClickAsync(),
            response => response.Request.Method == "PUT" && new Uri(response.Url).AbsolutePath == tenant + $"/products/{id:D}/unit-configuration");
        Assert.Equal(200, savedUnits.Status);
        await Expect(Button(page, "Guardar presentaciones")).ToBeEnabledAsync();
        await Button(page, "Cerrar Configurar presentaciones").ClickAsync();
        await Button(page, "Ver Bebida multisucursal").ClickAsync();
        await Button(page, "Lotes y stock").ClickAsync();
        await Expect(page.GetByRole(AriaRole.Row).Filter(new() { HasText = "Destino B02" })).ToContainTextAsync("2.5");
        await Expect(Button(page, "Registrar recepción")).ToBeDisabledAsync();
        var productDetail = page.GetByRole(AriaRole.Region, new() { Name = "Detalle del producto", Exact = true });
        await productDetail.GetByRole(AriaRole.Combobox, new() { Name = "Sucursal de la operación", Exact = true })
            .SelectOptionAsync(destination.BranchId.ToString("D"));
        await Button(page, "Registrar recepción").ClickAsync();
        await page.WaitForURLAsync(target + $"/compras?nueva=1&producto={id:D}");
        await Expect(page.GetByRole(AriaRole.Heading, new() { Name = "Nueva recepción", Level = 1, Exact = true })).ToBeVisibleAsync();
        var startDraft = Button(page, "Continuar con productos y lotes");
        var usesDraft = await startDraft.IsVisibleAsync();
        if (usesDraft) await startDraft.ClickAsync();
        await Button(page, "Usar producto consultado").ClickAsync();
        var presentation = page.GetByLabel("Presentación de compra", new() { Exact = true });
        await presentation.SelectOptionAsync(new SelectOptionValue { Label = "Botella sintética · 1 unidades base" });
        await page.GetByLabel("Cantidad de presentaciones", new() { Exact = true }).FillAsync("1");
        await page.GetByLabel("Costo por presentación (S/)", new() { Exact = true }).FillAsync("0.50");
        await Button(page, "Agregar línea a la recepción").ClickAsync();
        if (usesDraft)
        {
            await Button(page, "Guardar líneas y revisar recepción").ClickAsync();
            await Button(page, "Confirmar recepción de mercadería").ClickAsync();
            await Expect(page.GetByRole(AriaRole.Heading, new() { Name = "MERCADERÍA REGISTRADA", Exact = true })).ToBeVisibleAsync();
        }
        else
        {
            await Button(page, "Confirmar recepción e ingresar stock").ClickAsync();
            await Expect(Button(page, "Ver recepción confirmada")).ToBeVisibleAsync();
        }
        var afterReceipt = Assert.Single((await FoundationReadAsync(page, tenant + $"/inventory/availability?productIds={id:D}")).GetProperty("products").EnumerateArray());
        Assert.Equal(4.625000000001m, afterReceipt.GetProperty("physicalStockBase").GetDecimal());
        Assert.Equal(4.625000000001m, afterReceipt.GetProperty("sellableStockBase").GetDecimal());
        var afterBranches = afterReceipt.GetProperty("branches").EnumerateArray().ToDictionary(row => row.GetProperty("branchId").GetGuid(),
            row => row.GetProperty("physicalStockBase").GetDecimal());
        Assert.Equal(1.125000000001m, afterBranches[owner.BranchId]);
        Assert.Equal(3.5m, afterBranches[destination.BranchId]);
        Assert.Single((await FoundationReadAsync(page, tenant + "/products")).EnumerateArray());
        output.WriteLine("MULTISITE RECEPCION PRODUCTO COMPARTIDO SEDE EXPLICITA PASS");
        await VerifyTicketSnapshotAsync(page, database, destination, id, tenant);
        await VerifyCatalogOpeningAsync(page, global, tenant, owner.BranchId, category);
        await VerifyB02VisualAsync(page, global);
        output.WriteLine("MULTISITE STOCK EXACTO AISLAMIENTO TRANSICION Y REFLOW PASS");
    }

    private async Task VerifyB02VisualAsync(IPage page, string global)
    {
        await GoToAsync(page, global + "/productos");
        await Button(page, "Nuevo producto").ClickAsync();
        var modal = page.GetByRole(AriaRole.Dialog, new() { Name = "Nuevo producto", Exact = true });
        var evidence = Environment.GetEnvironmentVariable("MEDIPOS_E2E_EVIDENCE");
        foreach (var (width, height) in new[] { (1366, 768), (768, 1024), (390, 844), (320, 640) })
        {
            await page.SetViewportSizeAsync(width, height);
            await Expect(modal.GetByRole(AriaRole.Button, new() { Name = "Guardar producto", Exact = true })).ToBeVisibleAsync();
            Assert.True(await page.EvaluateAsync<bool>("document.documentElement.scrollWidth <= innerWidth"));
            Assert.True(await modal.EvaluateAsync<bool>("node => node.scrollWidth <= node.clientWidth + 1"));
            if (evidence is not null) await page.ScreenshotAsync(new() { Path = Path.Combine(evidence, $"multisite-formulario-{width}.png") });
        }
        await modal.PressAsync("Escape");
        await Expect(modal).ToBeVisibleAsync();
        await modal.GetByRole(AriaRole.Button, new() { NameRegex = new("^Cerrar ") }).ClickAsync();
        await Expect(modal).ToHaveCountAsync(0);
        await Expect(Button(page, "Nuevo producto")).ToBeFocusedAsync();
        await GoToAsync(page, global + "/configuracion");
        var fiscalTab = page.GetByRole(AriaRole.Tab, new() { Name = "Datos fiscales", Exact = true });
        var branchTab = page.GetByRole(AriaRole.Tab, new() { Name = "Sucursales", Exact = true });
        var fiscalTable = page.GetByRole(AriaRole.Region, new() { Name = "Datos fiscales de la botica", Exact = true });
        await Expect(fiscalTable).ToBeVisibleAsync();
        foreach (var (width, height) in new[] { (1366, 768), (768, 1024), (390, 844) })
        {
            await page.SetViewportSizeAsync(width, height);
            await Expect(fiscalTab).ToHaveAttributeAsync("aria-selected", "true");
            var selectedColor = await fiscalTab.EvaluateAsync<string>("node => getComputedStyle(node).backgroundColor");
            Assert.NotEqual(selectedColor, await branchTab.EvaluateAsync<string>("node => getComputedStyle(node).backgroundColor"));
            Assert.True(await page.EvaluateAsync<bool>("document.documentElement.scrollWidth <= innerWidth"));
            if (evidence is not null) await page.ScreenshotAsync(new() { Path = Path.Combine(evidence, $"b02-fiscal-{width}.png") });
        }
        await fiscalTab.PressAsync("ArrowRight");
        await Expect(branchTab).ToBeFocusedAsync();
        await Expect(branchTab).ToHaveAttributeAsync("aria-selected", "true");
        output.WriteLine("B02 C TECLADO FOCO PESTANAS Y TABLAS REFLOW PASS");
    }

    private async Task VerifyFiscalStructureAsync(IPage page, string tenant, string global, Guid assignedBranch)
    {
        var address = tenant + "/legal-entities";
        var original = Assert.Single((await FoundationReadAsync(page, address)).EnumerateArray());
        var id = original.GetProperty("id").GetGuid();
        var correction = await FoundationRequestAsync(page, address + $"/{id:D}", "PUT", new
        {
            legalName = "Botica 24 & Asociados",
            ruc = "20123456786",
            expectedName = original.GetProperty("legalName").GetString(),
            expectedRuc = original.GetProperty("ruc").GetString(),
            branchIds = new[] { assignedBranch },
        });
        Assert.Equal(200, correction.GetProperty("status").GetInt32());
        Assert.Equal("20123456786", correction.GetProperty("body").GetProperty("ruc").GetString());
        foreach (var (name, ruc, branchIds, status) in new (string, string, Guid[], int)[]
        {
            ("Otra Botica", "20123456781", [], 400),
            ("123", "10456789001", [], 400),
            ("Otra Botica", "20123456786", [], 409),
            ("Otra Botica", "10456789001", [assignedBranch], 409),
            ("Otra Botica", "10456789001", [], 201),
        })
        {
            var result = await FoundationRequestAsync(page, address, "POST", new { legalName = name, ruc, branchIds });
            Assert.True(result.GetProperty("status").GetInt32() == status, result.ToString());
        }
        await GoToAsync(page, global + "/configuracion");
        await Expect(page.GetByRole(AriaRole.Tab, new() { Name = "Datos fiscales", Selected = true })).ToBeVisibleAsync();
        await Expect(page.GetByRole(AriaRole.Cell, new() { Name = "20123456786", Exact = true })).ToBeVisibleAsync();
        await Expect(page.GetByRole(AriaRole.Cell, new() { Name = "Centro, Destino B02", Exact = true })).ToBeVisibleAsync();
        output.WriteLine("B02 A RUC CORRECCION COMPARTIDO DUPLICADO CONFLICTO Y SEGUNDO RUC PASS");
    }

    private async Task VerifyTicketSnapshotAsync(IPage page, PostgreSqlFixture database, IdentityAccessTestSetup.Setup branch, Guid product, string tenant)
    {
        var root = BranchApi(branch);
        var cash = await FoundationRequestAsync(page, root + "/cash-sessions", "POST", new { openingAmount = 10m });
        Assert.Equal(201, cash.GetProperty("status").GetInt32());
        var detail = await FoundationReadAsync(page, root + $"/products/{product:D}");
        var unit = Assert.Single(detail.GetProperty("units").EnumerateArray()).GetProperty("id").GetGuid();
        var created = await FoundationRequestAsync(page, root + "/sales", "POST", new { });
        Assert.Equal(201, created.GetProperty("status").GetInt32());
        var sale = created.GetProperty("body");
        var salePath = root + "/sales/" + sale.GetProperty("saleId").GetGuid().ToString("D");
        var revised = await FoundationRequestAsync(page, salePath + "/lines", "PUT", new
        {
            expectedVersion = sale.GetProperty("version").GetUInt32(),
            lines = new[] { new { businessProductId = product, productUnitId = unit, quantity = 1m, priceKind = "retail" } },
        });
        Assert.True(revised.GetProperty("status").GetInt32() == 200, revised.ToString());
        var confirmed = await FoundationRequestAsync(page, salePath + "/confirm", "POST", new
        {
            expectedVersion = revised.GetProperty("body").GetProperty("version").GetUInt32(),
            payments = new[] { new { method = "cash", amount = 6.20m } },
        });
        Assert.True(confirmed.GetProperty("status").GetInt32() == 200, confirmed.ToString());
        var ticket = (await FoundationReadAsync(page, salePath + "/ticket")).GetProperty("currentDisplayData");
        Assert.Equal(branch.BranchId, ticket.GetProperty("branchId").GetGuid());
        Assert.Equal("20123456786", ticket.GetProperty("ruc").GetString());
        var fiscalId = ticket.GetProperty("legalEntityId").GetGuid();
        var rejected = await FoundationRequestAsync(page, tenant + $"/legal-entities/{fiscalId:D}", "PUT", new
        {
            legalName = "Corrección bloqueada",
            expectedName = ticket.GetProperty("legalName").GetString(),
            expectedRuc = "20123456786",
            ruc = "20123456786",
        });
        Assert.Equal(409, rejected.GetProperty("status").GetInt32());
        await using var simulated = database.CreateConstraintContext();
        await simulated.Database.ExecuteSqlInterpolatedAsync($"""
            UPDATE legal_entities SET legal_name = 'Cambio simulado', ruc = '10456789001' WHERE id = {fiscalId}
            """, Token);
        var repeated = (await FoundationReadAsync(page, salePath + "/ticket")).GetProperty("currentDisplayData");
        Assert.Equal(ticket.GetProperty("legalName").GetString(), repeated.GetProperty("legalName").GetString());
        Assert.Equal(ticket.GetProperty("ruc").GetString(), repeated.GetProperty("ruc").GetString());
        var fiscalName = ticket.GetProperty("legalName").GetString();
        await simulated.Database.ExecuteSqlInterpolatedAsync($"""
            UPDATE legal_entities SET legal_name = {fiscalName}, ruc = '20123456786' WHERE id = {fiscalId}
            """, Token);
        output.WriteLine("B02 A TICKET FISCAL SNAPSHOT PASS");
    }

    private async Task VerifyCatalogOpeningAsync(IPage page, string global, string tenant, Guid branch, Guid category)
    {
        await GoToAsync(page, global + "/productos");
        await Button(page, "Nuevo producto").ClickAsync();
        var dialog = page.GetByRole(AriaRole.Dialog, new() { Name = "Nuevo producto", Exact = true });
        await dialog.GetByLabel("Nombre del producto", new() { Exact = true }).FillAsync("Perecedero de prueba");
        await dialog.GetByLabel("Tipo de producto", new() { Exact = true }).SelectOptionAsync("retail");
        await dialog.GetByLabel("Categoría", new() { Exact = true }).SelectOptionAsync(category.ToString("D"));
        await dialog.GetByLabel("Marca o laboratorio documentado", new() { Exact = true }).FillAsync("Marca de prueba");
        await dialog.GetByLabel("Precio minorista por unidad base (S/)", new() { Exact = true }).FillAsync("2.00");
        await dialog.GetByLabel("Trazabilidad de existencias", new() { Exact = true }).SelectOptionAsync("expiration");
        await dialog.GetByLabel("Sucursal de la constancia", new() { Exact = true }).SelectOptionAsync(branch.ToString("D"));
        await Button(page, "Guardar producto").ClickAsync();
        await Expect(Button(page, "Configurar presentaciones del producto guardado")).ToBeVisibleAsync();
        var product = Assert.Single((await FoundationReadAsync(page, tenant + "/products?q=Perecedero")).EnumerateArray());
        var productId = product.GetProperty("id").GetGuid();
        Assert.StartsWith("MP-", product.GetProperty("internalCode").GetString(), StringComparison.Ordinal);
        Assert.Equal("expiration", product.GetProperty("traceability").GetString());
        var empty = Assert.Single((await FoundationReadAsync(page, tenant + $"/inventory/availability?productIds={productId:D}")).GetProperty("products").EnumerateArray());
        Assert.Equal(0m, empty.GetProperty("physicalStockBase").GetDecimal());
        await Button(page, "Configurar presentaciones del producto guardado").ClickAsync();
        await page.GetByLabel("Nombre de presentación 1", new() { Exact = true }).FillAsync("Unidad perecedera");
        await Button(page, "Guardar presentaciones").ClickAsync();
        await Button(page, "Registrar existencias opcionales").ClickAsync();
        var intake = page.GetByRole(AriaRole.Dialog, new() { Name = "Existencias opcionales", Exact = true });
        await intake.GetByLabel("Origen de las existencias", new() { Exact = true }).SelectOptionAsync("opening");
        await intake.GetByLabel("Sucursal del ingreso", new() { Exact = true }).SelectOptionAsync(branch.ToString("D"));
        await intake.GetByLabel("Cantidad inicial en unidades base", new() { Exact = true }).FillAsync("2");
        await intake.GetByLabel("Costo por unidad base", new() { Exact = true }).FillAsync("0.50");
        await intake.GetByLabel("Vencimiento del lote de apertura", new() { Exact = true }).FillAsync("2099-12-31");
        await Button(page, "Agregar al conteo").ClickAsync();
        await intake.GetByLabel("Referencia del conteo o documento de apertura", new() { Exact = true }).FillAsync("Conteo preexistente B02");
        await Button(page, "Confirmar ingreso de existencias iniciales").ClickAsync();
        await Button(page, "Actualizar inventario con la apertura confirmada").ClickAsync();
        await Expect(page.GetByText("Producto guardado y existencias registradas.", new() { Exact = true })).ToBeVisibleAsync();
        var movements = await FoundationReadAsync(page, tenant + $"/inventory/movements?branchId={branch:D}&productId={productId:D}");
        var saved = Assert.Single(movements.EnumerateArray());
        Assert.Equal("opening", saved.GetProperty("kind").GetString());
        Assert.Equal(2m, saved.GetProperty("quantityDeltaBase").GetDecimal());
        output.WriteLine("B02 B SKU AUTOMATICO APERTURA PERECEDERA Y MOVIMIENTO PASS");
    }

    private async Task VerifyB02RecoveryAsync(IPage page, IdentityAccessTestSetup.Setup owner, Guid otherBranch)
    {
        var tenant = $"/api/tenants/{owner.TenantId:D}";
        var branch = BranchApi(owner);
        var categoryResponse = await FoundationRequestAsync(page, tenant + "/categories", "POST", new { name = "Trazabilidad B02" });
        Assert.Equal(201, categoryResponse.GetProperty("status").GetInt32());
        var categoryId = categoryResponse.GetProperty("body").GetProperty("id").GetGuid();
        var local = new { internalCode = (string?)null, productType = "retail", name = "Venta general B02", categoryId, brandOrLaboratory = "Prueba", retailPrice = 2m, traceability = "simple" };
        var intention = Guid.NewGuid();
        const string localPath = "/products/local";
        var created = await FoundationRequestAsync(page, tenant + localPath, "POST", local, intention.ToString("D"), owner.BranchId);
        Assert.True(created.GetProperty("status").GetInt32() == 201, created.ToString());
        var general = created.GetProperty("body").GetProperty("id").GetGuid();
        var replay = await FoundationRequestAsync(page, tenant + localPath, "POST", local, intention.ToString("D"), owner.BranchId);
        Assert.Equal(general, replay.GetProperty("body").GetProperty("id").GetGuid());
        Assert.Equal(409, (await FoundationRequestAsync(page, tenant + localPath, "POST", local, intention.ToString("D"), otherBranch)).GetProperty("status").GetInt32());
        var receipt = await FoundationReadAsync(page, branch + $"/operations/{intention:D}");
        Assert.Equal("product-local-v1", receipt.GetProperty("kind").GetString());
        Assert.Single((await FoundationReadAsync(page, tenant + "/products?q=Venta%20general%20B02")).EnumerateArray());

        var medicine = await FoundationRequestAsync(page, tenant + localPath, "POST", new
        {
            internalCode = "B02-MED", productType = "medicine", name = "Medicamento de prueba", categoryId,
            brandOrLaboratory = "Prueba", retailPrice = 3m,
            medicine = new { components = new[] { new { ingredient = "Ingrediente de prueba", strengthNormalized = "25 mg" } }, dosageForm = "Tableta" },
        });
        Assert.True(medicine.GetProperty("status").GetInt32() == 201, medicine.ToString());
        var drug = medicine.GetProperty("body").GetProperty("id").GetGuid();

        async Task<(Guid Unit, uint Version)> SetPresentationAsync(Guid product)
        {
            var path = tenant + $"/products/{product:D}/unit-configuration";
            var observed = await FoundationReadAsync(page, path);
            var updated = await FoundationRequestAsync(page, path, "PUT", new
            {
                expectedVersion = observed.GetProperty("version").GetUInt32(),
                units = new[] { new { id = (Guid?)null, name = "Unidad de prueba", conversionToBase = 1, isBaseUnit = true, isActive = true } },
            });
            Assert.True(updated.GetProperty("status").GetInt32() == 200, updated.ToString());
            var body = updated.GetProperty("body");
            return (Assert.Single(body.GetProperty("units").EnumerateArray()).GetProperty("id").GetGuid(), body.GetProperty("version").GetUInt32());
        }

        var retailUnit = await SetPresentationAsync(general);
        var medicineUnit = await SetPresentationAsync(drug);
        object Line(Guid product, (Guid Unit, uint Version) unit, string? batch = null, string? expiry = null) => new
        {
            line = new { businessProductId = product, productUnitId = unit.Unit, quantity = 1m, unitCost = 0.50m, batchNumber = batch, expirationDate = expiry },
            expectedProductVersion = unit.Version,
        };
        var endpoint = branch + "/purchase-receipts";
        var invalid = await FoundationRequestAsync(page, endpoint, "POST",
            new { supplierId = (Guid?)null, documentReference = "Incompleta", lines = new[] { Line(drug, medicineUnit) } }, Guid.NewGuid().ToString("D"));
        Assert.True(invalid.GetProperty("status").GetInt32() is 400 or 409, invalid.ToString());
        var purchaseKey = Guid.NewGuid();
        var purchaseInput = new { supplierId = (Guid?)null, documentReference = "B02 Compra múltiple", lines = new[]
            { Line(general, retailUnit), Line(drug, medicineUnit, "LOTE-A", "2099-11-30"), Line(drug, medicineUnit, "LOTE-B", "2099-12-31") } };
        var posted = await FoundationRequestAsync(page, endpoint, "POST", purchaseInput, purchaseKey.ToString("D"));
        Assert.True(posted.GetProperty("status").GetInt32() == 201, posted.ToString());
        var purchase = posted.GetProperty("body").GetProperty("id").GetGuid();
        var repeated = await FoundationRequestAsync(page, endpoint, "POST", purchaseInput, purchaseKey.ToString("D"));
        Assert.Equal(purchase, repeated.GetProperty("body").GetProperty("id").GetGuid());
        var confirmed = await FoundationReadAsync(page, branch + $"/purchases/{purchase:D}");
        Assert.Equal(3, confirmed.GetProperty("lines").GetArrayLength());
        var history = await FoundationReadAsync(page, tenant + "/purchases/history");
        Assert.Equal(purchase, Assert.Single(history.EnumerateArray()).GetProperty("id").GetGuid());
        var movements = await FoundationReadAsync(page, tenant + "/inventory/movements");
        Assert.Equal(3, movements.GetArrayLength());
        Assert.All(movements.EnumerateArray(), row => Assert.Equal("purchase_receipt", row.GetProperty("kind").GetString()));
        output.WriteLine("B02 B REPLAY SKU Y COMPRA MULTIPLE, MEDICAMENTO CON DOS LOTES Y TRES MOVIMIENTOS PASS");
    }

    private static async Task VerifyMultisiteCashierAsync(BrowserHost host, PostgreSqlFixture database,
        IdentityAccessTestSetup.Setup owner, string otherBranch, string global, string tenant)
    {
        await using var services = IdentityAccessTestSetup.CreateServices(database, TimeProvider.System);
        await using var scope = services.CreateAsyncScope();
        CashSessionTestData.Authenticate(scope.ServiceProvider, owner.UserId);
        var cashier = await CashTransferTestData.AddCashierAsync(scope.ServiceProvider, owner, owner.BranchId);
        await scope.ServiceProvider.GetRequiredService<ReplaceWorkScheduleHandler>().HandleAsync(new(owner.TenantId, cashier.MembershipId,
            Enum.GetValues<DayOfWeek>().Select(day => new WorkWindow(day, TimeOnly.MinValue, new TimeOnly(23, 59, 59))).ToArray(), owner.ActorId), Token);
        await using var browser = await host.NewBrowserContextAsync();
        var page = await browser.NewPageAsync();
        await SignInPersonalOwnerAsync(host, database, page, cashier.UserId);
        await GoToAsync(page, global + "/productos");
        await Expect(page.GetByRole(AriaRole.Heading, new() { Name = "Tu acceso está restringido", Exact = true })).ToBeVisibleAsync();
        await FoundationReadAsync(page, tenant + "/inventory/availability", 403);
        await GoToAsync(page, otherBranch + "/ventas");
        await Expect(page.GetByText("No tienes asignada esta sucursal", new() { Exact = false })).ToBeVisibleAsync();
        await GoToAsync(page, host.Origin + Workspace(owner) + "/ventas");
        await Expect(page.GetByRole(AriaRole.Heading, new() { Name = "Punto de venta", Level = 1 })).ToBeVisibleAsync();

        await scope.ServiceProvider.GetRequiredService<ReplaceWorkScheduleHandler>().HandleAsync(new(owner.TenantId, cashier.MembershipId,
            [], owner.ActorId), Token);
        await page.ReloadAsync();
        await Expect(page.GetByRole(AriaRole.Heading, new() { Name = "Estás fuera de tu horario", Exact = true })).ToBeVisibleAsync();
    }
}
