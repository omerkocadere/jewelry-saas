namespace KuyumSmart.Application.OrderTracking.Dhl.ImportDhlExport;

/// <summary>
/// That a file came, named as a workbook: DHL hands its report over as <c>.xls</c>, and <c>.xlsx</c> is taken should it
/// change. Whether the workbook is DHL's report the reader decides, by its header row.
/// </summary>
public class ImportDhlExportCommandValidator : AbstractValidator<ImportDhlExportCommand>
{
    private static readonly string[] Extensions = [".xls", ".xlsx"];

    public ImportDhlExportCommandValidator(ILocalizer localizer)
    {
        RuleFor(x => x.Content).NotNull().WithMessage(localizer["Validation.OrderTracking.Dhl.FileType"]);

        RuleFor(x => x.FileName)
            .Must(name => Extensions.Contains(Path.GetExtension(name ?? string.Empty), StringComparer.OrdinalIgnoreCase))
            .WithMessage(localizer["Validation.OrderTracking.Dhl.FileType"]);
    }
}
