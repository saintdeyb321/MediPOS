using System.Net;
using MediPOS.Domain.Modules.IdentityAccess;
using static MediPOS.UnitTests.Api.TenantApiHttpTests;

namespace MediPOS.UnitTests.Api;

[Collection("Observability")]
public sealed class EmployeeInvitationHttpTests
{
    [Theory]
    [InlineData("create", HttpStatusCode.MethodNotAllowed)]
    [InlineData("approve", HttpStatusCode.NotFound)]
    [InlineData("accept", HttpStatusCode.NotFound)]
    public async Task HistoricalInvitationMutationsAreRetired(string operation, HttpStatusCode expected)
    {
        var state = SeedBranch(); await using var host = await Host(state);
        await PlatformLicenseHttpTests.Login(host);
        var root = $"/api/tenants/{state.TenantId:D}/employee-invitations";
        var path = operation switch
        {
            "accept" => "/api/employee-invitations/accept",
            "approve" => $"{root}/{Guid.NewGuid():D}/approve",
            _ => root,
        };
        object input = operation == "accept" ? new { ticket = "invalid-not-a-protected-ticket" } : new { role = "cashier", clientRequestId = Guid.NewGuid() };
        using var response = await Send(host, "POST", path, input, await host.Csrf());
        Assert.Equal(expected, response.StatusCode);
        Assert.Empty(state.Employees); Assert.Empty(state.Audits);
    }

    [Theory]
    [InlineData(TenantRole.Cashier)]
    [InlineData(TenantRole.Pharmacist)]
    public async Task WorkerCannotGrantArbitraryMembership(TenantRole role)
    {
        var state = SeedBranch();
        state.Member = Membership.Create(state.TenantId, state.User.Id, role, DateTimeOffset.UtcNow);
        await using var host = await Host(state); await PlatformLicenseHttpTests.Login(host);
        using var response = await Send(host, "POST", $"/api/tenants/{state.TenantId:D}/employees", new { role = "owner", userId = Guid.NewGuid() }, await host.Csrf());
        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode); Assert.Empty(state.Employees); Assert.Empty(state.Audits);
    }
}
