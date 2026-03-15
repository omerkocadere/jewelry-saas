using System.ComponentModel.DataAnnotations;

namespace KuyumSmart.Infrastructure.Services.Label;

public class LabelOptions
{
    public const string SectionName = "Label";

    /// <summary>
    /// Public base URL prepended to short codes when generating QR codes on labels.
    /// Example: "https://kuyumsmart.azurewebsites.net" → QR encodes "https://kuyumsmart.azurewebsites.net/p/{shortCode}"
    /// </summary>
    [Required]
    [Url]
    public string PublicBaseUrl { get; set; } = "https://kuyumsmart.azurewebsites.net/";
}
