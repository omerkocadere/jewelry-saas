using KuyumSmart.Application.Subscriptions.Create;
using KuyumSmart.Domain.Stores;
using KuyumSmart.Domain.Subscriptions;
using KuyumSmart.Domain.Tenants;
using KuyumSmart.Domain.Users;

namespace KuyumSmart.Application.Users.Register;

/// <summary>
/// Command to register a new user with their first tenant and store.
/// Creates: Tenant → User (with TenantId) → Store (with TenantId) → Trial Subscription
/// </summary>
public sealed record RegisterUserCommand(
    string StoreName,
    string Email,
    string Password,
    DisplayCurrency PreferredCurrency = DisplayCurrency.TRY,
    string? FirstName = null,
    string? LastName = null,
    string? TenantName = null
) : ICommand<int>;

public sealed class RegisterUserCommandHandler(
    IUserManager userManager,
    IApplicationDbContext dbContext,
    ISender sender
) : ICommandHandler<RegisterUserCommand, int>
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

        // Check if tenant name already exists
        var tenantExists = await dbContext.Tenants.AnyAsync(t => t.Name == tenantName, cancellationToken);

        if (tenantExists)
        {
            return Result.Failure<int>(TenantErrors.NameAlreadyExists);
        }

        // Use execution strategy to wrap transaction (required with EnableRetryOnFailure)
        var strategy = dbContext.Database.CreateExecutionStrategy();

        return await strategy.ExecuteAsync(async () =>
        {
            await using var transaction = await dbContext.BeginTransactionAsync(cancellationToken);

            // 1. Create Tenant first
            var tenant = new Tenant
            {
                Name = tenantName,
                ContactEmail = request.Email,
                PreferredCurrency = request.PreferredCurrency,
            };

            dbContext.Tenants.Add(tenant);
            await dbContext.SaveChangesAsync(cancellationToken);

            // 2. Create User with TenantId
            var createResult = await userManager.CreateUserAsync(
                request.Email,
                request.Password,
                request.FirstName ?? string.Empty,
                request.LastName ?? string.Empty,
                null,
                tenant.Id
            );

            if (createResult.IsFailure)
            {
                return Result.Failure<int>(createResult.Error);
            }

            var user = createResult.Value;

            // 3. Assign Admin role (first user of tenant is admin)
            var roleResult = await userManager.AddToRoleAsync(user, Roles.TenantAdmin);
            if (roleResult.IsFailure)
            {
                return Result.Failure<int>(UserErrors.RoleAssignmentFailed);
            }

            // 4. Create Store with TenantId
            var store = new Store { Name = request.StoreName, TenantId = tenant.Id };

            dbContext.Stores.Add(store);
            await dbContext.SaveChangesAsync(cancellationToken);

            // 5. Create trial subscription (Basic plan, Monthly billing)
            var createSubscriptionCommand = new CreateSubscriptionCommand(
                TenantId: tenant.Id,
                Plan: SubscriptionPlan.Basic,
                BillingCycle: BillingCycle.Monthly,
                IsTrial: true
            );

            var subscriptionResult = await sender.Send(createSubscriptionCommand, cancellationToken);
            if (subscriptionResult.IsFailure)
            {
                return Result.Failure<int>(subscriptionResult.Error);
            }

            await transaction.CommitAsync(cancellationToken);

            return user.Id;
        });
    }
}
