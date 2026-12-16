using System.Text.Json.Serialization;
using MediPOS.Api.Errors;
using MediPOS.Application.Modules.Purchasing.Ubl;

namespace MediPOS.Api.Tenant;

public static partial class TenantEndpoints
{
    private const int MaximumUblBytes = 5 * 1024 * 1024;

    private static void MapSupplierUbl(RouteGroupBuilder tenants)
    {
        var group = tenants.MapGroup("/branches/{branchId}/supplier-ubl-imports");
        group.MapPost("", async (HttpContext c, ImportSupplierUblInvoiceHandler handler) =>
        {
            if (c.Request.ContentLength > MaximumUblBytes) throw new HttpBoundaryException(413, "api.body_too_large");
            if (c.Request.Headers.ContentEncoding.Count != 0 || c.Request.ContentType != "application/xml")
                throw new HttpBoundaryException(415, "api.xml_required");
            var fileName = c.Request.Headers["X-MediPOS-File-Name"];
            if (fileName.Count != 1 || fileName.ToString().Length > 2160) throw new HttpBoundaryException(400, "api.invalid_file");
            return TenantHttp.Response(await handler.HandleAsync(new(TenantHttp.Tenant(c), TenantHttp.Branch(c),
                c.Request.Body, Uri.UnescapeDataString(fileName.ToString())), c.RequestAborted), 201);
        }).Accepts<Stream>("application/xml").Produces<SupplierUblImportDetails>(201)
            .WithMetadata(new TenantRequestPolicy(MaximumUblBytes, true)).WithName("tenant.purchasing.ubl_import");
        group.MapGet("", async (HttpContext c, SearchSupplierUblImportsHandler handler) =>
            TenantHttp.Response(await handler.HandleAsync(new(TenantHttp.Tenant(c), TenantHttp.Branch(c),
                Document: TenantHttp.Query(c, "document"), Offset: TenantHttp.Offset(c), Limit: TenantHttp.Limit(c)), c.RequestAborted)))
            .Produces<SupplierUblImportPage>().WithName("tenant.purchasing.ubl_search").WithQuery<UblDirectoryPage>();
        group.MapGet("/{importId}", async (HttpContext c, GetSupplierUblImportHandler handler) =>
            TenantHttp.Response(await handler.HandleAsync(new(TenantHttp.Tenant(c), TenantHttp.Branch(c), TenantHttp.Id(c, "importId")), c.RequestAborted)))
            .Produces<SupplierUblImportDetails>().WithName("tenant.purchasing.ubl_read");
        group.MapGet("/{importId}/lines", async (HttpContext c, GetSupplierUblImportLinesHandler handler) =>
            TenantHttp.Response(await handler.HandleAsync(new(TenantHttp.Tenant(c), TenantHttp.Branch(c), TenantHttp.Id(c, "importId"),
                TenantHttp.Offset(c), TenantHttp.Limit(c)), c.RequestAborted)))
            .Produces<SupplierUblLinePage>().WithName("tenant.purchasing.ubl_lines").WithQuery<TenantOpenApi.Page>();
        group.MapPut("/{importId}/review", async (HttpContext c, ReviewSupplierUblImportHandler handler) =>
        {
            var input = await TenantHttp.Read<UblReviewRequest>(c);
            return TenantHttp.Response(await handler.HandleAsync(new(TenantHttp.Tenant(c), TenantHttp.Branch(c), TenantHttp.Id(c, "importId"),
                input.ExpectedVersion, input.SupplierId, input.Action, input.Notes, input.Lines), c.RequestAborted));
        }).Accepts<UblReviewRequest>("application/json").Produces<SupplierUblImportDetails>().WithName("tenant.purchasing.ubl_review");
        group.MapPost("/{importId}/purchase-draft", async (HttpContext c, ConvertSupplierUblImportToPurchaseDraftHandler handler) =>
        {
            var input = await TenantHttp.Read<UblVersionRequest>(c);
            return TenantHttp.Response(await handler.HandleAsync(new(TenantHttp.Tenant(c), TenantHttp.Branch(c), TenantHttp.Id(c, "importId"),
                input.ExpectedVersion), c.RequestAborted));
        }).Accepts<UblVersionRequest>("application/json").Produces<SupplierUblImportDetails>().WithName("tenant.purchasing.ubl_convert");
    }

    public sealed record UblReviewRequest([property: JsonRequired] long ExpectedVersion, Guid? SupplierId,
        [property: JsonRequired] string Action, [property: JsonRequired] string Notes, [property: JsonRequired] IReadOnlyList<ReviewSupplierUblLineInput> Lines);
    public sealed record UblVersionRequest([property: JsonRequired] long ExpectedVersion);
    public sealed class UblDirectoryPage : TenantOpenApi.Page { public string? Document { get; init; } }
}
