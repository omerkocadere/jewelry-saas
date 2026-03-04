namespace KuyumSmart.Application.Common.Models;

public class PaginatedList<T>(IReadOnlyCollection<T> items, int count, int pageNumber, int pageSize)
{
    public int PageNumber { get; } = pageNumber;
    public int PageSize { get; set; } = pageSize;
    public int TotalPages { get; } = (int)Math.Ceiling(count / (double)pageSize);
    public int TotalCount { get; } = count;
    public bool HasPreviousPage => PageNumber > 1 && PageNumber <= TotalPages + 1;
    public bool HasNextPage => PageNumber < TotalPages;

    public IReadOnlyCollection<T> Items { get; } = items;

    public static PaginatedList<T> Empty() => new([], 0, 1, 10);

    public static async Task<PaginatedList<T>> CreateAsync(IQueryable<T> source, int pageNumber, int pageSize)
    {
        var count = await source.CountAsync();
        var items = await source.Skip((pageNumber - 1) * pageSize).Take(pageSize).ToListAsync();

        return new PaginatedList<T>(items, count, pageNumber, pageSize);
    }
}
