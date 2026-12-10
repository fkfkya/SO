using System.Security.Claims;
using System.Security.Cryptography;
using DressTrack.Api.Access;
using DressTrack.Api.Auth;
using DressTrack.Api.Domain;
using Microsoft.EntityFrameworkCore;

namespace DressTrack.Api.Endpoints;

public static class ParcelCommandEndpoints
{
    private const string TrackingAlphabet = "0123456789ABCDEFGHJKLMNPQRSTUVWXYZ";
    private const int TrackingSuffixLength = 10;
    private const string WrongRoleMessage = "Действие недоступно для вашей роли";
    private const string WrongStatusMessage = "Переход недопустим в текущем статусе посылки";

    public static void MapParcelCommands(this RouteGroupBuilder parcels)
    {
        parcels.MapPost("/", CreateAsync);
        parcels.MapPut("/{id:guid}", UpdateAsync);
        parcels.MapPost("/{id:guid}/ship", (Guid id, ClaimsPrincipal principal,
            [AsParameters] ParcelServices services) =>
            MoveAsync(id, principal, services, Role.Seller, ParcelStatus.Created, ParcelStatus.Shipped));
        parcels.MapPost("/{id:guid}/cancel", (Guid id, ClaimsPrincipal principal,
            [AsParameters] ParcelServices services) =>
            MoveAsync(id, principal, services, Role.Seller, ParcelStatus.Created, ParcelStatus.Cancelled));
        parcels.MapPost("/{id:guid}/returned", (Guid id, ClaimsPrincipal principal,
            [AsParameters] ParcelServices services) =>
            MoveAsync(id, principal, services, Role.Seller, ParcelStatus.Returning,
                ParcelStatus.ReturnedToSeller));
        parcels.MapPost("/{id:guid}/arrive", ArriveAsync);
        parcels.MapPost("/{id:guid}/issue", IssueAsync);
        parcels.MapPost("/{id:guid}/return", ReturnAsync);
    }

    private static async Task<IResult> CreateAsync(CreateParcelRequest request,
        ClaimsPrincipal principal, [AsParameters] ParcelServices services)
    {
        var user = await CurrentUser.LoadAsync(principal, services.Db);
        if (user is null)
        {
            return Results.Unauthorized();
        }
        if (user is not { Role: Role.Seller, StoreId: int storeId })
        {
            return ParcelResponses.Forbidden(WrongRoleMessage);
        }

        var errors = ParcelRequestValidation.Validate(request);
        await ValidateBindingsAsync(errors, request.RecipientId, request.PickupPointId, services);
        if (errors.Count > 0)
        {
            return Results.ValidationProblem(errors);
        }

        var parcel = new Parcel(
            "DT-" + RandomNumberGenerator.GetString(TrackingAlphabet, TrackingSuffixLength),
            request.OrderNumber!.Trim(), storeId, request.RecipientId, request.PickupPointId,
            ParcelRequestValidation.ToItems(request.Items!), user.Id, services.Clock.GetUtcNow());
        services.Db.Parcels.Add(parcel);
        await services.Db.SaveChangesAsync();
        return Results.Created($"/parcels/{parcel.Id}", ParcelViews.For(parcel, user, services.Codes));
    }

    private static async Task<IResult> UpdateAsync(Guid id, UpdateParcelRequest request,
        ClaimsPrincipal principal, [AsParameters] ParcelServices services)
    {
        var (failure, user, _) = await LoadTargetAsync(id, principal, services, Role.Seller);
        if (failure is not null)
        {
            return failure;
        }

        var errors = ParcelRequestValidation.Validate(request);
        await ValidateBindingsAsync(errors, request.RecipientId, request.PickupPointId, services);
        if (errors.Count > 0)
        {
            return Results.ValidationProblem(errors);
        }

        var db = services.Db;
        await using var dbTransaction = await db.Database.BeginTransactionAsync();
        var updatedRows = await db.Parcels
            .Where(p => p.Id == id && p.Status == ParcelStatus.Created)
            .ExecuteUpdateAsync(s => s
                .SetProperty(p => p.RecipientId, request.RecipientId)
                .SetProperty(p => p.PickupPointId, request.PickupPointId));
        if (updatedRows != 1)
        {
            await dbTransaction.RollbackAsync();
            return ParcelResponses.Conflict("Посылку можно менять только в статусе «Создано»");
        }

        await db.ParcelItems.Where(i => i.ParcelId == id).ExecuteDeleteAsync();
        var items = ParcelRequestValidation.ToItems(request.Items!);
        items.ForEach(item => item.ParcelId = id);
        db.ParcelItems.AddRange(items);
        await db.SaveChangesAsync();
        await dbTransaction.CommitAsync();
        return await ParcelResponses.ViewAsync(id, user!, services);
    }

    private static async Task<IResult> ArriveAsync(Guid id, ArriveRequest request,
        ClaimsPrincipal principal, [AsParameters] ParcelServices services)
    {
        var (failure, user, _) = await LoadTargetAsync(id, principal, services, Role.Operator);
        if (failure is not null)
        {
            return failure;
        }
        var errors = ParcelRequestValidation.Validate(request);
        if (errors.Count > 0)
        {
            return Results.ValidationProblem(errors);
        }

        var now = services.Clock.GetUtcNow();
        var storageCell = request.StorageCell!.Trim();
        var applied = await services.Transitions.TryApplyAsync(new Transition(
            id, ParcelStatus.Shipped, ParcelStatus.AwaitingPickup, user!.Id,
            Setters: s => s
                .SetProperty(p => p.StorageCell, storageCell)
                .SetProperty(p => p.ArrivedAt, now)
                .SetProperty(p => p.StorageDeadline, now + Parcel.StoragePeriod)
                .SetProperty(p => p.FailedPickupAttempts, 0)));
        return applied
            ? await ParcelResponses.ViewAsync(id, user, services)
            : ParcelResponses.Conflict(WrongStatusMessage);
    }

