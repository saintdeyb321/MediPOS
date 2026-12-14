using System.Security.Cryptography;
using MediPOS.Domain.Modules.IdentityAccess;

namespace MediPOS.UnitTests.Modules.IdentityAccess;

public sealed class EmployeeInvitationTests
{
    private static readonly DateTimeOffset Now = new(2026, 10, 17, 0, 0, 0, TimeSpan.Zero);
    private static EmployeeInvitation Invitation() => EmployeeInvitation.Create(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), TenantRole.Cashier, SHA256.HashData("synthetic-invitation-secret"u8), Now);

    [Fact]
    public void OnlyHashIsRetainedAndAcceptanceBindsOneIdentityWithoutGrantingMembership()
    {
        var invitation = Invitation();
        var worker = Guid.NewGuid();
        Assert.Equal(32, invitation.SecretHash.Length);
        Assert.True(invitation.Accept(worker, Now.AddMinutes(1)));
        Assert.False(invitation.Accept(worker, Now.AddMinutes(2)));
        Assert.Throws<InvalidOperationException>(() => invitation.Accept(Guid.NewGuid(), Now.AddMinutes(2)));
        Assert.Equal(worker, invitation.AcceptedUserId);
        Assert.Null(invitation.ResultMembershipId);
        Assert.Equal(Now.AddMinutes(15), invitation.ExpiresAt);
        Assert.Equal(Now.AddMinutes(1), invitation.AcceptedAt);
    }

    [Theory]
    [InlineData(15)]
    [InlineData(16)]
    public void ExpiryIsExclusiveAndCannotBeExtendedByAccepting(int minutes)
    {
        var invitation = Invitation();
        Assert.Throws<InvalidOperationException>(() => invitation.Accept(Guid.NewGuid(), Now.AddMinutes(minutes)));
        Assert.Equal("expired", invitation.EffectiveStatus(Now.AddMinutes(minutes)));
        Assert.Null(invitation.AcceptedUserId);
    }

    [Fact]
    public void ApprovalRequiresAcceptanceAndDoesNotExpireTheCreatedMembership()
    {
        var invitation = Invitation();
        Assert.Throws<InvalidOperationException>(() => invitation.Approve(Guid.NewGuid(), 4, Now));
        invitation.Accept(Guid.NewGuid(), Now.AddMinutes(1));
        var membershipId = Guid.NewGuid();
        invitation.Approve(membershipId, 4, Now.AddMinutes(2));
        Assert.Equal(membershipId, invitation.ResultMembershipId);
        Assert.Equal(4L, invitation.ApprovedFromVersion);
        Assert.Equal("approved", invitation.EffectiveStatus(Now.AddYears(1)));
        Assert.Throws<InvalidOperationException>(() => invitation.Revoke(Guid.NewGuid(), "Must use membership deactivation", Now.AddMinutes(3)));
    }

    [Fact]
    public void AcceptedInvitationCannotBeApprovedAfterExpiryOrRevocation()
    {
        var expired = Invitation(); expired.Accept(Guid.NewGuid(), Now.AddMinutes(1));
        Assert.Throws<InvalidOperationException>(() => expired.Approve(Guid.NewGuid(), 1, Now.AddMinutes(15)));
        var revoked = Invitation(); revoked.Accept(Guid.NewGuid(), Now.AddMinutes(1)); revoked.Revoke(Guid.NewGuid(), "Wrong account", Now.AddMinutes(2));
        Assert.Throws<InvalidOperationException>(() => revoked.Approve(Guid.NewGuid(), 1, Now.AddMinutes(3)));
        Assert.Null(revoked.ResultMembershipId);
    }
}
