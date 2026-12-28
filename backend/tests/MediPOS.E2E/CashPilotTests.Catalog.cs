using System.Text.Json;
using MediPOS.Application.Modules.Catalog.CreateLocalBusinessProduct;
using MediPOS.Application.Modules.IdentityAccess.ReplaceWorkSchedule;
using MediPOS.Domain.Modules.AuditSupport;
using MediPOS.Domain.Modules.Catalog;
using MediPOS.Domain.Modules.IdentityAccess;
using MediPOS.IntegrationTests.Modules.Cash;
using MediPOS.IntegrationTests.Modules.Catalog;
using MediPOS.IntegrationTests.Modules.IdentityAccess;
using MediPOS.IntegrationTests.Modules.TenancyLicensing;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Playwright;
using static Microsoft.Playwright.Assertions;

namespace MediPOS.E2E;

public sealed partial class CashPilotTests
{
    [Fact]
    public async Task CatalogOwnerSavesCategoriesAndRejectsConcurrentEquivalentNames()
    {
        var (build, _, _) = BrowserHost.ReadInputs();
        await using var database = new PostgreSqlFixture();
        await database.StartForBrowserAsync();
        await using var host = new BrowserHost();
        await host.StartAsync(database, build, Token, access: true);
        var (owner, _, _) = await SeedAsync(database);
        await using var context = await host.NewBrowserContextAsync();
        var page = await context.NewPageAsync();
        var errors = new System.Collections.Concurrent.ConcurrentQueue<string>();
        page.PageError += (_, error) => errors.Enqueue(error);
        await SignInPersonalOwnerAsync(host, database, page, owner.UserId);
        await GoToAsync(page, host.Origin + Workspace(owner) + "/productos");

        await Button(page, "Categorías").ClickAsync();
        await Button(page, "Nueva categoría").ClickAsync();
        await page.GetByRole(AriaRole.Textbox, new() { Name = "Nombre", Exact = true }).FillAsync("Tónicos  naturales");
        await Button(page, "Guardar categoría").ClickAsync();
        await Expect(page.GetByRole(AriaRole.Dialog, new() { Name = "Nueva categoría" })).ToBeHiddenAsync();
        await Expect(page.GetByRole(AriaRole.Link, new() { NameRegex = new("^Tónicos +naturales$") })).ToBeVisibleAsync();
        Assert.Empty(errors);

        var tenant = $"/api/tenants/{owner.TenantId:D}";
        var csrf = await host.CsrfAsync(context);
        var same = await FoundationRequestAsync(page, tenant + "/categories", "POST",
            new { name = "TONICOS naturales" }, csrfToken: csrf);
        Assert.Equal(409, same.GetProperty("status").GetInt32());

        var attempts = await Task.WhenAll(
            FoundationRequestAsync(page, tenant + "/categories", "POST", new { name = "Bebidas" }, csrfToken: csrf),
            FoundationRequestAsync(page, tenant + "/categories", "POST", new { name = "BEBIDAS" }, csrfToken: csrf));
        var category = Assert.Single(attempts, result => result.GetProperty("status").GetInt32() == 201).GetProperty("body");
        Assert.Single(attempts, result => result.GetProperty("status").GetInt32() == 409);

        await page.SetViewportSizeAsync(320, 760);
        Assert.True(await page.EvaluateAsync<bool>("document.documentElement.scrollWidth <= document.documentElement.clientWidth"));
        var evidence = Environment.GetEnvironmentVariable("MEDIPOS_E2E_EVIDENCE");
        if (!string.IsNullOrWhiteSpace(evidence))
            await page.ScreenshotAsync(new() { Path = Path.Combine(evidence, "catalog-categories-320.png") });

        var categoryId = category.GetProperty("id").GetGuid();
        var name = category.GetProperty("name").GetString();
        async Task<System.Text.Json.JsonElement> CreateGeneralAsync(string productName) =>
            await FoundationRequestAsync(page, tenant + "/products/local", "POST", new
            {
                name = productName, productType = "retail", internalCode = (string?)null,
                categoryId, brandOrLaboratory = "", retailPrice = 1.50m,
            }, Guid.NewGuid().ToString("D"), csrfToken: csrf);
        var productAttempts = await Task.WhenAll(CreateGeneralAsync("Agua mineral 625 ml"), CreateGeneralAsync("AGUA MINERAL 625 ml"));
        Assert.Single(productAttempts, result => result.GetProperty("status").GetInt32() == 201);
        Assert.Single(productAttempts, result => result.GetProperty("status").GetInt32() == 409);
        Assert.Equal(201, (await CreateGeneralAsync("Agua mineral 1 L")).GetProperty("status").GetInt32());

        var inactive = await FoundationRequestAsync(page, tenant + $"/categories/{categoryId:D}", "PUT",
            new { name, isActive = false, expected = new { name, isActive = true } }, csrfToken: csrf);
        Assert.Equal(200, inactive.GetProperty("status").GetInt32());
        var rows = await FoundationReadAsync(page, tenant + "/categories?estado=inactivos&limit=100");
        Assert.Equal(categoryId, Assert.Single(rows.EnumerateArray()).GetProperty("id").GetGuid());
        await GoToAsync(page, host.Origin + Workspace(owner) + "/productos?catalogo=categories");
        await page.GetByLabel("Estado", new() { Exact = true }).SelectOptionAsync("inactive");
        await Expect(page.GetByRole(AriaRole.Link, new() { Name = name, Exact = true })).ToBeVisibleAsync();
        await Expect(page.GetByRole(AriaRole.Link, new() { NameRegex = new("^Tónicos +naturales$") })).ToHaveCountAsync(0);
        await page.SetViewportSizeAsync(1366, 900);
        await CatalogCaptureAsync(page, evidence, "catalog-categories.png");
        var forbidden = await FoundationRequestAsync(page, tenant + "/products/local", "POST", new
        {
            name = "Agua mineral 625 ml", productType = "retail", internalCode = (string?)null,
            categoryId, brandOrLaboratory = "", retailPrice = 1.50m,
        }, Guid.NewGuid().ToString("D"), csrfToken: csrf);
        Assert.Equal(404, forbidden.GetProperty("status").GetInt32());
        Assert.False((await FoundationReadAsync(page, tenant + "/catalog/capabilities")).GetProperty("presentationPricingEnabled").GetBoolean());
        await GoToAsync(page, host.Origin + Workspace(owner) + "/productos");
        var pencil = Button(page, "Editar Agua mineral 1 L");
        var plainName = page.GetByText("Agua mineral 1 L", new() { Exact = true });
        await plainName.ClickAsync();
        var drawer = page.GetByRole(AriaRole.Dialog, new() { Name = "Editar producto" });
        await Expect(drawer).ToHaveCountAsync(0);
        await pencil.ClickAsync();
        await Expect(drawer).ToHaveClassAsync(new System.Text.RegularExpressions.Regex("task-drawer"));
        await Expect(drawer.GetByRole(AriaRole.Textbox, new() { Name = "Nombre del producto" })).ToHaveValueAsync("Agua mineral 1 L");
        await Expect(drawer.GetByRole(AriaRole.Navigation, new() { Name = "Secciones del producto" })).ToBeVisibleAsync();
        await Expect(drawer.GetByRole(AriaRole.Combobox, new() { Name = "Estado del producto" })).ToHaveValueAsync("active");
        await Expect(drawer.GetByRole(AriaRole.Button, new() { Name = "Guardar cambios", Exact = true })).ToBeDisabledAsync();
        await CatalogCaptureAsync(page, evidence, "catalog-drawer-general.png");
        await page.SetViewportSizeAsync(320, 760);
        Assert.True(await page.EvaluateAsync<bool>("document.documentElement.scrollWidth <= document.documentElement.clientWidth"));
        Assert.True(await drawer.EvaluateAsync<bool>("node => new Set([...node.querySelectorAll(\'.task-dialog-footer button\')].map(button => Math.round(button.getBoundingClientRect().top))).size === 1"));
        await CatalogCaptureAsync(page, evidence, "catalog-drawer-general-320.png");
        await Button(page, "Cerrar Editar producto").ClickAsync();
        await Expect(pencil).ToBeFocusedAsync();
        await page.GetByLabel("Estado", new() { Exact = true }).SelectOptionAsync("inactive");
        await Expect(page.GetByText("Sin coincidencias en mis productos", new() { Exact = true })).ToBeVisibleAsync();
        await CatalogCaptureAsync(page, evidence, "catalog-toolbar-320.png");
    }

