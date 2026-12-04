using System.IO.Compression;
using System.Text;
using MediPOS.Application.Errors;
using MediPOS.Application.Modules.Catalog.OfficialImport;
using MediPOS.Infrastructure.Modules.Catalog.OfficialImport;

namespace MediPOS.UnitTests.Modules.Catalog.OfficialImport;

public sealed class DigemidWorkbookTests
{
    private const string Sheet = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";
    private const string Relationship = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";
    private const string PackageRelationship = "http://schemas.openxmlformats.org/package/2006/relationships";
    private static readonly string[] Headers = ["Cod_Prod", "Nom_Prod", "Concent", "Nom_Form_Farm", "Presentac", "Fracción",
        "Num_RegSan", "Nom_Titular", "Nom_Fabricante", "Nom_IFA", "Nom_Rubro", "Situación"];
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task NormalizesAnIntegerCodeAndPreservesTheRawRecordAndManufacturer()
    {
        using var book = Workbook();
        using var csv = new MemoryStream();
        var original = new string('a', 64);
        var options = new OfficialCatalogImportOptions();
        await DigemidWorkbook.NormalizeAsync(book, csv, original, options, Token);
        csv.Position = 0;
        var rows = new List<OfficialCatalogSourceRow>();
        await foreach (var row in new OfficialCatalogCsvReader().ReadAsync(csv, options, Token)) rows.Add(row);
        var staged = Assert.Single(rows).Fields;
        Assert.Equal("00123", staged["SourceRecordId"]);
        Assert.Equal("00123.0", staged["Cod_Prod"]);
        Assert.Equal("Titular sintético", staged["Nom_Titular"]);
        Assert.Equal("Fabricante sintético", staged["Laboratory"]);
        Assert.Equal("Fabricante sintético", staged["Nom_Fabricante"]);
        Assert.Equal("8", staged["XlsxRow"]);
        Assert.Equal(original, staged["OriginalWorkbookSha256"]);
        Assert.Equal("", staged["Strength"]);
        Assert.Equal("", staged["Route"]);
    }

    [Theory]
    [InlineData(true, false)]
    [InlineData(false, true)]
    public async Task RejectsFormulaAndExternalRelationship(bool formula, bool external)
    {
        using var book = Workbook(formula, external);
        using var csv = new MemoryStream();
        var failure = await Assert.ThrowsAsync<ApplicationErrorException>(() =>
            DigemidWorkbook.NormalizeAsync(book, csv, new string('a', 64), new(), Token));
        Assert.Equal("official_catalog.workbook_unsafe", failure.Error.Code);
    }

    private static MemoryStream Workbook(bool formula = false, bool external = false)
    {
        var bytes = new MemoryStream();
        using (var package = new ZipArchive(bytes, ZipArchiveMode.Create, leaveOpen: true))
        {
            void Part(string name, string xml)
            {
                using var output = new StreamWriter(package.CreateEntry(name).Open(), new UTF8Encoding(false));
                output.Write(xml);
            }
            Part("_rels/.rels", $"<Relationships xmlns='{PackageRelationship}'/>");
            Part("xl/workbook.xml", $"<workbook xmlns='{Sheet}' xmlns:r='{Relationship}'><sheets><sheet name='Catálogo' r:id='rId1'/></sheets></workbook>");
            var mode = external ? "TargetMode='External'" : string.Empty;
            Part("xl/_rels/workbook.xml.rels", $"<Relationships xmlns='{PackageRelationship}'><Relationship Id='rId1' Type='{Relationship}/worksheet' Target='worksheets/sheet1.xml' {mode}/></Relationships>");
            var header = string.Concat(Headers.Select((value, index) => $"<c r='{(char)('A' + index)}7' t='inlineStr'><is><t>{value}</t></is></c>"));
            var cell = formula ? "<f>1+1</f><v>2</v>" : "<v>00123.0</v>";
            Part("xl/worksheets/sheet1.xml", $"""
                <worksheet xmlns='{Sheet}'><sheetData><row r='7'>{header}</row>
                <row r='8'><c r='A8' t='n'>{cell}</c><c r='B8' t='inlineStr'><is><t>Producto sintético</t></is></c>
                <c r='H8' t='inlineStr'><is><t>Titular sintético</t></is></c>
                <c r='I8' t='inlineStr'><is><t>Fabricante sintético</t></is></c>
                <c r='L8' t='inlineStr'><is><t>ACT</t></is></c></row></sheetData></worksheet>
                """);
        }
        bytes.Position = 0;
        return bytes;
    }
}
