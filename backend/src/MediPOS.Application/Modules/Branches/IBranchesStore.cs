using MediPOS.Domain.Modules.AuditSupport;
using MediPOS.Domain.Modules.Branches;

namespace MediPOS.Application.Modules.Branches;

public interface IBranchesStore
{
    Task<bool> TenantExistsAsync(Guid tenantId, CancellationToken cancellationToken);
    Task<LegalEntity?> FindLegalEntityAsync(Guid tenantId, Guid legalEntityId, CancellationToken cancellationToken);
    Task<Branch?> FindBranchAsync(Guid tenantId, Guid branchId, CancellationToken cancellationToken);
    Task<Branch?> FindMainHubBranchAsync(Guid tenantId, CancellationToken cancellationToken);
    Task<int> CountBranchesAsync(Guid tenantId, CancellationToken cancellationToken);
    Task AddLegalEntityAsync(LegalEntity legalEntity, AuditLog audit, CancellationToken cancellationToken);
    Task<bool> HasFiscalHistoryAsync(Guid tenantId, Guid id, CancellationToken token) => throw new NotSupportedException();
    Task SaveFiscalIdentityAsync(LegalEntity legalEntity, string expectedName, string expectedRuc, AuditLog audit, CancellationToken token) => throw new NotSupportedException();
    Task<bool> RucExistsAsync(Guid tenantId, string ruc, Guid? exceptId, CancellationToken token) => throw new NotSupportedException();
    Task<int> CountOperationalRucsAsync(Guid tenantId, CancellationToken token) => throw new NotSupportedException();
    Task AddBranchAsync(Branch branch, AuditLog audit, CancellationToken cancellationToken);
    Task ReplaceMainHubAsync(Branch branch, AuditLog audit, CancellationToken cancellationToken);
    Task<Branch?> LockBranchAsync(Guid tenantId, Guid branchId, CancellationToken token) => throw new NotSupportedException();
    Task<bool> HasAnotherActiveBranchAsync(Guid tenantId, Guid branchId, CancellationToken token) => throw new NotSupportedException();
    Task<bool> HasPendingBranchOperationsAsync(Guid tenantId, Guid branchId, CancellationToken token) => throw new NotSupportedException();
    Task SaveBranchAsync(Branch branch, AuditLog audit, CancellationToken token) => throw new NotSupportedException();
}
