using MediPOS.Application.Modules.IdentityAccess;
using MediPOS.Application.Modules.IdentityAccess.Authentication;
using MediPOS.Application.Modules.IdentityAccess.Invitations;
using MediPOS.Domain.Modules.IdentityAccess;

namespace MediPOS.Api.Authentication;

public interface IGoogleSessionAdmission
{
    Task<Guid?> AdmitAsync(HttpContext request, VerifiedGoogleIdentity identity, CancellationToken token);
    Task<bool> AllowsSessionAsync(HttpContext request, Guid userId, CancellationToken token);
}

internal sealed class GoogleSessionAdmission(IServiceScopeFactory scopes, GoogleAuthenticationSettings settings, TimeProvider clock) : IGoogleSessionAdmission
{
    public async Task<Guid?> AdmitAsync(HttpContext request, VerifiedGoogleIdentity identity, CancellationToken token)
    {
        if (!identity.EmailVerified || GoogleEmailAddress.Normalize(identity.Email) is null) return null;
        var candidate = User.Create(identity.Subject, identity.Email, identity.DisplayName, clock.GetUtcNow(), true);
        await using var discovery = scopes.CreateAsyncScope();
        var admission = discovery.ServiceProvider.GetRequiredService<IGoogleAdmissionStore>();
        var existing = await admission.FindSubjectAsync(candidate.GoogleSubject, token).ConfigureAwait(false);
        Guid? userId = null;
        if (existing is not null && (IsPlatformAccount(request, existing.Id) ||
            await admission.HasActiveAccessAsync(existing.Id, token).ConfigureAwait(false)))
            userId = (await discovery.ServiceProvider.GetRequiredService<IIdentityAccessStore>()
                .UpsertGoogleUserAsync(candidate, token).ConfigureAwait(false)).Id;

        var targets = await admission.DiscoverAsync(candidate, settings.PreauthorizedEmployeeInvitations, clock.GetUtcNow(), token).ConfigureAwait(false);
        foreach (var tenant in targets.OwnerTenants.Order())
        {
            await using var scope = scopes.CreateAsyncScope();
            var claimed = await scope.ServiceProvider.GetRequiredService<InitialOwnerInvitations>()
                .RegisterAndClaimAsync(tenant, candidate, token).ConfigureAwait(false);
            userId ??= claimed;
        }
        foreach (var tenant in targets.EmployeeTenants.Order())
        {
            await using var scope = scopes.CreateAsyncScope();
            var claimed = await scope.ServiceProvider.GetRequiredService<GmailDesignation>()
                .RegisterAndClaimAsync(tenant, candidate, token).ConfigureAwait(false);
            userId ??= claimed;
        }
        // A concurrent first claim may have won after the discovery snapshot.
        userId ??= (await admission.FindSubjectAsync(candidate.GoogleSubject, token).ConfigureAwait(false))?.Id;
        return userId is { } id && await AllowsSessionAsync(request, id, token).ConfigureAwait(false) ? id : null;
    }

    public async Task<bool> AllowsSessionAsync(HttpContext request, Guid userId, CancellationToken token)
    {
        if (IsPlatformAccount(request, userId)) return true;
        await using var scope = scopes.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<IGoogleAdmissionStore>()
            .HasActiveAccessAsync(userId, token).ConfigureAwait(false);
    }

    private static bool IsPlatformAccount(HttpContext request, Guid id) =>
        request.RequestServices.GetService<PlatformAdministrationSettings>() is { } platform && platform.Allows(id) &&
        (!platform.IsLocalDevelopment || LocalDevelopmentPlatform.AllowsRequest(request));
}
