using Microsoft.EntityFrameworkCore;

namespace AuthService.Data;

public sealed class AuthDbContext(DbContextOptions<AuthDbContext> options) : DbContext(options)
{
    public DbSet<Account> Accounts => Set<Account>();
    public DbSet<Session> Sessions => Set<Session>();

    protected override void OnModelCreating(ModelBuilder model)
    {
        model.Entity<Account>().HasIndex(account => account.NormalizedLogin).IsUnique();
        model.Entity<Account>().Property(account => account.NormalizedLogin).UseCollation("utf8mb4_bin");
        model.Entity<Session>().HasKey(session => session.TokenHash);
        model.Entity<Session>().Property(session => session.TokenHash).IsFixedLength().IsUnicode(false);
    }
}
