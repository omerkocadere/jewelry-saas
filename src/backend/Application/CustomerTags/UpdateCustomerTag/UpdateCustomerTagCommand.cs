using KuyumSmart.Domain.Customers;

namespace KuyumSmart.Application.CustomerTags.UpdateCustomerTag;

/// <summary>Renames or recolours a customer label.</summary>
public sealed record UpdateCustomerTagCommand(int Id, string Name, string? Color)
    : ICommand,
        ITenantScoped,
        ICacheInvalidating
{
    IReadOnlyCollection<string> ICacheInvalidating.InvalidationTags => [CacheTags.CustomerTags];
}

internal sealed class UpdateCustomerTagCommandHandler(IApplicationDbContext context)
    : ICommandHandler<UpdateCustomerTagCommand>
{
    public async Task<Result> Handle(UpdateCustomerTagCommand request, CancellationToken cancellationToken)
    {
        var tag = await context.CustomerTags.FirstOrDefaultAsync(t => t.Id == request.Id, cancellationToken);

        if (tag is null)
            return Result.Failure(CustomerErrors.TagNotFound(request.Id));

        var name = request.Name.Trim();

        if (name != tag.Name && await context.CustomerTags.AnyAsync(t => t.Name == name, cancellationToken))
            return Result.Failure(CustomerErrors.TagNameAlreadyExists(name));

        tag.Name = name;
        tag.Color = request.Color?.Trim();

        await context.SaveChangesAsync(cancellationToken);

        return Result.Success();
    }
}
