using System.Net;
using System.Net.Sockets;
using Microsoft.Playwright;
using static Microsoft.Playwright.Assertions;

namespace MediPOS.E2E;

public sealed partial class CashPilotTests
{
    private async Task RunServiceWorkerAsync(BrowserHost host, PilotTrace trace)
    {
        output.WriteLine("B02 PWA START");
        trace.Enter("PWA_PAGE");
        await using var context = await host.NewBrowserContextAsync(serviceWorkers: true);
        var page = await context.NewPageAsync();
        await page.GotoAsync(host.Origin + "/");
        await Expect(page.GetByRole(AriaRole.Heading, new() { Name = "Ingresa a MediPOS" })).ToBeVisibleAsync();
        trace.Enter("PWA_ACTIVATION");
        await WaitForActivatedWorkerAsync(page);
        trace.Enter("PWA_CONTROL");
        await ReloadUnderWorkerAsync(page, trace.Http);
        var sessionStatus = await page.EvaluateAsync<int>("async () => (await fetch('/auth/me', {cache:'no-store'})).status");
        trace.Http(sessionStatus);
        Assert.Equal(401, sessionStatus);
        trace.Enter("PWA_CACHE");
        Assert.True(await page.EvaluateAsync<bool>("""
            async () => {
              const keys = await caches.keys();
              if (keys.length !== 1 || !keys[0].startsWith('medipos-shell-')) return false;
              const urls = (await (await caches.open(keys[0])).keys()).map(request => new URL(request.url));
              return urls.some(url => url.pathname === '/index.html') &&
                urls.every(url => url.origin === location.origin && !url.search &&
                  (['/index.html', '/manifest.webmanifest', '/favicon.svg'].includes(url.pathname) ||
                   /^\/assets\/[^/]+\.(js|css|woff2?)$/.test(url.pathname)));
            }
            """));

        // A different loopback port is a prohibited destination. The sentinel never serves traffic.
        trace.Enter("PWA_EGRESS");
        using var sentinel = new TcpListener(IPAddress.Loopback, 0);
        sentinel.Start();
        var port = ((IPEndPoint)sentinel.LocalEndpoint).Port;
        // Bypass the page-level Route guard for this request only, so the pinned proxy must deny it.
        const string probePath = "/b02-network-denial";
        await context.UnrouteAsync("**/*");
        try
        {
            var reached = await page.EvaluateAsync<bool>("""
                async target => {
                  try { await fetch(target, { mode: 'no-cors', signal: AbortSignal.timeout(1500) }); return true; }
                  catch { return false; }
                }
                """, $"https://localhost:{port}{probePath}");
            Assert.False(reached);
            Assert.False(sentinel.Pending());
        }
        finally
        {
            await context.RouteAsync("**/*", route => host.IsTestOrigin(route.Request.Url) ? route.ContinueAsync() : route.AbortAsync());
        }

        trace.Enter("PWA_FALLBACK");
        await context.SetOfflineAsync(true);
        var offline = await page.GotoAsync(host.Origin + "/contingencia");
        Assert.NotNull(offline);
        Assert.True(offline.FromServiceWorker);
        await Expect(page.GetByText("No hay una preparación vigente", new() { Exact = true })).ToBeVisibleAsync();
        await Expect(page.GetByRole(AriaRole.Button, new() { Name = "Guardar una vez en outbox local" })).ToHaveCountAsync(0);
        trace.Enter("PWA_OFFLINE_API");
        foreach (var request in new[] { new { path = "/auth/me", method = "GET" }, new { path = "/health/ready", method = "POST" } })
        {
            var received = await page.EvaluateAsync<bool>("""
                async ({path, method}) => {
                  try { await fetch(path, { method, cache:'no-store' }); return true; }
                  catch { return false; }
                }
                """, request);
            Assert.False(received);
        }
        trace.Enter("PWA_ISOLATION");
        await using var fresh = await host.NewBrowserContextAsync(serviceWorkers: true);
        var freshPage = await fresh.NewPageAsync();
        await freshPage.GotoAsync(host.Origin + "/health");
        Assert.True(await freshPage.EvaluateAsync<bool>("async () => (await caches.keys()).length === 0"));
    }

    private static Task<IJSHandle> WaitForActivatedWorkerAsync(IPage page) => page.WaitForFunctionAsync("""
        () => {
          // Playwright polls the immediate return value. A Promise is truthy even when it resolves to false.
          if (!globalThis.b02ActivationObserved) {
            globalThis.b02ActivationObserved = true;
            void navigator.serviceWorker.ready.then(registration => {
              const worker = registration.active;
              if (!worker) return;
              const observe = () => { globalThis.b02WorkerActivated = worker.state === 'activated'; };
              worker.addEventListener('statechange', observe);
              observe();
            });
          }
          return globalThis.b02WorkerActivated === true;
        }
        """);

    private static async Task ReloadUnderWorkerAsync(IPage page, Action<int> observeStatus, Action? observeControl = null)
    {
        var response = await page.ReloadAsync();
        Assert.NotNull(response);
        observeStatus(response.Status);
        Assert.Equal(200, response.Status);
        observeControl?.Invoke();
        await using var controlled = await page.WaitForFunctionAsync("""
            () => {
              const worker = navigator.serviceWorker?.controller;
              return worker?.state === 'activated' && worker.scriptURL === new URL('/sw.js', location.origin).href;
            }
            """);
        Assert.True(response.FromServiceWorker, "The reload must have been served through the site's Service Worker.");
    }

}
