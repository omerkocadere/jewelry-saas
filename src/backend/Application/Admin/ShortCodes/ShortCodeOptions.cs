using System.ComponentModel.DataAnnotations;

namespace KuyumSmart.Application.Admin.ShortCodes;

public class ShortCodeOptions
{
    public const string SectionName = "ShortCode";

    /// <summary>
    /// Minimum length of generated short codes.
    /// Default: 5 characters (balances brevity with collision resistance).
    /// </summary>
    [Range(4, 20, ErrorMessage = "MinLength 4 ile 20 arasında olmalıdır.")]
    public int MinLength { get; set; } = 5;
}
