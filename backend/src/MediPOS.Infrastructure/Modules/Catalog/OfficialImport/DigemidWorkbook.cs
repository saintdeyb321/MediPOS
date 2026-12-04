using System.Globalization;
using System.IO.Compression;
using System.Text;
using System.Xml;
using System.Xml.Linq;
using MediPOS.Application.Modules.Catalog.OfficialImport;

namespace MediPOS.Infrastructure.Modules.Catalog.OfficialImport;

// Observatorio export, revision 1. All derived columns are lexical mappings.
public static class DigemidWorkbook
{
    private const int MaximumPartBytes = 32 * 1024 * 1024;
    private const int MaximumExpandedBytes = 64 * 1024 * 1024;
    private const int HeaderRow = 7;
    private static readonly XNamespace Sheet = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";
    private static readonly XNamespace Rel = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";
    private static readonly XNamespace PackageRel = "http://schemas.openxmlformats.org/package/2006/relationships";
    private static readonly string[] Headers = ["Cod_Prod", "Nom_Prod", "Concent", "Nom_Form_Farm", "Presentac", "Fracción",
        "Num_RegSan", "Nom_Titular", "Nom_Fabricante", "Nom_IFA", "Nom_Rubro", "Situación"];
    private static readonly int[] SourceColumnsAfterCode = [1, 8, 6, 4, 9, 2, 3];
    private static readonly HashSet<string> PackageParts = new(StringComparer.Ordinal)
    {
        "[Content_Types].xml", "_rels/.rels", "xl/workbook.xml", "xl/_rels/workbook.xml.rels", "xl/sharedStrings.xml",
        "xl/styles.xml", "xl/theme/theme1.xml", "docProps/core.xml", "docProps/app.xml", "docProps/custom.xml",
        "xl/drawings/drawing1.xml", "xl/drawings/_rels/drawing1.xml.rels", "xl/media/image1.png"
    };

    public static async Task NormalizeAsync(Stream input, Stream output, string workbookSha256, OfficialCatalogImportOptions options, CancellationToken token)
    {
        options.Validate();
        try { await NormalizeVerifiedPackageAsync(input, output, workbookSha256, options, token).ConfigureAwait(false); }
        catch (Exception error) when (error is InvalidDataException or XmlException)
        { throw OfficialCatalogErrors.Error("workbook_invalid"); }
    }

