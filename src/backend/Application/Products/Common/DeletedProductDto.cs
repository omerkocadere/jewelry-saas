using System.Text.Json.Serialization;
using KuyumSmart.Application.Common.UserNames;

namespace KuyumSmart.Application.Products.Common;

public class DeletedProductDto : IAuditUserNames
{
    public int Id { get; set; }
    public int RemainingDays { get; set; }
    public bool CanRestore { get; set; }
    public string Code { get; set; } = string.Empty;

    [JsonIgnore]
    public string CategoryCode { get; set; } = string.Empty;
    public string CategoryName { get; set; } = string.Empty;
    public string? MainImageUrl { get; set; }
    public string StoreName { get; set; } = string.Empty;
    public DateTimeOffset TrashedAt { get; set; }
    public string? ShortCode { get; set; }
    public DateTimeOffset Created { get; set; }
    public int? CreatedBy { get; set; }
    public string? CreatedByFullName { get; set; }
    public bool CreatedByIsDeleted { get; set; }
    public DateTimeOffset? LastModified { get; set; }
    public int? LastModifiedBy { get; set; }
    public string? LastModifiedByFullName { get; set; }
    public bool LastModifiedByIsDeleted { get; set; }
}
