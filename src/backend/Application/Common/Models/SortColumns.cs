using System.Collections.Frozen;

namespace KuyumSmart.Application.Common.Models;

/// <summary>
/// The columns a list may be sorted by: the name a client sends, and what the list sorts on for it.
/// </summary>
/// <remarks>
/// <para><b>A sort is a read.</b> The text comes from the browser, and handed to Dynamic LINQ as it came it
/// sorts by any expression over any column of the row: <c>FixedCost desc</c>, <c>FixedCost > 5000 desc</c> —
/// for a caller the payload withholds that column from. An order ranks what was redacted, and a comparison in
/// it reads the figure out, one question at a time. So a list names what it sorts by, and nothing else is a
/// sort.</para>
///
/// <para><b>Closed by default.</b> A list that declares nothing has no order but its own
/// (<see cref="None"/>): <c>SortValidationBehaviour</c> refuses anything else before the handler runs, and
/// <c>QueryableExtensions.OrderBy</c> takes no text without the columns it may name.</para>
///
/// <para><b>The grammar is the one the tables speak</b> — a name, <c>asc</c> or <c>desc</c> after it or
/// nothing, more of the same after a comma — and nothing wider. Names match without regard to case, because
/// the two ends spell them differently (<c>created</c>, <c>Created</c>).</para>
/// </remarks>
public sealed class SortColumns
{
    /// <summary>No column at all: the list has its own order and takes no other.</summary>
    public static readonly SortColumns None = new([]);

    private readonly FrozenDictionary<string, SortColumn> _columns;

    private SortColumns(IEnumerable<SortColumn> columns) =>
        _columns = columns.ToFrozenDictionary(column => column.Name, StringComparer.OrdinalIgnoreCase);

    public static SortColumns Of(params ReadOnlySpan<SortColumn> columns) => new(columns.ToArray());

    /// <summary>These columns and <paramref name="more"/> — what a caller who may see more may also sort by.</summary>
    public SortColumns And(params ReadOnlySpan<SortColumn> more) => new([.. _columns.Values, .. more]);

    public IEnumerable<SortColumn> All => _columns.Values;

    /// <summary>
    /// <paramref name="orderBy"/> as the query runs it — the list's own paths, no word of the client's — or
    /// <c>null</c> when it is anything but a sort of these columns: a column the list does not offer, an
    /// expression, a direction that is neither, an empty term.
    /// </summary>
    /// <remarks>
    /// A computed column — the product list's price — sorts alone and comes back under its own name: it is an
    /// expression the list builds, so the handler sorts it and no text can carry it among other keys.
    /// </remarks>
    public string? Translate(string? orderBy)
    {
        if (string.IsNullOrWhiteSpace(orderBy))
            return null;

        var keys = new List<string>();
        var computed = false;

        foreach (var term in orderBy.Split(','))
        {
            var words = term.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);

            if (words.Length is not (1 or 2) || !_columns.TryGetValue(words[0], out var column))
                return null;

            var direction = words.Length == 2 ? words[1].ToLowerInvariant() : "asc";
            if (direction is not ("asc" or "desc"))
                return null;

            computed |= column.Computed;
            keys.Add(direction == "desc" ? $"{column.Path} desc" : column.Path);
        }

        return computed && keys.Count > 1 ? null : string.Join(", ", keys);
    }
}

/// <summary>One column a list sorts by.</summary>
/// <param name="Name">What the client calls it — the DTO's field, as a table header sends it.</param>
/// <param name="Path">What the query sorts on: a property of the row, or a path through it (<c>Category.Name</c>).</param>
/// <param name="Computed">An expression of the list's own, sorted by its handler — see <see cref="SortColumns.Translate"/>.</param>
public readonly record struct SortColumn(string Name, string Path, bool Computed = false)
{
    /// <summary>A column the row carries under the name the client uses.</summary>
    public static implicit operator SortColumn(string name) => new(name, name);

    public static implicit operator SortColumn((string Name, string Path) column) => new(column.Name, column.Path);
}
