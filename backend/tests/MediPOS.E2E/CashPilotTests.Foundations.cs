using System.Text.Json;
using MediPOS.Domain.Modules.AuditSupport;
using MediPOS.Domain.Modules.IdentityAccess;
using MediPOS.IntegrationTests.Modules.TenancyLicensing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Playwright;
using static Microsoft.Playwright.Assertions;

namespace MediPOS.E2E;

public sealed partial class CashPilotTests
{
    private async Task RunFoundationsAsync(PostgreSqlFixture database, string build)
    {
        var administrator = User.Create("rfa-platform", "platform-rfa@example.test", "Plataforma de prueba", DateTimeOffset.UtcNow, true);
        await using (var seed = database.CreateContext())
        {
            seed.Users.Add(administrator);
            await seed.SaveChangesAsync(Token);
        }
        await using var host = new BrowserHost();
        await host.StartAsync(database, build, Token, access: true, platformAdministrator: administrator.Id);
        output.WriteLine($"RFA POSTGRES {database.BrowserServerVersion} ROLE medipos_test_runtime");
        await using var platform = await host.NewBrowserContextAsync();
        await platform.Tracing.StartAsync(new() { Screenshots = true, Snapshots = true, Sources = true });
        var page = await platform.NewPageAsync();
        await GoToAsync(page, host.Origin + "/");
        await host.SignInPageAsync(page, administrator.Id);
        await GoToAsync(page, host.Origin + "/plataforma?area=businesses");
        await Button(page, "Nueva botica").ClickAsync();
        var create = Button(page, "Crear botica y asignación pendiente");
        await Expect(create).ToBeDisabledAsync();
        await page.GetByLabel("Nombre comercial", new() { Exact = true }).FillAsync("Botica RFA aislada");
        await page.GetByLabel("Gmail del propietario", new() { Exact = true }).FillAsync("invalido");
        var branches = page.GetByLabel("Máximo de sucursales", new() { Exact = true });
        await Expect(branches.Locator("option[value='6']")).ToHaveCountAsync(0);
        await Expect(create).ToBeDisabledAsync();
        const string ownerEmail = "owner-rfa@gmail.com";
        await page.GetByLabel("Gmail del propietario", new() { Exact = true }).FillAsync(ownerEmail);
        await branches.SelectOptionAsync("2");
        string? requestKey = null;
        JsonElement payload = default;
        page.Request += (_, request) =>
        {
            if (request.Method == "POST" && request.Url == host.Origin + "/platform/tenants/with-owner")
            {
                requestKey = request.Headers["idempotency-key"];
                using var body = JsonDocument.Parse(request.PostData!);
                payload = body.RootElement.Clone();
            }
        };
        var response = await ResponseAsync(page, "/platform/tenants/with-owner", create.ClickAsync);
        Assert.Equal(201, response.Status);
        var created = (await response.JsonAsync())!.Value;
        var tenant = created.GetProperty("tenantId").GetGuid();
        var license = created.GetProperty("licenseId").GetGuid();
        try { await Expect(page.GetByText("Botica creada. La constancia confirmó el alta.", new() { Exact = true })).ToBeVisibleAsync(); }
        catch
        {
            var evidence = Environment.GetEnvironmentVariable("MEDIPOS_E2E_EVIDENCE");
            if (evidence is not null)
            {
                Directory.CreateDirectory(evidence);
                await page.ScreenshotAsync(new() { Path = Path.Combine(evidence, "f01-failure.png"), FullPage = true });
                await platform.Tracing.StopAsync(new() { Path = Path.Combine(evidence, "f01-failure.zip") });
            }
            output.WriteLine(await page.Locator("body").InnerTextAsync());
            throw;
        }
        Assert.Equal("trial", created.GetProperty("status").GetString());
        Assert.Equal(TimeSpan.FromDays(7), created.GetProperty("expiresAt").GetDateTimeOffset() - created.GetProperty("startsAt").GetDateTimeOffset());
        Assert.Equal(2, created.GetProperty("maxBranches").GetInt32());
        Assert.NotNull(requestKey);
        var replay = await FoundationRequestAsync(page, "/platform/tenants/with-owner", "POST", payload, requestKey);
        Assert.Equal(200, replay.GetProperty("status").GetInt32());
        Assert.Equal("true", replay.GetProperty("replayed").GetString());
        Assert.Equal(tenant, replay.GetProperty("body").GetProperty("tenantId").GetGuid());
        await using (var before = database.CreateContext(tenant))
        {
            Assert.Single(await before.Licenses.ToListAsync(Token));
            Assert.Empty(await before.Memberships.ToListAsync(Token));
        }
        Assert.Equal("pending", (await FoundationReadAsync(page, $"/platform/tenants/{tenant:D}/initial-owner")).GetProperty("invitation").GetProperty("status").GetString());
        await using var owner = await host.NewBrowserContextAsync();
        var ownerPage = await owner.NewPageAsync();
        await GoToAsync(ownerPage, host.Origin + "/");
        await host.SignInThroughPageCallbackAsync(ownerPage, "rfa-owner", ownerEmail, verified: true);
        var ownerId = (await FoundationReadAsync(ownerPage, "/auth/me")).GetProperty("userId").GetGuid();
        await FoundationReadAsync(ownerPage, "/platform/session", 403);
        Assert.Empty((await FoundationReadAsync(page, "/api/me/tenants")).GetProperty("items").EnumerateArray());
        await using (var verify = database.CreateContext(tenant))
        {
            var membership = Assert.Single(await verify.Memberships.ToListAsync(Token));
            Assert.Equal((ownerId, TenantRole.Owner, true), (membership.UserId, membership.Role, membership.IsActive));
            Assert.Single(await verify.AuditLogs.Where(row => row.Action == AuditAction.InitialOwnerClaimed).ToListAsync(Token));
        }
        output.WriteLine("RFA F01 PASS UI_HTTP_POSTGRES_CLAIM_REPLAY_SEPARATION");
        await RunStructureAsync(host, database, ownerPage, tenant, ownerId);
        _ = license;
    }