    [Fact]
    public async Task CatalogOwnerKeepsPresentationOverridesAndRejectsStalePrices()
    {
        var (build, _, _) = BrowserHost.ReadInputs();
        await using var database = new PostgreSqlFixture();
        await database.StartForBrowserAsync();
        await using var host = new BrowserHost();
        await host.StartAsync(database, build, Token, pricing: true, access: true);
        var (owner, _, _) = await SeedAsync(database);
        var now = DateTimeOffset.UtcNow;
        var medicineCategory = Category.Create("Medicamentos", now);
        await using (var global = database.CreateContext())
        {
            global.Categories.Add(medicineCategory);
            global.GlobalProducts.Add(GlobalProduct.Create(ProductType.Medicine, ReferenceName, medicineCategory.Id,
                "Laboratorio sintético", null, MedicineData.Create([MedicineComponent.Create("Paracetamol", "500 mg")], "Tableta"), now));
            global.GlobalProducts.Add(GlobalProduct.Create(ProductType.Medicine, ReferenceName + " alternativa", medicineCategory.Id,
                "Segundo laboratorio sintético", null, MedicineData.Create([MedicineComponent.Create("Paracetamol", "500 mg")], "Tableta"), now));
            await global.SaveChangesAsync(Token);
        }
        var category = medicineCategory.Id;
        await using var context = await host.NewBrowserContextAsync();
        var page = await context.NewPageAsync();
        await SignInPersonalOwnerAsync(host, database, page, owner.UserId);
        await page.SetViewportSizeAsync(1366, 900);
        var address = host.Origin + Workspace(owner) + "/productos";
        await GoToAsync(page, address);
        var tenant = $"/api/tenants/{owner.TenantId:D}";
        var csrf = await host.CsrfAsync(context);
        var request = new
        {
            name = "Paracetamol sintético 500 mg", internalCode = (string?)null, productType = "medicine", categoryId = category,
            brandOrLaboratory = "Laboratorio sintético", retailPrice = 0.50m,
            medicine = new { components = new[] { new { ingredient = "Paracetamol", strengthNormalized = "500 mg" } }, dosageForm = "Tableta" },
            initialUnits = new[]
            {
                new { name = "Tableta", conversionToBase = 1, isBaseUnit = true, retailPricePerPresentation = (decimal?)null },
                new { name = "Blíster", conversionToBase = 10, isBaseUnit = false, retailPricePerPresentation = (decimal?)4.50m },
                new { name = "Caja personalizada", conversionToBase = 100, isBaseUnit = false, retailPricePerPresentation = (decimal?)40m },
                new { name = "Caja automática", conversionToBase = 100, isBaseUnit = false, retailPricePerPresentation = (decimal?)null },
            },
        };
        var key = Guid.NewGuid().ToString("D");
        var created = await FoundationRequestAsync(page, tenant + "/products/local", "POST", request, key, csrfToken: csrf);
        Assert.True(created.GetProperty("status").GetInt32() == 201, created.GetProperty("body").ToString());
        var id = created.GetProperty("body").GetProperty("id").GetGuid();
        var replay = await FoundationRequestAsync(page, tenant + "/products/local", "POST", request, key, csrfToken: csrf);
        Assert.Equal(id, replay.GetProperty("body").GetProperty("id").GetGuid());
        var duplicate = await FoundationRequestAsync(page, tenant + "/products/local", "POST", request,
            Guid.NewGuid().ToString("D"), csrfToken: csrf);
        Assert.Equal(409, duplicate.GetProperty("status").GetInt32());

        var product = tenant + $"/products/{id:D}";
        var before = await FoundationReadAsync(page, product);
        var revision = uint.Parse(before.GetProperty("revision").GetString()!, System.Globalization.CultureInfo.InvariantCulture);
        var priceChange = await FoundationRequestAsync(page, product + "/prices", "PUT",
            new { retailPrice = 0.60m, expectedVersion = revision }, csrfToken: csrf);
        Assert.Equal(200, priceChange.GetProperty("status").GetInt32());
        var stale = await FoundationRequestAsync(page, product + "/prices", "PUT",
            new { retailPrice = 0.70m, expectedVersion = revision }, csrfToken: csrf);
        Assert.Equal(409, stale.GetProperty("status").GetInt32());
        var posRows = await FoundationReadAsync(page, BranchApi(owner) + $"/pos-products?productId={id:D}");
        var posProduct = Assert.Single(posRows.EnumerateArray());
        Assert.Equal(0.60m, posProduct.GetProperty("retailPrice").GetDecimal());
        var posUnits = posProduct.GetProperty("units").EnumerateArray().ToDictionary(unit => unit.GetProperty("name").GetString()!);
        Assert.Equal(4.50m, posUnits["Blíster"].GetProperty("presentationPrice").GetProperty("retail").GetDecimal());
        Assert.Equal(40m, posUnits["Caja personalizada"].GetProperty("presentationPrice").GetProperty("retail").GetDecimal());
        Assert.Equal(JsonValueKind.Null, posUnits["Caja automática"].GetProperty("presentationPrice").GetProperty("retail").ValueKind);
        var purchasingRows = await FoundationReadAsync(page, BranchApi(owner) + "/operational-products?q=" + Uri.EscapeDataString(request.name));
        Assert.Equal(id, Assert.Single(purchasingRows.EnumerateArray()).GetProperty("id").GetGuid());

        await GoToAsync(page, address);
        await page.GetByRole(AriaRole.Searchbox, new() { Name = "Buscar en mis productos" }).FillAsync(request.name);
        var edit = Button(page, "Editar " + request.name);
        await Expect(edit).ToBeVisibleAsync();
        var evidence = Environment.GetEnvironmentVariable("MEDIPOS_E2E_EVIDENCE");
        await CatalogCaptureAsync(page, evidence, "catalog-products.png");
        await edit.ClickAsync();
        await Expect(page.GetByRole(AriaRole.Dialog, new() { Name = "Editar producto" })).ToHaveClassAsync(new System.Text.RegularExpressions.Regex("task-drawer"));
        await Expect(page.GetByRole(AriaRole.Textbox, new() { Name = "Nombre del producto", Exact = true })).ToHaveValueAsync(request.name);
        await CatalogCaptureAsync(page, evidence, "catalog-editor-data.png");
        await Button(page, "Presentaciones y precios").ClickAsync();
        await Expect(page.GetByText("S/ 4.50 · Personalizado", new() { Exact = true })).ToBeVisibleAsync();
        await Expect(page.GetByText("S/ 40.00 · Personalizado", new() { Exact = true })).ToBeVisibleAsync();
        await Expect(page.GetByText("S/ 60.00 · Automático", new() { Exact = true })).ToBeVisibleAsync();
        await CatalogCaptureAsync(page, evidence, "catalog-editor-prices.png");
        await page.SetViewportSizeAsync(768, 820);
        Assert.True(await page.EvaluateAsync<bool>("document.documentElement.scrollWidth <= document.documentElement.clientWidth"));
        await page.SetViewportSizeAsync(320, 760);
        Assert.True(await page.EvaluateAsync<bool>("document.documentElement.scrollWidth <= document.documentElement.clientWidth"));
        await Expect(Button(page, "Guardar presentaciones")).ToBeInViewportAsync();
        await CatalogCaptureAsync(page, evidence, "catalog-editor-prices-320.png");
        await page.SetViewportSizeAsync(1366, 900);
        await Button(page, "Cerrar Editar producto").ClickAsync();

        await Button(page, "Nuevo producto").ClickAsync();
        await Button(page, "Medicamento").ClickAsync();
        await Button(page, "Desde DIGEMID").ClickAsync();
        await page.GetByRole(AriaRole.Searchbox, new() { Name = "Buscar referencias DIGEMID" }).FillAsync(ReferenceName);
        await Expect(Button(page, "Añadir " + ReferenceName)).ToBeVisibleAsync();
        await CatalogCaptureAsync(page, evidence, "catalog-digemid.png");
        await Button(page, "Añadir " + ReferenceName).ClickAsync();
        await page.GetByLabel("Precio de venta base (S/)").FillAsync("1.00");
        await Button(page, "Guardar").ClickAsync();
        await Expect(page.GetByRole(AriaRole.Dialog, new() { Name = "Producto registrado" })).ToBeVisibleAsync();
        await CatalogCaptureAsync(page, evidence, "catalog-created.png");
        await Button(page, "Listo").ClickAsync();
        await Button(page, "Nuevo producto").ClickAsync();
        await Button(page, "Medicamento").ClickAsync();
        await Button(page, "Desde DIGEMID").ClickAsync();
        await page.GetByRole(AriaRole.Searchbox, new() { Name = "Buscar referencias DIGEMID" }).FillAsync(ReferenceName);
        await Expect(page.GetByText("Incorporado", new() { Exact = true })).ToBeVisibleAsync();
        await Expect(Button(page, "Añadir " + ReferenceName)).ToHaveCountAsync(0);
        await Expect(Button(page, "Añadir " + ReferenceName + " alternativa")).ToBeVisibleAsync();
        await CatalogCaptureAsync(page, evidence, "catalog-digemid.png");
        await Button(page, "Cerrar Nuevo producto").ClickAsync();

        await using var verify = database.CreateContext(owner.TenantId);
        var saved = await verify.BusinessProducts.SingleAsync(row => row.Id == id, Token);
        Assert.Equal(0.60m, saved.RetailPrice);
        Assert.False(await verify.InventoryLots.AnyAsync(row => row.BusinessProductId == id, Token));
        Assert.False(await verify.StockMovements.AnyAsync(row => row.BusinessProductId == id, Token));
    }

