using KuyumSmart.Domain.OrderTracking;

namespace KuyumSmart.Application.OrderTracking.Dhl;

/// <summary>A parcel of DHL's export as its order takes it (<see cref="TrackedOrder.TakeDhlParcel"/>), and as the matching rules read it.</summary>
internal static class DhlParcelStates
{
    /// <summary>
    /// The parcel's days as instants — each the tenant's midnight of DHL's day, the export carrying no time — beside its
    /// step and sentence. The returned day is the order's only once the parcel is returned: on its way back, the order
    /// is still shipped.
    /// </summary>
    public static DhlParcelState Of(DhlParcel parcel) =>
        new(
            parcel.TrackingNumber,
            parcel.ShippedOn.AtTenantMidnight(),
            parcel.DeliveredOn?.AtTenantMidnight(),
            parcel.Step == CarrierStep.Returned ? parcel.ReturnedOn?.AtTenantMidnight() : null,
            parcel.Step,
            parcel.StatusText
        );

    /// <summary>The parcel as the matching rules read it (<see cref="DhlMatching.Suggest"/>): the row it was kept from.</summary>
    public static DhlParcelData DataOf(DhlParcel parcel) =>
        new(
            parcel.TrackingNumber,
            parcel.ShippedOn,
            parcel.Reference,
            parcel.RecipientName,
            parcel.City,
            parcel.DoorAmount,
            parcel.StatusText,
            parcel.ShortStatus,
            parcel.DeliveredOn,
            parcel.ReturnStartedOn,
            parcel.ReturnedOn,
            parcel.Source
        );
}
