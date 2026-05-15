namespace KuyumSmart.Application.Common.Helpers;

internal interface IExportBuilder
{
    byte[] Build<T>(IEnumerable<T> rows, (string Header, Func<T, object?> Selector)[] columns);
}
