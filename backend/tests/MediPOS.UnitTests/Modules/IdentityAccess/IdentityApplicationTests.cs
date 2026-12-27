using MediPOS.Application.Errors;
using MediPOS.Application.Modules.Branches;
using MediPOS.Application.Modules.IdentityAccess;
using MediPOS.Application.Modules.IdentityAccess.Authentication;
using MediPOS.Application.Modules.IdentityAccess.CreateMembership;
using MediPOS.Application.Modules.IdentityAccess.DeactivateMembership;
using MediPOS.Application.Modules.IdentityAccess.OperationalAccess;
using MediPOS.Application.Modules.IdentityAccess.ReplaceWorkSchedule;
using MediPOS.Application.Modules.IdentityAccess.SetMembershipBranches;
using MediPOS.Application.Modules.IdentityAccess.UpsertGoogleUser;
using MediPOS.Application.Modules.TenancyLicensing;
using MediPOS.Domain.Modules.AuditSupport;
using MediPOS.Domain.Modules.Branches;
using MediPOS.Domain.Modules.IdentityAccess;

namespace MediPOS.UnitTests.Modules.IdentityAccess;

public sealed class IdentityApplicationTests
{
    private static readonly DateTimeOffset Now = new(2026, 10, 6, 14, 0, 0, TimeSpan.Zero);
    private static readonly string[] CreationSteps = ["lock", "user", "duplicate", "owners", "insert", "commit", "dispose"];
    private static readonly string[] LastOwnerRejectionSteps = ["lock", "owners", "dispose"];
    private static readonly string[] OwnerDeactivationSteps = ["lock", "owners", "deactivate", "commit", "dispose"];

    [Fact]
    public async Task GoogleUpsertUsesVerifiedSubjectAndPreservesIdentityWhenEmailChanges()
    {
        var store = new RecordingStore();
        var first = await new UpsertGoogleUserHandler(new VerifiedSource(new("stable-sub", "first@example.test", "First")), store, new Clock())
            .HandleAsync(TestContext.Current.CancellationToken);
        var second = await new UpsertGoogleUserHandler(new VerifiedSource(new("stable-sub", "second@example.test", "Second")), store, new Clock())
            .HandleAsync(TestContext.Current.CancellationToken);
        var other = await new UpsertGoogleUserHandler(new VerifiedSource(new("other-sub", "second@example.test", "Other")), store, new Clock())
            .HandleAsync(TestContext.Current.CancellationToken);
        Assert.Equal(first.Id, second.Id);
        Assert.NotEqual(second.Id, other.Id);
        Assert.Equal("second@example.test", second.Email);
        Assert.Equal("Second", second.DisplayName);
    }

