using MediPOS.Application.Errors;
using MediPOS.Application.Modules.Branches;
using MediPOS.Domain.Modules.AuditSupport;
using MediPOS.Domain.Modules.Branches;
using MediPOS.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace MediPOS.Infrastructure.Modules.Branches.Persistence;

internal sealed class BranchesStore(MediPosDbContext context) : IBranchesStore
{
    public Task<bool> TenantExistsAsync(Guid tenantId, CancellationToken cancellationToken)
    {
        context.SelectTenant(tenantId);
        return context.Tenants.AnyAsync(tenant => tenant.Id == tenantId, cancellationToken);
    }

    public Task<LegalEntity?> FindLegalEntityAsync(Guid tenantId, Guid legalEntityId, CancellationToken cancellationToken)
    {
        context.SelectTenant(tenantId);
        return context.LegalEntities.AsNoTracking().SingleOrDefaultAsync(
            legalEntity => legalEntity.TenantId == tenantId && legalEntity.Id == legalEntityId, cancellationToken);
    }

    public Task<Branch?> FindBranchAsync(Guid tenantId, Guid branchId, CancellationToken cancellationToken)
    {
        context.SelectTenant(tenantId);
        return context.Branches.AsNoTracking().SingleOrDefaultAsync(branch => branch.TenantId == tenantId && branch.Id == branchId, cancellationToken);
    }

    public Task<int> CountBranchesAsync(Guid tenantId, CancellationToken cancellationToken)
    {
        context.SelectTenant(tenantId);
        return context.Branches.CountAsync(branch => branch.TenantId == tenantId, cancellationToken);
    }

    public async Task<Branch?> LockBranchAsync(Guid tenantId, Guid branchId, CancellationToken token)
    {
        context.SelectTenant(tenantId);
        RequireProvisioningTransaction();
        var branches = await context.Branches.FromSql($"SELECT * FROM branches WHERE tenant_id = {tenantId} AND id = {branchId} FOR UPDATE")
            .ToListAsync(token);
        return branches.SingleOrDefault();
    }

    public Task<bool> HasAnotherActiveBranchAsync(Guid tenantId, Guid branchId, CancellationToken token) =>
        context.Branches.AnyAsync(row => row.TenantId == tenantId && row.Id != branchId && row.IsActive, token);

    public Task<bool> HasPendingBranchOperationsAsync(Guid tenantId, Guid branchId, CancellationToken token) =>
        context.Database.SqlQuery<bool>($"""
            SELECT (EXISTS (SELECT 1 FROM cash_sessions WHERE tenant_id = {tenantId} AND branch_id = {branchId} AND status = 'open')
                OR EXISTS (SELECT 1 FROM purchases WHERE tenant_id = {tenantId} AND branch_id = {branchId} AND status = 'draft')
                OR EXISTS (SELECT 1 FROM sales WHERE tenant_id = {tenantId} AND branch_id = {branchId} AND status = 'draft')
                OR EXISTS (SELECT 1 FROM transfers WHERE tenant_id = {tenantId} AND {branchId} IN (source_branch_id, destination_branch_id)
                    AND status IN ('requested', 'approved', 'in_transit'))
                OR EXISTS (SELECT 1 FROM cash_transfers WHERE tenant_id = {tenantId} AND {branchId} IN (source_branch_id, destination_branch_id)
                    AND status = 'in_transit')
                OR EXISTS (SELECT 1 FROM sync_events e JOIN sync_devices d ON d.tenant_id = e.tenant_id AND d.id = e.device_id
                    WHERE e.tenant_id = {tenantId} AND d.branch_id = {branchId} AND e.processing_status = 'pending')) AS "Value"
            """).SingleAsync(token);

    public Task SaveBranchAsync(Branch branch, AuditLog audit, CancellationToken token)
    {
        RequireProvisioningTransaction();
        context.AddAudit(audit, branch.TenantId, AuditAction.BranchMaintained, branch.Id);
        return context.SaveAuditedChangesAsync(token);
    }

    public Task<bool> RucExistsAsync(Guid tenantId, string ruc, Guid? exceptId, CancellationToken token)
    {
        context.SelectTenant(tenantId);
        return context.LegalEntities.AnyAsync(row => row.TenantId == tenantId && row.Ruc == ruc &&
            (!exceptId.HasValue || row.Id != exceptId), token);
    }

    public Task<int> CountOperationalRucsAsync(Guid tenantId, CancellationToken token)
    {
        context.SelectTenant(tenantId);
        return (from branch in context.Branches
                join legal in context.LegalEntities on new { branch.TenantId, Id = branch.LegalEntityId } equals new { legal.TenantId, legal.Id }
                where branch.TenantId == tenantId
                select legal.Ruc).Distinct().CountAsync(token);
    }

    public Task<Branch?> FindMainHubBranchAsync(Guid tenantId, CancellationToken cancellationToken)
    {
        context.SelectTenant(tenantId);
        return context.Branches.AsNoTracking().SingleOrDefaultAsync(branch => branch.TenantId == tenantId && branch.IsMainHub, cancellationToken);
    }

