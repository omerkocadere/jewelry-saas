namespace KuyumSmart.Domain.Subscriptions;

public static class SubscriptionPlanErrors
{
    public static readonly Error NotFound = Error.NotFound(
        "SubscriptionPlan.Get.NotFound",
        "Subscription plan not found."
    );

    // Conflict (409): the plan exists and the request is well-formed, but the plan's current
    // state (inactive) is incompatible with assigning it — not a malformed-input (400) case.
    public static readonly Error Inactive = Error.Conflict(
        "SubscriptionPlan.Assign.Inactive",
        "Selected subscription plan is inactive and cannot be assigned to new subscriptions."
    );

    public static Error NameAlreadyExists(string name) =>
        Error.Conflict("SubscriptionPlan.Create.NameExists", "A subscription plan named '{0}' already exists.", name);
}
