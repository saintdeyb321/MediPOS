using System.Globalization;
using MediPOS.Application.Modules.TenancyLicensing;
using Microsoft.AspNetCore.DataProtection;

namespace MediPOS.Api.Tenant;

internal sealed class TenantExportProtection(IDataProtectionProvider provider) : ITenantExportProtector
{
    private IDataProtector Scope(TenantExportKey key, DateTimeOffset expiresAt) =>
        provider.CreateProtector("MediPOS.TenantExport.v2", key.TenantId.ToString("D"), key.BranchId.ToString("D"),
            key.ActorId.ToString("D"), key.RequestId.ToString("D"), expiresAt.UtcTicks.ToString(CultureInfo.InvariantCulture));

    public byte[] Protect(TenantExportKey key, DateTimeOffset expiresAt, byte[] content) =>
        Scope(key, expiresAt).Protect(content);

    public byte[] Unprotect(TenantExportKey key, DateTimeOffset expiresAt, byte[] content) =>
        Scope(key, expiresAt).Unprotect(content);
}
