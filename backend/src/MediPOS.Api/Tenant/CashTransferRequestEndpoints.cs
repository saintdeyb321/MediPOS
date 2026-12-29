using System.Globalization;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;
using MediPOS.Api.Errors;
using MediPOS.Application.Modules.Cash;
using MediPOS.Application.Modules.Cash.DispatchCashTransfer;
using MediPOS.Application.Modules.IdentityAccess.OperationalAccess;

namespace MediPOS.Api.Tenant;

public static partial class TenantEndpoints
{
    private static void MapCashTransferRequests(RouteGroupBuilder tenants)
    {
        tenants.MapGet("/cash-transfer-directory", async (HttpContext c, CashTransferRequestsHandler handler) =>
            TenantHttp.Response(await handler.HistoryAsync(TenantHttp.Tenant(c), TenantHttp.OptionalId(c, "branchId"),
                TenantHttp.Query(c, "status"), TenantHttp.Offset(c), TenantHttp.Limit(c), c.RequestAborted)))
            .Produces<CashTransferDirectory>().WithQuery<CashTransferHistoryQuery>().WithName("tenant.cash_transfer_requests.directory");
        tenants.MapGet("/cash-transfer-requests/{requestId}", async (HttpContext c, CashTransferRequestsHandler handler) =>
            TenantHttp.Response(await handler.ReadAsync(TenantHttp.Tenant(c), TenantHttp.Id(c, "requestId"), false, c.RequestAborted)))
            .Produces<CashTransferRequestDetails>().WithName("tenant.cash_transfer_requests.read");
        tenants.MapGet("/cash-transfers/{cashTransferId}/request", async (HttpContext c, CashTransferRequestsHandler handler) =>
            TenantHttp.Response(new CashRequestLink(await handler.ReadAsync(
                TenantHttp.Tenant(c), TenantHttp.Id(c, "cashTransferId"), true, c.RequestAborted))))
            .Produces<CashRequestLink>().WithName("tenant.cash_transfer_requests.link");
        tenants.MapPost("/branches/{branchId}/cash-transfer-requests", async (HttpContext c, CashTransferRequestsHandler handler) =>
        {
            var input = await TenantHttp.Read<CreateCashTransferRequest>(c);
            return await CashRequestIntention(c, CashTransferRequestsHandler.ReceiptKind,
                new { input.SourceBranchId, Amount = input.Amount.ToString("G29", CultureInfo.InvariantCulture) },
                (tenant, branch, token) => handler.CreateAsync(tenant, branch, input.SourceBranchId, input.Amount, token));
        }).Accepts<CreateCashTransferRequest>("application/json").Produces<CashTransferRequestDetails>(201).WithName("tenant.cash_transfer_requests.create");
        tenants.MapPost("/branches/{branchId}/cash-transfer-requests/{requestId}/decision", async (HttpContext c, CashTransferRequestsHandler handler) =>
        {
            var input = await TenantHttp.Read<CashRequestDecision>(c);
            return TenantHttp.Response(await handler.DecideAsync(TenantHttp.Tenant(c), TenantHttp.Branch(c), TenantHttp.Id(c, "requestId"),
                input.Approved, input.Reason, c.RequestAborted));
        }).Accepts<CashRequestDecision>("application/json").Produces<CashTransferRequestDetails>().WithName("tenant.cash_transfer_requests.decide");
        tenants.MapPost("/branches/{branchId}/cash-transfer-requests/{requestId}/dispatch", async (HttpContext c, CashTransferRequestsHandler handler) =>
        {
            var input = await TenantHttp.Read<CashRequestDispatch>(c);
            var request = TenantHttp.Id(c, "requestId");
            return await CashRequestIntention(c, DispatchCashTransferHandler.ReceiptKind, new { request, input.SourceCashSessionId },
                (tenant, branch, token) => handler.DispatchAsync(tenant, branch, request, input.SourceCashSessionId, token));
        }).Accepts<CashRequestDispatch>("application/json").Produces<CashTransferDetails>(201).WithName("tenant.cash_transfer_requests.dispatch");
    }

    private static async Task<IResult> CashRequestIntention<T>(HttpContext c, string kind, object input,
        Func<Guid, Guid, CancellationToken, Task<T>> execute)
    {
        var tenant = TenantHttp.Tenant(c);
        var branch = TenantHttp.Branch(c);
        if (!c.Request.Headers.TryGetValue("Idempotency-Key", out var keys) || keys.Count != 1)
            throw new HttpBoundaryException(400, "api.invalid_identifier");
        var id = TenantHttp.ParseId(keys[0]);
        if (c.Request.Headers.TryGetValue("X-MediPOS-Branch", out var scopes) &&
            (scopes.Count != 1 || TenantHttp.ParseId(scopes[0]) != branch))
            throw new HttpBoundaryException(403, "access.branch_denied");
        var hash = Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(input, TenantHttp.Json)));
        var receipt = await c.RequestServices.GetRequiredService<IRecoverableOperations>().ExecuteAsync(tenant, branch, id, kind, hash,
            async token => JsonSerializer.Serialize(await execute(tenant, branch, token), TenantHttp.Json), c.RequestAborted);
        return Results.Text(receipt.ResultJson, "application/json", statusCode: 201);
    }

    public sealed record CreateCashTransferRequest([property: JsonRequired] Guid SourceBranchId, [property: JsonRequired] decimal Amount);
    public sealed record CashRequestDecision([property: JsonRequired] bool Approved, string? Reason = null);
    public sealed record CashRequestLink(CashTransferRequestDetails? Request);
    public sealed record CashRequestDispatch([property: JsonRequired] Guid SourceCashSessionId);
}
