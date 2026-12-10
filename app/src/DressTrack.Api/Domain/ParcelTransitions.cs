using System.Linq.Expressions;
using DressTrack.Api.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Query;

namespace DressTrack.Api.Domain;

public sealed record Transition(
    Guid ParcelId,
    ParcelStatus From,
    ParcelStatus To,
    Guid? ActorId,
    string? Reason = null,
    Expression<Func<Parcel, bool>>? Condition = null,
    Action<UpdateSettersBuilder<Parcel>>? Setters = null)
{
    public static Transition Issue(Guid parcelId, DateTimeOffset? arrivedAt, Guid operatorId,
        DateTimeOffset now) =>
        new(parcelId, ParcelStatus.AwaitingPickup, ParcelStatus.Issued, operatorId,
            Condition: p => p.StorageDeadline > now
                && p.FailedPickupAttempts < Parcel.MaxFailedPickupAttempts
                && p.ArrivedAt == arrivedAt);

    public static Transition ExpireStorage(Guid parcelId, DateTimeOffset now) =>
        new(parcelId, ParcelStatus.AwaitingPickup, ParcelStatus.Returning, ActorId: null,
            Reason: nameof(ReturnReason.StorageExpired),
            Condition: p => p.StorageDeadline <= now,
            Setters: s => s.SetProperty(p => p.ReturnReason, ReturnReason.StorageExpired));
}

public sealed class ParcelTransitions(AppDbContext db, TimeProvider clock)
{
    public async Task<bool> TryApplyAsync(Transition transition, CancellationToken ct = default)
    {
        await using var dbTransaction = await db.Database.BeginTransactionAsync(ct);

        var target = db.Parcels.Where(p => p.Id == transition.ParcelId && p.Status == transition.From);
        if (transition.Condition is not null)
        {
            target = target.Where(transition.Condition);
        }

        var updatedRows = await target.ExecuteUpdateAsync(setters =>
        {
            setters.SetProperty(p => p.Status, transition.To);
            transition.Setters?.Invoke(setters);
        }, ct);

        if (updatedRows != 1)
        {
            await dbTransaction.RollbackAsync(ct);
            return false;
        }

        db.StatusChanges.Add(new ParcelStatusChange
        {
            ParcelId = transition.ParcelId,
            FromStatus = transition.From,
            ToStatus = transition.To,
            ChangedBy = transition.ActorId,
            ChangedAt = clock.GetUtcNow(),
            Reason = transition.Reason
        });
        await db.SaveChangesAsync(ct);
        await dbTransaction.CommitAsync(ct);
        return true;
    }
}
