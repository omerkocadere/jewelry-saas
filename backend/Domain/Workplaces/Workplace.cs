namespace KuyumSmart.Domain.Workplaces;

/// <summary>
/// Workplace entity. A user can have zero, one, or multiple workplaces.
/// </summary>
public class Workplace : FullAuditableEntity<int>
{
    /// <summary>
    /// Workplace name.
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
