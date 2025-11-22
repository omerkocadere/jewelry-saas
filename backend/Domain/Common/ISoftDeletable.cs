namespace KuyumSmart.Domain.Common;

public interface ISoftDeletable
{
    bool IsDeleted { get; set; }
    DateTimeOffset? DeletedAt { get; set; }
    int? DeletedBy { get; set; }
}
