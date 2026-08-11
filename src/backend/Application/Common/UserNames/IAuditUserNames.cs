namespace KuyumSmart.Application.Common.UserNames;

/// <summary>
/// Marks a DTO that carries audit user name fields populated after pagination.
/// Implemented by any DTO that needs CreatedBy/LastModifiedBy full-name enrichment.
/// </summary>
/// <remarks>
/// Each name is paired with a deleted flag rather than being dropped or decorated server-side: the
/// name is data, "this account no longer exists" is presentation, and only the client knows whether
/// it has room for an icon (a table), a suffix (a spreadsheet cell) or neither.
/// </remarks>
public interface IAuditUserNames
{
    int? CreatedBy { get; }
    string? CreatedByFullName { get; set; }
    bool CreatedByIsDeleted { get; set; }
    int? LastModifiedBy { get; }
    string? LastModifiedByFullName { get; set; }
    bool LastModifiedByIsDeleted { get; set; }
}
