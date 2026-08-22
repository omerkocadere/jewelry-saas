using KuyumSmart.Domain.Customers;

namespace KuyumSmart.Application.CustomerTags.CreateCustomerTag;

/// <summary>Creates a customer label the shop defines for itself — VIP, toptancı, düzenli.</summary>
public sealed record CreateCustomerTagCommand(string Name, string? Color)
    : ICommand<int>,
        ITenantScoped,
        ICacheInvalidating
{
    IReadOnlyCollection<string> ICacheInvalidating.InvalidationTags => [CacheTags.CustomerTags];
}

internal sealed class CreateCustomerTagCommandHandler(IApplicationDbContext context)
    : ICommandHandler<CreateCustomerTagCommand, int>
{
    public async Task<Result<int>> Handle(CreateCustomerTagCommand request, CancellationToken cancellationToken)
    {
        var name = request.Name.Trim();

        if (await context.CustomerTags.AnyAsync(t => t.Name == name, cancellationToken))
            return Result.Failure<int>(CustomerErrors.TagNameAlreadyExists(name));

        var tag = new CustomerTag { Name = name, Color = request.Color?.Trim() };

        context.CustomerTags.Add(tag);
        await context.SaveChangesAsync(cancellationToken);

        return Result.Success(tag.Id);
    }
}
