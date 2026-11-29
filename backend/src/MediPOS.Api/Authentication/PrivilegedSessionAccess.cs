using MediPOS.Application.Modules.IdentityAccess.Directory;

namespace MediPOS.Api.Authentication;

internal static class PrivilegedSessionAccess
{
    internal static async Task<bool> AllowsAsync(HttpContext context, Guid userId, CancellationToken token)
    {
        var platform = context.RequestServices.GetService<PlatformAdministrationSettings>();
        if (platform?.Allows(userId) == true && (!platform.IsLocalDevelopment || LocalDevelopmentPlatform.AllowsRequest(context)))
            return true;
        // Owner claims can have selected a tenant already. Self-discovery requires a fresh tenant context.
        await using var scope = context.RequestServices.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<IActiveOwnerDirectory>()
            .HasActiveOwnershipAsync(userId, token).ConfigureAwait(false);
    }
}
