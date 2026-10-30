namespace KuyumSmart.Application.Products.Common;

/// <summary>
/// The fiş a sold piece went out on — enough to name it and to reach it.
/// </summary>
/// <remarks>
/// <para><b>Custody, not money.</b> This says which document holds the piece and nothing about what
/// the tenant made — that is a figure of the whole fiş, read on the fiş, by whoever may see earnings. A
/// document number is not a cost and cannot be turned back into one, so this travels to every role —
/// which is the point: the seller who may revert a sale is precisely the one who has to be told that
/// this one is not theirs to revert.</para>
///
/// <para><b>Null means no fiş holds the piece</b> — one sold before every sale went through a fiş,
/// where the product row is the entire record and "Müsait Yap" is the whole undo.</para>
/// </remarks>
public sealed record SaleDocumentRefDto(int DocumentId, string DocumentNo);
