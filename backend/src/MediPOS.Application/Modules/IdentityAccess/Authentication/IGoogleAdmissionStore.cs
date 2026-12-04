using MediPOS.Domain.Modules.IdentityAccess;

namespace MediPOS.Application.Modules.IdentityAccess.Authentication;

public sealed record GoogleClaimTargets(IReadOnlyList<Guid> OwnerTenants, IReadOnlyList<Guid> EmployeeTenants);

public interface IGoogleAdmissionStore
{
    Task<User?> FindSubjectAsync(string subject, CancellationToken token);
    Task<bool> HasActiveAccessAsync(Guid userId, CancellationToken token);
    Task<GoogleClaimTargets> DiscoverAsync(User candidate, bool employeeDesignations, DateTimeOffset now, CancellationToken token);
}
