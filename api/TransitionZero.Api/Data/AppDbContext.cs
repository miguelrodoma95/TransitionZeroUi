using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;

namespace TransitionZero.Api.Data;

public sealed class AppDbContext(DbContextOptions<AppDbContext> options)
    : IdentityDbContext<ApplicationUser>(options)
{
    public DbSet<RaceEvent> RaceEvents => Set<RaceEvent>();
    public DbSet<RaceDistanceClass> RaceDistanceClasses => Set<RaceDistanceClass>();
    public DbSet<UserDiscipline> UserDisciplines => Set<UserDiscipline>();
    public DbSet<Trip> Trips => Set<Trip>();
    public DbSet<TrackerEntry> TrackerEntries => Set<TrackerEntry>();
    public DbSet<TravelSegment> TravelSegments => Set<TravelSegment>();
    public DbSet<Lodging> Lodgings => Set<Lodging>();
    public DbSet<CrewMember> CrewMembers => Set<CrewMember>();
    public DbSet<ItineraryItem> ItineraryItems => Set<ItineraryItem>();
    public DbSet<GearItem> GearItems => Set<GearItem>();
    public DbSet<GeocodeCache> GeocodeCache => Set<GeocodeCache>();

    protected override void OnModelCreating(ModelBuilder builder)
    {
        base.OnModelCreating(builder);
        builder.Entity<RaceEvent>().HasKey(race => race.Id);
        builder.Entity<RaceDistanceClass>(entity =>
        {
            entity.HasKey(item => new { item.RaceId, item.Class });
            entity.Property(item => item.Class).HasMaxLength(32);
            entity.HasOne<RaceEvent>().WithMany(race => race.Classes).HasForeignKey(item => item.RaceId)
                .OnDelete(DeleteBehavior.Cascade);
        });
        builder.Entity<UserDiscipline>(entity =>
        {
            entity.HasKey(item => new { item.UserId, item.Discipline });
            entity.Property(item => item.Discipline).HasMaxLength(32);
            entity.HasOne(item => item.User).WithMany().HasForeignKey(item => item.UserId)
                .OnDelete(DeleteBehavior.Cascade);
        });
        builder.Entity<TrackerEntry>(entity =>
        {
            entity.Property(item => item.CreationOrder).UseIdentityColumn();
            entity.HasIndex(item => new { item.UserId, item.RaceId }).IsUnique();
            entity.HasOne(item => item.User).WithMany().HasForeignKey(item => item.UserId)
                .OnDelete(DeleteBehavior.Cascade);
            entity.HasOne(item => item.Race).WithMany().HasForeignKey(item => item.RaceId)
                .OnDelete(DeleteBehavior.Restrict);
        });
        builder.Entity<Trip>(entity =>
        {
            entity.HasOne(item => item.User).WithMany().HasForeignKey(item => item.UserId)
                .OnDelete(DeleteBehavior.Cascade);
            entity.HasOne(item => item.Race).WithMany().HasForeignKey(item => item.RaceId)
                .OnDelete(DeleteBehavior.Restrict);
            entity.HasOne(item => item.TrackerEntry).WithMany().HasForeignKey(item => item.TrackerEntryId)
                .OnDelete(DeleteBehavior.Restrict);
            entity.HasIndex(item => item.TrackerEntryId).IsUnique()
                .HasFilter("[TrackerEntryId] IS NOT NULL");
        });
        builder.Entity<TravelSegment>().HasOne(item => item.Trip).WithMany()
            .HasForeignKey(item => item.TripId).OnDelete(DeleteBehavior.Cascade);
        builder.Entity<Lodging>().HasOne(item => item.Trip).WithMany()
            .HasForeignKey(item => item.TripId).OnDelete(DeleteBehavior.Cascade);
        builder.Entity<CrewMember>(entity =>
        {
            entity.HasOne(item => item.Trip).WithMany()
                .HasForeignKey(item => item.TripId).OnDelete(DeleteBehavior.Cascade);
            entity.Property(item => item.CreationOrder).UseIdentityColumn();
        });
        builder.Entity<ItineraryItem>(entity =>
        {
            entity.HasOne(item => item.Trip).WithMany()
                .HasForeignKey(item => item.TripId).OnDelete(DeleteBehavior.Cascade);
            entity.Property(item => item.CreationOrder).UseIdentityColumn();
        });
        builder.Entity<GearItem>(entity =>
        {
            entity.HasOne(item => item.Trip).WithMany()
                .HasForeignKey(item => item.TripId).OnDelete(DeleteBehavior.Cascade);
            entity.Property(item => item.Name).HasMaxLength(120).IsRequired();
            entity.Property(item => item.Category).HasMaxLength(60).IsRequired();
            entity.Property(item => item.IsChecked).HasDefaultValue(false);
            entity.Property(item => item.CreationOrder).UseIdentityColumn();
        });
        builder.Entity<GeocodeCache>(entity =>
        {
            entity.Property(item => item.Query).HasMaxLength(450);
            entity.Property(item => item.Status).HasMaxLength(16);
            entity.HasIndex(item => item.Query).IsUnique();
        });
    }
}
