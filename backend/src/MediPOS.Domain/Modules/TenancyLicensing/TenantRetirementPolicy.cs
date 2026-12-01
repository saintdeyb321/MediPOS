namespace MediPOS.Domain.Modules.TenancyLicensing;

public enum TenantRetirementStage { Requested, Frozen, Drained, Revoked, RetentionReview }

public sealed record TenantRetirementEvidence(long FenceGeneration, long DrainedGeneration, long RevokedGeneration,
    bool WritersFenced, bool InFlightAndQueuesEmpty, bool TenantAccessRevoked, bool ExportDispositionRecorded,
    bool RetentionPolicyApproved, DateTimeOffset? RetainUntil, bool LegalHoldInventoryVerified, bool HasLegalHold,
    bool IndependentApproval, bool ExternalTombstoneCommitted);

public static class TenantRetirementPolicy
{
    public static bool CanAdvance(TenantRetirementStage current, TenantRetirementStage next, TenantRetirementEvidence evidence) =>
        (current, next) switch
        {
            (TenantRetirementStage.Requested, TenantRetirementStage.Frozen) => IsFrozen(evidence),
            (TenantRetirementStage.Frozen, TenantRetirementStage.Drained) => IsDrained(evidence),
            (TenantRetirementStage.Drained, TenantRetirementStage.Revoked) => IsRevoked(evidence) && evidence.ExportDispositionRecorded,
            (TenantRetirementStage.Revoked, TenantRetirementStage.RetentionReview) => IsRevoked(evidence) &&
                evidence.ExportDispositionRecorded && evidence.RetentionPolicyApproved && evidence.RetainUntil?.Offset == TimeSpan.Zero &&
                evidence.LegalHoldInventoryVerified && evidence.ExternalTombstoneCommitted,
            _ => false,
        };

    public static bool CanConsiderRemoval(TenantRetirementStage stage, TenantRetirementEvidence evidence, DateTimeOffset now) =>
        stage == TenantRetirementStage.RetentionReview &&
        CanAdvance(TenantRetirementStage.Revoked, TenantRetirementStage.RetentionReview, evidence) &&
        !evidence.HasLegalHold && evidence.IndependentApproval && now >= evidence.RetainUntil;

    // An isolated restore must reconcile against the independent retirement registry before reopening traffic.
    public static bool CanReopenFromRestore(bool registryReconciled, bool tombstonePresent) =>
        registryReconciled && !tombstonePresent;

    private static bool IsFrozen(TenantRetirementEvidence evidence) => evidence.WritersFenced && evidence.FenceGeneration > 0;

    private static bool IsDrained(TenantRetirementEvidence evidence) => IsFrozen(evidence) && evidence.InFlightAndQueuesEmpty &&
        evidence.DrainedGeneration == evidence.FenceGeneration;

    private static bool IsRevoked(TenantRetirementEvidence evidence) => IsDrained(evidence) && evidence.TenantAccessRevoked &&
        evidence.RevokedGeneration == evidence.FenceGeneration;
}
