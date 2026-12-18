using MediPOS.Application.Modules.Branches;
using MediPOS.Application.Errors;
using MediPOS.Domain.Modules.Catalog;
using MediPOS.Domain.Modules.Purchasing;
using MediPOS.Domain.Modules.Purchasing.Ubl;

namespace MediPOS.Application.Modules.Purchasing.Ubl;

// Tenant/branch are selections. All actor identity and permissions come from ResolveAccessContextHandler.
public sealed record ImportSupplierUblInvoiceCommand(Guid TenantId, Guid BranchId, Stream InputStream, string OriginalFileName);
public sealed record ReviewSupplierUblLineInput(Guid LineId, bool Ready, Guid? BusinessProductId, Guid? ProductUnitId,
    decimal? ReceivedQuantity, decimal? UnitCost, bool PresentationConfirmed, string Notes, IReadOnlyList<SupplierUblReceipt> Receipts);
public sealed record ReviewSupplierUblImportCommand(Guid TenantId, Guid BranchId, Guid ImportId, long ExpectedVersion,
    Guid? SupplierId, string Action, string Notes, IReadOnlyList<ReviewSupplierUblLineInput> Lines);
public sealed record ConvertSupplierUblImportToPurchaseDraftCommand(Guid TenantId, Guid BranchId, Guid ImportId, long ExpectedVersion);
public sealed record ParsedSupplierUblInvoice(SupplierUblInvoiceEvidence Invoice, byte[] Xml, string Checksum);
public interface ISupplierUblInvoiceParser
{ Task<ParsedSupplierUblInvoice> ParseAsync(Stream input, string fileName, CancellationToken cancellationToken); }
public sealed record SupplierUblCatalog(IReadOnlyDictionary<Guid, BusinessProduct> Products, IReadOnlyDictionary<Guid, ProductUnit> Units);
public sealed record SupplierUblSuggestions(Guid? SupplierId, IReadOnlyDictionary<int, (string Status, Guid? ProductId, Guid? UnitId)> Lines);

public interface ISupplierUblImportStore
{
    Task<SupplierUblImport?> FindIdentityAsync(Guid tenantId, SupplierUblInvoiceEvidence invoice, CancellationToken token);
    Task<SupplierUblImport?> LockAsync(Guid tenantId, Guid branchId, Guid id, CancellationToken token);
    Task<SupplierUblSuggestions> SuggestAsync(Guid tenantId, SupplierUblInvoiceEvidence invoice, CancellationToken token);
    Task<SupplierUblCatalog> CatalogAsync(Guid tenantId, IReadOnlyList<Guid> products, IReadOnlyList<Guid> units, CancellationToken token);
    Task<IReadOnlyList<SupplierUblImportLine>> LinesAsync(Guid tenantId, Guid importId, CancellationToken token);
    Task SaveImportAsync(SupplierUblImport import, IReadOnlyList<SupplierUblImportLine> lines, Guid actorId, CancellationToken token);
    Task SaveReviewAsync(SupplierUblImport import, string before, Guid actorId, CancellationToken token);
    Task SaveConversionAsync(SupplierUblImport import, Purchase purchase, IReadOnlyList<PurchaseLine> lines,
        IReadOnlyList<SupplierUblPurchaseLineLink> links, Guid actorId, CancellationToken token);
    Task RecordRejectedFileAsync(Guid tenantId, Guid branchId, Guid actorId, string code, CancellationToken token);
}

internal static class SupplierUblPostingFixture
{
    internal static async Task<Guid> ReceiverAsync(IBranchesStore branches, Guid tenantId, Guid branchId, string buyerRuc, CancellationToken token)
    {
        var branch = await branches.FindBranchAsync(tenantId, branchId, token).ConfigureAwait(false) ?? throw SupplierUblErrors.Error("branch_not_found", ErrorCategory.NotFound);
        var legal = await branches.FindLegalEntityAsync(tenantId, branch.LegalEntityId, token).ConfigureAwait(false) ?? throw SupplierUblErrors.Error("buyer_mismatch");
        try { SupplierUblRules.ValidateBuyer(tenantId, branch.TenantId, legal.TenantId, legal.Ruc, buyerRuc); }
        catch (InvalidOperationException) { throw SupplierUblErrors.Error("buyer_mismatch"); }
        return legal.Id;
    }
    internal static ApplicationErrorException Domain(Exception error) => SupplierUblErrors.Error(error.Message.StartsWith("ubl.", StringComparison.Ordinal) ? error.Message : "review_invalid", ErrorCategory.Conflict);
}
