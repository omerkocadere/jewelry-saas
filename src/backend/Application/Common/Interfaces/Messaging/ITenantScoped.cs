namespace KuyumSmart.Application.Common.Interfaces.Messaging;

/// <summary>
/// Marker interface for commands and queries that require tenant context validation.
/// Any request implementing this interface will automatically have its tenant context validated.
/// </summary>
public interface ITenantScoped { }