    private static async Task CatalogCaptureAsync(IPage page, string? directory, string name)
    {
        if (!string.IsNullOrWhiteSpace(directory))
            await page.ScreenshotAsync(new() { Path = Path.Combine(directory, name) });
    }

    private const string CatalogIngredient = "Ingrediente P5 trazable";
    private const string CatalogTarget = "Medicamento sintético P5";
    private const string CatalogCreated = "Producto local P5";
    private const string ReferenceName = "Referencia sintética P5";
    private const string CatalogBrand = @"Marca %_\ literal";

    private async Task P5Async(BrowserHost host, PostgreSqlFixture database)
    {
        var trace = new CatalogPilotTrace(output);
        trace.Start("SEED", "ACTORS");
        try
        {
            await RunCatalogPilotAsync(host, database, trace);
        }
        catch
        {
            trace.Fail();
            throw;
        }

        trace.Pass();
    }

    private static async Task RunCatalogPilotAsync(BrowserHost host, PostgreSqlFixture database, CatalogPilotTrace trace)
    {
        var (owner, cashier, outsider, category, target, firstProduct, reference, privateProduct) = await SeedCatalogAsync(database, trace);
        trace.Step("SESSIONS");
        await using var browser = await host.NewBrowserContextAsync();
        await using var worker = await host.NewBrowserContextAsync();
        await using var foreign = await host.NewBrowserContextAsync();
        await host.SignInAsync(browser, owner.UserId);
        await host.SignInAsync(worker, cashier.UserId);
        await host.SignInAsync(foreign, outsider.UserId);
        var page = await browser.NewPageAsync();
        var workspace = host.Origin + Workspace(owner);
        var directory = $"/api/tenants/{owner.TenantId:D}/products";
        trace.Pass();
        trace.Start("SEARCH", "DEFAULT_PAGE");
        await VerifyCatalogSearchAsync(host, browser, worker, foreign, page, workspace, directory, owner, category, target, firstProduct, trace);
        trace.Step("FOREIGN_DIRECTORY");
        var outsidePath = $"/api/tenants/{outsider.TenantId:D}/products";
        Assert.Equal(privateProduct, Assert.Single((await GetAsync(host, foreign, QueryHelpers.AddQueryString(outsidePath, "q", CatalogBrand)))
            .EnumerateArray()).GetProperty("id").GetGuid());
        trace.Pass();
        trace.Start("CREATE", "FORM");
        var product = await CatalogCreateFromUiAsync(host, database, owner, page, workspace, directory, category, trace);
        trace.Pass();
        trace.Start("EDIT", "METADATA");
        await VerifyCatalogWritesAsync(host, database, browser, page, owner, workspace, directory, category, product, reference, trace);
        trace.Pass();
        trace.Start("IMPORT", "TEMPLATE");
        var importJob = await VerifyCatalogImportAsync(host, browser, foreign, page, owner, workspace, category, trace);

        trace.Pass();
        trace.Start("PERSISTENCE", "RLS");
        await using var verify = database.CreateContext(owner.TenantId);
        Assert.False(await verify.BusinessProducts.IgnoreQueryFilters().AnyAsync(row => row.Id == privateProduct, Token));
        trace.Step("LOCAL_AND_LINKED");
        var local = await verify.BusinessProducts.SingleAsync(row => row.Id == product, Token);
        Assert.StartsWith("MP-", local.InternalCode);
        Assert.Equal((product, "Corrección P5", 2.57m, (decimal?)1.23m, false),
            (local.Id, local.Name, local.RetailPrice, local.WholesalePrice, local.IsActive));
        Assert.Null(local.GlobalProductId);
        var linked = await verify.BusinessProducts.SingleAsync(row => row.GlobalProductId == reference, Token);
        Assert.StartsWith("MP-", linked.InternalCode);
        Assert.Equal(reference, linked.GlobalProductId);
        Assert.Equal(ReferenceName, (await verify.GlobalProducts.SingleAsync(row => row.Id == reference, Token)).Name);
        trace.Step("UNITS");
        var units = await verify.ProductUnits.Where(row => row.BusinessProductId == product).ToListAsync(Token);
        Assert.Equal(1m, Assert.Single(units, unit => unit.IsBaseUnit).ConversionToBase);
        Assert.Equal(10.125m, Assert.Single(units, unit => !unit.IsBaseUnit).ConversionToBase);
        trace.Step("IMPORT_ROWS");
        var import = await verify.ImportJobs.SingleAsync(Token);
        Assert.Equal((importJob, 22, 1, 21), (import.Id, import.TotalRows, import.ImportedRows, import.InvalidRows));
        Assert.Equal(22, await verify.ImportRowResults.CountAsync(Token));
        var imported = await verify.BusinessProducts.SingleAsync(row => row.InternalCode == "P5-XLSX", Token);
        Assert.Equal(2.12m, imported.RetailPrice);
        Assert.True((await verify.ProductUnits.SingleAsync(row => row.BusinessProductId == imported.Id, Token)).IsBaseUnit);
        Assert.False(await verify.BusinessProducts.AnyAsync(row => row.InternalCode.StartsWith("P5-BAD"), Token));
        trace.Step("AUDIT");
        var audit = await verify.AuditLogs.Where(row => row.EntityId == product || row.EntityId == linked.Id || row.EntityId == importJob).ToListAsync(Token);
        Assert.Equal(7, audit.Count);
        Assert.All(audit, row => Assert.Equal(owner.UserId, row.ActorId));
        Assert.Single(audit, row => row.Action == AuditAction.BusinessProductCreated && row.EntityId == product);
        Assert.Single(audit, row => row.Action == AuditAction.BusinessProductCreated && row.EntityId == linked.Id);
        Assert.Single(audit, row => row.Action == AuditAction.BusinessProductDataCorrected);
        Assert.Single(audit, row => row.Action == AuditAction.BusinessProductPriceChanged);
        Assert.Single(audit, row => row.Action == AuditAction.BusinessProductStatusChanged);
        Assert.Single(audit, row => row.Action == AuditAction.BusinessProductUnitsChanged);
        Assert.Single(audit, row => row.Action == AuditAction.CatalogProductsImported);
        trace.Step("NO_STOCK");
        Assert.Empty(await verify.InventoryLots.ToListAsync(Token));
        Assert.Empty(await verify.StockMovements.ToListAsync(Token));
        trace.Step("CLEANUP");
    }

