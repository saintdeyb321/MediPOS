using MediPOS.Application.Errors;
using MediPOS.Application.Modules.IdentityAccess.OperationalAccess;

namespace MediPOS.Application.Modules.Transfers;

public sealed record TransferCounterpart(Guid Id, string Name);

public interface ITransferCounterpartReader
{
    Task<IReadOnlyList<TransferCounterpart>> ReadAsync(Guid tenant, Guid branch, int offset, int limit, CancellationToken token);
}

public sealed class GetTransferCounterpartsHandler(ITenantOperationAuthorizer authorization, ITransferCounterpartReader reader)
{
    public async Task<IReadOnlyList<TransferCounterpart>> HandleAsync(Guid tenant, Guid branch, int offset, int limit, CancellationToken token)
    {
        if (branch == Guid.Empty || offset is < 0 or > 10000 || limit is < 1 or > 100)
            throw new ApplicationErrorException(ApplicationErrors.InvalidRequest);
        var access = await authorization.RequireAsync(tenant, branch, null, TenantOperation.ProductSearch, token).ConfigureAwait(false);
        var rows = await reader.ReadAsync(tenant, branch, offset, limit, token).ConfigureAwait(false);
        var verified = await authorization.RequireAsync(tenant, branch, access.UserId, TenantOperation.ProductSearch, token).ConfigureAwait(false);
        if (verified.MembershipId != access.MembershipId || verified.Role != access.Role)
            throw new ApplicationErrorException(TransferErrors.Forbidden);
        return rows;
    }
}
