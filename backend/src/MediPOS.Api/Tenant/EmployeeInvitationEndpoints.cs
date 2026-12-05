using System.Text.Json.Serialization;
using MediPOS.Application.Modules.IdentityAccess.Invitations;

namespace MediPOS.Api.Tenant;

public static partial class TenantEndpoints
{
    private static void MapEmployeeInvitationHistory(RouteGroupBuilder tenants)
    {
        tenants.MapGet("/employee-invitations/{invitationId}", async (HttpContext c, EmployeeInvitationHandler handler) =>
            TenantHttp.Response(await handler.ReadAsync(TenantHttp.Tenant(c), TenantHttp.Id(c, "invitationId"), c.RequestAborted)))
            .Produces<EmployeeInvitationDetails>().WithName("tenant.employee_invitations.read");
        tenants.MapGet("/employee-invitations", async (HttpContext c, EmployeeInvitationHandler handler) =>
            TenantHttp.Response(await handler.ListAsync(TenantHttp.Tenant(c), TenantHttp.OptionalId(c, "clientRequestId"), TenantHttp.Offset(c), TenantHttp.Limit(c), c.RequestAborted)))
            .Produces<IReadOnlyList<EmployeeInvitationDetails>>().WithName("tenant.employee_invitations.list").WithQuery<EmployeeInvitationQuery>();
        tenants.MapPost("/employee-invitations/{invitationId}/revoke", async (HttpContext c, EmployeeInvitationHandler handler) =>
        {
            var input = await TenantHttp.Read<RevokeInvitationRequest>(c);
            return TenantHttp.Response(await handler.RevokeAsync(TenantHttp.Tenant(c), TenantHttp.Id(c, "invitationId"), input.ExpectedVersion, input.Reason, c.RequestAborted));
        }).Accepts<RevokeInvitationRequest>("application/json").Produces<EmployeeInvitationDetails>().WithName("tenant.employee_invitations.revoke");
    }
    public sealed class EmployeeInvitationQuery : TenantOpenApi.Page { public Guid? ClientRequestId { get; init; } }
    public sealed record RevokeInvitationRequest([property: JsonRequired] uint ExpectedVersion, [property: JsonRequired] string Reason);
}