    private static async Task<(IdentityAccessTestSetup.Setup Owner, IdentityAccessTestSetup.Setup Cashier, IdentityAccessTestSetup.Setup Outsider,
        Guid Category, Guid Target, string FirstProduct, Guid Reference, Guid PrivateProduct)> SeedCatalogAsync(PostgreSqlFixture database, CatalogPilotTrace trace)
    {
        await using var seed = IdentityAccessTestSetup.CreateServices(database, TimeProvider.System);
        await using var scope = seed.CreateAsyncScope();
        var source = scope.ServiceProvider;
        var now = DateTimeOffset.UtcNow;
        var owner = await IdentityAccessTestSetup.CreateAsync(source, TenantRole.Owner, now);
        var cashier = await CashTransferTestData.AddCashierAsync(source, owner, owner.BranchId);
        await source.GetRequiredService<ReplaceWorkScheduleHandler>().HandleAsync(new(owner.TenantId, cashier.MembershipId,
            Enum.GetValues<DayOfWeek>().Select(day => new WorkWindow(day, TimeOnly.MinValue, new TimeOnly(23, 59, 59))).ToArray(), owner.ActorId), Token);
        trace.Step("PRODUCTS");
        var category = Category.Create("Medicamentos", now);
        var medicine = MedicineData.Create([MedicineComponent.Create("Ingrediente común P5", "25 mg")], "Tableta", "Oral");
        var reference = GlobalProduct.Create(ProductType.Medicine, ReferenceName, category.Id, "Marca P5", null, medicine, now);
        await using (var global = database.CreateContext())
        {
            global.Categories.Add(category);
            global.GlobalProducts.Add(reference);
            await global.SaveChangesAsync(Token);
        }
        var retail = await source.GetRequiredService<MediPOS.Application.Modules.Catalog.TenantCategoryMaintenance>()
            .SaveAsync(owner.TenantId, null, "Venta general P5", true, null, owner.UserId, Token);
        var products = Enumerable.Range(1, 51).Select(i =>
            BusinessProduct.CreateLocal(owner.TenantId, $"P5-{i:D2}", ProductType.Medicine, $"Artículo P5 {i:D2}",
                category.Id, "Marca corriente", null, medicine, 1m, null, now)).OrderBy(product => product.Id).ToArray();
        var target = products[^1];
        target.CorrectLocalData(CatalogTarget, category.Id, CatalogBrand, null,
            MedicineData.Create([MedicineComponent.Create(CatalogIngredient, "25 mg")], "Tableta", "Oral"));
        target.SetStatus(false);
        await using (var fixtureRows = database.CreateContext(owner.TenantId))
        {
            fixtureRows.BusinessProducts.AddRange(products);
            await fixtureRows.SaveChangesAsync(Token);
        }
        trace.Step("FOREIGN_TENANT");
        await using var otherScope = seed.CreateAsyncScope();
        var otherServices = otherScope.ServiceProvider;
        var outsider = await IdentityAccessTestSetup.CreateAsync(otherServices, TenantRole.Owner, now);
        var otherCategory = await otherServices.GetRequiredService<MediPOS.Application.Modules.Catalog.TenantCategoryMaintenance>()
            .SaveAsync(outsider.TenantId, null, "Venta general", true, null, outsider.UserId, Token);
        var other = await otherServices.GetRequiredService<CreateLocalBusinessProductHandler>().HandleAsync(new(outsider.TenantId,
            "P5-OTHER", ProductType.Retail, "Otro catálogo privado P5", otherCategory.Id, CatalogBrand, null, null, 1m, null, outsider.ActorId), Token);
        await SeedVerifiedPilotProfilesAsync(database, owner.UserId, cashier.UserId, outsider.UserId);
        return (owner, cashier, outsider, retail.Id, target.Id, products[0].Name, reference.Id, other.Id);
    }

