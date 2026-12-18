using System.Text.Json;
using ClosedXML.Excel;
using MediPOS.Application.Modules.OfflineSync;
using MediPOS.Application.Modules.IdentityAccess.CreateMembership;
using MediPOS.Application.Modules.IdentityAccess.ReplaceWorkSchedule;
using MediPOS.Application.Modules.IdentityAccess.SetMembershipBranches;
using MediPOS.Domain.Modules.Catalog;
using MediPOS.Domain.Modules.IdentityAccess;
using MediPOS.Domain.Modules.OfflineSync;
using MediPOS.IntegrationTests.Modules.IdentityAccess;
using MediPOS.IntegrationTests.Modules.Purchasing.Ubl;
using MediPOS.IntegrationTests.Modules.TenancyLicensing;
using MediPOS.TestFixtures;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Playwright;
using static Microsoft.Playwright.Assertions;

namespace MediPOS.E2E;

public sealed partial class CashPilotTests
{
    private async Task RunB04WorkbookAsync(BrowserHost host, PostgreSqlFixture database, IdentityAccessTestSetup.Setup owner,
        IdentityAccessTestSetup.Setup? openingDestination = null)
    {
        await using var browser = await host.NewBrowserContextAsync();
        var page = await browser.NewPageAsync();
        await SignInPersonalOwnerAsync(host, database, page, owner.UserId);
        var csrf = await host.CsrfAsync(browser);
        var tenant = $"/api/tenants/{owner.TenantId:D}";
        var archivedBuyer = openingDestination is null ? (Guid?)null : await ConfigureArchiveBuyerAsync(page, tenant, csrf);
        var categoryResult = await FoundationRequestAsync(page, tenant + "/categories", "POST", new { name = "Excel B04" },
            Guid.NewGuid().ToString("D"), csrfToken: csrf);
        Assert.Equal(201, categoryResult.GetProperty("status").GetInt32());
        var result = await FoundationRequestAsync(page, tenant + "/products/local", "POST", new
        {
            internalCode = (string?)null, productType = "retail", name = "Producto Excel B04", brandOrLaboratory = "",
            categoryId = categoryResult.GetProperty("body").GetProperty("id").GetGuid(), retailPrice = 4m,
            initialUnits = new[] { new { name = "Unidad", conversionToBase = 1, isBaseUnit = true } }
        }, Guid.NewGuid().ToString("D"), csrfToken: csrf);
        Assert.Equal(201, result.GetProperty("status").GetInt32());
        var product = result.GetProperty("body");
        var id = product.GetProperty("id").GetGuid();

        await GoToAsync(page, host.Origin + Workspace(owner) + "/abastecimiento?nueva=1");
        var download = await page.RunAndWaitForDownloadAsync(() => Button(page, "Descargar plantilla").ClickAsync());
        var template = await File.ReadAllBytesAsync(await download.PathAsync(), Token);
        var file = page.GetByLabel("Archivo Excel de compra");
        async Task UploadAsync(bool formula)
        {
            using var input = new MemoryStream(template);
            using var book = new XLWorkbook(input);
            var sheet = book.Worksheet("Compra");
            sheet.Cell(3, 1).Value = product.GetProperty("internalCode").GetString()!;
            sheet.Cell(3, 3).Value = "Unidad";
            sheet.Cell(3, 4).Value = "1";
            sheet.Cell(3, 5).Value = "2";
            sheet.Cell(3, 6).Value = "1.25";
            if (formula) sheet.Cell(3, 5).FormulaA1 = "1+1";
            else
            {
                sheet.Cell(4, 1).Value = "SKU-AJENO";
                sheet.Cell(4, 3).Value = "Unidad";
                sheet.Cell(4, 5).Value = "1";
                sheet.Cell(4, 6).Value = "1.25";
                sheet.Cell(5, 1).Value = product.GetProperty("internalCode").GetString()!;
                sheet.Cell(5, 3).Value = "Unidad";
                sheet.Cell(5, 4).Value = "99";
                sheet.Cell(5, 5).Value = "1";
                sheet.Cell(5, 6).Value = "1.25";
            }
            using var bytes = new MemoryStream();
            book.SaveAs(bytes);
            await file.SetInputFilesAsync(new FilePayload
            {
                Name = "compra.xlsx", MimeType = "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", Buffer = bytes.ToArray()
            });
        }
        await UploadAsync(formula: true);
        await Expect(page.GetByText("No pudimos leer la plantilla de compra", new() { Exact = true })).ToBeVisibleAsync();

        await UploadAsync(formula: false);
        await Expect(page.GetByText("1 líneas añadidas · 2 por revisar.", new() { Exact = true })).ToBeVisibleAsync();
        await using var db = database.CreateContext(owner.TenantId);
        Assert.False(await db.InventoryLots.AnyAsync(row => row.BusinessProductId == id, Token));
        var confirm = Button(page, "Confirmar recepción e ingresar stock");
        await Expect(confirm).ToBeDisabledAsync();
        await Button(page, "Retirar fila 4").ClickAsync();
        await Expect(confirm).ToBeDisabledAsync();
        await Button(page, "Retirar fila 5").ClickAsync();
        await CaptureB03Async(page, confirm, "b04-excel");
        await confirm.ClickAsync();
        await Button(page, "Ver recepción confirmada").ClickAsync();
        var lot = await db.InventoryLots.SingleAsync(row => row.BusinessProductId == id, Token);
        Assert.Equal(2m, lot.QuantityAvailableBase);
        output.WriteLine("B04 C5 XLSX FÓRMULA RECHAZADA, SKU AJENO NO RESUELTO, PREVIEW SIN STOCK Y CONFIRMACIÓN POR GRILLA PASS");
        if (openingDestination is null) return;

        await GoToAsync(page, host.Origin + Workspace(owner) + $"/abastecimiento?nueva=1&origen=opening&producto={id:D}");
        await Expect(page.GetByLabel("Origen de la mercadería")).ToHaveValueAsync("opening");
        await page.GetByLabel("Referencia de apertura").FillAsync("Existencias de simulación B05");
        var line = page.Locator("fieldset.purchase-line");
        await line.GetByLabel("Cantidad", new() { Exact = true }).FillAsync("5");
        await line.GetByLabel("Costo por presentación (S/)").FillAsync("1.25");
        await line.GetByLabel("Lote (opcional)", new() { Exact = true }).FillAsync("B05-APERTURA");
        await line.GetByText("Repartir este lote", new() { Exact = true }).ClickAsync();
        await line.GetByLabel("Cantidad para Destino B02").FillAsync("2");
        await CaptureB03Async(page, confirm, "b05-apertura", tablet: true);
        var errors = new System.Collections.Concurrent.ConcurrentQueue<string>();
        void CaptureOpeningError(object? sender, System.Runtime.ExceptionServices.FirstChanceExceptionEventArgs args)
        {
            if (args.Exception is Npgsql.PostgresException databaseError)
                errors.Enqueue($"PostgreSQL {databaseError.SqlState} {databaseError.ConstraintName}: {databaseError.MessageText}");
            else if (args.Exception.StackTrace?.Contains("InventoryOpeningHandler", StringComparison.Ordinal) == true)
                errors.Enqueue($"{args.Exception.GetType().Name}: {args.Exception.Message}");
        }
        AppDomain.CurrentDomain.FirstChanceException += CaptureOpeningError;
        try
        {
            var posted = await page.RunAndWaitForResponseAsync(() => confirm.ClickAsync(), response =>
                response.Request.Method == "POST" && response.Url.EndsWith("/inventory/openings/reviewed", StringComparison.Ordinal));
            Assert.True(posted.Status == 201, await posted.TextAsync() + Environment.NewLine + string.Join(Environment.NewLine, errors.Distinct()));
        }
        finally { AppDomain.CurrentDomain.FirstChanceException -= CaptureOpeningError; }
        await Button(page, "Ver apertura confirmada").ClickAsync();
        await Expect(page.GetByRole(AriaRole.Region, new() { Name = "Líneas de apertura" })).ToBeVisibleAsync();
        var opening = await db.InventoryOpenings.SingleAsync(row => row.Reference == "Existencias de simulación B05", Token);
        var openingLot = await db.InventoryLots.SingleAsync(row => row.BusinessProductId == id && row.SourceOpeningLineId != null, Token);
        var reservation = await db.PurchaseTransferReservations.SingleAsync(row => row.OpeningId == opening.Id, Token);
        Assert.Null(reservation.PurchaseId);
        Assert.Equal(openingLot.Id, reservation.InventoryLotId);
        Assert.Equal(5m, openingLot.QuantityAvailableBase);
        Assert.Equal(2m, openingLot.ReservedQuantityBase);
        Assert.Equal(1, await db.Purchases.CountAsync(Token));
        var stock = Assert.Single((await FoundationReadAsync(page, tenant + $"/inventory/availability?productIds={id:D}")).GetProperty("products").EnumerateArray());
        Assert.Equal(7m, stock.GetProperty("physicalStockBase").GetDecimal());
        Assert.Equal(5m, stock.GetProperty("sellableStockBase").GetDecimal());
        Assert.Equal("B05-APERTURA", openingLot.BatchNumber);
        var capitalPath = tenant + "/reports/inventory-capital";
        async Task<JsonElement> CapitalAsync() => (await FoundationReadAsync(page, capitalPath)).GetProperty("totals");
        var reservedCapital = await CapitalAsync();
        Assert.Equal(2.50m, reservedCapital.GetProperty("reservedInventoryCapital").GetDecimal());
        Assert.Equal(0m, reservedCapital.GetProperty("inTransitInventoryCapital").GetDecimal());
        var transferPath = tenant + $"/transfers/{reservation.TransferId:D}";
        foreach (var (transition, body) in new (string, object)[] { ("approve", new { }), ("dispatch", new { allocations = Array.Empty<object>() }) })
        {
            var response = await FoundationRequestAsync(page, transferPath + "/" + transition, "POST", body, csrfToken: csrf);
            Assert.True(response.GetProperty("status").GetInt32() == 200, response.ToString());
        }
        var transitCapital = await CapitalAsync();
        Assert.Equal(0m, transitCapital.GetProperty("reservedInventoryCapital").GetDecimal());
        Assert.Equal(2.50m, transitCapital.GetProperty("inTransitInventoryCapital").GetDecimal());
        Assert.Equal(reservedCapital.GetProperty("totalInventoryCapital").GetDecimal() - 2.50m,
            transitCapital.GetProperty("totalInventoryCapital").GetDecimal());
        var transfer = await FoundationReadAsync(page, transferPath);
        var allocation = Assert.Single(transfer.GetProperty("allocations").EnumerateArray());
        var received = await FoundationRequestAsync(page, transferPath + "/receive", "POST",
            new { quantities = new[] { new { allocationId = allocation.GetProperty("id").GetGuid(), quantityBase = 2m } } }, csrfToken: csrf);
        Assert.True(received.GetProperty("status").GetInt32() == 200, received.ToString());
        var destination = await db.InventoryLots.SingleAsync(row => row.BranchId == openingDestination.BranchId && row.BusinessProductId == id, Token);
        Assert.Equal(openingLot.SourceOpeningLineId, destination.SourceOpeningLineId);
        var receivedCapital = await CapitalAsync();
        Assert.Equal(0m, receivedCapital.GetProperty("inTransitInventoryCapital").GetDecimal());
        Assert.Equal(reservedCapital.GetProperty("totalInventoryCapital").GetDecimal(), receivedCapital.GetProperty("totalInventoryCapital").GetDecimal());
        await FoundationReadAsync(page, BranchApi(owner) + "/supplier-ubl-imports");
        var retired = await FoundationRequestAsync(page, BranchApi(owner) + "/supplier-ubl-imports", "POST", new { }, csrfToken: csrf);
        Assert.Equal(405, retired.GetProperty("status").GetInt32());
        await VerifyB05ArchiveAsync(host, database, page, owner, openingDestination, archivedBuyer!.Value,
            categoryResult.GetProperty("body").GetProperty("id").GetGuid(), csrf);
        output.WriteLine("B05 GRILLA ÚNICA, APERTURA CON RESERVA Y PROCEDENCIA EN DESTINO, UBL SOLO LECTURA PASS");
    }

