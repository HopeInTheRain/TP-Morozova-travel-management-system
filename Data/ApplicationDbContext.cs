using Microsoft.EntityFrameworkCore;
using TravelManagement.Models;

namespace TravelManagement.Data
{
    public class ApplicationDbContext : DbContext
    {
        public ApplicationDbContext(DbContextOptions<ApplicationDbContext> options) : base(options) { }
        
        public DbSet<Country> Countries { get; set; }

        public DbSet<Place> Places { get; set; }

        public DbSet<PlaceSuggestion> PlaceSuggestions => Set<PlaceSuggestion>();

        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            var suggestions = modelBuilder.Entity<PlaceSuggestion>();
            suggestions.Property(item => item.CountryName).HasMaxLength(100);
            suggestions.Property(item => item.Name).HasMaxLength(100);
            suggestions.Property(item => item.Description).HasMaxLength(1000);
            suggestions.Property(item => item.BaseCost).HasPrecision(10, 2);
            suggestions.Property(item => item.Status).IsConcurrencyToken();
            suggestions.HasIndex(item => new { item.AuthorId, item.Id });
            suggestions.HasIndex(item => new { item.Status, item.Id });
            suggestions.HasOne<Country>().WithMany().HasForeignKey(item => item.CountryId).OnDelete(DeleteBehavior.SetNull);
            suggestions.HasOne(item => item.PublishedPlace).WithMany()
                .HasForeignKey(item => item.PublishedPlaceId).OnDelete(DeleteBehavior.SetNull);
        }
    }
}