    private static async Task VerifyCatalogSearchAsync(BrowserHost host, IBrowserContext browser, IBrowserContext worker,
        IBrowserContext foreign, IPage page, string workspace, string directory, IdentityAccessTestSetup.Setup owner, Guid category, Guid target,
        string firstProduct, CatalogPilotTrace trace)
    {
        var first = await GetAsync(host, browser, directory);
        Assert.Equal(50, first.GetArrayLength());
        Assert.DoesNotContain(first.EnumerateArray(), value => value.GetProperty("id").GetGuid() == target);
        Assert.Equal(target, Assert.Single((await GetAsync(host, browser, directory + "?offset=50"))
            .EnumerateArray()).GetProperty("id").GetGuid());
        trace.Step("INGREDIENT_UI");
        await GoToAsync(page, workspace + "/productos");
        var name = Button(page, "Editar " + CatalogTarget);
        await Expect(Button(page, "Editar " + firstProduct)).ToBeVisibleAsync();
        await Expect(name).ToHaveCountAsync(0);
        var filter = page.GetByRole(AriaRole.Form, new() { Name = "Filtros de mis productos" });
        await filter.GetByRole(AriaRole.Searchbox).FillAsync(CatalogIngredient);
        await filter.GetByLabel("Categoría").SelectOptionAsync(new SelectOptionValue { Label = "Medicamentos" });
        await filter.GetByLabel("Estado").SelectOptionAsync("inactive");
        await Expect(name).ToBeVisibleAsync();
        await Expect(Button(page, "Editar " + firstProduct)).ToHaveCountAsync(0);
        trace.Step("LITERAL_FILTERS");
        var literal = QueryHelpers.AddQueryString(directory, "q", @"%_\");
        Assert.Equal(target, Assert.Single((await GetAsync(host, browser, literal)).EnumerateArray()).GetProperty("id").GetGuid());
        Assert.Empty((await GetAsync(host, browser, literal + "&status=active")).EnumerateArray());
        Assert.Empty((await GetAsync(host, browser, literal + $"&categoryId={Guid.NewGuid():D}")).EnumerateArray());
        Assert.Empty((await GetAsync(host, browser, literal + "&offset=1")).EnumerateArray());
        await GetAsync(host, browser, directory + "?status=1", 400);
        trace.Step("PERMISSIONS");
        await GetAsync(host, worker, literal, 403);
        await GetAsync(host, foreign, literal, 403);
        var operational = await GetAsync(host, worker, QueryHelpers.AddQueryString(BranchApi(owner) + "/operational-products", "q", CatalogTarget));
        Assert.Empty(operational.EnumerateArray());
        trace.Step("CLEAR");
        await Button(page, "Restablecer filtros").ClickAsync();
        await Expect(Button(page, "Editar " + firstProduct)).ToBeVisibleAsync();
    }

    private static async Task<Guid> CatalogCreateFromUiAsync(BrowserHost host, PostgreSqlFixture database, IdentityAccessTestSetup.Setup owner,
        IPage page, string workspace, string directory, Guid category, CatalogPilotTrace trace)
    {
        var endpoint = host.Origin + directory + "/local";
        var probe = new CreatePostProbe(endpoint, trace);
        trace.Step("PREFLIGHT");
        await CheckCatalogSnapshotAsync(database, owner, probe, trace, before: true);
        page.Request += probe.ObserveRequest;
        try
        {
            // Observe the whole form: even advancing a step must not submit a write.
            await page.RouteAsync(endpoint, probe.InterceptAsync);
            try
            {
                await ExerciseCatalogCreateAsync(host, owner, page, workspace, category, probe, trace);
            }
            catch
            {
                try { await CheckCatalogSnapshotAsync(database, owner, probe, trace, observeOnly: true); }
                catch { trace.Create("READ FAILED"); }
                throw;
            }
            trace.Step("PERSISTENCE");
            await CheckCatalogSnapshotAsync(database, owner, probe, trace);
            trace.Step("COUNTS");
            probe.AssertSinglePost();
            return probe.Product;
        }
        finally
        {
            page.Request -= probe.ObserveRequest;
            probe.ReportCounts();
        }
    }

    private static async Task ExerciseCatalogCreateAsync(BrowserHost host, IdentityAccessTestSetup.Setup owner, IPage page,
        string workspace, Guid category, CreatePostProbe probe, CatalogPilotTrace trace)
    {
        trace.Step("FORM");
        await Button(page, "Nuevo producto").ClickAsync();
        var form = page.GetByRole(AriaRole.Dialog, new() { Name = "Nuevo producto" });
        await form.GetByLabel("Nombre del producto").FillAsync(CatalogCreated);
        await form.GetByLabel("Categoría").SelectOptionAsync(category.ToString("D"));
        await form.GetByLabel("Precio de venta (S/)").FillAsync("1.23");
        trace.Step("REVIEW");
        var key = $"medipos-catalog-creation/{owner.UserId:D}/{owner.TenantId:D}/{owner.MembershipId:D}";
        var save = form.GetByRole(AriaRole.Button, new() { Name = "Guardar", Exact = true });
        await Expect(save).ToHaveCountAsync(1);
        await Expect(save).ToBeVisibleAsync();
        await Expect(save).ToBeEnabledAsync();
        Assert.True(await form.GetByRole(AriaRole.Form, new() { Name = "Crear producto local" })
            .EvaluateAsync<bool>("form => form.matches(':valid')"));
        Assert.Null(await page.EvaluateAsync<string?>("key => sessionStorage.getItem(key)", key));
        Assert.False(QueryHelpers.ParseQuery(new Uri(page.Url).Query).ContainsKey("catalogPending"));
        probe.AssertNoPost();
        trace.Step("CLICK");
        await save.ClickAsync();
        trace.Create("CLICK DONE");
        await probe.WaitForDiscardAsync();
        trace.Step("UI_PENDING");
        await Expect(Button(page, "Consultar operación original")).ToBeEnabledAsync();
        await Expect(save).ToHaveCountAsync(0);
        var original = $"receipt:{probe.RequestId:D}:tenant:local";
        Assert.Equal(original, await page.EvaluateAsync<string>("key => sessionStorage.getItem(key)", key));
        trace.Create("GUARD PENDING");
        trace.Step("REENTRY");
        await GoToAsync(page, workspace + "/productos");
        await Expect(Button(page, "Nuevo producto")).ToBeDisabledAsync();
        Assert.Equal(original, await page.EvaluateAsync<string>("key => sessionStorage.getItem(key)", key));
        var consult = Button(page, "Consultar producto de la operación");
        trace.Step("RECONCILIATION_CONSULT");
        var detail = await page.RunAndWaitForResponseAsync(async () =>
        {
            await consult.ClickAsync();
            trace.Step("RECONCILIATION_GET");
        },
            response => response.Request.Method == "GET" && response.Url == host.Origin + $"/api/tenants/{owner.TenantId:D}/products/{probe.Product:D}");
        trace.Step("RECONCILIATION_HTTP");
        Assert.Equal(200, detail.Status);
        trace.Step("RECONCILIATION_ID_CODE");
        var recovered = (await detail.JsonAsync())!.Value.GetProperty("product");
        Assert.Equal(probe.Product, recovered.GetProperty("id").GetGuid());
        var code = recovered.GetProperty("internalCode").GetString()!;
        Assert.StartsWith("MP-", code);
        trace.Step("RECONCILIATION_OBSERVED");
        await Expect(page.GetByText($"Producto consultado: {CatalogCreated} · Código {code}.", new() { Exact = false })
            .Filter(new() { Visible = true })).ToBeVisibleAsync();
        trace.Step("RECONCILIATION_INPUT");
        await page.GetByRole(AriaRole.Textbox, new() { Name = "Código interno de la solicitud original", Exact = true }).FillAsync(code);
        trace.Step("RECONCILIATION_CHECKBOX");
        await page.GetByRole(AriaRole.Checkbox, new() { NameRegex = new("^Verifiqué el código") }).CheckAsync();
        var confirm = Button(page, "Continuar tras conciliación verificada");
        trace.Step("RECONCILIATION_CONFIRM");
        await Expect(confirm).ToBeEnabledAsync();
        await confirm.ClickAsync();
        trace.Step("RECONCILIATION_UNLOCK");
        await Expect(Button(page, "Nuevo producto")).ToBeEnabledAsync();
        trace.Step("RECONCILIATION_STORAGE");
        Assert.Null(await page.EvaluateAsync<string?>("key => sessionStorage.getItem(key)", key));
        trace.Step("RECONCILIATION_COUNTS");
        probe.AssertSinglePost();
        await page.GetByRole(AriaRole.Searchbox, new() { Name = "Buscar en mis productos" }).FillAsync(code);
        await Expect(Button(page, "Editar " + CatalogCreated)).ToBeVisibleAsync();
    }

    private static async Task VerifyCatalogWritesAsync(BrowserHost host, PostgreSqlFixture database, IBrowserContext browser, IPage page, IdentityAccessTestSetup.Setup owner,
        string workspace, string directory, Guid category, Guid product, Guid reference, CatalogPilotTrace trace)
    {
        var detailPath = BranchApi(owner) + $"/products/{product:D}";
        var target = directory + $"/{product:D}";
        var revision = (await GetAsync(host, browser, detailPath)).GetProperty("revision").GetString();
        await Button(page, "Editar " + CatalogCreated).ClickAsync();
        var edit = page.GetByRole(AriaRole.Form, new() { Name = "Corregir producto local" });
        await edit.GetByLabel("Nombre del producto").FillAsync("Corrección P5");
        await edit.GetByRole(AriaRole.Checkbox, new() { NameRegex = new("^Verifiqué los atributos") }).CheckAsync();
        await edit.GetByRole(AriaRole.Button, new() { Name = "Guardar cambios", Exact = true }).ClickAsync();
        await Expect(edit.GetByLabel("Nombre del producto")).ToHaveValueAsync("Corrección P5");
        await Expect(page.GetByRole(AriaRole.Dialog, new() { Name = "Editar producto" })
            .GetByText("Operación guardada y producto consultado nuevamente en el servidor.", new() { Exact = false })).ToBeVisibleAsync();
        trace.Step("STALE_REVISION");
        await PutCatalogAsync(host, browser, target + "/local-data",
            new { expectedRevision = revision, name = "Revisión obsoleta", categoryId = category, brandOrLaboratory = "Marca P5" }, 409, "catalog.concurrent_change");
        trace.Step("PRICES");
        await PutCatalogAsync(host, browser, target + "/prices", new { retailPrice = 2.57m, wholesalePrice = 1.23m });
        var units = new[]
        {
            new { name = "Base P5", conversionToBase = 1m, isBaseUnit = true, isActive = true },
            new { name = "Caja P5", conversionToBase = 10.125m, isBaseUnit = false, isActive = true },
        };
        var originalConfig = await GetAsync(host, browser, target + "/unit-configuration");
        var baseId = Assert.Single(originalConfig.GetProperty("units").EnumerateArray()).GetProperty("id").GetGuid();
        var newUnits = units.Select(unit => new { id = unit.isBaseUnit ? (Guid?)baseId : null, unit.name, unit.conversionToBase, unit.isBaseUnit, unit.isActive }).ToArray();
        await VerifyVersionedUnitsAsync(host, database, browser, owner, product, target + "/unit-configuration", newUnits, trace);
        trace.Step("LEGACY_UNITS");
        await PutCatalogAsync(host, browser, target + "/units", new { units }, 404, "http.404");
        trace.Step("STATUS");
        await PutCatalogAsync(host, browser, target + "/status", new { isActive = false });
        var saved = (await GetAsync(host, browser, detailPath)).GetProperty("product");
        Assert.Equal(2.57m, saved.GetProperty("retailPrice").GetDecimal());
        Assert.Equal(1.23m, saved.GetProperty("wholesalePrice").GetDecimal());
        Assert.False(saved.GetProperty("isActive").GetBoolean());

        trace.Pass();
        trace.Start("ASSOCIATION", "FORM");
        await GoToAsync(page, workspace + "/productos");
        var linkedId = await AssociateCatalogReferenceAsync(host, page, directory, reference, trace);
        await PutCatalogAsync(host, browser, directory + $"/{linkedId:D}/local-data",
            new { expectedRevision = "0", name = "No permitido", categoryId = category, brandOrLaboratory = "Marca P5" }, 409, "catalog.global_reference_locked");
    }

    private static async Task VerifyVersionedUnitsAsync(BrowserHost host, PostgreSqlFixture database, IBrowserContext browser,
        IdentityAccessTestSetup.Setup owner, Guid product, string path, object units, CatalogPilotTrace trace)
    {
        trace.Step("UNITS_READ_BEFORE");
        var before = await ReadUnitsSnapshotAsync(database, owner, product);
        trace.UnitsRead("BEFORE", before, before);
        try
        {
            trace.Step("UNITS_GET");
            var config = await GetAsync(host, browser, path, observeStatus: status => trace.UnitsStatus("GET", status));
            trace.Step("UNITS_VERSION");
            var version = config.GetProperty("version").GetUInt32();
            Assert.NotEqual(0u, version);
            Assert.Equal(before.Version, version);
            var payload = new { expectedVersion = version, units };

            trace.Step("UNITS_PUT");
            await PutCatalogAsync(host, browser, path, payload, unitsTrace: trace);
            trace.Step("UNITS_READ_AFTER_PUT");
            var saved = await ReadUnitsSnapshotAsync(database, owner, product);
            trace.UnitsRead("AFTER_PUT", saved, before);
            trace.Step("UNITS_PERSISTED_VERSION");
            Assert.NotEqual(before.Version, saved.Version);
            trace.Step("UNITS_PERSISTED_ROWS");
            Assert.Equal(2, saved.Units.Length);
            Assert.All(saved.Units, unit => { Assert.NotEqual(Guid.Empty, unit.Id); Assert.True(unit.Active); });
            var baseUnit = Assert.Single(saved.Units, unit => unit.Base);
            var box = Assert.Single(saved.Units, unit => !unit.Base);
            Assert.Equal(("Base P5", 1m), (baseUnit.Name, baseUnit.Factor));
            Assert.Equal(("Caja P5", 10.125m), (box.Name, box.Factor));
            Assert.All(before.Units, unit => Assert.Contains(saved.Units, row => row.Id == unit.Id && row.Factor == unit.Factor && row.Base == unit.Base));
            trace.Step("UNITS_AUDIT");
            var audit = Assert.Single(saved.Audits.Except(before.Audits));
            Assert.Equal(before.Audits.Length + 1, saved.Audits.Length);
            Assert.Equal(owner.UserId, audit.Actor);
            trace.Step("UNITS_EFFECTS");
            Assert.Equal(before.Effects, saved.Effects);

            trace.Step("UNITS_STALE");
            await PutCatalogAsync(host, browser, path, payload, 409, "catalog.concurrent_change", trace);
            trace.Step("UNITS_READ_AFTER_STALE");
            var afterConflict = await ReadUnitsSnapshotAsync(database, owner, product);
            trace.UnitsRead("AFTER_STALE", afterConflict, saved);
            trace.Step("UNITS_CONFLICT_STATE");
            Assert.Equal(saved.Version, afterConflict.Version);
            Assert.Equal(saved.Units, afterConflict.Units);
            Assert.Equal(saved.Audits, afterConflict.Audits);
            Assert.Equal(saved.Effects, afterConflict.Effects);
        }
        catch
        {
            // A snapshot on failure can be taken while a write is still settling.
            try { trace.UnitsRead("INCONCLUSIVE", await ReadUnitsSnapshotAsync(database, owner, product), before); }
            catch { trace.UnitsReadFailed(); }
            throw;
        }
    }

    private sealed record UnitsSnapshot(uint Version, (Guid Id, string Name, decimal Factor, bool Base, bool Active)[] Units,
        (Guid Id, Guid Actor)[] Audits, (int Lots, int Moves, int Sales, int Purchases, int Transfers) Effects);

    private static async Task<UnitsSnapshot> ReadUnitsSnapshotAsync(PostgreSqlFixture database, IdentityAccessTestSetup.Setup owner, Guid product)
    {
        await using var db = database.CreateContext(owner.TenantId);
        await using var snapshot = await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.RepeatableRead, Token);
        var version = await db.BusinessProducts.Where(row => row.Id == product)
            .Select(row => EF.Property<uint>(row, "Version")).SingleAsync(Token);
        var units = await db.ProductUnits.Where(row => row.BusinessProductId == product).OrderBy(row => row.Id)
            .Select(row => new { row.Id, row.Name, row.ConversionToBase, row.IsBaseUnit, row.IsActive }).ToArrayAsync(Token);
        var audits = await db.AuditLogs.Where(row => row.EntityId == product && row.Action == AuditAction.BusinessProductUnitsChanged)
            .OrderBy(row => row.Id).Select(row => new { row.Id, row.ActorId }).ToArrayAsync(Token);
        return new(version, units.Select(row => (row.Id, row.Name, row.ConversionToBase, row.IsBaseUnit, row.IsActive)).ToArray(),
            audits.Select(row => (row.Id, row.ActorId)).ToArray(),
            (await db.InventoryLots.CountAsync(row => row.BusinessProductId == product, Token),
                await db.StockMovements.CountAsync(row => row.BusinessProductId == product, Token),
                await db.SaleLines.CountAsync(row => row.BusinessProductId == product, Token),
                await db.PurchaseLines.CountAsync(row => row.BusinessProductId == product, Token),
                await db.TransferLines.CountAsync(row => row.BusinessProductId == product, Token)));
    }

