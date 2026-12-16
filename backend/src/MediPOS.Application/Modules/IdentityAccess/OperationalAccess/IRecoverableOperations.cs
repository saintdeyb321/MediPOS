namespace MediPOS.Application.Modules.IdentityAccess.OperationalAccess;

public sealed record OperationReceipt(Guid RequestId, string Kind, string ResultJson);
public interface IRecoverableOperations
{
    Task<OperationReceipt> ExecuteAsync(Guid tenantId, Guid branchId, Guid requestId, string kind, string payloadHash,
        Func<CancellationToken, Task<string>> execute, CancellationToken token);
    Task<OperationReceipt> ReadAsync(Guid tenantId, Guid branchId, Guid requestId, CancellationToken token);
    Task<OperationReceipt> ReadCatalogAsync(Guid tenantId, Guid requestId, CancellationToken token) => throw new NotSupportedException();
    Task<OperationReceipt> ExecuteCatalogAsync(Guid tenantId, Guid requestId, string kind, string payloadHash,
        Func<CancellationToken, Task<string>> execute, CancellationToken token) => throw new NotSupportedException();
    Task<OperationReceipt> ReadExportPartsAsync(Guid tenantId, Guid branchId, Guid requestId, CancellationToken token) =>
        ReadAsync(tenantId, branchId, requestId, token);
}
