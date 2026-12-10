public static class FixtureEndpoints
{
    public static async Task Violations(AppDbContext db, User user, Guid id)
    {
        // ruleid: dresstrack-parcel-read-without-visibleto
        var direct = await db.Parcels.SingleOrDefaultAsync(p => p.Id == id);
        // ruleid: dresstrack-parcel-read-without-visibleto
        var untracked = await db.Parcels.AsNoTracking().FirstOrDefaultAsync(p => p.Id == id);
        // ruleid: dresstrack-parcel-read-without-visibleto
        var listed = await db.Parcels.Where(p => p.StoreId == 1).ToListAsync();
        // ruleid: dresstrack-parcel-read-without-visibleto
        var found = await db.Parcels.FindAsync(id);
    }

    public static async Task Allowed(AppDbContext db, User user, Guid id)
    {
        // ok: dresstrack-parcel-read-without-visibleto
        var visible = await db.Parcels.AsNoTracking().VisibleTo(user).SingleOrDefaultAsync(p => p.Id == id);
        // ok: dresstrack-parcel-read-without-visibleto
        var scoped = await db.Parcels.VisibleTo(user).ToListAsync();
        // ok: dresstrack-parcel-read-without-visibleto
        await db.Parcels.Where(p => p.Id == id && p.Status == ParcelStatus.Created)
            .ExecuteUpdateAsync(s => s.SetProperty(p => p.PickupPointId, 2));
    }
}