    private static async Task<Guid> AssociateCatalogReferenceAsync(BrowserHost host, IPage page, string directory, Guid reference, CatalogPilotTrace trace)
    {
        var endpoint = host.Origin + directory + "/from-global";
        var posts = 0;
        bool IsAssociation(IRequest request) => request.Method == "POST" && request.Url == endpoint;
        void ObserveAssociation(object? sender, IRequest request)
        {
            if (IsAssociation(request)) Interlocked.Increment(ref posts);
        }

        page.Request += ObserveAssociation;
        try
        {
            await Button(page, "Nuevo producto").ClickAsync();
            await Button(page, "Medicamento").ClickAsync();
            await Button(page, "Desde DIGEMID").ClickAsync();
            await page.GetByRole(AriaRole.Searchbox, new() { Name = "Buscar referencias DIGEMID" }).FillAsync(ReferenceName);
            await Button(page, "Añadir " + ReferenceName).ClickAsync();
            var link = page.GetByRole(AriaRole.Form, new() { Name = "Asociar producto global" });
            await Expect(link.GetByLabel("Código interno", new() { Exact = true })).ToHaveCountAsync(0);
            await link.GetByLabel("Precio de venta base (S/)").FillAsync("4.12");
            var confirm = Button(page, "Guardar");
            await Expect(link.GetByLabel("Nombre del producto")).ToHaveValueAsync(ReferenceName);
            await Expect(link.GetByLabel("Nombre del producto")).ToHaveAttributeAsync("readonly", "");
            await Expect(confirm).ToBeEnabledAsync();
            Assert.False(QueryHelpers.ParseQuery(new Uri(page.Url).Query).ContainsKey("catalogPending"));
            Assert.Equal(0, Volatile.Read(ref posts));

            trace.Step("POST");
            var linked = await page.RunAndWaitForResponseAsync(() => confirm.PressAsync("Enter"), response => IsAssociation(response.Request));
            Assert.Equal(201, linked.Status);
            var linkedRow = (await linked.JsonAsync())!.Value;
            Assert.Equal(reference, linkedRow.GetProperty("globalProductId").GetGuid());
            trace.Step("READ_ONLY_REFERENCE");
            await Expect(page.GetByText("Producto guardado correctamente.", new() { Exact = true })).ToBeVisibleAsync();
            Assert.Equal(1, Volatile.Read(ref posts));
            return linkedRow.GetProperty("id").GetGuid();
        }
        finally
        {
            page.Request -= ObserveAssociation;
        }
    }

