using MediPOS.Domain.Modules.TenancyLicensing;

namespace MediPOS.UnitTests.Modules.TenancyLicensing;

public sealed class TenantRetirementPolicyTests
{
    private static readonly DateTimeOffset Cutoff = DateTimeOffset.UnixEpoch.AddDays(1);
    private static readonly TenantRetirementEvidence Complete = new(4, 4, 4, true, true, true, true, true, Cutoff, true, false, true, true);

    [Fact]
    public void StaleFenceOrOutstandingWorkPreventsLaterTransitions()
    {
        Assert.True(TenantRetirementPolicy.CanAdvance(TenantRetirementStage.Frozen, TenantRetirementStage.Drained, Complete));
        Assert.False(TenantRetirementPolicy.CanAdvance(TenantRetirementStage.Requested, TenantRetirementStage.Drained, Complete));
        Assert.False(TenantRetirementPolicy.CanAdvance(TenantRetirementStage.Frozen, TenantRetirementStage.Drained, Complete with { DrainedGeneration = 3 }));
        Assert.False(TenantRetirementPolicy.CanAdvance(TenantRetirementStage.Drained, TenantRetirementStage.Revoked, Complete with { InFlightAndQueuesEmpty = false }));
        Assert.False(TenantRetirementPolicy.CanAdvance(TenantRetirementStage.Drained, TenantRetirementStage.Revoked, Complete with { ExportDispositionRecorded = false }));
    }

    [Fact]
    public void RemovalReviewRequiresHoldEvidenceTombstoneApprovalAndAnApprovedExpiredRetention()
    {
        var phase = TenantRetirementStage.RetentionReview;
        Assert.True(TenantRetirementPolicy.CanConsiderRemoval(phase, Complete, Cutoff));
        Assert.False(TenantRetirementPolicy.CanConsiderRemoval(phase, Complete, Cutoff.AddTicks(-1)));
        Assert.False(TenantRetirementPolicy.CanConsiderRemoval(phase, Complete with { HasLegalHold = true }, Cutoff));
        Assert.False(TenantRetirementPolicy.CanConsiderRemoval(phase, Complete with { LegalHoldInventoryVerified = false }, Cutoff));
        Assert.False(TenantRetirementPolicy.CanConsiderRemoval(phase, Complete with { ExternalTombstoneCommitted = false }, Cutoff));
        Assert.False(TenantRetirementPolicy.CanConsiderRemoval(phase, Complete with { IndependentApproval = false }, Cutoff));
        Assert.False(TenantRetirementPolicy.CanConsiderRemoval(phase, Complete with { RetainUntil = null }, Cutoff));
    }

    [Theory]
    [InlineData(false, false, false)]
    [InlineData(false, true, false)]
    [InlineData(true, true, false)]
    [InlineData(true, false, true)]
    public void RestoreCannotReopenARetiredTenantOrAnUnreconciledRestore(bool reconciled, bool tombstone, bool allowed) =>
        Assert.Equal(allowed, TenantRetirementPolicy.CanReopenFromRestore(reconciled, tombstone));
}
