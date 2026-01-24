namespace KuyumSmart.Application.Subscriptions.Update;

public sealed class UpdateSubscriptionCommandValidator : AbstractValidator<UpdateSubscriptionCommand>
{
    public UpdateSubscriptionCommandValidator()
    {
        RuleFor(x => x.TenantId).GreaterThan(0).WithMessage("TenantId geçerli olmalıdır.");

        RuleFor(x => x.NewPlan)
            .IsInEnum()
            .When(x => x.NewPlan != default)
            .WithMessage("Geçerli bir plan seçilmelidir.");

        RuleFor(x => x.NewBillingCycle)
            .IsInEnum()
            .When(x => x.NewBillingCycle != default)
            .WithMessage("Geçerli bir faturalama döngüsü seçilmelidir.");
    }
}