    private static async Task PutCatalogAsync(BrowserHost host, IBrowserContext browser, string path, object payload, int status = 200,
        string? code = null, CatalogPilotTrace? unitsTrace = null)
    {
        var staleTrace = code is null ? null : unitsTrace;
        staleTrace?.Step("UNITS_STALE_CSRF");
        Action<int>? observeCsrf = staleTrace is null ? null : httpStatus => staleTrace.UnitsStatus("STALE_CSRF", httpStatus);
        Action? observeReuse = staleTrace is null ? null : () => staleTrace.UnitsCsrfReused();
        var csrf = await host.CsrfAsync(browser, observeCsrf, observeReuse);
        staleTrace?.Step("UNITS_STALE_REQUEST");
        var response = await browser.APIRequest.PutAsync(host.Origin + path, new()
        {
            Headers = new Dictionary<string, string> { ["Origin"] = host.Origin, ["X-CSRF-TOKEN"] = csrf },
            DataObject = payload,
            MaxRedirects = 0,
        });
        try
        {
            host.ObserveWriteStatus(browser, response.Status);
            unitsTrace?.UnitsStatus(code is null ? "PUT" : "STALE", response.Status);
            Assert.Equal(status, response.Status);
            if (code is not null)
            {
                unitsTrace?.Step("UNITS_CODE");
                Assert.Equal(code, (await response.JsonAsync())!.Value.GetProperty("code").GetString());
            }
        }
        finally { await response.DisposeAsync(); }
    }

    private static async Task<Guid> VerifyCatalogImportAsync(BrowserHost host, IBrowserContext browser, IBrowserContext foreign, IPage page,
        IdentityAccessTestSetup.Setup owner, string workspace, Guid category, CatalogPilotTrace trace)
    {
        var url = $"/api/tenants/{owner.TenantId:D}/product-imports";
        // The writer remains a historical API contract. The workspace only exposes its original receipts and results.
        var template = await browser.APIRequest.GetAsync(host.Origin + url + "/template");
        try
        {
            Assert.Equal(200, template.Status);
            Assert.Contains("medipos-product-import-v1.xlsx", template.Headers["content-disposition"], StringComparison.Ordinal);
        }
        finally { await template.DisposeAsync(); }
        trace.Step("WORKBOOK");
        var good = ProductImportTestData.Retail(category, "P5-XLSX");
        var bad = Enumerable.Range(1, 21).Select(i =>
        {
            var row = ProductImportTestData.Retail(category, $"P5-BAD-{i:D2}");
            row["RetailPrice"] = "-1";
            return row;
        });
        const string fileName = "b02-p5.xlsx";
        var request = Guid.NewGuid().ToString("D");
        var workbook = await ProductImportTestData.WorkbookAsync([good, .. bad]);
        var options = new APIRequestContextOptions
        {
            DataByte = workbook,
            Headers = new Dictionary<string, string>
            {
                ["Content-Type"] = "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
                ["Origin"] = host.Origin,
                ["X-CSRF-TOKEN"] = await host.CsrfAsync(browser),
                ["Idempotency-Key"] = request,
            },
            MaxRedirects = 0,
        };
        trace.Step("POST_LOST_ACK");
        Guid job;
        var posted = await browser.APIRequest.PostAsync(host.Origin + url + "?fileName=" + fileName, options);
        try
        {
            Assert.Equal(201, posted.Status);
            job = (await posted.JsonAsync())!.Value.GetProperty("importJobId").GetGuid();
        }
        finally { await posted.DisposeAsync(); }
        await GoToAsync(page, workspace + "/importacion?importPending=" + request);
        await Expect(Button(page, "Importar productos")).ToHaveCountAsync(0);
        await Expect(Button(page, "Localizar trabajo por su intención original")).ToBeEnabledAsync();
        trace.Step("RECEIPT");
        await page.ReloadAsync();
        await Button(page, "Localizar trabajo por su intención original").ClickAsync();
        await Expect(page.GetByRole(AriaRole.Heading, new() { Name = "Resultado: Completado" })).ToBeVisibleAsync();
        Assert.Equal(job.ToString("D"), QueryHelpers.ParseQuery(new Uri(page.Url).Query)["importJob"].ToString());
        trace.Step("PAGINATION");
        var first = await GetAsync(host, browser, url + $"/{job:D}?limit=20");
        Assert.Equal((22, 1, 21), (first.GetProperty("totalRows").GetInt32(), first.GetProperty("importedRows").GetInt32(),
            first.GetProperty("invalidRows").GetInt32()));
        Assert.Equal(20, first.GetProperty("rows").GetArrayLength());
        await Button(page, "Resultados siguientes").ClickAsync();
        var results = page.GetByRole(AriaRole.Region, new() { Name = "Tabla de resultados de importación" });
        await Expect(results.GetByRole(AriaRole.Row)).ToHaveCountAsync(3);
        await Expect(results.GetByRole(AriaRole.Cell, new() { Name = "25", Exact = true })).ToBeVisibleAsync();
        trace.Step("PERMISSIONS");
        await GetAsync(host, foreign, url + $"/{job:D}", 403);
        trace.Step("COMPLETE");
        await Button(page, "Finalizar revisión de importación").ClickAsync();
        Assert.NotEqual(Guid.Empty, job);
        return job;
    }

    private static string CountBand(int count) => count switch { 0 => "0", 1 => "1", _ => "MANY" };

