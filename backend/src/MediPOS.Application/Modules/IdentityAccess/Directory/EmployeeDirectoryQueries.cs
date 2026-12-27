using MediPOS.Application.Errors;
using MediPOS.Application.Modules.IdentityAccess.OperationalAccess;
using MediPOS.Application.Modules.IdentityAccess.Invitations;
using MediPOS.Application.Modules.IdentityAccess.ReplaceWorkSchedule;
using MediPOS.Domain.Modules.IdentityAccess;

namespace MediPOS.Application.Modules.IdentityAccess.Directory;

public sealed record EmployeeSummary(Guid MembershipId, Guid UserId, string DisplayName, TenantRole Role, bool IsActive, DateTimeOffset CreatedAt,
    IReadOnlyList<Guid> BranchIds, IReadOnlyList<WorkWindow> Schedule, string? GivenNames = null, string? FamilyNames = null,
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)] string? Email = null,
    DateTimeOffset? ArchivedAt = null, bool GoogleEmailVerified = false);
public interface IEmployeeDirectoryReader
{
    Task<IReadOnlyList<EmployeeSummary>> ReadAsync(Guid tenantId, int offset, int limit, CancellationToken token);
    async Task<IReadOnlyList<EmployeeSummary>> ReadMemberAsync(Guid tenantId, Guid membershipId, CancellationToken token) =>
        (await ReadAsync(tenantId, 0, 100, token)).Where(row => row.MembershipId == membershipId).ToArray();
}
public sealed record PersonnelPage(IReadOnlyList<EmployeeSummary> Employees, IReadOnlyList<GmailDesignationDetails> Designations, bool HasMore);
public interface IPersonnelDirectoryReader
{
    Task<PersonnelPage> ReadAsync(Guid tenantId, Guid actor, string search, int offset, int limit, bool includePending, CancellationToken token);
}
public sealed class EmployeeDirectoryQueries(IEmployeeDirectoryReader reader, ITenantOperationAuthorizer authorization)
{
    public async Task<IReadOnlyList<EmployeeSummary>> HandleAsync(Guid tenantId, int offset, int limit, CancellationToken token, Guid? membershipId = null)
    {
        if (offset is < 0 or > 10_000 || limit is < 1 or > 100) throw new ApplicationErrorException(ApplicationErrors.InvalidRequest);
        await authorization.RequireAsync(tenantId, null, null, TenantOperation.Administration, token).ConfigureAwait(false);
        var result = membershipId is { } id ? await reader.ReadMemberAsync(tenantId, id, token).ConfigureAwait(false)
            : await reader.ReadAsync(tenantId, offset, limit, token).ConfigureAwait(false);
        await authorization.RequireAsync(tenantId, null, null, TenantOperation.Administration, token).ConfigureAwait(false);
        return result;
    }
}

public sealed class PersonnelDirectoryQueries(IPersonnelDirectoryReader reader, ITenantOperationAuthorizer authorization)
{
    public async Task<PersonnelPage> HandleAsync(Guid tenantId, Guid actor, string search, int offset, int limit, bool includePending, CancellationToken token)
    {
        if (offset is < 0 or > 10000 || limit is < 1 or > 100 || search.Length > 128 || search.Any(char.IsControl))
            throw new ApplicationErrorException(ApplicationErrors.InvalidRequest);
        await authorization.RequireAsync(tenantId, null, actor, TenantOperation.Administration, token);
        var result = await reader.ReadAsync(tenantId, actor, search.Trim(), offset, limit, includePending, token);
        await authorization.RequireAsync(tenantId, null, actor, TenantOperation.Administration, token);
        return result;
    }
}
