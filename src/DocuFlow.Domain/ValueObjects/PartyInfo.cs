namespace DocuFlow.Domain.ValueObjects;

public sealed record PartyInfo
{
    public string? Name { get; init; }
    public string? Address { get; init; }
    public string? TaxId { get; init; }
    public string? Email { get; init; }

    public static PartyInfo Empty => new();
}