    private const string ArchiveBuyerRuc = "20123456786";

    private static async Task<Guid> ConfigureArchiveBuyerAsync(IPage page, string tenant, string csrf)
    {
        var legal = Assert.Single((await FoundationReadAsync(page, tenant + "/legal-entities")).EnumerateArray());
        var legalId = legal.GetProperty("id").GetGuid();
        var edited = await FoundationRequestAsync(page, tenant + $"/legal-entities/{legalId:D}", "PUT", new
        {
            legalName = legal.GetProperty("legalName").GetString(), ruc = ArchiveBuyerRuc,
            expectedName = legal.GetProperty("legalName").GetString(), expectedRuc = legal.GetProperty("ruc").GetString(),
        }, csrfToken: csrf);
        Assert.True(edited.GetProperty("status").GetInt32() == 200, edited.ToString());
        return legalId;
    }

    private static async Task VerifyB05ArchiveAsync(BrowserHost host, PostgreSqlFixture database, IPage page,
        IdentityAccessTestSetup.Setup owner, IdentityAccessTestSetup.Setup destination, Guid legalId, Guid categoryId, string csrf)
    {
        await using var fixtures = SupplierUblTestData.CreateServices(database, TimeProvider.System);
        await using var scope = fixtures.CreateAsyncScope();
        var source = scope.ServiceProvider;
        SupplierUblTestData.Authenticate(source, owner.UserId);
        var tenant = $"/api/tenants/{owner.TenantId:D}";
        var supplier = await FoundationRequestAsync(page, tenant + "/suppliers", "POST",
            new { name = "Proveedor histórico B05", ruc = SupplierUblSyntheticXml.SupplierRuc },
            Guid.NewGuid().ToString("D"), branch: owner.BranchId, csrfToken: csrf);
        Assert.True(supplier.GetProperty("status").GetInt32() == 201, supplier.ToString());
        var supplierId = supplier.GetProperty("body").GetProperty("id").GetGuid();
        var productId = await SupplierUblTestData.Product(source, owner.TenantId, owner.UserId, categoryId, "B05-ARCHIVE");
        var rows = new SupplierUblTestData.Rows(owner.TenantId, owner.BranchId, legalId, owner.UserId, owner.MembershipId, supplierId, categoryId, [productId]);
        var imported = await SupplierUblTestData.Import(source, rows,
            SupplierUblSyntheticXml.Create("F001-817", ArchiveBuyerRuc, buyerCode: "B05-ARCHIVE"));
        var historical = await SupplierUblTestData.Convert(source, rows, await SupplierUblTestData.Review(source, rows, imported, [productId]));
        await GoToAsync(page, host.Origin + Workspace(owner) + "/abastecimiento");
        await page.GetByText("Comprobantes históricos", new() { Exact = true }).ClickAsync();
        await Button(page, "Ver comprobante").ClickAsync();
        await Expect(page.GetByRole(AriaRole.Heading, new() { Name = historical.OriginalDocumentId, Exact = true })).ToBeVisibleAsync();
        await Expect(page.GetByRole(AriaRole.Region, new() { Name = "Líneas del comprobante histórico" })).ToBeVisibleAsync();
        await Expect(Button(page, "Ver ingreso vinculado")).ToBeVisibleAsync();
        var wrongBranch = await FoundationRequestAsync(page, BranchApi(destination) + $"/supplier-ubl-imports/{historical.Id:D}/lines");
        Assert.Equal(404, wrongBranch.GetProperty("status").GetInt32());
        await using var persisted = database.CreateContext(owner.TenantId);
        var previous = await persisted.SupplierUblImports.SingleAsync(Token);
        Assert.Equal(historical.XmlChecksumSha256, previous.XmlChecksumSha256);
        Assert.Equal(previous.XmlChecksumSha256, Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(previous.SourceXml)));
        Assert.Equal(historical.RelatedPurchaseId, previous.RelatedPurchaseId);
        var unit = await persisted.ProductUnits.SingleAsync(row => row.BusinessProductId == productId && row.IsBaseUnit, Token);
        var config = await FoundationReadAsync(page, tenant + $"/products/{productId:D}/unit-configuration");
        var duplicate = await FoundationRequestAsync(page, BranchApi(owner) + "/purchase-receipts", "POST", new
        {
            supplierId, documentReference = (string?)null, lines = new[] { new { line = new { businessProductId = productId, productUnitId = unit.Id,
                quantity = 1m, unitCost = 1m, batchNumber = "DUPLICATE", expirationDate = new DateOnly(2031, 1, 1), netCostConfirmed = true },
                expectedProductVersion = config.GetProperty("version").GetUInt32() } },
            terms = new { commercialDate = historical.IssueDate, paymentCondition = "cash", dueDate = (DateOnly?)null, documentaryTotal = 1m,
                document = new { type = "01", series = " f001 ", number = "00817" } },
        }, Guid.NewGuid().ToString("D"), csrfToken: csrf);
        Assert.True(duplicate.GetProperty("status").GetInt32() == 409, duplicate.ToString());
        Assert.Equal("purchasing.document_exists", duplicate.GetProperty("body").GetProperty("code").GetString());
        Assert.Equal(2, await persisted.Purchases.CountAsync(Token));
        Assert.False(await persisted.InventoryLots.AnyAsync(row => row.BusinessProductId == productId, Token));
    }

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
        var availability = Assert.Single((await FoundationReadAsync(page, tenant + $"/inventory/availability?productIds={productId:D}"))
            .GetProperty("products").EnumerateArray());
        Assert.Equal(1000m, availability.GetProperty("physicalStockBase").GetDecimal());
        Assert.Equal(600m, availability.GetProperty("sellableStockBase").GetDecimal());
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
            [new(productId, unitId, 7m, 100m, 5m, "retail")], [new("cash", 3500m)], 3500m), JsonSerializerOptions.Web);
        var localDate = DateOnly.FromDateTime(recorded.ToOffset(TimeSpan.FromHours(-5)).DateTime);
        var offline = new SyncEventEnvelope(Guid.CreateVersion7(), deviceId, SyncEvent.OfflineSaleV1, 1, recorded, localDate,
            "America/Lima", payload, SyncPayload.Canonicalize(payload).Hash);
        // This endpoint uses the established same JSON envelope as the offline pricing pilot.
        var sync = await PostAsync(host, browser, tenant + "/sync/batches", new { deviceId, protocolVersion = 1, events = new[] { offline } });
        Assert.Equal(200, sync.Status);
        var syncResult = Assert.Single(sync.Json.GetProperty("results").EnumerateArray());
        Assert.Equal("conflict", syncResult.GetProperty("status").GetString());
        Assert.Equal("sync.sale_insufficient_stock", syncResult.GetProperty("resultCode").GetString());
        var ordinary = await Write(tenant + "/transfers", new { sourceBranchId = owner.BranchId, destinationBranchId = destination.BranchId,
            lines = new[] { new { businessProductId = productId, productUnitId = unitId, quantity = 7m } } });
        var ordinaryTransfer = tenant + $"/transfers/{ordinary.GetProperty("id").GetGuid():D}";
        var ordinaryLine = Assert.Single(ordinary.GetProperty("lines").EnumerateArray()).GetProperty("id").GetGuid();
        await Write(ordinaryTransfer + "/approve", new { }, 200);
        var rejectedDispatch = await FoundationRequestAsync(page, ordinaryTransfer + "/dispatch", "POST",
            new { allocations = new[] { new { transferLineId = ordinaryLine, inventoryLotId = lotId, quantityBase = 700m } } }, csrfToken: csrf);
        Assert.Equal(409, rejectedDispatch.GetProperty("status").GetInt32());
        Assert.Equal("transfer.insufficient_stock", rejectedDispatch.GetProperty("body").GetProperty("code").GetString());
        await Write(ordinaryTransfer + "/cancel", new { reason = "Despacho de prueba rechazado" }, 200);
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

        var racePlan = plan with { distribution = new[] { new { lineIndex = 0, destinationBranchId = destination.BranchId, quantity = 10m } } };
        var checkout = FoundationRequestAsync(page, branch + "/checkout", "POST", new
        {
            expectedCashSessionId = cash.GetProperty("cashSessionId").GetGuid(),
            lines = new[] { new { line = new { businessProductId = productId, productUnitId = unitId, quantity = 23m, priceKind = "retail" },
                expectedBasePrice = 5m, expectedConversion = 100m } },
            payments = new[] { new { method = "cash", amount = 11500m } }
        }, Guid.NewGuid().ToString("D"), csrfToken: csrf);
        var racePurchase = Write(branch + "/purchase-receipts", racePlan);
        await Task.WhenAll(checkout, racePurchase);
        Assert.Equal(409, (await checkout).GetProperty("status").GetInt32());
        Assert.Equal("inventory.insufficient_stock", (await checkout).GetProperty("body").GetProperty("code").GetString());
        Assert.Equal(1000m, await persisted.InventoryLots.Where(row => row.BusinessProductId == productId).SumAsync(row => row.ReservedQuantityBase, Token));
        var raceDetail = await FoundationReadAsync(page, branch + $"/purchases/{(await racePurchase).GetProperty("id").GetGuid():D}");
        var raceTransfer = Assert.Single(raceDetail.GetProperty("distribution").EnumerateArray()).GetProperty("transferId").GetGuid();
        await Write(tenant + $"/transfers/{raceTransfer:D}/cancel", new { reason = "Fin de carrera POS" }, 200);

        var oppositePlan = plan with { distribution = new[] { new { lineIndex = 0, destinationBranchId = owner.BranchId, quantity = 4m } } };
        var destinationPath = BranchApi(destination);
        var receiptRace = FoundationRequestAsync(page, destinationPath + "/purchase-receipts", "POST", oppositePlan,
            Guid.NewGuid().ToString("D"), csrfToken: csrf);
        var deactivateRace = FoundationRequestAsync(page, destinationPath, "PUT", new
        {
            name = branchDetails.GetProperty("name").GetString(), isActive = false, expectedRevision = branchDetails.GetProperty("revision").GetUInt32()
        }, csrfToken: csrf);
        await Task.WhenAll(receiptRace, deactivateRace);
        var receiptStatus = (await receiptRace).GetProperty("status").GetInt32();
        var deactivateStatus = (await deactivateRace).GetProperty("status").GetInt32();
        Assert.True((receiptStatus, deactivateStatus) is (201, 409) or (403, 200), $"Compra {receiptStatus}, desactivación {deactivateStatus}.");
        var beverage = await Write(tenant + "/products/local", new { internalCode = (string?)null, productType = "retail", name = "Bebida B04",
            categoryId = category.GetProperty("id").GetGuid(), brandOrLaboratory = "", retailPrice = 5m, traceability = "expiration",
            initialUnits = new[] { new { name = "Botella", conversionToBase = 1, isBaseUnit = true } } });
        var beverageId = beverage.GetProperty("id").GetGuid();
        var beverageConfig = await FoundationReadAsync(page, tenant + $"/products/{beverageId:D}/unit-configuration");
        var bottle = Assert.Single(beverageConfig.GetProperty("units").EnumerateArray()).GetProperty("id").GetGuid();
        var expiryDate = BranchCatalogPolicy.BusinessDate(DateTimeOffset.UtcNow);
        await Write(branch + "/purchase-receipts", new { supplierId = (Guid?)null, documentReference = (string?)null, lines = new[] { (-1, 5m), (0, 2m), (1, 3m) }.Select(item => new
        {
            line = new { businessProductId = beverageId, productUnitId = bottle, quantity = item.Item2, unitCost = 1m,
                batchNumber = (string?)null, expirationDate = expiryDate.AddDays(item.Item1) }, expectedProductVersion = beverageConfig.GetProperty("version").GetUInt32()
        }).ToArray() });
        var beverageBalance = Assert.Single((await FoundationReadAsync(page, tenant + $"/inventory/availability?productIds={beverageId:D}"))
            .GetProperty("products").EnumerateArray());
        Assert.Equal(10m, beverageBalance.GetProperty("physicalStockBase").GetDecimal());
        Assert.Equal(5m, beverageBalance.GetProperty("sellableStockBase").GetDecimal());
        async Task<JsonElement> CheckoutBeverage(decimal quantity) => await FoundationRequestAsync(page, branch + "/checkout", "POST", new
        {
            expectedCashSessionId = cash.GetProperty("cashSessionId").GetGuid(), payments = new[] { new { method = "cash", amount = quantity * 5m } },
            lines = new[] { new { line = new { businessProductId = beverageId, productUnitId = bottle, quantity, priceKind = "retail" },
                expectedBasePrice = 5m, expectedConversion = 1m } }
        }, Guid.NewGuid().ToString("D"), csrfToken: csrf);
        var expired = await CheckoutBeverage(6m);
        Assert.Equal(409, expired.GetProperty("status").GetInt32());
        Assert.Equal("inventory.expired_stock", expired.GetProperty("body").GetProperty("code").GetString());
        var accepted = await CheckoutBeverage(1m);
        Assert.Equal(201, accepted.GetProperty("status").GetInt32());
        Assert.Equal(1m, (await persisted.InventoryLots.SingleAsync(row => row.BusinessProductId == beverageId && row.ExpirationDate == expiryDate, Token)).QuantityAvailableBase);
        Assert.Equal(5m, (await persisted.InventoryLots.SingleAsync(row => row.BusinessProductId == beverageId && row.ExpirationDate == expiryDate.AddDays(-1), Token)).QuantityAvailableBase);
        output.WriteLine("B04 C4 LOTE EXACTO, POS, AJUSTES, OFFLINE, TRASLADO ORDINARIO, CARRERAS Y CONCILIACIÓN PASS");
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
        var historyPath = tenant + $"/purchases/costs/{productId:D}";
        var history = (await FoundationReadAsync(page, historyPath)).EnumerateArray().ToArray();
        Assert.Collection(history, row => Assert.Equal(3m, row.GetProperty("unitCost").GetDecimal()),
            row => Assert.Equal(2m, row.GetProperty("unitCost").GetDecimal()));
        Assert.All(history, row => Assert.Equal("Unidad B04", row.GetProperty("unitName").GetString()));
        var payablesPath = tenant + "/purchases/payables";
        Assert.Equal(purchaseId, Assert.Single((await FoundationReadAsync(page, payablesPath)).EnumerateArray()).GetProperty("purchaseId").GetGuid());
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
        Assert.Empty((await FoundationReadAsync(page, payablesPath)).EnumerateArray());
        var reversal = new { amount = (decimal?)null, reversesPaymentId = first.GetProperty("id").GetGuid(), reference = "Corrección administrativa" };
        await Write(path, reversal);
        await Write(path, reversal, 409);
        var partial = await FoundationReadAsync(page, path);
        Assert.Equal("partial", partial.GetProperty("status").GetString());
        Assert.Equal(5m, partial.GetProperty("balance").GetDecimal());
        var denied = await FoundationRequestAsync(page, $"/api/tenants/{other.TenantId:D}/purchases/{purchaseId:D}/payments");
        Assert.Equal(403, denied.GetProperty("status").GetInt32());
        await FoundationReadAsync(page, $"/api/tenants/{other.TenantId:D}/purchases/payables", 403);
        await FoundationReadAsync(page, $"/api/tenants/{other.TenantId:D}/purchases/costs/{productId:D}", 403);
        await GoToAsync(page, host.Origin + Workspace(owner) + "/abastecimiento");
        await page.GetByRole(AriaRole.Tab, new() { Name = "Pendientes", Exact = true }).ClickAsync();
        var payables = page.GetByRole(AriaRole.Region, new() { Name = "Obligaciones de compra pendientes" });
        await Expect(payables.GetByText("S/ 5.00", new() { Exact = true })).ToBeVisibleAsync();
        await Button(page, "Ver compra").ClickAsync();
        await Expect(page.GetByRole(AriaRole.Region, new() { Name = "Pagos de la compra" })).ToBeVisibleAsync();
        await GoToAsync(page, host.Origin + $"/boticas/{owner.TenantId:D}/vista/global/ventas");
        await Expect(page.GetByRole(AriaRole.Article).Filter(new() { HasText = "Cortauñas comercial B04" })
            .GetByText("S/ 7.50", new() { Exact = false })).ToBeVisibleAsync();
        await GoToAsync(page, host.Origin + Workspace(owner) + $"/compras?purchase={purchaseId:D}");
        await Expect(page.GetByRole(AriaRole.Region, new() { Name = "Pagos de la compra" }).GetByText("Saldo S/ 5.00", new() { Exact = false })).ToBeVisibleAsync();
        var supplierPath = tenant + $"/suppliers/{supplierId:D}";
        var edits = new { name = "Proveedor renombrado B05", ruc = "20512345678", contact = "Contacto de simulación", isActive = false, expectedRevision = 0 };
        var identityChange = await Write(supplierPath, edits with { ruc = "20512345679" }, 409, "PUT");
        Assert.Equal("purchasing.supplier_ruc_locked", identityChange.GetProperty("code").GetString());
        var deactivated = await Write(supplierPath, edits, 200, "PUT");
        Assert.False(deactivated.GetProperty("isActive").GetBoolean());
        var rejected = await Write(branch + "/purchase-receipts", credit with { terms = credit.terms with { document = new { type = "01", series = "F001", number = "2" } } }, 409);
        Assert.Equal("purchasing.supplier_inactive", rejected.GetProperty("code").GetString());
        Assert.Equal(5m, (await FoundationReadAsync(page, path)).GetProperty("balance").GetDecimal());
        Assert.Equal(2, (await FoundationReadAsync(page, historyPath)).GetArrayLength());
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
        await GoToAsync(page, host.Origin + $"/boticas/{owner.TenantId:D}/vista/global/abastecimiento");
        await page.GetByRole(AriaRole.Tab, new() { Name = "Proveedores", Exact = true }).ClickAsync();
        await Button(page, "Nuevo proveedor").ClickAsync();
        await page.GetByLabel("Nombre del proveedor").FillAsync(input.name);
        await page.GetByLabel("RUC del proveedor (opcional)").FillAsync(input.ruc);
        var created = await page.RunAndWaitForResponseAsync(() => Button(page, "Crear proveedor").ClickAsync(),
            response => response.Request.Method == "POST" && response.Url.EndsWith(directory, StringComparison.Ordinal));
        Assert.True(created.Status == 201, await created.TextAsync());
        var id = (await created.JsonAsync())!.Value.GetProperty("id").GetGuid();
        await Expect(page.GetByRole(AriaRole.Dialog, new() { Name = "Nuevo proveedor" })).ToBeHiddenAsync();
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
        await Button(page, $"Editar proveedor {input.name}").ClickAsync();
        await page.GetByLabel("Contacto (opcional)").FillAsync("Contacto editado por Owner");
        await page.GetByLabel("Proveedor activo").UncheckAsync();
        var changed = await page.RunAndWaitForResponseAsync(() => Button(page, "Guardar cambios").ClickAsync(),
            response => response.Request.Method == "PUT" && response.Url.EndsWith(directory + $"/{id:D}", StringComparison.Ordinal));
        Assert.True(changed.Status == 200, await changed.TextAsync());
        await Expect(page.GetByRole(AriaRole.Dialog, new() { Name = "Editar proveedor" })).ToBeHiddenAsync();
        await Expect(page.GetByText("No se encontraron proveedores.")).ToBeVisibleAsync();
        await page.GetByLabel("Mostrar inactivos").CheckAsync();
        await Expect(page.GetByText("Contacto editado por Owner")).ToBeVisibleAsync();
        var stale = await FoundationRequestAsync(page, directory + $"/{id:D}", "PUT", new
        { input.name, input.ruc, contact = (string?)null, isActive = true, expectedRevision = 0 }, csrfToken: csrf);
        Assert.Equal(409, stale.GetProperty("status").GetInt32());
        Assert.Equal("purchasing.supplier_changed", stale.GetProperty("body").GetProperty("code").GetString());
        var inactive = await FoundationRequestAsync(page, BranchApi(owner) + "/purchases", "POST",
            new { supplierId = id, documentReference = "B05-INACTIVO" }, csrfToken: csrf);
        Assert.Equal(409, inactive.GetProperty("status").GetInt32());
        Assert.Equal("purchasing.supplier_inactive", inactive.GetProperty("body").GetProperty("code").GetString());
        await Button(page, $"Editar proveedor {input.name}").ClickAsync();
        await page.GetByLabel("Proveedor activo").CheckAsync();
        await Button(page, "Guardar cambios").ClickAsync();
        await Expect(page.GetByRole(AriaRole.Dialog, new() { Name = "Editar proveedor" })).ToBeHiddenAsync();
        await GoToAsync(page, host.Origin + Workspace(owner) + "/compras");
        await page.GetByRole(AriaRole.Tab, new() { Name = "Proveedores", Exact = true }).ClickAsync();
        var provider = page.GetByRole(AriaRole.Row).Filter(new() { HasText = input.name });
        var scoped = await page.RunAndWaitForResponseAsync(() => provider.GetByRole(AriaRole.Button, new() { Name = "Ver proveedor" }).ClickAsync(),
            response => response.Url.Contains("/purchases/history?", StringComparison.Ordinal) && response.Url.Contains($"supplierId={id:D}", StringComparison.Ordinal));
        Assert.Equal(200, scoped.Status);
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
        var stored = await persisted.Suppliers.SingleAsync(row => row.Ruc == input.ruc, Token);
        Assert.Equal(id, stored.Id);
        Assert.Equal(2, stored.Revision);
        Assert.True(stored.IsActive);
        Assert.Equal(2, await persisted.AuditLogs.CountAsync(row => row.EntityId == id && row.Action == MediPOS.Domain.Modules.AuditSupport.AuditAction.SupplierMaintained, Token));
        Assert.Equal(1, await persisted.Purchases.CountAsync(row => row.SupplierId == id, Token));

        await using var services = IdentityAccessTestSetup.CreateServices(database, TimeProvider.System);
        await using var setup = services.CreateAsyncScope();
        var employee = await IdentityAccessTestSetup.CreateUserAsync(setup.ServiceProvider);
        var member = await setup.ServiceProvider.GetRequiredService<CreateMembershipHandler>()
            .HandleAsync(new(owner.TenantId, employee.Id, TenantRole.Pharmacist, owner.UserId), Token);
        await setup.ServiceProvider.GetRequiredService<SetMembershipBranchesHandler>()
            .HandleAsync(new(owner.TenantId, member.Id, [owner.BranchId], owner.UserId), Token);
        var hours = Enum.GetValues<DayOfWeek>().Select(day => new WorkWindow(day, TimeOnly.MinValue, new(23, 59, 59))).ToArray();
        await setup.ServiceProvider.GetRequiredService<ReplaceWorkScheduleHandler>()
            .HandleAsync(new(owner.TenantId, member.Id, hours, owner.UserId), Token);
        await using var worker = await host.NewBrowserContextAsync();
        var workerPage = await worker.NewPageAsync();
        await SignInPersonalOwnerAsync(host, database, workerPage, employee.Id);
        var limited = await FoundationRequestAsync(workerPage, directory, "POST", new { name = "Solo Owner" }, csrfToken: await host.CsrfAsync(worker));
        Assert.Equal(403, limited.GetProperty("status").GetInt32());
        var editDenied = await FoundationRequestAsync(workerPage, directory + $"/{id:D}", "PUT", new
        { input.name, input.ruc, contact = (string?)null, isActive = false, expectedRevision = 2 }, csrfToken: await host.CsrfAsync(worker));
        Assert.Equal(403, editDenied.GetProperty("status").GetInt32());
        await GoToAsync(workerPage, host.Origin + Workspace(owner) + "/abastecimiento?nueva=1");
        await Button(workerPage, "Nuevo proveedor").ClickAsync();
        await workerPage.GetByLabel("Nombre del proveedor").FillAsync("Proveedor contextual B05");
        await workerPage.GetByLabel("Contacto (opcional)", new() { Exact = true }).FillAsync("Contacto sintético");
        var saved = await workerPage.RunAndWaitForResponseAsync(() => Button(workerPage, "Crear proveedor una vez").ClickAsync(),
            response => response.Request.Method == "POST" && response.Url.EndsWith(BranchApi(owner) + "/suppliers", StringComparison.Ordinal));
        Assert.True(saved.Status == 201, await saved.TextAsync());
        await Expect(workerPage.GetByText("Proveedor seleccionado: Proveedor contextual B05.")).ToBeVisibleAsync();
        Assert.Equal("Contacto sintético", (await persisted.Suppliers.SingleAsync(row => row.Name == "Proveedor contextual B05", Token)).Contact);
        output.WriteLine("B05 PROVEEDOR REUTILIZADO, HISTORIAL POR ID, AISLAMIENTO, ALTA CONTEXTUAL QF Y ADMINISTRACIÓN DENEGADA PASS");
    }
}
