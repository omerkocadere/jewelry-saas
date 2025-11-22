namespace KuyumSmart.Application.Common.DTOs;

public sealed record EnumMetadataDto
{
    public required string Value { get; init; }
    public required string Label { get; init; }
    public string? Severity { get; init; }
}

public sealed record MetadataResponseDto { }