    private static async Task NormalizeVerifiedPackageAsync(Stream input, Stream output, string workbookSha256, OfficialCatalogImportOptions options, CancellationToken token)
    {
        using var archive = new ZipArchive(input, ZipArchiveMode.Read, leaveOpen: true);
        if (archive.Entries.Count is < 4 or > 24 || archive.Entries.Any(e => e.Length > MaximumPartBytes) ||
            archive.Entries.Sum(e => e.Length) > MaximumExpandedBytes ||
            archive.Entries.Select(entry => entry.FullName).Distinct(StringComparer.OrdinalIgnoreCase).Count() != archive.Entries.Count)
            throw OfficialCatalogErrors.Error("workbook_limits");
        var workbook = Metadata(archive, "xl/workbook.xml");
        var sheets = workbook.Descendants(Sheet + "sheet").ToArray();
        if (sheets.Length != 1 || (string?)sheets[0].Attribute("name") != "Catálogo" ||
            (string?)sheets[0].Attribute(Rel + "id") is not { Length: > 0 } relation ||
            workbook.Descendants(Sheet + "externalReferences").Any() || workbook.Descendants(Sheet + "definedNames").Any())
            throw OfficialCatalogErrors.Error("workbook_schema");
        var relations = Metadata(archive, "xl/_rels/workbook.xml.rels");
        var relationships = relations.Elements(PackageRel + "Relationship").ToArray();
        var matched = relationships.Where(item => (string?)item.Attribute("Id") == relation).ToArray();
        if (relationships.Any(IsExternal) || Metadata(archive, "_rels/.rels").Elements(PackageRel + "Relationship").Any(IsExternal) ||
            matched.Length != 1 || (string?)matched[0].Attribute("Type") != Rel.NamespaceName + "/worksheet" ||
            (string?)matched[0].Attribute("Target") is not { } target)
            throw OfficialCatalogErrors.Error("workbook_unsafe");
        var worksheetPath = target.StartsWith("/xl/", StringComparison.Ordinal) ? target[1..] : "xl/" + target;
        const string prefix = "xl/worksheets/sheet";
        if (!worksheetPath.StartsWith(prefix, StringComparison.Ordinal) || !worksheetPath.EndsWith(".xml", StringComparison.Ordinal) ||
            !int.TryParse(worksheetPath.AsSpan(prefix.Length, worksheetPath.Length - prefix.Length - 4), NumberStyles.None, CultureInfo.InvariantCulture, out var sheetNumber) ||
            sheetNumber < 1)
            throw OfficialCatalogErrors.Error("workbook_unsafe");
        var sheetRelations = "xl/worksheets/_rels/" + Path.GetFileName(worksheetPath) + ".rels";
        if (archive.Entries.Any(entry => entry.FullName != worksheetPath && entry.FullName != sheetRelations && !PackageParts.Contains(entry.FullName)))
            throw OfficialCatalogErrors.Error("workbook_unsafe");
        // The observed export embeds a logo. Never open the image or dereference any links.
        RequireDecorationRelationship(archive, sheetRelations, "drawing", "../drawings/drawing1.xml");
        RequireDecorationRelationship(archive, "xl/drawings/_rels/drawing1.xml.rels", "image", "../media/image1.png");

        var shared = ReadSharedStrings(archive, token);
        using var writer = new StreamWriter(output, new UTF8Encoding(false, true), 8192, leaveOpen: true) { NewLine = "\n" };
        long written = 0;
        async Task RecordAsync(IEnumerable<string> cells)
        {
            var line = string.Join(',', cells.Select(EscapeCsv));
            if (line.Length + 1 > OfficialCatalogInput.MaximumRecordCharacters)
                throw OfficialCatalogErrors.Error("record_envelope_exceeded");
            written += Encoding.UTF8.GetByteCount(line) + 1;
            if (written > options.MaximumFileBytes) throw OfficialCatalogErrors.Error("file_too_large");
            await writer.WriteLineAsync(line.AsMemory(), token).ConfigureAwait(false);
        }

        await RecordAsync(OfficialCatalogInput.RequiredColumns.Concat(Headers).Append("XlsxRow").Append("OriginalWorkbookSha256")).ConfigureAwait(false);
        using var xml = OpenXml(archive.GetEntry(worksheetPath) ?? throw OfficialCatalogErrors.Error("workbook_schema"));
        var readHeader = false;
        var previous = 0;
        var count = 0;
        while (xml.Read())
        {
            token.ThrowIfCancellationRequested();
            if (xml.NodeType != XmlNodeType.Element || xml.NamespaceURI != Sheet.NamespaceName) continue;
            if (xml.LocalName is "f" or "formula" or "formula1" or "formula2" or "oleObjects" or "controls")
                throw OfficialCatalogErrors.Error("workbook_unsafe");
            if (xml.LocalName != "row") continue;
            using var subtree = xml.ReadSubtree();
            var row = XElement.Load(subtree, LoadOptions.PreserveWhitespace);
            if (!int.TryParse((string?)row.Attribute("r"), NumberStyles.None, CultureInfo.InvariantCulture, out var number) || number <= previous)
                throw OfficialCatalogErrors.Error("row_sequence_invalid");
            previous = number;
            if (row.Descendants(Sheet + "f").Any()) throw OfficialCatalogErrors.Error("workbook_unsafe");
            if (number < HeaderRow) continue;
            var values = Cells(row, number, shared);
            if (number == HeaderRow)
            {
                if (!values.SequenceEqual(Headers, StringComparer.Ordinal)) throw OfficialCatalogErrors.Error("headers_invalid");
                readHeader = true;
                continue;
            }
            if (!readHeader) throw OfficialCatalogErrors.Error("headers_invalid");
            if (values.All(string.IsNullOrEmpty)) continue;
            if (++count > options.MaximumRows) throw OfficialCatalogErrors.Error("rows_exceeded");
            await RecordAsync(SourceColumnsAfterCode.Select(column => values[column]).Prepend(IntegralCode(values[0])).Append(string.Empty).Concat(values)
                .Append(number.ToString(CultureInfo.InvariantCulture)).Append(workbookSha256)).ConfigureAwait(false);
        }
        if (count == 0) throw OfficialCatalogErrors.Error("file_empty");
        await writer.FlushAsync(token).ConfigureAwait(false);
    }

