using ClosedXML.Excel;

namespace KuyumSmart.Application.Common.Helpers;

internal sealed class ExcelBuilder : IExportBuilder
{
    public byte[] Build<T>(IEnumerable<T> rows, (string Header, Func<T, object?> Selector)[] columns)
    {
        using var workbook = new XLWorkbook();
        var sheet = workbook.Worksheets.Add("Sheet1");

        for (var col = 0; col < columns.Length; col++)
        {
            var header = sheet.Cell(1, col + 1);
            header.Value = columns[col].Header;
            header.Style.Font.Bold = true;
        }

        var rowIdx = 2;
        foreach (var row in rows)
        {
            for (var col = 0; col < columns.Length; col++)
                SetCellValue(sheet.Cell(rowIdx, col + 1), columns[col].Selector(row));
            rowIdx++;
        }

        if (rowIdx > 2)
            sheet.RangeUsed()?.SetAutoFilter();

        sheet.SheetView.FreezeRows(1);
        sheet.ColumnsUsed().AdjustToContents();

        using var ms = new MemoryStream();
        workbook.SaveAs(ms);
        return ms.ToArray();
    }

    private static void SetCellValue(IXLCell cell, object? value)
    {
        switch (value)
        {
            case null or "":
                break;
            case string s:
                cell.Value = s;
                break;
            case decimal d:
                cell.Value = d;
                break;
            case double d:
                cell.Value = d;
                break;
            case float f:
                cell.Value = f;
                break;
            case int i:
                cell.Value = i;
                break;
            case long l:
                cell.Value = l;
                break;
            case bool b:
                cell.Value = b;
                break;
            case DateTime dt:
                cell.Value = dt;
                break;
            case DateTimeOffset dto:
                cell.Value = dto.LocalDateTime;
                break;
            default:
                cell.Value = value.ToString() ?? string.Empty;
                break;
        }
    }
}