    public async Task AddLegalEntityAsync(LegalEntity legalEntity, AuditLog audit, CancellationToken cancellationToken)
    {
        context.SelectTenant(legalEntity.TenantId);
        context.AddAudit(audit, legalEntity.TenantId, AuditAction.LegalEntityCreated, legalEntity.Id);
        context.LegalEntities.Add(legalEntity);
        await context.SaveAuditedChangesAsync(cancellationToken).ConfigureAwait(false);
    }

    public async Task<bool> HasFiscalHistoryAsync(Guid tenantId, Guid id, CancellationToken token)
    {
        context.SelectTenant(tenantId);
        RequireProvisioningTransaction();
        // Confirmed tickets resolve this fiscal name from the current entity. Block new
        // references while checking and wait for any already-created draft to finish.
        var branches = await context.Database.SqlQuery<Guid>($"""
            SELECT id AS "Value" FROM branches WHERE tenant_id = {tenantId} AND legal_entity_id = {id} ORDER BY id FOR UPDATE
            """).ToArrayAsync(token);
        if (await context.ElectronicDocuments.AnyAsync(row => row.TenantId == tenantId && row.LegalEntityId == id, token)) return true;
        if (branches.Length == 0) return false;
        if (await HasConfirmedRowsAsync(tenantId, branches, token)) return true;
        await context.Database.SqlQuery<Guid>($"""
            SELECT id AS "Value" FROM sales WHERE tenant_id = {tenantId} AND branch_id = ANY({branches}) AND status = 'draft' ORDER BY id FOR UPDATE
            """).ToArrayAsync(token);
        await context.Database.SqlQuery<Guid>($"""
            SELECT id AS "Value" FROM purchases WHERE tenant_id = {tenantId} AND branch_id = ANY({branches}) AND status = 'draft' ORDER BY id FOR UPDATE
            """).ToArrayAsync(token);
        return await HasConfirmedRowsAsync(tenantId, branches, token);
    }

    private async Task<bool> HasConfirmedRowsAsync(Guid tenantId, Guid[] branches, CancellationToken token)
    {
        return await context.Database.SqlQuery<bool>($"""
            SELECT (EXISTS (SELECT 1 FROM sales WHERE tenant_id = {tenantId} AND branch_id = ANY({branches}) AND status <> 'draft')
                 OR EXISTS (SELECT 1 FROM purchases WHERE tenant_id = {tenantId} AND branch_id = ANY({branches}) AND status <> 'draft')) AS "Value"
            """).SingleAsync(token);
    }

    public async Task SaveFiscalIdentityAsync(LegalEntity legalEntity, string expectedName, string expectedRuc, AuditLog audit, CancellationToken token)
    {
        context.SelectTenant(legalEntity.TenantId);
        RequireProvisioningTransaction();
        var updated = await context.LegalEntities.Where(row => row.TenantId == legalEntity.TenantId && row.Id == legalEntity.Id &&
                row.LegalName == expectedName && row.Ruc == expectedRuc)
            .ExecuteUpdateAsync(set => set.SetProperty(row => row.LegalName, legalEntity.LegalName)
                .SetProperty(row => row.Ruc, legalEntity.Ruc), token);
        if (updated != 1) throw new ApplicationErrorException(new("legal_entity.changed", ErrorCategory.Conflict, "Fiscal details have changed."));
        context.AddAudit(audit, legalEntity.TenantId, AuditAction.LegalEntityCorrected, legalEntity.Id);
        await context.SaveAuditedChangesAsync(token);
    }

    public async Task AddBranchAsync(Branch branch, AuditLog audit, CancellationToken cancellationToken)
    {
        context.SelectTenant(branch.TenantId);
        RequireProvisioningTransaction();
        context.AddAudit(audit, branch.TenantId, AuditAction.BranchCreated, branch.Id);
        context.Branches.Add(branch);
        await context.SaveAuditedChangesAsync(cancellationToken).ConfigureAwait(false);
    }

    public async Task ReplaceMainHubAsync(Branch branch, AuditLog audit, CancellationToken cancellationToken)
    {
        context.SelectTenant(branch.TenantId);
        RequireProvisioningTransaction();
        context.ValidateAudit(audit, branch.TenantId, AuditAction.BranchMainHubChanged, branch.Id);
        // Two ordered statements avoid a transient unique-index violation when moving the role.
        await context.Branches.Where(value => value.TenantId == branch.TenantId && value.IsMainHub)
            .ExecuteUpdateAsync(setters => setters.SetProperty(value => value.IsMainHub, false), cancellationToken).ConfigureAwait(false);
        var updated = await context.Branches.Where(value => value.TenantId == branch.TenantId && value.Id == branch.Id)
            .ExecuteUpdateAsync(setters => setters.SetProperty(value => value.IsMainHub, true), cancellationToken).ConfigureAwait(false);

        if (updated != 1)
        {
            throw new ApplicationErrorException(ApplicationErrors.BranchNotFound);
        }
        context.AddAudit(audit, branch.TenantId, AuditAction.BranchMainHubChanged, branch.Id);
        await context.SaveAuditedChangesAsync(cancellationToken).ConfigureAwait(false);
    }

    private void RequireProvisioningTransaction()
    {
        if (context.Database.CurrentTransaction is null)
        {
            throw new InvalidOperationException("Branch provisioning requires a tenant license provisioning scope.");
        }
    }
}
