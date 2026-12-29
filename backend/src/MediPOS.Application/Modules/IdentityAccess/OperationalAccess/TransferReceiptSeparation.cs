using MediPOS.Application.Errors;
using MediPOS.Domain.Modules.IdentityAccess;

namespace MediPOS.Application.Modules.IdentityAccess.OperationalAccess;

internal static class TransferReceiptSeparation
{
    public static string? Require(AccessContext access, Guid dispatcher, string? exceptionReason)
    {
        if (access.UserId != dispatcher)
        {
            if (exceptionReason is not null) throw new ApplicationErrorException(ApplicationErrors.InvalidRequest);
            return null;
        }

        if (access.Role != TenantRole.Owner)
            throw new ApplicationErrorException(new("transfer.receipt_requires_other_operator", ErrorCategory.Forbidden,
                "A different authorized operator must receive this transfer."));
        var reason = exceptionReason?.Trim();
        if (string.IsNullOrWhiteSpace(reason) || reason.Length > 512)
            throw new ApplicationErrorException(new("transfer.owner_receipt_reason_required", ErrorCategory.Validation,
                "The owner must record why they receive their own dispatch."));
        return reason;
    }
}
