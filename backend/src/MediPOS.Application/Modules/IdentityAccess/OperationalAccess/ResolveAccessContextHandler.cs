using MediPOS.Application.Modules.IdentityAccess.Authentication;
using MediPOS.Application.Tenancy;

namespace MediPOS.Application.Modules.IdentityAccess.OperationalAccess;

public sealed class ResolveAccessContextHandler(
    IAuthenticatedMediPosUser authenticatedUser, IOperationalAccessReader reader, ITenantDataContext tenantDataContext)
{
    // Tenant/branch are selection requests only. Identity comes exclusively from the validated server session.
    // Re-evaluate per protected operation with server time; this result is not a durable authorization token.
    public Task<OperationalAccessResult> HandleAsync(
        Guid tenantId, Guid? branchId, DateTimeOffset serverInstant, CancellationToken cancellationToken) =>
        ResolveAsync(tenantId, branchId, serverInstant, null, cancellationToken);

    internal Task<OperationalAccessResult> HandleExportAsync(Guid tenantId, Guid? branchId, DateTimeOffset serverInstant,
        InactiveExportRelease? release, CancellationToken cancellationToken) =>
        ResolveAsync(tenantId, branchId, serverInstant, release, cancellationToken);

    internal Task<OperationalAccessResult> HandleReceiptAsync(Guid tenantId, Guid branchId, DateTimeOffset serverInstant, CancellationToken cancellationToken) =>
        ResolveAsync(tenantId, branchId, serverInstant, null, cancellationToken, historicalReceipt: true);

    private async Task<OperationalAccessResult> ResolveAsync(Guid tenantId, Guid? branchId, DateTimeOffset serverInstant,
        InactiveExportRelease? release, CancellationToken cancellationToken, bool historicalReceipt = false)
    {
        var userId = authenticatedUser.UserId;
        if (!userId.HasValue || userId == Guid.Empty)
            return OperationalAccessResult.Denied("access.unauthenticated");
        tenantDataContext.SelectTenant(tenantId);
        var snapshot = await reader.ReadAsync(userId.Value, tenantId, branchId, cancellationToken).ConfigureAwait(false);
        var closureExport = release is not null && release.TenantId == tenantId &&
            release.OwnerId == userId.Value && serverInstant < release.ExpiresAt;
        return EvaluateOperationalAccess.Evaluate(userId.Value, tenantId, branchId, serverInstant, snapshot, closureExport, historicalReceipt);
    }
}
