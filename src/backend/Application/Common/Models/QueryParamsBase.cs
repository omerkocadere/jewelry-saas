namespace KuyumSmart.Application.Common.Models;

// Base query parameters record that combines paging and sorting functionality.
// Derived records should add their specific filter properties for automatic model binding.
public record QueryParamsBase
{
    /// <summary>The largest page any list returns; a larger request is served this many rows.</summary>
    public const int MaxPageSize = 50;

    // Nullable for binding, computed properties for business logic
    public int? PageNumber { get; set; }
    public int? PageSize { get; set; }

    // Computed properties with defaults
    public int PageNumberValue => PageNumber ?? 1;
    public int PageSizeValue
    {
        get
        {
            if (!PageSize.HasValue)
                return 10;

            return PageSize.Value > MaxPageSize ? MaxPageSize : PageSize.Value;
        }
    }

    /// <summary>
    /// The order the client asks for: a column the list offers, <c>asc</c> or <c>desc</c> after it, more of the
    /// same after a comma — <c>"created desc"</c>, <c>"fullName"</c>. What a list offers is
    /// <see cref="SortableBy"/>; anything else is refused.
    /// </summary>
    public string? OrderBy { get; init; }

    /// <summary>
    /// The columns this list may be sorted by, for <paramref name="caller"/>. None unless the list says
    /// otherwise — see <see cref="SortColumns"/>.
    /// </summary>
    /// <remarks>
    /// <para>Asked by <c>SortValidationBehaviour</c> before the handler runs, and by the handler for what each
    /// name sorts on, so the two cannot offer different columns.</para>
    ///
    /// <para><b>A column the caller may not read is not one they may sort by.</b> A list that withholds a
    /// figure from some roles offers it only to the others — an order ranks what the payload left out.</para>
    /// </remarks>
    public virtual SortColumns SortableBy(ICurrentUser caller) => SortColumns.None;

    /// <summary>
    /// Search term for filtering across relevant text fields
    /// </summary>
    public string? SearchTerm { get; init; }
}
