using MediPOS.Api.Authentication;
using MediPOS.Application.Modules.IdentityAccess.Authentication;
using MediPOS.Application.Modules.IdentityAccess.UpsertGoogleUser;
using Microsoft.AspNetCore.Http;

namespace MediPOS.UnitTests.Api;

// OIDC transport and endpoint fixtures provide their own synthetic identity store.
internal sealed class SyntheticGoogleSessionAdmission(UpsertGoogleUserHandler users) : IGoogleSessionAdmission
{
    public async Task<Guid?> AdmitAsync(HttpContext request, VerifiedGoogleIdentity identity, CancellationToken token) =>
        (await users.HandleAsync(token).ConfigureAwait(false)).Id;

    public Task<bool> AllowsSessionAsync(HttpContext request, Guid userId, CancellationToken token) => Task.FromResult(true);
}
