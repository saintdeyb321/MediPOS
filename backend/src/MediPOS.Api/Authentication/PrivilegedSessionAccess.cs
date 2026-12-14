using MediPOS.Application.Modules.IdentityAccess.Directory;

namespace MediPOS.Api.Authentication;

internal static class PrivilegedSessionAccess
{
    internal static bool IsPlatform(HttpContext context, Guid userId) =>
        context.RequestServices.GetService<PlatformAdministrationSettings>() is { } platform && platform.Allows(userId) &&
        (!platform.IsLocalDevelopment || LocalDevelopmentPlatform.AllowsRequest(context));

    internal static async Task<bool> AllowsAsync(HttpContext context, Guid userId, CancellationToken token)
    {
        if (IsPlatform(context, userId)) return true;
        return await HasOwnershipAsync(context, userId, token).ConfigureAwait(false);
    }

    internal static async Task<bool> HasOwnershipAsync(HttpContext context, Guid userId, CancellationToken token)
    {
        // Owner claims can have selected a tenant already. Self-discovery requires a fresh tenant context.
        await using var scope = context.RequestServices.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<IActiveOwnerDirectory>()
            .HasActiveOwnershipAsync(userId, token).ConfigureAwait(false);
    }
}