    [Fact]
    public async Task MissingVerifiedIdentityCannotCreateUser()
    {
        var store = new RecordingStore();
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() =>
            new UpsertGoogleUserHandler(new VerifiedSource(null), store, new Clock()).HandleAsync(TestContext.Current.CancellationToken));
        Assert.Empty(store.Users);
    }

    [Fact]
    public async Task MembershipCountsAndInsertAreInsideTenantScope()
    {
        var store = new RecordingStore();
        var provisioning = new RecordingProvisioning(store);
        var result = await new CreateMembershipHandler(store, provisioning, new Clock(), new BusinessRuleAuthorizationStub(), new PlatformAdministrationStub(null)).HandleAsync(
            new(store.TenantId, store.UserId, TenantRole.Owner, Guid.NewGuid()), TestContext.Current.CancellationToken);
        Assert.Equal(CreationSteps, store.Steps);
        Assert.Equal(Now, result.CreatedAt);
        Assert.True(result.IsActive);
    }

    [Fact]
    public async Task DuplicateActiveMembershipIsRejectedAndScopeIsDisposedWithoutCommit()
    {
        var store = new RecordingStore();
        store.Memberships.Add(Membership.Create(store.TenantId, store.UserId, TenantRole.Cashier, Now));
        await Assert.ThrowsAsync<ApplicationErrorException>(() => CreateHandler(store).HandleAsync(
            new(store.TenantId, store.UserId, TenantRole.Owner, Guid.NewGuid()), TestContext.Current.CancellationToken));
        Assert.Single(store.Memberships);
        Assert.DoesNotContain("commit", store.Steps);
        Assert.Empty(store.Audits);
        Assert.Equal("dispose", store.Steps[^1]);
    }

    [Fact]
    public async Task ExactlyTwoOwnersAreAllowedAndThirdIsRejected()
    {
        var store = new RecordingStore();
        var handler = CreateHandler(store);
        await handler.HandleAsync(new(store.TenantId, Guid.NewGuid(), TenantRole.Owner, Guid.NewGuid()), TestContext.Current.CancellationToken);
        await handler.HandleAsync(new(store.TenantId, Guid.NewGuid(), TenantRole.Owner, Guid.NewGuid()), TestContext.Current.CancellationToken);
        await Assert.ThrowsAsync<ApplicationErrorException>(() => handler.HandleAsync(
            new(store.TenantId, Guid.NewGuid(), TenantRole.Owner, Guid.NewGuid()), TestContext.Current.CancellationToken));
        Assert.Equal(2, store.Memberships.Count);
        Assert.Equal(2, store.Audits.Count);
        await handler.HandleAsync(new(store.TenantId, Guid.NewGuid(), TenantRole.Pharmacist, Guid.NewGuid()), TestContext.Current.CancellationToken);
        Assert.Equal(3, store.Memberships.Count);
    }

    [Fact]
    public async Task InactiveOwnerDoesNotConsumeOwnerSlotOrBlockNewMembership()
    {
        var store = new RecordingStore();
        var inactive = Membership.Create(store.TenantId, store.UserId, TenantRole.Owner, Now);
        inactive.Deactivate(Now);
        store.Memberships.Add(inactive);
        store.Memberships.Add(Membership.Create(store.TenantId, Guid.NewGuid(), TenantRole.Owner, Now));
        var result = await CreateHandler(store).HandleAsync(new(store.TenantId, store.UserId, TenantRole.Owner, Guid.NewGuid()), TestContext.Current.CancellationToken);
        Assert.NotEqual(inactive.Id, result.Id);
        Assert.False(inactive.IsActive);
        Assert.Equal(2, store.Memberships.Count(value => value.Role == TenantRole.Owner && value.IsActive));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task MissingTenantOrUserCannotCreateMembership(bool missingTenant)
    {
        var store = new RecordingStore { UserExists = missingTenant };
        var provisioning = new RecordingProvisioning(store) { Missing = missingTenant };
        await Assert.ThrowsAsync<ApplicationErrorException>(() => new CreateMembershipHandler(store, provisioning, new Clock(), new BusinessRuleAuthorizationStub(), new PlatformAdministrationStub(null)).HandleAsync(
            new(store.TenantId, store.UserId, TenantRole.Owner, Guid.NewGuid()), TestContext.Current.CancellationToken));
        Assert.Empty(store.Memberships);
        Assert.DoesNotContain("commit", store.Steps);
    }

    [Fact]
    public async Task BranchReplacementValidatesEntireSelectionBeforeWriting()
    {
        var store = WithMembership();
        var branches = new BranchLookup();
        var branch = Branch.Create(store.TenantId, Guid.NewGuid(), store.TenantId, "Centro", Now);
        branches.Values.Add(branch);
        store.Assignments.Add(MembershipBranch.Create(store.TenantId, store.Memberships[0].Id, store.TenantId, branch.Id, store.TenantId));
        var handler = new SetMembershipBranchesHandler(store, branches, new RecordingProvisioning(store), new Clock(), new BusinessRuleAuthorizationStub());
        await Assert.ThrowsAsync<ApplicationErrorException>(() => handler.HandleAsync(
            new(store.TenantId, store.Memberships[0].Id, [branch.Id, Guid.NewGuid()], Guid.NewGuid()), TestContext.Current.CancellationToken));
        Assert.Single(store.Assignments);
        Assert.DoesNotContain("replace_branches", store.Steps);
        Assert.DoesNotContain("commit", store.Steps);
    }

    [Fact]
    public async Task BranchReplacementAllowsMultipleBranchesAndEmptySelectionAtomically()
    {
        var store = WithMembership();
        var branches = new BranchLookup();
        branches.Values.Add(Branch.Create(store.TenantId, Guid.NewGuid(), store.TenantId, "Centro", Now));
        branches.Values.Add(Branch.Create(store.TenantId, Guid.NewGuid(), store.TenantId, "Norte", Now));
        var handler = new SetMembershipBranchesHandler(store, branches, new RecordingProvisioning(store), new Clock(), new BusinessRuleAuthorizationStub());
        await handler.HandleAsync(new(store.TenantId, store.Memberships[0].Id, branches.Values.Select(value => value.Id).ToArray(), Guid.NewGuid()),
            TestContext.Current.CancellationToken);
        Assert.Equal(2, store.Assignments.Count);
        Assert.Contains("commit", store.Steps);
        await handler.HandleAsync(new(store.TenantId, store.Memberships[0].Id, [], Guid.NewGuid()), TestContext.Current.CancellationToken);
        Assert.Empty(store.Assignments);
    }

    [Fact]
    public async Task DuplicateBranchesAndSchedulesAreRejectedBeforeMutation()
    {
        var store = WithMembership();
        var membershipId = store.Memberships[0].Id;
        var branchId = Guid.NewGuid();
        await Assert.ThrowsAsync<ApplicationErrorException>(() =>
            new SetMembershipBranchesHandler(store, new BranchLookup(), new RecordingProvisioning(store), new Clock(), new BusinessRuleAuthorizationStub()).HandleAsync(
                new(store.TenantId, membershipId, [branchId, branchId], Guid.NewGuid()), TestContext.Current.CancellationToken));
        var window = new WorkWindow(DayOfWeek.Tuesday, new(9, 0), new(18, 0));
        await Assert.ThrowsAsync<ApplicationErrorException>(() =>
            new ReplaceWorkScheduleHandler(store, new RecordingProvisioning(store), new Clock(), new BusinessRuleAuthorizationStub()).HandleAsync(
                new(store.TenantId, membershipId, [window, window], Guid.NewGuid()), TestContext.Current.CancellationToken));
        Assert.Empty(store.Steps);
    }

    [Fact]
    public async Task InvalidScheduleLeavesExistingScheduleIntact()
    {
        var store = WithMembership();
        var membership = store.Memberships[0];
        store.Schedule.Add(WorkSchedule.Create(store.TenantId, membership.Id, store.TenantId, DayOfWeek.Tuesday, new(9, 0), new(18, 0)));
        await Assert.ThrowsAsync<ApplicationErrorException>(() => new ReplaceWorkScheduleHandler(store, new RecordingProvisioning(store), new Clock(), new BusinessRuleAuthorizationStub())
            .HandleAsync(new(store.TenantId, membership.Id,
                [new(DayOfWeek.Monday, new(9, 0), new(18, 0)), new(DayOfWeek.Tuesday, new(18, 0), new(9, 0))], Guid.NewGuid()), TestContext.Current.CancellationToken));
        Assert.Single(store.Schedule);
        Assert.DoesNotContain("replace_schedule", store.Steps);
    }

    [Fact]
    public async Task ScheduleReplacementAllowsMultipleDailyWindowsAndClearing()
    {
        var store = WithMembership();
        var handler = new ReplaceWorkScheduleHandler(store, new RecordingProvisioning(store), new Clock(), new BusinessRuleAuthorizationStub());
        await handler.HandleAsync(new(store.TenantId, store.Memberships[0].Id,
            [new(DayOfWeek.Tuesday, new(9, 0), new(12, 0)), new(DayOfWeek.Tuesday, new(14, 0), new(18, 0)),
             new(DayOfWeek.Wednesday, new(9, 0), new(18, 0))], Guid.NewGuid()), TestContext.Current.CancellationToken);
        Assert.Equal(3, store.Schedule.Count);
        Assert.Contains("commit", store.Steps);
        await handler.HandleAsync(new(store.TenantId, store.Memberships[0].Id, [], Guid.NewGuid()), TestContext.Current.CancellationToken);
        Assert.Empty(store.Schedule);
    }

    [Theory]
    [InlineData(DayOfWeek.Monday, 8, 14, DayOfWeek.Monday, 12, 20, false)]
    [InlineData(DayOfWeek.Monday, 8, 14, DayOfWeek.Monday, 14, 20, true)]
    [InlineData(DayOfWeek.Monday, 22, 6, DayOfWeek.Tuesday, 4, 8, false)]
    [InlineData(DayOfWeek.Sunday, 22, 6, DayOfWeek.Monday, 4, 8, false)]
    [InlineData(DayOfWeek.Saturday, 22, 6, DayOfWeek.Sunday, 6, 8, true)]
    public async Task WeeklyReplacementChecksHalfOpenWindows(DayOfWeek firstDay, int firstStart, int firstEnd,
        DayOfWeek nextDay, int nextStart, int nextEnd, bool allowed)
    {
        var store = WithMembership();
        var handler = new ReplaceWorkScheduleHandler(store, new RecordingProvisioning(store), new Clock(), new BusinessRuleAuthorizationStub());
        var command = new ReplaceWorkScheduleCommand(store.TenantId, store.Memberships[0].Id,
            [new(firstDay, new(firstStart, 0), new(firstEnd, 0), firstStart > firstEnd),
             new(nextDay, new(nextStart, 0), new(nextEnd, 0), nextStart > nextEnd)], Guid.NewGuid());
        if (allowed)
        {
            await handler.HandleAsync(command, TestContext.Current.CancellationToken);
            Assert.Equal(2, store.Schedule.Count);
        }
        else
        {
            await Assert.ThrowsAsync<ApplicationErrorException>(() => handler.HandleAsync(command, TestContext.Current.CancellationToken));
            Assert.DoesNotContain("replace_schedule", store.Steps);
        }
    }

    [Fact]
    public async Task DeactivationPreservesAssignmentsAndScheduleAndRejectsFurtherReplacement()
    {
        var store = WithMembership();
        var membership = store.Memberships[0];
        store.Assignments.Add(MembershipBranch.Create(store.TenantId, membership.Id, store.TenantId, Guid.NewGuid(), store.TenantId));
        store.Schedule.Add(WorkSchedule.Create(store.TenantId, membership.Id, store.TenantId, DayOfWeek.Tuesday, new(9, 0), new(18, 0)));
        var provisioning = new RecordingProvisioning(store);
        var handler = new DeactivateMembershipHandler(store, provisioning, new Clock(), new BusinessRuleAuthorizationStub());
        var result = await handler.HandleAsync(new(store.TenantId, membership.Id, Guid.NewGuid()), TestContext.Current.CancellationToken);
        Assert.False(result.IsActive);
        Assert.Equal(Now, result.DeactivatedAt);
        await handler.HandleAsync(new(store.TenantId, membership.Id, Guid.NewGuid()), TestContext.Current.CancellationToken);
        Assert.Single(store.Memberships);
        Assert.Single(store.Assignments);
        Assert.Single(store.Schedule);
        await Assert.ThrowsAsync<ApplicationErrorException>(() =>
            new SetMembershipBranchesHandler(store, new BranchLookup(), provisioning, new Clock(), new BusinessRuleAuthorizationStub()).HandleAsync(
                new(store.TenantId, membership.Id, [], Guid.NewGuid()), TestContext.Current.CancellationToken));
        await Assert.ThrowsAsync<ApplicationErrorException>(() =>
            new ReplaceWorkScheduleHandler(store, provisioning, new Clock(), new BusinessRuleAuthorizationStub()).HandleAsync(
                new(store.TenantId, membership.Id, [], Guid.NewGuid()), TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task ForeignTenantMembershipCannotBeDeactivated()
    {
        var store = WithMembership();
        await Assert.ThrowsAsync<ApplicationErrorException>(() =>
            new DeactivateMembershipHandler(store, new RecordingProvisioning(store), new Clock(), new BusinessRuleAuthorizationStub()).HandleAsync(
                new(Guid.NewGuid(), store.Memberships[0].Id, Guid.NewGuid()), TestContext.Current.CancellationToken));
        Assert.True(store.Memberships[0].IsActive);
        Assert.DoesNotContain("commit", store.Steps);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task LastActiveOwnerFailsInsideProvisioningWithoutMutationOrAudit(bool self)
    {
        var store = new RecordingStore();
        var owner = Membership.Create(store.TenantId, store.UserId, TenantRole.Owner, Now);
        var historical = Membership.Create(store.TenantId, Guid.NewGuid(), TenantRole.Owner, Now);
        historical.Deactivate(Now);
        store.Memberships.AddRange([owner, historical]);
        var handler = new DeactivateMembershipHandler(store, new RecordingProvisioning(store), new Clock(), new BusinessRuleAuthorizationStub());
        var error = await Assert.ThrowsAsync<ApplicationErrorException>(() => handler.HandleAsync(
            new(store.TenantId, owner.Id, self ? owner.UserId : Guid.NewGuid()), TestContext.Current.CancellationToken));
        Assert.Equal("membership.last_active_owner", error.Error.Code);
        Assert.Equal(ErrorCategory.Conflict, error.Error.Category);
        Assert.Equal(LastOwnerRejectionSteps, store.Steps);
        Assert.True(owner.IsActive);
        Assert.Null(owner.DeactivatedAt);
        Assert.Empty(store.Audits);
    }

    [Fact]
    public async Task TwoActiveOwnersAllowOneDeactivationAndThenRejectTheRemainingOwner()
    {
        var store = new RecordingStore();
        var first = Membership.Create(store.TenantId, store.UserId, TenantRole.Owner, Now);
        var second = Membership.Create(store.TenantId, Guid.NewGuid(), TenantRole.Owner, Now);
        store.Memberships.AddRange([first, second]);
        var handler = new DeactivateMembershipHandler(store, new RecordingProvisioning(store), new Clock(), new BusinessRuleAuthorizationStub());
        await handler.HandleAsync(new(store.TenantId, first.Id, first.UserId), TestContext.Current.CancellationToken);
        Assert.Equal(OwnerDeactivationSteps, store.Steps);
        Assert.Equal(first.Id, Assert.Single(store.Audits).EntityId);
        var error = await Assert.ThrowsAsync<ApplicationErrorException>(() => handler.HandleAsync(
            new(store.TenantId, second.Id, second.UserId), TestContext.Current.CancellationToken));
        Assert.Equal("membership.last_active_owner", error.Error.Code);
        Assert.True(second.IsActive);
        await handler.HandleAsync(new(store.TenantId, first.Id, second.UserId), TestContext.Current.CancellationToken);
        Assert.Single(store.Audits);
        Assert.Single(store.Memberships, value => value.IsActive);
    }

    [Theory]
    [InlineData(TenantRole.Cashier)]
    [InlineData(TenantRole.Pharmacist)]
    public async Task WorkerDeactivationDoesNotReadOwnerCount(TenantRole role)
    {
        var store = new RecordingStore();
        var worker = Membership.Create(store.TenantId, store.UserId, role, Now);
        store.Memberships.Add(worker);
        await new DeactivateMembershipHandler(store, new RecordingProvisioning(store), new Clock(), new BusinessRuleAuthorizationStub()).HandleAsync(
            new(store.TenantId, worker.Id, Guid.NewGuid()), TestContext.Current.CancellationToken);
        Assert.False(worker.IsActive);
        Assert.DoesNotContain("owners", store.Steps);
        Assert.Single(store.Audits);
    }

    [Theory]
    [InlineData("access.membership_inactive")]
    [InlineData("access.license_denied")]
    public async Task DeactivationReauthorizesAfterWaitingBeforeReadingOwnersOrMutating(string code)
    {
        var store = new RecordingStore();
        var owner = Membership.Create(store.TenantId, store.UserId, TenantRole.Owner, Now);
        store.Memberships.Add(owner);
        var handler = new DeactivateMembershipHandler(store, new RecordingProvisioning(store), new Clock(), new RevokedAuthorization(code));
        var error = await Assert.ThrowsAsync<ApplicationErrorException>(() => handler.HandleAsync(
            new(store.TenantId, owner.Id, owner.UserId), TestContext.Current.CancellationToken));
        Assert.Equal(code, error.Error.Code);
        Assert.Equal("lock", store.Steps[0]);
        Assert.Equal("dispose", store.Steps[^1]);
        Assert.DoesNotContain("owners", store.Steps);
        Assert.DoesNotContain("commit", store.Steps);
        Assert.True(owner.IsActive);
        Assert.Empty(store.Audits);
    }

    [Fact]
    public async Task SensitiveMembershipChangesCarryMinimalAuditsAndRepeatedDeactivationDoesNotDuplicate()
    {
        var store = new RecordingStore();
        var actor = Guid.NewGuid();
        var provisioning = new RecordingProvisioning(store);
        var membership = await new CreateMembershipHandler(store, provisioning, new Clock(), new BusinessRuleAuthorizationStub(), new PlatformAdministrationStub(null)).HandleAsync(
            new(store.TenantId, store.UserId, TenantRole.Pharmacist, actor), TestContext.Current.CancellationToken);
        var branches = new BranchLookup();
        var branch = Branch.Create(store.TenantId, Guid.NewGuid(), store.TenantId, "Centro", Now);
        branches.Values.Add(branch);
        await new SetMembershipBranchesHandler(store, branches, provisioning, new Clock(), new BusinessRuleAuthorizationStub()).HandleAsync(
            new(store.TenantId, membership.Id, [branch.Id], actor), TestContext.Current.CancellationToken);
        await new ReplaceWorkScheduleHandler(store, provisioning, new Clock(), new BusinessRuleAuthorizationStub()).HandleAsync(
            new(store.TenantId, membership.Id, [new(DayOfWeek.Tuesday, new(9, 0), new(18, 0))], actor), TestContext.Current.CancellationToken);
        var deactivate = new DeactivateMembershipHandler(store, provisioning, new Clock(), new BusinessRuleAuthorizationStub());
        await deactivate.HandleAsync(new(store.TenantId, membership.Id, actor), TestContext.Current.CancellationToken);
        await deactivate.HandleAsync(new(store.TenantId, membership.Id, actor), TestContext.Current.CancellationToken);
        Assert.Equal(4, store.Audits.Count);
        Assert.Equal(AuditAction.MembershipCreated, store.Audits[0].Action);
        Assert.Equal(AuditAction.MembershipBranchesReplaced, store.Audits[1].Action);
        Assert.Equal(AuditAction.MembershipScheduleReplaced, store.Audits[2].Action);
        Assert.Equal(AuditAction.MembershipDeactivated, store.Audits[3].Action);
        Assert.All(store.Audits, audit =>
        {
            Assert.Equal(actor, audit.ActorId);
            Assert.Equal(membership.Id, audit.EntityId);
            Assert.Equal(Now, audit.OccurredAt);
        });
        Assert.Contains(branch.Id.ToString("D"), store.Audits[1].AfterJson, StringComparison.Ordinal);
        Assert.Contains("tue", store.Audits[2].AfterJson, StringComparison.Ordinal);
        Assert.Contains("false", store.Audits[3].AfterJson, StringComparison.Ordinal);
        Assert.Single(store.Assignments);
        Assert.Single(store.Schedule);
    }

    [Fact]
    public async Task MissingActorFailsBeforeProvisioningOrRecordingAudit()
    {
        var store = new RecordingStore();
        var error = await Assert.ThrowsAsync<ApplicationErrorException>(() => CreateHandler(store).HandleAsync(
            new(store.TenantId, store.UserId, TenantRole.Owner, Guid.Empty), TestContext.Current.CancellationToken));
        Assert.Equal("audit.actor_required", error.Error.Code);
        Assert.Empty(store.Steps);
        Assert.Empty(store.Audits);
        Assert.Empty(store.Memberships);
    }

    [Fact]
    public async Task PlatformCanBootstrapOnlyTheFirstOwnerAndDoesNotReopenHistoricalBootstrap()
    {
        var store = new RecordingStore();
        var actor = Guid.NewGuid();
        var handler = new CreateMembershipHandler(store, new RecordingProvisioning(store), new Clock(),
            new BusinessRuleAuthorizationStub(), new PlatformAdministrationStub(actor));
        var result = await handler.HandleAsync(new(store.TenantId, store.UserId, TenantRole.Owner, actor), TestContext.Current.CancellationToken);
        var membership = Assert.Single(store.Memberships);
        Assert.Equal(result.Id, membership.Id);
        Assert.Equal(actor, Assert.Single(store.Audits).ActorId);
        membership.Deactivate(Now);
        var error = await Assert.ThrowsAsync<ApplicationErrorException>(() => handler.HandleAsync(
            new(store.TenantId, Guid.NewGuid(), TenantRole.Owner, actor), TestContext.Current.CancellationToken));
        Assert.Equal("access.bootstrap_denied", error.Error.Code);
        Assert.Single(store.Memberships);
        Assert.Single(store.Audits);
    }

    [Theory]
    [InlineData(TenantRole.Pharmacist)]
    [InlineData(TenantRole.Cashier)]
    public async Task PlatformBootstrapCannotProvisionAnEmployeeInsteadOfTheInitialOwner(TenantRole role)
    {
        var store = new RecordingStore();
        var actor = Guid.NewGuid();
        var handler = new CreateMembershipHandler(store, new RecordingProvisioning(store), new Clock(),
            new BusinessRuleAuthorizationStub(), new PlatformAdministrationStub(actor));
        var error = await Assert.ThrowsAsync<ApplicationErrorException>(() => handler.HandleAsync(
            new(store.TenantId, store.UserId, role, actor), TestContext.Current.CancellationToken));
        Assert.Equal("access.bootstrap_denied", error.Error.Code);
        Assert.Empty(store.Memberships);
        Assert.Empty(store.Audits);
    }

    private static CreateMembershipHandler CreateHandler(RecordingStore store) => new(store, new RecordingProvisioning(store), new Clock(), new BusinessRuleAuthorizationStub(), new PlatformAdministrationStub(null));

    private static RecordingStore WithMembership()
    {
        var store = new RecordingStore();
        store.Memberships.Add(Membership.Create(store.TenantId, store.UserId, TenantRole.Cashier, Now.AddDays(-1)));
        return store;
    }

    private sealed class Clock : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => Now;
    }

    private sealed class RevokedAuthorization(string code) : ITenantOperationAuthorizer
    {
        private readonly BusinessRuleAuthorizationStub _allowed = new();
        private int _reads;
        public Task<AccessContext> RequireAsync(Guid tenantId, Guid? branchId, Guid? actorId, TenantOperation operation, CancellationToken token)
        {
            if (++_reads > 1) throw new ApplicationErrorException(new(code, ErrorCategory.Forbidden, "Revoked while waiting."));
            return _allowed.RequireAsync(tenantId, branchId, actorId, operation, token);
        }
        public Task<AccessContext> IdentifyForBranchLookupAsync(Guid tenantId, Guid? actorId, TenantOperation operation, CancellationToken token) => throw new NotSupportedException();
    }

    private sealed class VerifiedSource(VerifiedGoogleIdentity? identity) : IVerifiedGoogleIdentitySource
    {
        public Task<VerifiedGoogleIdentity?> GetVerifiedIdentityAsync(CancellationToken cancellationToken) => Task.FromResult(identity);
    }

    // Recording ports test application sequencing, not PostgreSQL concurrency or constraints.
    private sealed class RecordingStore : IIdentityAccessStore
    {
        public Task<bool> HasOwnerHistoryAsync(Guid tenantId, CancellationToken token) =>
            Task.FromResult(Memberships.Any(value => value.TenantId == tenantId && value.Role == TenantRole.Owner));
        public Guid TenantId { get; } = Guid.NewGuid();
        public Guid UserId { get; } = Guid.NewGuid();
        public bool UserExists { get; init; } = true;
        public bool InScope { get; set; }
        public List<string> Steps { get; } = [];
        public List<User> Users { get; } = [];
        public List<AuditLog> Audits { get; } = [];
        public List<Membership> Memberships { get; } = [];
        public List<MembershipBranch> Assignments { get; } = [];
        public List<WorkSchedule> Schedule { get; } = [];

        public Task<User> UpsertGoogleUserAsync(User user, CancellationToken cancellationToken)
        {
            var existing = Users.SingleOrDefault(value => value.GoogleSubject == user.GoogleSubject);
            if (existing is null)
            {
                Users.Add(user);
                return Task.FromResult(user);
            }
            existing.UpdateGoogleProfile(user.Email, user.DisplayName);
            return Task.FromResult(existing);
        }
        public Task<bool> UserExistsAsync(Guid userId, CancellationToken cancellationToken)
        {
            Steps.Add("user");
            return Task.FromResult(UserExists);
        }
        public Task<bool> HasActiveMembershipAsync(Guid tenantId, Guid userId, CancellationToken cancellationToken)
        {
            Assert.True(InScope);
            Steps.Add("duplicate");
            return Task.FromResult(Memberships.Any(value => value.TenantId == tenantId && value.UserId == userId && value.IsActive));
        }
        public Task<int> CountActiveOwnersAsync(Guid tenantId, CancellationToken cancellationToken)
        {
            Assert.True(InScope);
            Steps.Add("owners");
            return Task.FromResult(Memberships.Count(value => value.TenantId == tenantId && value.IsActive && value.Role == TenantRole.Owner));
        }
        public Task<Membership?> FindMembershipAsync(Guid tenantId, Guid membershipId, CancellationToken cancellationToken) =>
            Task.FromResult(Memberships.SingleOrDefault(value => value.TenantId == tenantId && value.Id == membershipId));
        public Task<IReadOnlyList<Guid>> FindBranchAssignmentsAsync(Guid tenantId, Guid membershipId, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<Guid>>(Assignments.Where(value => value.TenantId == tenantId && value.MembershipId == membershipId).Select(value => value.BranchId).ToArray());
        public Task<IReadOnlyList<WorkSchedule>> FindWorkScheduleAsync(Guid tenantId, Guid membershipId, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<WorkSchedule>>(Schedule.Where(value => value.TenantId == tenantId && value.MembershipId == membershipId).ToArray());
        public Task AddMembershipAsync(Membership membership, AuditLog audit, CancellationToken cancellationToken)
        {
            Assert.True(InScope);
            Steps.Add("insert");
            Memberships.Add(membership);
            Audits.Add(audit);
            return Task.CompletedTask;
        }
        public Task SaveDeactivationAsync(Membership membership, AuditLog audit, CancellationToken cancellationToken)
        {
            Assert.True(InScope);
            Steps.Add("deactivate");
            Audits.Add(audit);
            return Task.CompletedTask;
        }
        public Task ReplaceBranchesAsync(Guid tenantId, Guid membershipId, IReadOnlyList<MembershipBranch> branches, AuditLog audit, CancellationToken cancellationToken)
        {
            Assert.True(InScope);
            Steps.Add("replace_branches");
            Assignments.Clear();
            Assignments.AddRange(branches);
            Audits.Add(audit);
            return Task.CompletedTask;
        }
        public Task ReplaceScheduleAsync(Guid tenantId, Guid membershipId, IReadOnlyList<WorkSchedule> schedule, AuditLog audit, CancellationToken cancellationToken)
        {
            Assert.True(InScope);
            Steps.Add("replace_schedule");
            Schedule.Clear();
            Schedule.AddRange(schedule);
            Audits.Add(audit);
            return Task.CompletedTask;
        }
    }

    private sealed class RecordingProvisioning(RecordingStore store) : ITenantLicenseProvisioning
    {
        public bool Missing { get; init; }
        public Task<ITenantLicenseProvisioningScope?> BeginAsync(Guid tenantId, CancellationToken cancellationToken)
        {
            store.Steps.Add("lock");
            store.InScope = !Missing;
            return Task.FromResult<ITenantLicenseProvisioningScope?>(Missing ? null : new Scope(store, tenantId));
        }

        private sealed class Scope(RecordingStore store, Guid tenantId) : ITenantLicenseProvisioningScope
        {
            public Guid TenantId => tenantId;
            public int MaxBranches => 3;
            public bool AllowsOperation(DateTimeOffset at) => true;
            public Task CompleteAsync(CancellationToken cancellationToken)
            {
                store.Steps.Add("commit");
                return Task.CompletedTask;
            }
            public ValueTask DisposeAsync()
            {
                store.InScope = false;
                store.Steps.Add("dispose");
                return ValueTask.CompletedTask;
            }
        }
    }

    private sealed class BranchLookup : IBranchesStore
    {
        public List<Branch> Values { get; } = [];
        public Task<Branch?> FindBranchAsync(Guid tenantId, Guid branchId, CancellationToken cancellationToken) =>
            Task.FromResult(Values.SingleOrDefault(value => value.TenantId == tenantId && value.Id == branchId));
        public Task<bool> TenantExistsAsync(Guid tenantId, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<LegalEntity?> FindLegalEntityAsync(Guid tenantId, Guid legalEntityId, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<Branch?> FindMainHubBranchAsync(Guid tenantId, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<int> CountBranchesAsync(Guid tenantId, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task AddLegalEntityAsync(LegalEntity legalEntity, AuditLog audit, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task AddBranchAsync(Branch branch, AuditLog audit, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task ReplaceMainHubAsync(Branch branch, AuditLog audit, CancellationToken cancellationToken) => throw new NotSupportedException();
    }
}
