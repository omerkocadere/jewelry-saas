namespace KuyumSmart.Application.Compliance.FreezeList;

/// <summary>MASAK answered, but not with a list this platform can trust. The message is English and names no person.</summary>
public sealed class FreezeListFormatException(string message) : Exception(message);
