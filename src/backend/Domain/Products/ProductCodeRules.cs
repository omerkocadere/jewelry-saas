namespace KuyumSmart.Domain.Products;

/// <summary>
/// The length bounds on <see cref="Product.Code"/>.
/// <para>
/// In Domain rather than beside the validators that were its first callers: both bounds hold for
/// every row, so the EF configuration that sizes the column, the write validators that reject a bad
/// code and the read validators that cap a search term can all name the same number instead of each
/// carrying its own.
/// </para>
/// </summary>
public static class ProductCodeRules
{
    /// <summary>
    /// Shortest a product code may be.
    /// <para>
    /// Three, because that is the shortest a generated code's prefix can be: every seeded
    /// <c>Category.Code</c> is three letters and no endpoint creates or edits one, so a generated
    /// code is always <c>{3 letters}-{5 digits}</c> and this floor can never reject one. What it
    /// rejects is a hand-typed one or two characters, which nobody means as a product code and
    /// which turns every stray keystroke on a scan screen into a lookup.
    /// </para>
    /// <para>
    /// A real invariant, not create-only policy: create and update both enforce it, and both do so
    /// on the trimmed value they actually store. Checked before making it one — no row in the
    /// production or test database is shorter.
    /// </para>
    /// </summary>
    public const int MinLength = 3;

    /// <summary>The <c>Product.Code</c> column width, applied by <c>ProductConfiguration</c>.</summary>
    public const int MaxLength = 20;
}
