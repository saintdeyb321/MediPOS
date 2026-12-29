using System.Data;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using MediPOS.Application.Errors;
using MediPOS.Application.Modules.Cash;
using MediPOS.Application.Modules.Cash.DispatchCashTransfer;
using MediPOS.Application.Modules.Catalog.CreateBusinessProductFromGlobal;
using MediPOS.Application.Modules.Catalog.CreateLocalBusinessProduct;
using MediPOS.Application.Modules.IdentityAccess.Authentication;
using MediPOS.Application.Modules.IdentityAccess.OperationalAccess;
using MediPOS.Application.Modules.Inventory;
using MediPOS.Application.Modules.Purchasing;
using MediPOS.Application.Modules.SalesPos.ConfirmSale;
using MediPOS.Application.Modules.TenancyLicensing;
using MediPOS.Application.Modules.Transfers.DispatchTransfer;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace MediPOS.Infrastructure.Persistence;

internal sealed class RecoverableOperations(MediPosDbContext db, ITenantOperationAuthorizer authorization,
    TimeProvider clock, IAuthenticatedMediPosUser? user = null) : IRecoverableOperations
{
    private Guid RequireActor() => user?.UserId is { } id && id != Guid.Empty ? id :
        throw new ApplicationErrorException(new("access.unauthenticated", ErrorCategory.Forbidden, "An authenticated server session is required."));

    private static TenantOperation Policy(string kind) => kind switch
    {
        "supplier" or "supplier-maintenance" or "minimum" or "product-import" or CreateBusinessProductFromGlobalHandler.ReceiptKind or
            CreateLocalBusinessProductHandler.ReceiptKind or InventoryOpeningHandler.ReceiptKind or
            TenantStructureExport.ReceiptKind or TenantCommercialExport.ReceiptKind or
            StockIntakeHandler.ReceiptKind or StockIntakeHandler.DistributionReceiptKind or StockIntakeHandler.ExpirationReceiptKind => TenantOperation.Administration,
        TenantExportParts.ReceiptKind => TenantOperation.ExportParts,
        "adjustment" or DispatchDirectTransferHandler.ReceiptKind => TenantOperation.Inventory,
        "sale-draft" or "transfer-request" or DirectCheckoutHandler.ReceiptKind => TenantOperation.ProductSearch,
        "purchase-draft" or "supplier-context" or DirectPurchaseHandler.ReceiptKind => TenantOperation.Purchasing,
        DispatchCashTransferHandler.ReceiptKind or CashTransferRequestsHandler.ReceiptKind => TenantOperation.CashTransferDispatch,
        _ => throw new ApplicationErrorException(ApplicationErrors.InvalidRequest),
    };
    private static ApplicationErrorException Conflict() => new(new("operation.intention_conflict", ErrorCategory.Conflict, "The original intention is bound to another request."));
    private static ApplicationErrorException Missing() => new(new("operation.not_observed", ErrorCategory.NotFound, "No committed receipt is visible yet; this does not prove rollback."));
    public Task<OperationReceipt> ReadAsync(Guid tenantId, Guid branchId, Guid requestId, CancellationToken token) =>
        ReadCoreAsync(tenantId, branchId, requestId, parts: false, token);

    public Task<OperationReceipt> ReadExportPartsAsync(Guid tenantId, Guid branchId, Guid requestId, CancellationToken token) =>
        ReadCoreAsync(tenantId, branchId, requestId, parts: true, token);

    public async Task<OperationReceipt> ReadCatalogAsync(Guid tenantId, Guid requestId, CancellationToken token)
    {
        var access = await authorization.RequireAsync(tenantId, null, RequireActor(), TenantOperation.Administration, token);
        db.SelectTenant(tenantId);
        var row = await db.Set<OperationReceiptRow>().AsNoTracking().SingleOrDefaultAsync(x => x.TenantId == tenantId &&
            x.BranchId == null && x.ActorId == access.UserId && x.MembershipId == access.MembershipId && x.RequestId == requestId, token) ?? throw Missing();
        var current = await authorization.RequireAsync(tenantId, null, access.UserId, TenantOperation.Administration, token);
        if (current.MembershipId != access.MembershipId) throw Missing();
        return new(row.RequestId, row.Kind, row.ResultJson);
    }

    private async Task<OperationReceipt> ReadCoreAsync(Guid tenantId, Guid branchId, Guid requestId, bool parts, CancellationToken token)
    {
        var access = await authorization.RequireReceiptAsync(tenantId, branchId, RequireActor(),
            parts ? TenantOperation.ExportParts : TenantOperation.ProductSearch, token);
        db.SelectTenant(tenantId);
        var row = await db.Set<OperationReceiptRow>().AsNoTracking().SingleOrDefaultAsync(x => x.TenantId == tenantId && x.BranchId == branchId && x.ActorId == access.UserId && x.MembershipId == access.MembershipId && x.RequestId == requestId, token) ?? throw Missing();
        if (parts != (row.Kind == TenantExportParts.ReceiptKind)) throw Missing();
        var current = await authorization.RequireReceiptAsync(tenantId, branchId, access.UserId, Policy(row.Kind), token);
        if (current.MembershipId != row.MembershipId) throw Missing();
        return new(row.RequestId, row.Kind, row.ResultJson);
    }
    public async Task<OperationReceipt> ExecuteAsync(Guid tenantId, Guid branchId, Guid requestId, string kind, string payloadHash,
        Func<CancellationToken, Task<string>> execute, CancellationToken token) =>
        await ExecuteCoreAsync(tenantId, branchId, requestId, kind, payloadHash, execute, token);

    public Task<OperationReceipt> ExecuteCatalogAsync(Guid tenantId, Guid requestId, string kind, string payloadHash,
        Func<CancellationToken, Task<string>> execute, CancellationToken token) =>
        kind is "supplier" or "supplier-maintenance" or CreateLocalBusinessProductHandler.ReceiptKind or CreateBusinessProductFromGlobalHandler.ReceiptKind
            or StockIntakeHandler.ReceiptKind or StockIntakeHandler.DistributionReceiptKind or StockIntakeHandler.ExpirationReceiptKind
            ? ExecuteCoreAsync(tenantId, null, requestId, kind, payloadHash, execute, token)
            : throw new ApplicationErrorException(ApplicationErrors.InvalidRequest);

    private async Task<OperationReceipt> ExecuteCoreAsync(Guid tenantId, Guid? branchId, Guid requestId, string kind, string payloadHash,
        Func<CancellationToken, Task<string>> execute, CancellationToken token)
    {
        if (requestId == Guid.Empty || payloadHash.Length != 64) throw new ApplicationErrorException(ApplicationErrors.InvalidRequest);
        var access = await authorization.RequireAsync(tenantId, branchId, RequireActor(), Policy(kind), token);
        db.SelectTenant(tenantId);
        // A session lock also spans XLSX's independently committed rows. Never return it to the pool held.
        await db.Database.OpenConnectionAsync(token);
        var branchLock = LockId($"{tenantId:D}/{branchId:D}/{access.UserId:D}/{requestId:D}");
        var cashDispatch = kind == DispatchCashTransferHandler.ReceiptKind;
        var bindToFirstBranch = cashDispatch || kind is CashTransferRequestsHandler.ReceiptKind or "transfer-request" or DispatchDirectTransferHandler.ReceiptKind or CreateBusinessProductFromGlobalHandler.ReceiptKind or
            CreateLocalBusinessProductHandler.ReceiptKind or DirectPurchaseHandler.ReceiptKind or DirectCheckoutHandler.ReceiptKind or
            InventoryOpeningHandler.ReceiptKind or TenantStructureExport.ReceiptKind or TenantCommercialExport.ReceiptKind or TenantExportParts.ReceiptKind;
        // A transfer intention binds to its first branch, even when its actor is authorized elsewhere.
        long[] lockIds = bindToFirstBranch ? [LockId($"{kind}/{tenantId:D}/{access.UserId:D}/{requestId:D}"), branchLock] : [branchLock];
        var acquired = 0;
        try
        {
            foreach (var lockId in lockIds)
            {
                if (!await db.Database.SqlQuery<bool>($"SELECT pg_try_advisory_lock({lockId}) AS \"Value\"").SingleAsync(token))
                    throw new ApplicationErrorException(new("operation.in_progress", ErrorCategory.Conflict, "The original intention is still executing. Consult its receipt without creating another intention."));
                acquired++;
            }
            var existing = await db.Set<OperationReceiptRow>().AsNoTracking().FirstOrDefaultAsync(x => x.TenantId == tenantId &&
                x.ActorId == access.UserId && x.RequestId == requestId && (x.BranchId == branchId || (bindToFirstBranch && x.Kind == kind)), token);
            if (existing is not null)
            {
                if (existing.BranchId != branchId || existing.Kind != kind || existing.PayloadHash != payloadHash || existing.MembershipId != access.MembershipId) throw Conflict();
                var current = await authorization.RequireAsync(tenantId, branchId, access.UserId, Policy(kind), token);
                if (current.MembershipId != existing.MembershipId) throw Conflict();
                return new(requestId, kind, existing.ResultJson);
            }
            var row = new OperationReceiptRow
            {
                TenantId = tenantId,
                BranchId = branchId,
                ActorId = access.UserId,
                MembershipId = access.MembershipId,
                RequestId = requestId,
                Kind = kind,
                PayloadHash = payloadHash,
                CreatedAt = clock.GetUtcNow()
            };
            if (kind == "product-import")
            {
                db.PendingImportReceipt = row;
                try { await execute(token); }
                finally { db.PendingImportReceipt = null; }
                // StartAsync durably records the job identity before any independently committed product rows.
                if (row.ResultJson.Length == 0) throw new InvalidOperationException("Import did not register its original job.");
                return new(requestId, kind, row.ResultJson);
            }
            await using var transaction = cashDispatch || kind is DirectCheckoutHandler.ReceiptKind or DirectPurchaseHandler.ReceiptKind or InventoryOpeningHandler.ReceiptKind
                ? await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, token)
                : await db.Database.BeginTransactionAsync(token);
            db.RecoverableWriteKind = kind;
            try
            {
                row.ResultJson = await execute(token);
                var current = await authorization.RequireAsync(tenantId, branchId, access.UserId, Policy(kind), token);
                if (current.MembershipId != row.MembershipId) throw Conflict();
                db.Set<OperationReceiptRow>().Add(row);
                await db.SaveChangesAsync(token);
                await transaction.CommitAsync(token);
                return new(requestId, kind, row.ResultJson);
            }
            catch (Exception error) when (kind == StockIntakeHandler.ExpirationReceiptKind &&
                (error is DbUpdateConcurrencyException ||
                 (error.GetBaseException() as PostgresException)?.SqlState is
                    PostgresErrorCodes.LockNotAvailable or PostgresErrorCodes.DeadlockDetected or PostgresErrorCodes.SerializationFailure))
            {
                throw new ApplicationErrorException(new("purchasing.intake_changed", ErrorCategory.Conflict,
                    "The intake changed during the expiration review. Refresh the intake."));
            }
            finally { db.RecoverableWriteKind = null; db.ChangeTracker.Clear(); }
        }
        finally
        {
            try
            {
                while (acquired > 0) await db.Database.ExecuteSqlAsync($"SELECT pg_advisory_unlock({lockIds[--acquired]})", CancellationToken.None);
            }
            finally { await db.Database.CloseConnectionAsync(); }
        }
    }
    private static long LockId(string scope) => BitConverter.ToInt64(SHA256.HashData(Encoding.UTF8.GetBytes(scope)), 0);
}
