namespace MediPOS.Domain.Modules.Catalog;

public sealed class Category
{
    public const string MedicineSystemName = "Medicamentos";
    private Category() { }
    public Guid Id { get; private set; }
    public Guid? TenantId { get; private set; }
    public string Name { get; private set; } = string.Empty;
    public bool IsActive { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }

    public bool IsMedicineSystemCategory() => TenantId is null && IsMedicineSystemName(Name);
    public static bool IsMedicineSystemName(string name) =>
        NameKey(name) == NameKey(MedicineSystemName);

    public static string NameKey(string name) => string.IsNullOrWhiteSpace(name) ? string.Empty :
        PharmaCanonicalization.Normalize(name, int.MaxValue, nameof(name));

    public static Category Create(string name, DateTimeOffset createdAt, bool isActive = true) => new()
    {
        Id = Guid.CreateVersion7(),
        Name = CatalogFields.Required(name, 128, nameof(name)),
        IsActive = isActive,
        CreatedAt = createdAt.ToUniversalTime(),
    };

    public static Category CreateForTenant(Guid tenantId, string name, DateTimeOffset at)
    {
        if (tenantId == Guid.Empty) throw new ArgumentException("A tenant identifier is required.", nameof(tenantId));
        var category = Create(name, at);
        category.TenantId = tenantId;
        return category;
    }

    public void Maintain(Guid tenantId, string name, bool active)
    {
        if (TenantId != tenantId || tenantId == Guid.Empty) throw new InvalidOperationException("Only the category owner can maintain it.");
        Name = CatalogFields.Required(name, 128, nameof(name));
        IsActive = active;
    }
}