    // The numeric cell stores an integer as 12345.0. Strip an all-zero fractional
    // suffix lexically; keep the original column and never round a number.
    private static string IntegralCode(string value)
    {
        var dot = value.IndexOf('.', StringComparison.Ordinal);
        return dot > 0 && dot + 1 < value.Length && value.AsSpan(0, dot).IndexOfAnyExceptInRange('0', '9') == -1 &&
            value.AsSpan(dot + 1).IndexOfAnyExcept('0') == -1 ? value[..dot] : value;
    }

    private static string[] Cells(XElement row, int rowNumber, List<string> shared)
    {
        var values = new string[Headers.Length];
        foreach (var cell in row.Elements(Sheet + "c"))
        {
            var address = (string?)cell.Attribute("r");
            if (address is not { Length: >= 2 } || address[0] < 'A' || address[0] >= 'A' + Headers.Length ||
                !int.TryParse(address.AsSpan(1), NumberStyles.None, CultureInfo.InvariantCulture, out var cellRow) || cellRow != rowNumber ||
                values[address[0] - 'A'] is not null)
                throw OfficialCatalogErrors.Error("workbook_schema");
            var raw = cell.Element(Sheet + "v")?.Value ?? string.Empty;
            var value = (string?)cell.Attribute("t") switch
            {
                "s" when int.TryParse(raw, NumberStyles.None, CultureInfo.InvariantCulture, out var index) && index >= 0 && index < shared.Count => shared[index],
                "inlineStr" => TextParts(cell.Element(Sheet + "is")),
                null or "n" or "str" => raw,
                _ => throw OfficialCatalogErrors.Error("workbook_cell_type"),
            };
            CheckCell(value);
            values[address[0] - 'A'] = value;
        }
        return values.Select(value => value ?? string.Empty).ToArray();
    }

    private static List<string> ReadSharedStrings(ZipArchive archive, CancellationToken token)
    {
        var values = new List<string>();
        if (archive.GetEntry("xl/sharedStrings.xml") is not { } entry) return values;
        using var xml = OpenXml(entry);
        while (xml.Read())
        {
            token.ThrowIfCancellationRequested();
            if (xml.NodeType != XmlNodeType.Element || xml.LocalName != "si" || xml.NamespaceURI != Sheet.NamespaceName) continue;
            if (values.Count == 200_000) throw OfficialCatalogErrors.Error("workbook_limits");
            using var subtree = xml.ReadSubtree();
            var value = TextParts(XElement.Load(subtree, LoadOptions.PreserveWhitespace));
            CheckCell(value);
            values.Add(value);
        }
        return values;
    }

    private static string EscapeCsv(string value) => "\"" + value.Replace("\"", "\"\"", StringComparison.Ordinal) + "\"";
    private static string TextParts(XElement? root) => root is null ? string.Empty : string.Concat(root.Elements()
        .SelectMany(part => part.Name == Sheet + "r" ? part.Elements(Sheet + "t") : part.Name == Sheet + "t" ? [part] : Array.Empty<XElement>())
        .Select(part => part.Value));
    private static void CheckCell(string value)
    {
        if (value.Length > OfficialCatalogInput.MaximumCellCharacters || value.Contains('\0'))
            throw OfficialCatalogErrors.Error("cell_envelope_exceeded");
    }
    private static bool IsExternal(XElement relation) => (string?)relation.Attribute("TargetMode") is not (null or "Internal");
    private static void RequireDecorationRelationship(ZipArchive archive, string path, string type, string target)
    {
        if (archive.GetEntry(path) is null) return;
        var links = Metadata(archive, path).Elements(PackageRel + "Relationship").ToArray();
        if (links.Length != 1 || IsExternal(links[0]) || (string?)links[0].Attribute("Target") != target ||
            (string?)links[0].Attribute("Type") != Rel.NamespaceName + "/" + type)
            throw OfficialCatalogErrors.Error("workbook_unsafe");
    }
    private static XElement Metadata(ZipArchive archive, string path)
    {
        var entry = archive.GetEntry(path) ?? throw OfficialCatalogErrors.Error("workbook_schema");
        if (entry.Length > 256 * 1024) throw OfficialCatalogErrors.Error("workbook_limits");
        using var reader = OpenXml(entry);
        return XElement.Load(reader);
    }
    private static XmlReader OpenXml(ZipArchiveEntry entry) => XmlReader.Create(entry.Open(), new XmlReaderSettings
    {
        DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null, MaxCharactersInDocument = MaximumPartBytes, CloseInput = true
    });
}
