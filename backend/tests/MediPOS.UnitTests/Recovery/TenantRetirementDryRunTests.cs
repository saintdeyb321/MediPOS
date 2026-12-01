using MediPOS.Recovery;

namespace MediPOS.UnitTests.Recovery;

public sealed class TenantRetirementDryRunTests
{
    [Fact]
    public void OrdersCustodyBeforeReceiptAndPreservesGlobalIdentities()
    {
        string[] owned = ["tenants", "tenant_operation_receipts", "tenant_export_artifacts", "sales"];
        string[] preserved = ["users", "categories"];
        RetirementForeignKey[] references = [new("tenant_export_artifacts", "tenant_operation_receipts"),
            new("tenant_operation_receipts", "tenants"), new("sales", "tenants"), new("sales", "users")];
        var review = TenantRetirementDryRun.Inspect(owned, preserved, owned.Concat(preserved), references, []);
        Assert.Empty(review.Blockers);
        Assert.Equal(["sales", "tenant_export_artifacts", "tenant_operation_receipts", "tenants"], review.LeafFirst);
        Assert.Equal(["categories", "users"], review.Preserved);
        Assert.False(review.ExecutionEnabled);
    }

    [Fact]
    public void UnknownObjectsHistoryGuardsCyclesAndInboundPreservedReferencesBlockTheReview()
    {
        string[] owned = ["tenants", "audit_logs", "stock_movements"];
        string[] preserved = ["users"];
        var review = TenantRetirementDryRun.Inspect(owned, preserved, [.. owned, .. preserved, "unclassified"],
            [new("stock_movements", "stock_movements"), new("stock_movements", "tenants"), new("users", "tenants")], ["audit_logs"]);
        Assert.Contains("UNCLASSIFIED_TABLE:unclassified", review.Blockers);
        Assert.Contains("IMMUTABLE_OR_GUARDED:audit_logs", review.Blockers);
        Assert.Contains("PRESERVED_REFERENCE:users:tenants", review.Blockers);
        Assert.Contains("DEPENDENCY_CYCLE_OR_DEPENDENT:stock_movements", review.Blockers);
        Assert.Contains("DEPENDENCY_CYCLE_OR_DEPENDENT:tenants", review.Blockers);
        Assert.False(review.ExecutionEnabled);
    }
}
