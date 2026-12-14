using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.OpenIdConnect;
using MediPOS.Application.Modules.IdentityAccess.Authentication;

namespace MediPOS.Api.Authentication;

public sealed class GoogleAuthenticationEvents(VerifiedGoogleIdentitySource source, IGoogleSessionAdmission admission,
    GoogleAuthenticationSettings settings, TimeProvider clock) : OpenIdConnectEvents
{
    // The stock OIDC state formatter encrypts and authenticates these challenge properties.
    internal const string InvitationState = "medipos.employee_invitation";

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
        var token = context.HttpContext.RequestAborted;
        var identity = await source.GetVerifiedIdentityAsync(token).ConfigureAwait(false)
            ?? throw new InvalidOperationException("Verified identity is absent.");
        if (context.Properties?.Items.ContainsKey(InvitationState) == true)
        {
            context.HandleResponse();
            context.Response.Redirect("/?invitacion=no-disponible");
            return;
        }
        var admitted = await admission.AdmitAsync(context.HttpContext, identity, token).ConfigureAwait(false);
        if (admitted is not { } userId)
        {
            context.HandleResponse();
            context.Response.Redirect("/?acceso=denegado");
            return;
        }
        context.Principal = SessionIdentity.Create(userId);
        var properties = context.Properties ?? throw new InvalidOperationException("Validated authentication properties are absent.");
        properties.Items.Clear();
        properties.Parameters.Clear();
        properties.IsPersistent = false;
        properties.AllowRefresh = false;
        var platform = PrivilegedSessionAccess.IsPlatform(context.HttpContext, userId);
        var owner = !platform && (settings.CommercialSessions || settings.ExtendedPrivilegedSessions) &&
            await PrivilegedSessionAccess.HasOwnershipAsync(context.HttpContext, userId, token).ConfigureAwait(false);
        var now = clock.GetUtcNow();
        properties.IssuedUtc = now;
        properties.ExpiresUtc = now.AddMinutes(settings.SessionMinutes);
        if (settings.CommercialSessions && !platform) ServerSessionTicketStore.ConfigureCommercial(properties, now, owner);
        else if (settings.ExtendedPrivilegedSessions && (platform || owner)) ServerSessionTicketStore.ConfigurePrivileged(properties, now);
        properties.Items[ServerSessionTicketStore.DisplayNameProperty] = identity.DisplayName.Trim();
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