    private static async Task<IResult> IssueAsync(Guid id, IssueRequest request,
        ClaimsPrincipal principal, [AsParameters] ParcelServices services)
    {
        var (failure, user, parcel) = await LoadTargetAsync(id, principal, services, Role.Operator);
        if (failure is not null)
        {
            return failure;
        }

        var now = services.Clock.GetUtcNow();
        if (parcel!.Status != ParcelStatus.AwaitingPickup || parcel.IsStorageExpired(now))
        {
            return ParcelResponses.Conflict(WrongStatusMessage);
        }
        if (parcel.IsPickupBlocked)
        {
            return ParcelResponses.Forbidden("Выдача заблокирована после неверных кодов");
        }
        if (!services.Codes.Matches(parcel, request.Code))
        {
            await RegisterFailedPickupAsync(id, request.Code, services);
            return ParcelResponses.Forbidden("Неверный код получения");
        }

        var applied = await services.Transitions.TryApplyAsync(
            Transition.Issue(id, parcel.ArrivedAt, user!.Id, now));
        return applied
            ? await ParcelResponses.ViewAsync(id, user, services)
            : ParcelResponses.Conflict(WrongStatusMessage);
    }

    private static async Task<IResult> ReturnAsync(Guid id, ReturnRequest request,
        ClaimsPrincipal principal, [AsParameters] ParcelServices services)
    {
        var (failure, user, _) = await LoadTargetAsync(id, principal, services, Role.Operator);
        if (failure is not null)
        {
            return failure;
        }
        var errors = ParcelRequestValidation.Validate(request);
        if (errors.Count > 0)
        {
            return Results.ValidationProblem(errors);
        }

        var reason = request.Reason!.Value;
        var comment = string.IsNullOrWhiteSpace(request.Comment) ? null : request.Comment.Trim();
        var applied = await services.Transitions.TryApplyAsync(new Transition(
            id, ParcelStatus.AwaitingPickup, ParcelStatus.Returning, user!.Id, reason.ToString(),
            Setters: s => s
                .SetProperty(p => p.ReturnReason, reason)
                .SetProperty(p => p.ReturnComment, comment)));
        return applied
            ? await ParcelResponses.ViewAsync(id, user, services)
            : ParcelResponses.Conflict(WrongStatusMessage);
    }

    private static async Task<IResult> MoveAsync(Guid id, ClaimsPrincipal principal,
        ParcelServices services, Role requiredRole, ParcelStatus from, ParcelStatus to)
    {
        var (failure, user, _) = await LoadTargetAsync(id, principal, services, requiredRole);
        if (failure is not null)
        {
            return failure;
        }
        var applied = await services.Transitions.TryApplyAsync(new Transition(id, from, to, user!.Id));
        return applied
            ? await ParcelResponses.ViewAsync(id, user, services)
            : ParcelResponses.Conflict(WrongStatusMessage);
    }

    private static async Task<(IResult? Failure, User? User, Parcel? Parcel)> LoadTargetAsync(
        Guid id, ClaimsPrincipal principal, ParcelServices services, Role requiredRole)
    {
        var user = await CurrentUser.LoadAsync(principal, services.Db);
        if (user is null)
        {
            return (Results.Unauthorized(), null, null);
        }
        var parcel = await services.Db.Parcels.AsNoTracking()
            .VisibleTo(user)
            .SingleOrDefaultAsync(p => p.Id == id);
        if (parcel is null)
        {
            return (Results.NotFound(), user, null);
        }
        return user.Role == requiredRole
            ? (null, user, parcel)
            : (ParcelResponses.Forbidden(WrongRoleMessage), user, parcel);
    }

    private static async Task ValidateBindingsAsync(Dictionary<string, string[]> errors,
        Guid recipientId, int pickupPointId, ParcelServices services)
    {
        var recipientIsBuyer = await services.Db.Users
            .AnyAsync(u => u.Id == recipientId && u.Role == Role.Buyer);
        if (!recipientIsBuyer)
        {
            errors["recipientId"] = ["Получатель должен быть существующим покупателем"];
        }
        if (!await services.Db.PickupPoints.AnyAsync(p => p.Id == pickupPointId))
        {
            errors["pickupPointId"] = ["Пункт выдачи не найден"];
        }
    }

    private static async Task RegisterFailedPickupAsync(Guid id, string? presentedCode,
        ParcelServices services)
    {
        if (string.IsNullOrEmpty(presentedCode))
        {
            return;
        }
        await services.Db.Parcels
            .Where(p => p.Id == id && p.Status == ParcelStatus.AwaitingPickup
                && p.FailedPickupAttempts < Parcel.MaxFailedPickupAttempts)
            .ExecuteUpdateAsync(s => s.SetProperty(p => p.FailedPickupAttempts,
                p => p.FailedPickupAttempts + 1));
    }
}