    private static async Task CheckCatalogSnapshotAsync(PostgreSqlFixture database, IdentityAccessTestSetup.Setup owner,
        CreatePostProbe probe, CatalogPilotTrace trace, bool before = false, bool observeOnly = false)
    {
        // Fresh runtime connection and a consistent tenant snapshot, including on the failure path.
        var settled = probe.ReceivedResponse;
        var replyId = probe.Product;
        await using var db = database.CreateContext(owner.TenantId);
        await using var snapshot = await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.RepeatableRead, Token);
        var products = db.BusinessProducts.Where(row => row.Name == CatalogCreated).Select(row => row.Id);
        var ids = await products.ToListAsync(Token);
        var created = db.AuditLogs.Where(row => row.Action == AuditAction.BusinessProductCreated &&
            (products.Contains(row.EntityId) || row.EntityId == replyId));
        var audits = await created.CountAsync(Token);
        var byOwner = await created.CountAsync(row => row.ActorId == owner.UserId, Token);
        // This isolated tenant starts with no lots or movements, including for the other seeded products.
        var lots = await db.InventoryLots.CountAsync(Token);
        var moves = await db.StockMovements.CountAsync(Token);
        var matches = replyId == Guid.Empty ? "UNKNOWN" : ids.Count == 1 && ids[0] == replyId ? "YES" : "NO";
        var timing = before ? "BEFORE" : settled ? "AFTER_RESPONSE" : "INCONCLUSIVE";
        trace.Create($"READ {timing} PRODUCTS {CountBand(ids.Count)} AUDIT {CountBand(audits)} OWNER {CountBand(byOwner)} " +
            $"LOTS {CountBand(lots)} MOVES {CountBand(moves)} MATCH {matches}");
        if (observeOnly) return;
        Assert.Equal(before ? 0 : 1, ids.Count);
        Assert.Equal(before ? 0 : 1, audits);
        Assert.Equal(audits, byOwner);
        Assert.Equal(0, lots);
        Assert.Equal(0, moves);
        if (!before) Assert.Equal("YES", matches);
    }

    // CREATE only. The independent browser event and route counter remain active through re-entry.
    private sealed class CreatePostProbe(string endpoint, CatalogPilotTrace trace)
    {
        private readonly TaskCompletionSource<string?> _finished = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private int _posts;
        private int _intercepts;
        private volatile string? _validId;
        private volatile bool _receivedResponse;
        public Guid Product => Guid.TryParse(_validId, out var id) ? id : Guid.Empty;
        public bool ReceivedResponse => _receivedResponse;
        public Guid RequestId { get; private set; }

        public void ObserveRequest(object? sender, IRequest request)
        {
            if (request.Method == "POST" && request.Url == endpoint)
                Interlocked.Increment(ref _posts);
        }

        public async Task InterceptAsync(IRoute route)
        {
            if (route.Request.Method != "POST") { await route.FallbackAsync(); return; }
            if (Interlocked.Increment(ref _intercepts) != 1)
            {
                // Never forward a duplicate, even after the first receipt was discarded.
                try { await route.AbortAsync(); }
                catch { trace.Create("ABORT FAILED"); }
                return;
            }

            string? failure = null;
            IAPIResponse? response = null;
            try
            {
                RequestId = Guid.Parse((await route.Request.HeaderValueAsync("Idempotency-Key"))!);
                response = await route.FetchAsync(new() { MaxRedirects = 0, MaxRetries = 0 });
                _receivedResponse = true;
                var status = response.Status;
                var band = status switch
                {
                    201 => "201",
                    400 => "400",
                    401 => "401",
                    403 => "403",
                    409 => "409",
                    429 => "429",
                    >= 500 and < 600 => "5XX",
                    _ => "OTHER",
                };
                trace.Create("UPSTREAM " + band);
                if (status != 201)
                    failure = status >= 400 ? "UPSTREAM_REJECT" : "RESPONSE_CONTRACT";
                else
                {
                    var body = await response.JsonAsync();
                    var id = body!.Value.GetProperty("id").GetGuid();
                    if (id == Guid.Empty) throw new FormatException();
                    _validId = id.ToString("D");
                    trace.Create("ID VALID");
                }
            }
            catch
            {
                failure = response is null ? "INDETERMINADA" : "RESPONSE_CONTRACT";
                if (response?.Status == 201) trace.Create("ID INVALID");
            }
            try
            {
                await route.AbortAsync();
                trace.Create("ABORT DONE");
            }
            catch
            {
                trace.Create("ABORT FAILED");
                failure ??= "ACK_ABORT";
            }
            if (response is not null)
            {
                try { await response.DisposeAsync(); }
                catch { trace.Create("DISPOSE FAILED"); failure ??= "INDETERMINADA"; }
            }
            _finished.SetResult(failure);
        }

        public async Task WaitForDiscardAsync()
        {
            string? failure;
            try { failure = await _finished.Task.WaitAsync(TimeSpan.FromSeconds(20), Token); }
            catch (TimeoutException)
            {
                trace.Step(Volatile.Read(ref _intercepts) > 0 ? "INDETERMINADA" :
                    Volatile.Read(ref _posts) == 0 ? "NO_POST" : "NO_INTERCEPTION");
                throw;
            }
            if (failure is not null)
            {
                trace.Step(failure);
                throw new InvalidOperationException("The catalog lost-ack boundary failed.");
            }
            trace.Step("COUNTS");
            AssertSinglePost();
        }

        public void AssertNoPost() => AssertCounts(0);
        public void AssertSinglePost() => AssertCounts(1);
        private void AssertCounts(int expected)
        {
            Assert.Equal(expected, Volatile.Read(ref _posts));
            Assert.Equal(expected, Volatile.Read(ref _intercepts));
        }
        public void ReportCounts() => trace.Create($"POST {CountBand(Volatile.Read(ref _posts))} INTERCEPT {CountBand(Volatile.Read(ref _intercepts))}");
    }

    // Only test-authored identifiers cross the diagnostics boundary.
    private sealed class CatalogPilotTrace(ITestOutputHelper output)
    {
        private string _scenario = "";
        private string _check = "";

        public void Start(string scenario, string check)
        {
            _scenario = scenario;
            _check = check;
            output.WriteLine($"B02 P5 DIAG {_scenario} START");
        }

        public void Step(string check) => _check = check;
        public void Create(string observation) => output.WriteLine($"B02 P5 CREATE {observation}");
        public void UnitsCsrfReused() => output.WriteLine("B02 P5 UNITS STALE_CSRF REUSED");

        public void UnitsStatus(string request, int status)
        {
            var band = status switch
            {
                200 => "200",
                400 => "400",
                401 => "401",
                403 => "403",
                404 => "404",
                409 => "409",
                429 => "429",
                >= 500 and < 600 => "5XX",
                _ => "OTHER",
            };
            output.WriteLine($"B02 P5 UNITS {request} HTTP {band}");
        }
        public void UnitsRead(string phase, UnitsSnapshot state, UnitsSnapshot baseline) =>
            output.WriteLine($"B02 P5 UNITS READ {phase} VERSION {(state.Version == baseline.Version ? "SAME" : "CHANGED")} " +
                $"ROWS {CountBand(state.Units.Length)} AUDIT {CountBand(state.Audits.Length)} EFFECTS {(state.Effects == baseline.Effects ? "SAME" : "CHANGED")}");
        public void UnitsReadFailed() => output.WriteLine("B02 P5 UNITS READ INCONCLUSIVE FAILED");
        public void Pass() => output.WriteLine($"B02 P5 DIAG {_scenario} PASS");
        public void Fail() => output.WriteLine($"B02 P5 DIAG {_scenario} FAIL {_check}");
    }
}
