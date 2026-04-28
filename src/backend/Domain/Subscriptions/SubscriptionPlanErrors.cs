namespace KuyumSmart.Domain.Subscriptions;

public static class SubscriptionPlanErrors
{
    public static readonly Error NotFound = Error.NotFound(
        "SubscriptionPlan.Get.NotFound",
        "Subscription plan not found."
    );

    public static readonly Error Inactive = Error.Validation(
        "SubscriptionPlan.Assign.Inactive",
        "Selected subscription plan is inactive and cannot be assigned to new subscriptions."
    );

    public static Error NameAlreadyExists(string name) =>
        Error.Conflict("SubscriptionPlan.Create.NameExists", "A subscription plan named '{0}' already exists.", name);
}
