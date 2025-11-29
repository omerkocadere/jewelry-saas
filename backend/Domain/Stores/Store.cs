namespace KuyumSmart.Domain.Stores;

/// <summary>
/// Store entity. A user can have zero, one, or multiple stores (jewelry shops).
/// </summary>
public class Store : FullAuditableEntity<int>
{
    /// <summary>
    /// Store name.
    /// </summary>
    public string Name { get; set; } = string.Empty;

    /// <summary>
    /// Owner user ID (AspNetUsers.Id foreign key).
    /// </summary>
    public int UserId { get; set; }

    /// <summary>
    /// Owner user navigation property.
    /// </summary>
    public virtual IUser? User { get; set; }
}
