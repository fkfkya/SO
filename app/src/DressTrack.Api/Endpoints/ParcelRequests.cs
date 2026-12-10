using DressTrack.Api.Data;
using DressTrack.Api.Domain;

namespace DressTrack.Api.Endpoints;

public record ItemRequest(string? Name, string? Size, int Quantity, decimal Price);

public record CreateParcelRequest(string? OrderNumber, Guid RecipientId, int PickupPointId,
    IReadOnlyList<ItemRequest>? Items);

public record UpdateParcelRequest(Guid RecipientId, int PickupPointId, IReadOnlyList<ItemRequest>? Items);

public record ArriveRequest(string? StorageCell);

public record IssueRequest(string? Code);

public record ReturnRequest(ReturnReason? Reason, string? Comment);

public static class ParcelRequestValidation
{
    public const int MaxItems = 50;
    public const int MaxQuantity = 100;
    public const decimal MaxPrice = 1_000_000m;

    public static Dictionary<string, string[]> Validate(CreateParcelRequest request)
    {
        var errors = ValidateItems(request.Items);
        RequireText(errors, "orderNumber", request.OrderNumber, AppDbContext.MaxShortTextLength);
        return errors;
    }

    public static Dictionary<string, string[]> Validate(UpdateParcelRequest request) =>
        ValidateItems(request.Items);

    public static Dictionary<string, string[]> Validate(ArriveRequest request)
    {
        var errors = new Dictionary<string, string[]>();
        RequireText(errors, "storageCell", request.StorageCell, AppDbContext.MaxShortTextLength);
        return errors;
    }

    public static Dictionary<string, string[]> Validate(ReturnRequest request)
    {
        var errors = new Dictionary<string, string[]>();
        if (request.Reason is not { } reason || !Enum.IsDefined(reason)
            || reason == ReturnReason.StorageExpired)
        {
            errors["reason"] = ["Причина недоступна для оператора"];
        }
        if (request.Comment is { Length: > AppDbContext.MaxCommentLength })
        {
            errors["comment"] = [$"Не длиннее {AppDbContext.MaxCommentLength} символов"];
        }
        return errors;
    }

    public static List<ParcelItem> ToItems(IReadOnlyList<ItemRequest> items) =>
        items.Select(i => new ParcelItem
        {
            Name = i.Name!.Trim(),
            Size = i.Size!.Trim(),
            Quantity = i.Quantity,
            Price = i.Price
        }).ToList();

    private static Dictionary<string, string[]> ValidateItems(IReadOnlyList<ItemRequest>? items)
    {
        var errors = new Dictionary<string, string[]>();
        if (items is null || items.Count is 0 or > MaxItems)
        {
            errors["items"] = [$"От 1 до {MaxItems} позиций"];
            return errors;
        }
        for (var index = 0; index < items.Count; index++)
        {
            var item = items[index];
            RequireText(errors, $"items[{index}].name", item.Name, AppDbContext.MaxNameLength);
            RequireText(errors, $"items[{index}].size", item.Size, AppDbContext.MaxShortTextLength);
            if (item.Quantity is < 1 or > MaxQuantity)
            {
                errors[$"items[{index}].quantity"] = [$"От 1 до {MaxQuantity}"];
            }
            if (item.Price is < 0 or > MaxPrice)
            {
                errors[$"items[{index}].price"] = [$"От 0 до {MaxPrice}"];
            }
        }
        return errors;
    }

    private static void RequireText(Dictionary<string, string[]> errors, string field, string? value,
        int maxLength)
    {
        if (string.IsNullOrWhiteSpace(value) || value.Trim().Length > maxLength)
        {
            errors[field] = [$"Обязательно, не длиннее {maxLength} символов"];
        }
    }
}
