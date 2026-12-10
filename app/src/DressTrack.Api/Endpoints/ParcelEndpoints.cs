using System.Security.Claims;
using DressTrack.Api.Access;
using DressTrack.Api.Auth;
using DressTrack.Api.Data;
using DressTrack.Api.Domain;
using Microsoft.EntityFrameworkCore;

namespace DressTrack.Api.Endpoints;

public readonly record struct ParcelServices(
    AppDbContext Db,
    ParcelTransitions Transitions,
    PickupCodes Codes,
    TimeProvider Clock);

public static class ParcelEndpoints
{
    public static void MapParcelEndpoints(this IEndpointRouteBuilder app)
    {
        var parcels = app.MapGroup("/parcels");
        parcels.MapGet("/", ListAsync);
        parcels.MapGet("/{id:guid}", GetAsync);
        parcels.MapGet("/{id:guid}/history", GetHistoryAsync);
        parcels.MapParcelCommands();
    }

    private static async Task<IResult> ListAsync(ClaimsPrincipal principal,
        [AsParameters] ParcelServices services)
    {
        var user = await CurrentUser.LoadAsync(principal, services.Db);
        if (user is null)
        {
            return Results.Unauthorized();
        }

        var visible = await services.Db.Parcels.AsNoTracking()
            .VisibleTo(user)
            .Include(p => p.Items)
            .OrderBy(p => p.TrackingNumber)
            .ToListAsync();
        return Results.Ok(visible.Select(p => ParcelViews.For(p, user, services.Codes)));
    }

    private static async Task<IResult> GetAsync(Guid id, ClaimsPrincipal principal,
        [AsParameters] ParcelServices services)
    {
        var user = await CurrentUser.LoadAsync(principal, services.Db);
        if (user is null)
        {
            return Results.Unauthorized();
        }
        return await ParcelResponses.ViewAsync(id, user, services);
    }

    private static async Task<IResult> GetHistoryAsync(Guid id, ClaimsPrincipal principal,
        AppDbContext db)
    {
        var user = await CurrentUser.LoadAsync(principal, db);
        if (user is null)
        {
            return Results.Unauthorized();
        }

        var parcel = await db.Parcels.AsNoTracking()
            .VisibleTo(user)
            .Include(p => p.History)
            .SingleOrDefaultAsync(p => p.Id == id);
        return parcel is null
            ? Results.NotFound()
            : Results.Ok(parcel.History.OrderBy(c => c.Id).Select(ParcelViews.ForChange));
    }
}

public static class ParcelResponses
{
    public static async Task<IResult> ViewAsync(Guid id, User user, ParcelServices services)
    {
        var parcel = await services.Db.Parcels.AsNoTracking()
            .VisibleTo(user)
            .Include(p => p.Items)
            .SingleOrDefaultAsync(p => p.Id == id);
        return parcel is null
            ? Results.NotFound()
            : Results.Ok(ParcelViews.For(parcel, user, services.Codes));
    }

    public static IResult Forbidden(string detail) =>
        Results.Problem(detail, statusCode: StatusCodes.Status403Forbidden);

    public static IResult Conflict(string detail) =>
        Results.Problem(detail, statusCode: StatusCodes.Status409Conflict);
}
