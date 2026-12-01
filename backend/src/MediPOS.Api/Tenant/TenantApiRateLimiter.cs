using System.Threading.RateLimiting;

namespace MediPOS.Api.Tenant;

// Native idle-partition reclamation; only authenticated server UUIDs allocate user budgets.
public sealed class TenantApiRateLimiter : IDisposable
{
    private readonly PartitionedRateLimiter<(Guid User, bool Read, bool Heavy, bool Sync, bool ExportPart)> _limiter = PartitionedRateLimiter.CreateChained(
        PartitionedRateLimiter.Create<(Guid User, bool Read, bool Heavy, bool Sync, bool ExportPart), (Guid User, bool Read, bool Heavy, bool Sync, bool ExportPart)>(key => RateLimitPartition.GetFixedWindowLimiter(key,
            value => new() { PermitLimit = value.Sync ? 30 : value.ExportPart ? 8 : value.Heavy ? 2 : value.Read ? 1200 : 240, Window = TimeSpan.FromMinutes(1), QueueLimit = 0 })),
        PartitionedRateLimiter.Create<(Guid User, bool Read, bool Heavy, bool Sync, bool ExportPart), Guid>(key => RateLimitPartition.GetConcurrencyLimiter(key.User,
            _ => new() { PermitLimit = 4, QueueLimit = 0 })),
        PartitionedRateLimiter.Create<(Guid User, bool Read, bool Heavy, bool Sync, bool ExportPart), bool>(key => RateLimitPartition.GetConcurrencyLimiter(key.Heavy || key.Sync,
            heavy => new() { PermitLimit = heavy ? 2 : 64, QueueLimit = 0 })),
        PartitionedRateLimiter.Create<(Guid User, bool Read, bool Heavy, bool Sync, bool ExportPart), int>(_ => RateLimitPartition.GetConcurrencyLimiter(0,
            _ => new() { PermitLimit = 64, QueueLimit = 0 })));
    public RateLimitLease Acquire(Guid user, bool read, bool heavy = false, bool sync = false, bool exportPart = false)
    {
        if (user == Guid.Empty) throw new InvalidOperationException("Tenant admission requires an authenticated server identity.");
        if (exportPart && (!read || !heavy || sync)) throw new InvalidOperationException("Export parts require bounded read admission.");
        return _limiter.AttemptAcquire((user, read, heavy, sync, exportPart));
    }
    public void Dispose() => _limiter.Dispose();
}
