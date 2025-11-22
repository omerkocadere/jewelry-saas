namespace KuyumSmart.Application.Common.Interfaces;

using Microsoft.EntityFrameworkCore.Storage;

public interface IApplicationDbContext
{
    Task<int> SaveChangesAsync(CancellationToken cancellationToken = default);

    Task<IDbContextTransaction> BeginTransactionAsync(CancellationToken cancellationToken = default);
}
