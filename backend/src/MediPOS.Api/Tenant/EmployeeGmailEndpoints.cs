using System.Text.Json.Serialization;
using MediPOS.Application.Modules.IdentityAccess.Invitations;
using MediPOS.Application.Modules.IdentityAccess.ReplaceWorkSchedule;
using MediPOS.Domain.Modules.IdentityAccess;

namespace MediPOS.Api.Tenant;

public static partial class TenantEndpoints
{
    private static void MapGmailDesignations(RouteGroupBuilder tenants)
    {
        const string path = "/employee-gmail-designations";
        tenants.MapGet(path, async (HttpContext c, GmailDesignation handler) =>
            TenantHttp.Response(await handler.ListAsync(TenantHttp.Tenant(c), TenantHttp.Actor(c), TenantHttp.OptionalId(c, "intentionId"), TenantHttp.OptionalId(c, "designationId"),
                TenantHttp.Offset(c), TenantHttp.Limit(c), c.RequestAborted)))
            .Produces<IReadOnlyList<GmailDesignationDetails>>().WithName("tenant.gmail_designations.list").WithQuery<GmailDesignationQuery>();
        tenants.MapPost(path, async (HttpContext c, GmailDesignation handler) =>
        {
            var input = await TenantHttp.Read<CreateGmailDesignationRequest>(c);
            return TenantHttp.Response(await handler.IssueAsync(TenantHttp.Tenant(c), TenantHttp.Actor(c),
                new(input.IntentionId, input.Email, input.Role, input.Branches, input.Windows), c.RequestAborted));
        }).Accepts<CreateGmailDesignationRequest>("application/json").Produces<GmailDesignationDetails>().WithName("tenant.gmail_designations.issue");
        tenants.MapPost(path + "/{designationId}/revoke", async (HttpContext c, GmailDesignation handler) =>
            TenantHttp.Response(await handler.RevokeAsync(TenantHttp.Tenant(c), TenantHttp.Actor(c), TenantHttp.Id(c, "designationId"), c.RequestAborted)))
            .Produces<GmailDesignationDetails>().WithName("tenant.gmail_designations.revoke");
    }

    public sealed class GmailDesignationQuery : TenantOpenApi.Page { public Guid? IntentionId { get; init; } public Guid? DesignationId { get; init; } }

    public sealed record CreateGmailDesignationRequest([property: JsonRequired] Guid IntentionId, [property: JsonRequired] string Email,
        [property: JsonRequired] TenantRole Role, [property: JsonRequired] Guid[] Branches, [property: JsonRequired] WorkWindow[] Windows);
}
