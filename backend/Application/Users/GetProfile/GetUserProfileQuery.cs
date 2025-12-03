using KuyumSmart.Application.Common.Interfaces.Messaging;
using KuyumSmart.Application.Users.Common;

namespace KuyumSmart.Application.Users.GetProfile;

/// <summary>
/// Query to get the current user's profile information.
/// Requires authenticated user context.
/// </summary>
public sealed record GetUserProfileQuery : IQuery<UserProfileDto>;
