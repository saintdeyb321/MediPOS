namespace MediPOS.Recovery;

public sealed record RetirementForeignKey(string Child, string Parent);
public sealed record RetirementDryRun(string[] LeafFirst, string[] Preserved, string[] Blockers)
{
    public bool ExecutionEnabled { get; }
}

public static class TenantRetirementDryRun
{
    // This planner consumes a reviewed snapshot from the synthetic fixture. It never creates SQL or locks.
    public static RetirementDryRun Inspect(IEnumerable<string> tenantTables, IEnumerable<string> preservedTables,
        IEnumerable<string> observedTables, IEnumerable<RetirementForeignKey> constraints, IEnumerable<string> guardedTables)
    {
        var owned = tenantTables.ToHashSet(StringComparer.Ordinal);
        var retained = preservedTables.ToHashSet(StringComparer.Ordinal);
        var observed = observedTables.ToHashSet(StringComparer.Ordinal);
        var blockers = new SortedSet<string>(StringComparer.Ordinal);
        if (!owned.Contains("tenants") || !retained.Contains("users") || owned.Overlaps(retained))
            blockers.Add("INVALID_CLASSIFICATION");

        foreach (var unclassified in observed.Except(owned.Concat(retained), StringComparer.Ordinal))
            blockers.Add("UNCLASSIFIED_TABLE:" + unclassified);
        foreach (var missing in owned.Concat(retained).Except(observed, StringComparer.Ordinal))
            blockers.Add("TABLE_MISSING:" + missing);
        foreach (var table in guardedTables.Where(owned.Contains))
            blockers.Add("IMMUTABLE_OR_GUARDED:" + table);

        var parentByChild = owned.ToDictionary(table => table, _ => new HashSet<string>(StringComparer.Ordinal), StringComparer.Ordinal);
        var incoming = owned.ToDictionary(table => table, _ => 0, StringComparer.Ordinal);
        foreach (var (child, parent) in constraints)
        {
            if (!observed.Contains(child) || !observed.Contains(parent))
                blockers.Add("UNKNOWN_FOREIGN_KEY:" + child + ":" + parent);
            if (!owned.Contains(parent)) continue;
            if (retained.Contains(child))
                blockers.Add("PRESERVED_REFERENCE:" + child + ":" + parent);
            if (owned.Contains(child) && parentByChild[child].Add(parent)) incoming[parent]++;
        }

        var available = new SortedSet<string>(incoming.Where(pair => pair.Value == 0).Select(pair => pair.Key), StringComparer.Ordinal);
        var order = new List<string>();
        while (available.Count > 0)
        {
            var leaf = available.Min!;
            available.Remove(leaf);
            order.Add(leaf);
            foreach (var parent in parentByChild[leaf])
            {
                if (--incoming[parent] == 0) available.Add(parent);
            }
        }
        foreach (var residue in owned.Except(order, StringComparer.Ordinal))
            blockers.Add("DEPENDENCY_CYCLE_OR_DEPENDENT:" + residue);
        return new(order.ToArray(), retained.Order(StringComparer.Ordinal).ToArray(), blockers.ToArray());
    }
}
