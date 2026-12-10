using DressTrack.Api.Domain;
using Microsoft.EntityFrameworkCore;

namespace DressTrack.Api.Data;

public class AppDbContext(DbContextOptions<AppDbContext> options) : DbContext(options)
{
    public const int MaxNameLength = 200;
    public const int MaxShortTextLength = 50;
    public const int MaxCommentLength = 500;

    public DbSet<User> Users => Set<User>();
    public DbSet<Store> Stores => Set<Store>();
    public DbSet<PickupPoint> PickupPoints => Set<PickupPoint>();
    public DbSet<Parcel> Parcels => Set<Parcel>();
    public DbSet<ParcelItem> ParcelItems => Set<ParcelItem>();
    public DbSet<ParcelStatusChange> StatusChanges => Set<ParcelStatusChange>();

    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder)
    {
        configurationBuilder.Properties<Role>().HaveConversion<string>();
        configurationBuilder.Properties<ParcelStatus>().HaveConversion<string>();
        configurationBuilder.Properties<ReturnReason>().HaveConversion<string>();
    }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<User>(user =>
        {
            user.HasIndex(u => u.Login).IsUnique();
            user.Property(u => u.Login).HasMaxLength(MaxNameLength);
            user.HasOne<Store>().WithMany().HasForeignKey(u => u.StoreId);
            user.HasOne<PickupPoint>().WithMany().HasForeignKey(u => u.PickupPointId);
        });

        modelBuilder.Entity<Parcel>(parcel =>
        {
            parcel.HasIndex(p => p.TrackingNumber).IsUnique();
            parcel.Property(p => p.TrackingNumber).HasMaxLength(MaxShortTextLength);
            parcel.Property(p => p.OrderNumber).HasMaxLength(MaxShortTextLength);
            parcel.Property(p => p.StorageCell).HasMaxLength(MaxShortTextLength);
            parcel.Property(p => p.ReturnComment).HasMaxLength(MaxCommentLength);
            parcel.HasOne<Store>().WithMany().HasForeignKey(p => p.StoreId);
            parcel.HasOne<User>().WithMany().HasForeignKey(p => p.RecipientId);
            parcel.HasOne<PickupPoint>().WithMany().HasForeignKey(p => p.PickupPointId);
            parcel.HasMany(p => p.Items).WithOne().HasForeignKey(i => i.ParcelId);
            parcel.HasMany(p => p.History).WithOne().HasForeignKey(c => c.ParcelId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<ParcelItem>(item =>
        {
            item.Property(i => i.Name).HasMaxLength(MaxNameLength);
            item.Property(i => i.Size).HasMaxLength(MaxShortTextLength);
            item.Property(i => i.Price).HasPrecision(10, 2);
        });

        modelBuilder.Entity<ParcelStatusChange>(change =>
        {
            change.ToTable("ParcelStatusHistory");
            change.Property(c => c.Reason).HasMaxLength(MaxShortTextLength);
        });
    }
}
