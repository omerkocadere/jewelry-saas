namespace KuyumSmart.Domain.Counterparties;

/// <summary>The person who acts for a company card: md. 7/1 asks the md. 6 information of them.</summary>
public sealed record RepresentativeIdentity
{
    public string? FullName { get; init; }

    public string? NationalId { get; init; }

    public string? Address { get; init; }

    public IdentityDetails Details { get; init; } = new();
}
