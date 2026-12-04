using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.OpenIdConnect;
using MediPOS.Application.Errors;
using MediPOS.Application.Modules.IdentityAccess.Authentication;
using MediPOS.Application.Modules.IdentityAccess.Invitations;
using MediPOS.Domain.Modules.IdentityAccess;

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
        if (context.Properties?.Items.TryGetValue(InvitationState, out var invitation) == true && invitation is not null)
        {
            var request = context.HttpContext;
            var services = request.RequestServices;
            try
            {
                if (!identity.EmailVerified) throw new ApplicationErrorException(InvitationErrors.Unavailable);
                var candidate = User.Create(identity.Subject, identity.Email, identity.DisplayName, clock.GetUtcNow(), true);
                var command = services.GetRequiredService<EmployeeInvitationTickets>().Read(invitation);
                var existing = await services.GetRequiredService<IGoogleAdmissionStore>()
                    .FindSubjectAsync(candidate.GoogleSubject, token).ConfigureAwait(false);
                await services.GetRequiredService<EmployeeInvitationHandler>()
                    .RegisterAcceptanceAsync(command, candidate, existing?.Id, token).ConfigureAwait(false);
                context.HandleResponse();
                context.Response.Redirect("/?invitacion=aceptada");
            }
            catch (ApplicationErrorException error) when (error.Error == InvitationErrors.Unavailable)
            {
                context.HandleResponse();
                context.Response.Redirect("/?invitacion=no-disponible");
            }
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
        var privileged = settings.ExtendedPrivilegedSessions &&
            await PrivilegedSessionAccess.AllowsAsync(context.HttpContext, userId, token).ConfigureAwait(false);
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
