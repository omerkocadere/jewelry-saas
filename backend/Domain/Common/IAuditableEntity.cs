namespace KuyumSmart.Domain.Common;

public interface IAuditableEntity
{
    DateTimeOffset Created { get; set; }
    int? CreatedBy { get; set; }
    DateTimeOffset? LastModified { get; set; }
    int? LastModifiedBy { get; set; }
}