    private static async Task<JsonElement> FoundationReadAsync(IPage page, string path, int expected = 200)
    {
        var result = await FoundationRequestAsync(page, path);
        Assert.Equal(expected, result.GetProperty("status").GetInt32());
        return result.GetProperty("body");
    }

    private static async Task<JsonElement> FoundationRequestAsync(IPage page, string path, string method = "GET", object? body = null, string? key = null, Guid? branch = null, string? csrfToken = null)
    {
        var raw = await page.EvaluateAsync<string>("""
            async input => {
              if (!input.path.startsWith('/') || input.path.startsWith('//')) throw new Error('Non-local test request');
              const headers = { 'Content-Type': 'application/json' };
              if (input.method !== 'GET') {
                if (input.csrfToken) headers['X-CSRF-TOKEN'] = input.csrfToken;
                else {
                  const csrf = await fetch('/auth/csrf', { redirect: 'error' });
                  if (!csrf.ok) return JSON.stringify({ status: csrf.status, body: {} });
                  headers['X-CSRF-TOKEN'] = (await csrf.json()).requestToken;
                }
                if (input.key) headers['Idempotency-Key'] = input.key;
                if (input.branch) headers['X-MediPOS-Branch'] = input.branch;
              }
              const response = await fetch(input.path, { method: input.method, headers, redirect: 'error',
                body: input.method === 'GET' ? undefined : input.bodyJson });
              return JSON.stringify({ status: response.status, replayed: response.headers.get('Idempotency-Replayed'), body: response.status === 204 ? null : await response.json() });
            }
            """, new { path, method, bodyJson = JsonSerializer.Serialize(body), key, branch = branch?.ToString("D"), csrfToken });
        using var parsed = JsonDocument.Parse(raw);
        return parsed.RootElement.Clone();
    }
}
