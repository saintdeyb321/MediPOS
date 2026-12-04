using MediPOS.Application.Modules.Catalog.OfficialImport;

namespace MediPOS.UnitTests.Modules.Catalog;

public sealed class DevReferenceProposalTests
{
    private static readonly string Workbook = new('a', 64);
    private static OfficialCatalogStagingRowResult Row(string ingredient, string strength, string status = "ACT", string[]? duplicates = null) =>
        new(Guid.NewGuid(), 8, "1234", "Producto de prueba", "Fabricante", "REG-01", "Envase", ingredient, strength, "Tableta", null,
            new Dictionary<string, string> { ["OriginalWorkbookSha256"] = Workbook, ["Situación"] = status },
            "valid", [], duplicates ?? [], null, DateTimeOffset.UnixEpoch, new string('b', 64));

    [Fact]
    public void KeepsVerifiedSourceFactsWithoutInventingRouteOrChangingStrength()
    {
        var category = Guid.NewGuid();
        var proposal = Assert.IsType<MediPOS.Domain.Modules.Catalog.OfficialCuration.OfficialCatalogProposal>(
            OfficialCatalogInput.DevReferenceProposal(Row("Ingrediente", "12,5 mg/5 mL"), Workbook, category));
        Assert.Equal(category, proposal.CategoryId);
        Assert.Equal("1234", proposal.OfficialIdentity);
        Assert.Equal("REG-01", proposal.Registration);
        Assert.Equal("Tableta", proposal.DosageForm);
        Assert.Null(proposal.Route);
        Assert.Equal("12,5 mg/5 mL", Assert.Single(proposal.Components).Strength);
        Assert.Empty(proposal.Errors());
    }

    [Theory]
    [InlineData("Uno + Dos", "10 mg", "ACT")]
    [InlineData("Uno y Dos", "10 mg", "ACT")]
    [InlineData("Uno", "10 mg + 2 mg", "ACT")]
    [InlineData("Uno", "10 mg", "INA")]
    public void LeavesAmbiguousOrInactiveRowsForReview(string ingredient, string strength, string status) =>
        Assert.Null(OfficialCatalogInput.DevReferenceProposal(Row(ingredient, strength, status), Workbook, Guid.NewGuid()));

    [Fact]
    public void LeavesDuplicatesAndDifferentWorkbooksUnpublished()
    {
        Assert.Null(OfficialCatalogInput.DevReferenceProposal(Row("Ingrediente", "10 mg", duplicates: ["potential"]), Workbook, Guid.NewGuid()));
        Assert.Null(OfficialCatalogInput.DevReferenceProposal(Row("Ingrediente", "10 mg"), new string('c', 64), Guid.NewGuid()));
    }
}
