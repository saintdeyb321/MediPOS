using MediPOS.IntegrationTests.Modules.IdentityAccess;
using MediPOS.IntegrationTests.Modules.TenancyLicensing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Playwright;
using static Microsoft.Playwright.Assertions;

namespace MediPOS.E2E;

public sealed partial class CashPilotTests
{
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
