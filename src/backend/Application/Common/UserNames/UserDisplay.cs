namespace KuyumSmart.Application.Common.UserNames;

/// <summary>A resolved user's display name, paired with whether that account has since been deleted.</summary>
public sealed record UserDisplay(string DisplayName, bool IsDeleted);
