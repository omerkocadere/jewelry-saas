namespace KuyumSmart.Application.Compliance.FreezeList;

/// <summary>Where the freeze list is read from — MASAK's own search endpoint today (<c>MasakFreezeListSource</c>).</summary>
/// <remarks>One seam, so a change in how the state publishes the list (the 2026 draft moving UN freezes to the Treasury,
/// or MASAK closing the endpoint for its CSV files) is a new implementation, not a new screening.</remarks>
public interface IFreezeListSource
{
    /// <summary>The whole list. Throws <see cref="HttpRequestException"/>, <see cref="TaskCanceledException"/>,
    /// <see cref="System.Text.Json.JsonException"/> or <see cref="FreezeListFormatException"/> when it cannot be had.</summary>
    Task<IReadOnlyList<FreezeListRecord>> FetchAsync(CancellationToken cancellationToken);
}
