namespace KuyumSmart.Application.Common.Helpers;

/// <summary>Which file an export produces. Selects the keyed <see cref="IExportBuilder"/>.</summary>
public enum ExportFormat
{
    Excel,
    Csv,
}
