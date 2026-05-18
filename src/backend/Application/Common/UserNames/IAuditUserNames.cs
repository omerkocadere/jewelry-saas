namespace KuyumSmart.Application.Common.UserNames;

/// <summary>
/// Marks a DTO that carries audit user name fields populated after pagination.
/// Implemented by any DTO that needs CreatedBy/LastModifiedBy full-name enrichment.
/// </summary>
public interface IAuditUserNames
{
    int? CreatedBy { get; }
    string? CreatedByFullName { get; set; }
    int? LastModifiedBy { get; }
    string? LastModifiedByFullName { get; set; }
}
