using DressTrack.Api.Auth;
using DressTrack.Api.Domain;

namespace DressTrack.Api.Endpoints;

public record ItemView(string Name, string Size, int Quantity, decimal Price);

public record OperatorItemView(string Name, string Size, int Quantity);

public record SellerParcelView(Guid Id, string TrackingNumber, string OrderNumber, int StoreId,
    Guid RecipientId, int PickupPointId, ParcelStatus Status, string? StorageCell,
    DateTimeOffset? StorageDeadline, ReturnReason? ReturnReason, string? ReturnComment,
    IReadOnlyList<ItemView> Items);

public record BuyerParcelView(Guid Id, string TrackingNumber, string OrderNumber, int StoreId,
    int PickupPointId, ParcelStatus Status, DateTimeOffset? StorageDeadline, string? PickupCode,
    IReadOnlyList<ItemView> Items);

public record OperatorParcelView(Guid Id, string TrackingNumber, Guid RecipientId,
    int PickupPointId, ParcelStatus Status, string? StorageCell,
    DateTimeOffset? StorageDeadline, bool PickupBlocked, IReadOnlyList<OperatorItemView> Items);

public record StatusChangeView(ParcelStatus? From, ParcelStatus To, Guid? ChangedBy,
    DateTimeOffset ChangedAt, string? Reason);

public static class ParcelViews
{
    public static object For(Parcel parcel, User viewer, PickupCodes codes) => viewer.Role switch
    {
        Role.Operator => ForOperator(parcel),
        Role.Buyer => ForBuyer(parcel, codes),
        _ => ForSeller(parcel)
    };

    public static StatusChangeView ForChange(ParcelStatusChange c) =>
        new(c.FromStatus, c.ToStatus, c.ChangedBy, c.ChangedAt, c.Reason);

    private static SellerParcelView ForSeller(Parcel p) =>
        new(p.Id, p.TrackingNumber, p.OrderNumber, p.StoreId, p.RecipientId, p.PickupPointId,
            p.Status, p.StorageCell, p.StorageDeadline, p.ReturnReason, p.ReturnComment, PricedItems(p));

    private static BuyerParcelView ForBuyer(Parcel p, PickupCodes codes) =>
        new(p.Id, p.TrackingNumber, p.OrderNumber, p.StoreId, p.PickupPointId, p.Status,
            p.StorageDeadline, codes.For(p), PricedItems(p));

    private static OperatorParcelView ForOperator(Parcel p) =>
        new(p.Id, p.TrackingNumber, p.RecipientId, p.PickupPointId, p.Status, p.StorageCell,
            p.StorageDeadline, p.IsPickupBlocked,
            p.Items.Select(i => new OperatorItemView(i.Name, i.Size, i.Quantity)).ToList());

    private static List<ItemView> PricedItems(Parcel p) =>
        p.Items.Select(i => new ItemView(i.Name, i.Size, i.Quantity, i.Price)).ToList();
}
