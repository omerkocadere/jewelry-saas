using KuyumSmart.Domain.Stores;
using KuyumSmart.Domain.Tenants;
using KuyumSmart.Domain.Users;

namespace KuyumSmart.Application.Users.Register;

/// <summary>
/// Command to register a new user with their first tenant and store.
/// Creates: Tenant → User (with TenantId) → Store (with TenantId)
/// </summary>
public sealed record RegisterUserCommand(
    string StoreName,
    string Email,
    string Password,
    string? FirstName = null,
    string? LastName = null,
    string? TenantName = null
) : ICommand<int>;

public sealed class RegisterUserCommandHandler(IUserManager userManager, IApplicationDbContext dbContext)
    : ICommandHandler<RegisterUserCommand, int>
{
    public async Task<Result<int>> Handle(RegisterUserCommand request, CancellationToken cancellationToken)
    {
        // Check if email already exists
        var existingUser = await userManager.FindByEmailAsync(request.Email);
        if (existingUser is not null)
        {
            return Result.Failure<int>(UserErrors.EmailAlreadyExists);
        }

        // Generate tenant name - use store name if not provided
        var tenantName = string.IsNullOrWhiteSpace(request.TenantName) ? request.StoreName : request.TenantName;

        // Use execution strategy to wrap transaction (required with EnableRetryOnFailure)
        var strategy = dbContext.Database.CreateExecutionStrategy();

        return await strategy.ExecuteAsync(async () =>
        {
            await using var transaction = await dbContext.BeginTransactionAsync(cancellationToken);

            try
            {
                // 1. Create Tenant first
                var tenant = new Tenant
                {
                    Name = tenantName,
                    IsActive = true,
                    ContactEmail = request.Email,
                };

                dbContext.Tenants.Add(tenant);
                await dbContext.SaveChangesAsync(cancellationToken);

                // 2. Create User with TenantId
                var createResult = await userManager.CreateUserWithTenantAsync(
                    request.Email,
                    request.Password,
                    tenant.Id,
                    request.FirstName ?? string.Empty,
                    request.LastName ?? string.Empty
                );

                if (createResult.IsFailure)
                {
                    await transaction.RollbackAsync(cancellationToken);
                    return Result.Failure<int>(createResult.Error);
                }

                var userId = createResult.Value;

                // 3. Assign Admin role (first user of tenant is admin)
                var roleResult = await userManager.AddToRoleAsync(userId, Roles.Admin);
                if (roleResult.IsFailure)
                {
                    await transaction.RollbackAsync(cancellationToken);
                    return Result.Failure<int>(UserErrors.RoleAssignmentFailed);
                }

                // 4. Create Store with TenantId
                var store = new Store
                {
                    Name = request.StoreName,
                    TenantId = tenant.Id,
                    IsActive = true,
                };

                dbContext.Stores.Add(store);
                await dbContext.SaveChangesAsync(cancellationToken);

                await transaction.CommitAsync(cancellationToken);

                return userId;
            }
            catch
            {
                await transaction.RollbackAsync(cancellationToken);
                throw;
            }
        });
    }
}
