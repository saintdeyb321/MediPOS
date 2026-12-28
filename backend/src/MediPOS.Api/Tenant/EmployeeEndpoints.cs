using System.Text.Json.Serialization;
using MediPOS.Api.Errors;
using MediPOS.Application.Modules.IdentityAccess;
using MediPOS.Application.Modules.IdentityAccess.CreateMembership;
using MediPOS.Application.Modules.IdentityAccess.DeactivateMembership;
using MediPOS.Application.Modules.IdentityAccess.Directory;
using MediPOS.Application.Modules.IdentityAccess.ReplaceWorkSchedule;
using MediPOS.Application.Modules.IdentityAccess.SetMembershipBranches;
using MediPOS.Domain.Modules.IdentityAccess;

namespace MediPOS.Api.Tenant;

public static partial class TenantEndpoints
{
    private static void MapEmployees(RouteGroupBuilder tenants)
    {
        tenants.MapGet("/employees", async (HttpContext c, EmployeeDirectoryQueries queries) => TenantHttp.Response(await queries.HandleAsync(TenantHttp.Tenant(c), TenantHttp.Offset(c), TenantHttp.Limit(c), c.RequestAborted,
            TenantHttp.OptionalId(c, "membershipId"))))
            .Produces<IReadOnlyList<EmployeeSummary>>().WithName("tenant.employees.list").WithQuery<EmployeeLookup>();
        tenants.MapGet("/personnel", async (HttpContext c, PersonnelDirectoryQueries queries) => TenantHttp.Response(await queries.HandleAsync(TenantHttp.Tenant(c),
            TenantHttp.Actor(c), TenantHttp.Query(c, "q") ?? "", TenantHttp.Offset(c), TenantHttp.Limit(c),
            c.RequestServices.GetService<MediPOS.Api.Authentication.GoogleAuthenticationSettings>()?.PreauthorizedEmployeeInvitations == true, c.RequestAborted)))
            .Produces<PersonnelPage>().WithName("tenant.personnel.list").WithQuery<PersonnelFilter>();
        tenants.MapPost("/employees", async Task<IResult> (HttpContext c, MediPOS.Application.Modules.IdentityAccess.OperationalAccess.ITenantOperationAuthorizer authorization) =>
        {
            await TenantHttp.Read<EmployeeRequest>(c);
            await authorization.RequireAsync(TenantHttp.Tenant(c), null, TenantHttp.Actor(c), MediPOS.Application.Modules.IdentityAccess.OperationalAccess.TenantOperation.Administration, c.RequestAborted);
            throw new MediPOS.Application.Errors.ApplicationErrorException(MediPOS.Application.Modules.IdentityAccess.Invitations.InvitationErrors.Required);
        }).Accepts<EmployeeRequest>("application/json").Produces<MembershipDetails>(201).WithName("tenant.employees.create");
        tenants.MapPost("/employees/{membershipId}/deactivate", async (HttpContext c, DeactivateMembershipHandler handler) =>
        {
            await TenantHttp.Read<EmptyRequest>(c);
            return TenantHttp.Response(await handler.HandleAsync(new(TenantHttp.Tenant(c), TenantHttp.Id(c, "membershipId"), TenantHttp.Actor(c)), c.RequestAborted));
        }).Accepts<EmptyRequest>("application/json").Produces<MembershipDetails>().WithName("tenant.employees.deactivate");
        tenants.MapPost("/employees/{membershipId}/archive", async (HttpContext c, UpdateWorker handler) =>
        {
            await TenantHttp.Read<EmptyRequest>(c);
            await handler.ArchiveAsync(TenantHttp.Tenant(c), TenantHttp.Id(c, "membershipId"), TenantHttp.Actor(c), c.RequestAborted);
            return Results.NoContent();
        }).Accepts<EmptyRequest>("application/json").Produces(204).WithName("tenant.employees.archive");
        tenants.MapPut("/employees/{membershipId}/branches", async (HttpContext c, SetMembershipBranchesHandler handler) =>
        {
            var input = await TenantHttp.Read<EmployeeBranchesRequest>(c);
            await handler.HandleAsync(new(TenantHttp.Tenant(c), TenantHttp.Id(c, "membershipId"), input.BranchIds, TenantHttp.Actor(c)), c.RequestAborted);
            return Results.NoContent();
        }).Accepts<EmployeeBranchesRequest>("application/json").Produces(204).WithName("tenant.employees.branches");
        tenants.MapPut("/employees/{membershipId}/worker", async (HttpContext c, UpdateWorker handler) =>
        {
            var input = await TenantHttp.Read<WorkerRequest>(c);
            await handler.HandleAsync(new(TenantHttp.Tenant(c), TenantHttp.Id(c, "membershipId"), TenantHttp.Actor(c),
                input.GivenNames, input.FamilyNames, input.Role, input.Reactivate), c.RequestAborted);
            return Results.NoContent();
        }).Accepts<WorkerRequest>("application/json").Produces(204).WithName("tenant.employees.worker");
        tenants.MapPut("/employees/{membershipId}/schedule", async (HttpContext c, ReplaceWorkScheduleHandler handler) =>
        {
            var input = await TenantHttp.Read<EmployeeScheduleRequest>(c);
            await handler.HandleAsync(new(TenantHttp.Tenant(c), TenantHttp.Id(c, "membershipId"), input.Windows, TenantHttp.Actor(c)), c.RequestAborted);
            return Results.NoContent();
        }).Accepts<EmployeeScheduleRequest>("application/json").Produces(204).WithName("tenant.employees.schedule");
        tenants.MapPut("/employees/{membershipId}/branch-schedules", async (HttpContext c, ReplaceWorkScheduleHandler handler) =>
        {
            var input = await TenantHttp.Read<EmployeeBranchScheduleRequest>(c);
            if (input.BranchIds is null || input.Windows is null) throw new HttpBoundaryException(400, "api.invalid_json");
            await handler.HandleAsync(new(TenantHttp.Tenant(c), TenantHttp.Id(c, "membershipId"), input.Windows,
                TenantHttp.Actor(c), input.BranchIds), c.RequestAborted);
            return Results.NoContent();
        }).Accepts<EmployeeBranchScheduleRequest>("application/json").Produces(204).WithName("tenant.employees.branch_schedules");
    }
    public sealed class EmployeeLookup : TenantOpenApi.Page { public Guid? MembershipId { get; init; } }
    public sealed class PersonnelFilter : TenantOpenApi.Page { public string? Q { get; init; } }
    public sealed record EmployeeRequest([property: JsonRequired] Guid UserId, [property: JsonRequired] TenantRole Role);
    public sealed record EmployeeBranchesRequest([property: JsonRequired] IReadOnlyList<Guid> BranchIds);
    public sealed record EmployeeScheduleRequest([property: JsonRequired] IReadOnlyList<WorkWindow> Windows);
    public sealed record EmployeeBranchScheduleRequest([property: JsonRequired] IReadOnlyList<Guid> BranchIds,
        [property: JsonRequired] IReadOnlyList<WorkWindow> Windows);
    public sealed record WorkerRequest([property: JsonRequired] string GivenNames, [property: JsonRequired] string FamilyNames,
        [property: JsonRequired] TenantRole Role, [property: JsonRequired] bool Reactivate);
}
