using Microsoft.EntityFrameworkCore;

namespace TripService.Data;

public sealed class TripDbContext(DbContextOptions<TripDbContext> options) : DbContext(options)
{
    public DbSet<Trip> Trips => Set<Trip>();
    public DbSet<TripExpense> Expenses => Set<TripExpense>();
    public DbSet<ExpenseCategory> ExpenseCategories => Set<ExpenseCategory>();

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

        var expenses = model.Entity<TripExpense>();
        expenses.HasIndex(expense => new { expense.TripId, expense.ExpenseDate, expense.Id });
        expenses.Property(expense => expense.Amount).HasPrecision(12, 2);
        expenses.Property(expense => expense.Currency).HasMaxLength(3).IsFixedLength();
        expenses.Property(expense => expense.Comment).HasMaxLength(1000);
        expenses.HasOne<Trip>().WithMany().HasForeignKey(expense => expense.TripId).OnDelete(DeleteBehavior.Cascade);
        expenses.HasOne<ExpenseCategory>().WithMany().HasForeignKey(expense => expense.CategoryId).OnDelete(DeleteBehavior.Restrict);

        var categories = model.Entity<ExpenseCategory>();
        categories.Property(category => category.Name).HasMaxLength(100);
        categories.HasData(
            new ExpenseCategory { Id = 1, Name = "Транспорт" },
            new ExpenseCategory { Id = 2, Name = "Проживание" },
            new ExpenseCategory { Id = 3, Name = "Питание" },
            new ExpenseCategory { Id = 4, Name = "Экскурсии" },
            new ExpenseCategory { Id = 5, Name = "Прочее" });
    }
}
