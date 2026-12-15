namespace MediPOS.Domain.Modules.Branches;

public sealed class LegalEntity
{
    private LegalEntity()
    {
    }

    public Guid Id { get; private set; }
    public Guid TenantId { get; private set; }
    public string LegalName { get; private set; } = string.Empty;
    public string Ruc { get; private set; } = string.Empty;
    public DateTimeOffset CreatedAt { get; private set; }

    public static bool IsValidRuc(string? value)
    {
        if (value?.Trim() is not { Length: 11 } ruc || !ruc.All(char.IsAsciiDigit) || ruc.All(digit => digit == '0')) return false;
        ReadOnlySpan<int> weights = [5, 4, 3, 2, 7, 6, 5, 4, 3, 2];
        var sum = 0;
        for (var index = 0; index < weights.Length; index++) sum += (ruc[index] - '0') * weights[index];
        return (11 - sum % 11) % 10 == ruc[^1] - '0';
    }

    public void CorrectName(string name)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        name = name.Trim();
        if (!IsValidName(name)) throw new ArgumentException("Invalid legal name.", nameof(name));
        LegalName = name;
    }

    public static bool IsValidName(string? name) => name?.Trim() is { Length: > 0 and <= 256 } value &&
        !value.Any(char.IsControl) && !value.All(character => char.IsDigit(character) || char.IsWhiteSpace(character));

    public void CorrectRuc(string ruc)
    {
        if (!IsValidRuc(ruc)) throw new ArgumentException("Invalid RUC.", nameof(ruc));
        Ruc = ruc.Trim();
    }

    public static LegalEntity Create(Guid tenantId, string legalName, string ruc, DateTimeOffset createdAt)
    {
        if (tenantId == Guid.Empty)
        {
            throw new ArgumentException("A tenant identifier is required.", nameof(tenantId));
        }

        ArgumentException.ThrowIfNullOrWhiteSpace(legalName);
        ArgumentException.ThrowIfNullOrWhiteSpace(ruc);

        return new LegalEntity
        {
            Id = Guid.CreateVersion7(),
            TenantId = tenantId,
            LegalName = legalName.Trim(),
            Ruc = ruc.Trim(),
            CreatedAt = createdAt.ToUniversalTime(),
        };
    }
}
