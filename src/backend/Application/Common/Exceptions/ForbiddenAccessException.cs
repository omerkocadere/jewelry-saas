namespace KuyumSmart.Application.Common.Exceptions;

/// <summary>
/// Exception thrown when an authenticated user lacks the required authorization for an operation.
/// Maps to HTTP 403 Forbidden — distinct from UnauthorizedAccessException (HTTP 401).
/// </summary>
public sealed class ForbiddenAccessException(string message) : Exception(message);
