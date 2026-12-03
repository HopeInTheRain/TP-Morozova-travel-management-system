using Microsoft.EntityFrameworkCore;

namespace TripService.Data;

public sealed class TripDbContext(DbContextOptions<TripDbContext> options) : DbContext(options)
{
    public DbSet<Trip> Trips => Set<Trip>();

    protected override void OnModelCreating(ModelBuilder model)
    {
        var trips = model.Entity<Trip>();
        trips.HasIndex(trip => new { trip.TravelerId, trip.StartDate, trip.Id });
        trips.Property(trip => trip.PlannedBudget).HasPrecision(16, 2);
        trips.Property(trip => trip.TotalCost).HasPrecision(16, 2);
        trips.HasMany(trip => trip.Stops).WithOne().HasForeignKey(stop => stop.TripId).OnDelete(DeleteBehavior.Cascade);

        var stops = model.Entity<TripStop>();
        stops.HasIndex(stop => new { stop.TripId, stop.Order }).IsUnique();
        stops.Property(stop => stop.CountryName).HasMaxLength(100);
        stops.Property(stop => stop.PlaceName).HasMaxLength(100);
        stops.Property(stop => stop.DailyBaseCost).HasPrecision(10, 2);
        stops.Property(stop => stop.Cost).HasPrecision(16, 2);
    }
}
