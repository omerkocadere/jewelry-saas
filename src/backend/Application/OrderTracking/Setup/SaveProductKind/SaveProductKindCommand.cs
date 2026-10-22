using KuyumSmart.Domain.OrderTracking;

namespace KuyumSmart.Application.OrderTracking.Setup.SaveProductKind;

/// <summary>Adds a kind of piece (Kolye, Yüzük …), or renames one. Answers its id.</summary>
public sealed record SaveProductKindCommand(int? Id, string Name, int SortOrder) : ICommand<int>, ITenantScoped;

internal sealed class SaveProductKindCommandHandler(IApplicationDbContext context)
    : ICommandHandler<SaveProductKindCommand, int>
{
    public async Task<Result<int>> Handle(SaveProductKindCommand request, CancellationToken cancellationToken)
    {
        var name = request.Name.Trim();
        if (await context.OrderProductKinds.AnyAsync(k => k.Name == name && k.Id != request.Id, cancellationToken))
            return Result.Failure<int>(OrderTrackingErrors.DuplicateName);

        OrderProductKind kind;
        if (request.Id is { } id)
        {
            var found = await context.OrderProductKinds.FirstOrDefaultAsync(k => k.Id == id, cancellationToken);
            if (found is null)
                return Result.Failure<int>(OrderTrackingErrors.KindNotFound);
            kind = found;
            kind.Rename(name, request.SortOrder);
        }
        else
        {
            kind = OrderProductKind.Create(name, request.SortOrder);
            context.OrderProductKinds.Add(kind);
        }

        await context.SaveChangesAsync(cancellationToken);
        return kind.Id;
    }
}
