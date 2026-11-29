using MediPOS.Application.Modules.IdentityAccess.Invitations;
using MediPOS.Application.Modules.IdentityAccess.UpsertGoogleUser;
using Microsoft.AspNetCore.Authentication.OpenIdConnect;

namespace MediPOS.Api.Authentication;

public sealed class GoogleAuthenticationEvents(VerifiedGoogleIdentitySource source, UpsertGoogleUserHandler users,
    GoogleAuthenticationSettings settings, TimeProvider clock) : OpenIdConnectEvents
{
    public override Task MessageReceived(MessageReceivedContext context)
    {
        // The callback is code-only. Browser-supplied front-channel tokens never enter identity processing.
        if (string.IsNullOrEmpty(context.ProtocolMessage.Error) && (string.IsNullOrWhiteSpace(context.ProtocolMessage.Code) ||
            !string.IsNullOrEmpty(context.ProtocolMessage.IdToken) || !string.IsNullOrEmpty(context.ProtocolMessage.AccessToken)))
            context.Fail("An authorization code response is required.");
        return Task.CompletedTask;
    }

    public override async Task TicketReceived(Microsoft.AspNetCore.Authentication.TicketReceivedContext context)
    {
        // TokenValidated is too early: nonce/protocol checks still follow it. TicketReceived runs after all checks.
        source.AcceptValidatedTicket(context.Principal ?? throw new InvalidOperationException("Verified identity is absent."));
        var user = await users.HandleAsync(context.HttpContext.RequestAborted).ConfigureAwait(false);
        if (settings.PreauthorizedEmployeeInvitations)
        {
            var token = context.HttpContext.RequestAborted;
            var identity = await source.GetVerifiedIdentityAsync(token).ConfigureAwait(false)
                ?? throw new InvalidOperationException("Verified identity is absent.");
            await using var discovery = context.HttpContext.RequestServices.CreateAsyncScope();
            var tenants = await discovery.ServiceProvider.GetRequiredService<GmailDesignation>().DiscoverAsync(user.Id, identity, token).ConfigureAwait(false);
            foreach (var tenant in tenants)
            {
                await using var scope = context.HttpContext.RequestServices.CreateAsyncScope();
                await scope.ServiceProvider.GetRequiredService<GmailDesignation>().ClaimAsync(tenant, user.Id, identity, token).ConfigureAwait(false);
            }
        }
        context.Principal = SessionIdentity.Create(user.Id);
        var properties = context.Properties ?? throw new InvalidOperationException("Validated authentication properties are absent.");
        properties.Items.Clear();
        properties.Parameters.Clear();
        properties.IsPersistent = false;
        properties.AllowRefresh = false;
        var privileged = settings.ExtendedPrivilegedSessions &&
            await PrivilegedSessionAccess.AllowsAsync(context.HttpContext, user.Id, context.HttpContext.RequestAborted).ConfigureAwait(false);
        var now = clock.GetUtcNow();
        properties.IssuedUtc = now;
        properties.ExpiresUtc = now.AddMinutes(settings.SessionMinutes);
        if (privileged) ServerSessionTicketStore.ConfigurePrivileged(properties, now);
        context.ReturnUri = "/";
    }
    public override Task RedirectToIdentityProvider(RedirectContext context)
    {
        context.ProtocolMessage.RedirectUri = settings.Origin.GetLeftPart(UriPartial.Authority) + GoogleAuthenticationSettings.CallbackPath;
        return Task.CompletedTask;
    }
    public override Task AuthenticationFailed(AuthenticationFailedContext context)
    { context.HandleResponse(); return AuthProblem.WriteAsync(context.HttpContext, 401, "auth.google_failed"); }
    public override Task RemoteFailure(Microsoft.AspNetCore.Authentication.RemoteFailureContext context)
    { context.HandleResponse(); return AuthProblem.WriteAsync(context.HttpContext, 401, "auth.google_failed"); }
}
