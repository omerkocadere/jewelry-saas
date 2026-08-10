namespace KuyumSmart.Domain.Products;

/// <summary>
/// The length bounds on <see cref="Product.Code"/>.
/// <para>
/// In Domain rather than beside the validators that were its first callers: both bounds hold for
/// every row, so the EF configuration that sizes the column, the write validators that reject a bad
/// code and the read validators that cap a search term can all name the same number instead of each
/// carrying its own.
/// </para>
/// <para>
/// <b>This is the source of truth, and it has one hand-kept mirror:</b>
/// <c>angular/src/app/core/constants/product-code.constants.ts</c>. Orval generates types, not value
/// constants, so the frontend cannot derive these — change them here first, then there. The backend
/// validator is authoritative regardless; a stale mirror only costs the user a 400 it could have
/// caught in the form.
/// </para>
/// </summary>
public static class ProductCodeRules
{
    /// <summary>
    /// Shortest a product code may be.
    /// <para>
    /// Three, because that is the shortest a generated code's prefix can be: every seeded
    /// <c>Category.Code</c> is three letters and no endpoint creates or edits one, so a generated
    /// code is always <c>{3 letters}{5 digits}</c> and this floor can never reject one. What it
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

    /// <summary>
    /// Longest a product code may be — both the <c>Product.Code</c> column width applied by
    /// <c>ProductConfiguration</c> and the cap the write validators enforce.
    /// <para>
    /// Nine, because that is the longest code this system has ever generated: the retired
    /// <c>{3 letters}-{5 digits}</c> format. Codes generated now are eight (<c>YZK00001</c>), and the
    /// sequence would have to pass 99 999 in one tenant's category to need a ninth — so nine holds
    /// every generated code, past and present, with a character to spare.
    /// </para>
    /// <para>
    /// It is also what the hang tag can carry. A 65 mm RFID label puts the DataMatrix at x=160 dots
    /// with the code line starting at x=37, so a long hand-typed code prints over the symbol; the
    /// cap keeps the data inside what the label can render rather than leaving the renderer to
    /// truncate after the fact.
    /// </para>
    /// <para>
    /// Was 20. Lowering a column width is not a free migration — SQL Server refuses the ALTER
    /// outright if any row is longer, so check <c>SELECT COUNT(*) FROM Products WHERE LEN(Code) > 9</c>
    /// before deploying this to an environment whose products predate it.
    /// </para>
    /// </summary>
    public const int MaxLength = 9;
}
