using MediPOS.Application.Modules.IdentityAccess;
using MediPOS.Application.Modules.IdentityAccess.Authentication;
using MediPOS.Application.Modules.IdentityAccess.Invitations;
using MediPOS.Domain.Modules.IdentityAccess;
using MediPOS.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace MediPOS.Infrastructure.Modules.IdentityAccess.Persistence;

internal sealed class GoogleAdmissionStore(MediPosDbContext context, IIdentityAccessStore identities,
    InitialOwnerInvitationStore owners, GmailDesignationStore employees) : IGoogleAdmissionStore
{
    public Task<User?> FindSubjectAsync(string subject, CancellationToken token) =>
        context.Users.AsNoTracking().SingleOrDefaultAsync(row => row.GoogleSubject == subject, token);

    public async Task<bool> HasActiveAccessAsync(Guid userId, CancellationToken token)
    {
        await using var transaction = await context.Database.BeginTransactionAsync(token).ConfigureAwait(false);
        await context.Database.ExecuteSqlRawAsync("SET TRANSACTION READ ONLY", token).ConfigureAwait(false);
        await context.Database.ExecuteSqlInterpolatedAsync($"SELECT set_config('medipos.discovery_user_id', {userId.ToString("D")}, true)", token).ConfigureAwait(false);
        return await context.Memberships.IgnoreQueryFilters().AnyAsync(row => row.UserId == userId && row.IsActive &&
            context.Users.Any(user => user.Id == userId && user.GoogleEmailVerified), token).ConfigureAwait(false);
    }

    public async Task<GoogleClaimTargets> DiscoverAsync(User candidate, bool employeeDesignations, DateTimeOffset now, CancellationToken token)
    {
        if (!candidate.GoogleEmailVerified || GoogleEmailAddress.Normalize(candidate.Email) is not { } email)
            return new([], []);
        await using var transaction = await context.Database.BeginTransactionAsync(token).ConfigureAwait(false);
        // The existing RLS predicates require an identity row. This probe cannot commit it.
        // A later claim binds the profile inside its own tenant license transaction.
        var row = await identities.UpsertGoogleUserAsync(candidate, token).ConfigureAwait(false);
        var ownerTenants = await owners.PendingInRegistrationAsync(row.Id, row.GoogleSubject, email, token).ConfigureAwait(false);
        var employeeTenants = employeeDesignations && GmailDesignation.Normalize(email) is not null
            ? await employees.DiscoverInRegistrationAsync(row.Id, row.GoogleSubject, email, now, token).ConfigureAwait(false) : [];
        await transaction.RollbackAsync(token).ConfigureAwait(false);
        return new(ownerTenants, employeeTenants);
    }
}
