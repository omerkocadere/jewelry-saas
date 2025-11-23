namespace KuyumSmart.Application.Common.Interfaces;

/// <summary>
/// Marker interface for DTOs used exclusively for stored procedure results.
/// Types implementing this interface will be automatically registered as keyless entities in EF Core.
/// </summary>
public interface IStoredProcedureDto { }
