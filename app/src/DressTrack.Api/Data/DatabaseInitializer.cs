using Microsoft.EntityFrameworkCore;

namespace DressTrack.Api.Data;

public static class DatabaseInitializer
{
    private const string HistoryImmutabilitySql = """
        CREATE OR REPLACE FUNCTION reject_history_change() RETURNS trigger
        LANGUAGE plpgsql AS $$
        BEGIN
            RAISE EXCEPTION 'ParcelStatusHistory is append-only'
                USING ERRCODE = 'insufficient_privilege';
        END;
        $$;

        DROP TRIGGER IF EXISTS history_append_only ON "ParcelStatusHistory";
        CREATE TRIGGER history_append_only
            BEFORE UPDATE OR DELETE ON "ParcelStatusHistory"
            FOR EACH ROW EXECUTE FUNCTION reject_history_change();

        DROP TRIGGER IF EXISTS history_no_truncate ON "ParcelStatusHistory";
        CREATE TRIGGER history_no_truncate
            BEFORE TRUNCATE ON "ParcelStatusHistory"
            FOR EACH STATEMENT EXECUTE FUNCTION reject_history_change();
        """;

    public static async Task InitializeAsync(AppDbContext db)
    {
        await db.Database.EnsureCreatedAsync();
        await db.Database.ExecuteSqlRawAsync(HistoryImmutabilitySql);
    }
}
