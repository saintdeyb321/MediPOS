using MediPOS.Domain.Modules.AuditSupport;
using MediPOS.Domain.Modules.Cash;
using Microsoft.EntityFrameworkCore;

namespace MediPOS.Infrastructure.Persistence;

public sealed partial class MediPosDbContext
{
    private void ValidateCashTransferWrites()
    {
        var writes = ChangeTracker.Entries<CashTransfer>().Where(e => e.State is EntityState.Added or EntityState.Modified or EntityState.Deleted).ToArray();
        var audits = ChangeTracker.Entries<AuditLog>().Where(e => e.State == EntityState.Added && e.Entity.EntityType == AuditEntityType.CashTransfer).Select(e => e.Entity).ToArray();
        if (writes.Length + audits.Length == 0) return;
        if (Database.CurrentTransaction is null || audits.Any(a => !writes.Any(e => e.Entity.Id == a.EntityId && e.Entity.TenantId == a.TenantId)))
            throw new InvalidOperationException("Cash transfer and audit require their own explicit transaction.");
        foreach (var entry in writes)
        {
            var t = entry.Entity;
            t.Validate();
            var added = entry.State == EntityState.Added;
            var received = !added && t.Status == CashTransferStatus.Received;
            var discrepancy = !added && t.Status == CashTransferStatus.InTransit;
            if (entry.State == EntityState.Deleted ||
                added && (t.Status != CashTransferStatus.InTransit || t.DiscrepancyCount.HasValue) ||
                !added && entry.Property(e => e.Status).OriginalValue != CashTransferStatus.InTransit ||
                discrepancy && (entry.Property(e => e.DiscrepancyCount).OriginalValue.HasValue || !t.DiscrepancyCount.HasValue ||
                    entry.Properties.Any(p => p.IsModified && p.Metadata.Name is not (nameof(CashTransfer.DiscrepancyCount) or
                        nameof(CashTransfer.DiscrepancyAt) or nameof(CashTransfer.DiscrepancyActorId) or nameof(CashTransfer.DiscrepancyCashSessionId)))) ||
                received && (entry.Property(e => e.ReceivedAt).OriginalValue.HasValue ||
                    entry.Properties.Any(p => p.IsModified && p.Metadata.Name is not (nameof(CashTransfer.Status) or nameof(CashTransfer.DestinationCashSessionId) or
                        nameof(CashTransfer.ReceivedAt) or nameof(CashTransfer.ReceivedByActorId) or nameof(CashTransfer.SettledAmount)))))
                throw new InvalidOperationException("Cash transfer dispatch and discrepancy history are immutable.");
            var sessionId = added ? t.SourceCashSessionId : received ? t.DestinationCashSessionId : t.DiscrepancyCashSessionId;
            var time = added ? t.DispatchedAt : received ? t.ReceivedAt : t.DiscrepancyAt;
            var actor = added ? t.DispatchedByActorId : received ? t.ReceivedByActorId : t.DiscrepancyActorId;
            var action = added ? AuditAction.CashTransferDispatched : received ? AuditAction.CashTransferReceived : AuditAction.CashTransferDiscrepancyRecorded;
            var session = ChangeTracker.Entries<CashSession>().SingleOrDefault(e => e.Entity.Id == sessionId)?.Entity;
            if (session is null || session.TenantId != t.TenantId || session.BranchId != (added ? t.SourceBranchId : t.DestinationBranchId) ||
                session.Status != CashSessionStatus.Open || time is null || session.OpenedAt > time)
                throw new InvalidOperationException("Transfer requires its tracked open cash session and exact ownership/time.");
            var own = audits.Where(a => a.TenantId == t.TenantId && a.EntityId == t.Id).ToArray();
            if (own.Length != 1 || own[0].Action != action || own[0].ActorId != actor || own[0].OccurredAt != time)
                throw new InvalidOperationException("Every cash transfer transition requires exactly its matching audit actor and UTC time.");
        }
    }
}
