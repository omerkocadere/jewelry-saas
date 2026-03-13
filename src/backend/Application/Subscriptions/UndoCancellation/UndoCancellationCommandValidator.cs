namespace KuyumSmart.Application.Subscriptions.UndoCancellation;

public sealed class UndoCancellationCommandValidator : AbstractValidator<UndoCancellationCommand>
{
    public UndoCancellationCommandValidator()
    {
        RuleFor(x => x.TenantId).GreaterThan(0);
    }
}
