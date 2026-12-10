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
    Func<DateTimeOffset, Expression<Func<Parcel, bool>>>? ConditionAt = null,
    Action<UpdateSettersBuilder<Parcel>>? Setters = null)
{
    public static Transition Issue(Guid parcelId, DateTimeOffset? arrivedAt, Guid operatorId) =>
        new(parcelId, ParcelStatus.AwaitingPickup, ParcelStatus.Issued, operatorId,
            ConditionAt: appliedAt => p => p.StorageDeadline > appliedAt
                && p.FailedPickupAttempts < Parcel.MaxFailedPickupAttempts
                && p.ArrivedAt == arrivedAt);

    public static Transition ExpireStorage(Guid parcelId) =>
        new(parcelId, ParcelStatus.AwaitingPickup, ParcelStatus.Returning, ActorId: null,
            Reason: nameof(ReturnReason.StorageExpired),
            ConditionAt: appliedAt => p => p.StorageDeadline <= appliedAt,
            Setters: s => s.SetProperty(p => p.ReturnReason, ReturnReason.StorageExpired));
}

public sealed class ParcelTransitions(AppDbContext db, TimeProvider clock)
{
    public async Task<bool> TryApplyAsync(Transition transition, CancellationToken ct = default)
    {
        await using var dbTransaction = await db.Database.BeginTransactionAsync(ct);
        var appliedAt = clock.GetUtcNow();

        var target = db.Parcels.Where(p => p.Id == transition.ParcelId && p.Status == transition.From);
        if (transition.ConditionAt is not null)
        {
            target = target.Where(transition.ConditionAt(appliedAt));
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
            ChangedAt = appliedAt,
            Reason = transition.Reason
        });
        await db.SaveChangesAsync(ct);
        await dbTransaction.CommitAsync(ct);
        return true;
    }
}
