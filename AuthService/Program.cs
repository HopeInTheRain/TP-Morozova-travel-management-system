using System.Threading.RateLimiting;
using AuthService;
using AuthService.Data;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using MySqlConnector;

bool createAdmin = args.Contains("--create-admin", StringComparer.Ordinal);
var builder = WebApplication.CreateBuilder(args.Where(arg => arg != "--create-admin").ToArray());
var connectionString = builder.Configuration.GetConnectionString("AuthConnection");
if (string.IsNullOrWhiteSpace(connectionString))
    throw new InvalidOperationException("Set ConnectionStrings:AuthConnection for the separate auth MySQL database.");

var authDatabase = new MySqlConnectionStringBuilder(connectionString).Database;
if (string.IsNullOrWhiteSpace(authDatabase) || authDatabase.Equals("TravelManagement", StringComparison.OrdinalIgnoreCase))
    throw new InvalidOperationException("Configure a dedicated auth database, for example travel_auth.");

var version = ServerVersion.Parse(builder.Configuration["Auth:MySqlVersion"] ?? "8.0.0-mysql");
builder.Services.AddDbContext<AuthDbContext>(options => options.UseMySql(connectionString, version));
builder.Services.AddScoped<IPasswordHasher<Account>, PasswordHasher<Account>>();
builder.Services.AddRateLimiter(options =>
{
    options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    options.AddPolicy("credentials", context => RateLimitPartition.GetFixedWindowLimiter(
        context.Connection.RemoteIpAddress?.ToString() ?? "local",
        _ => new FixedWindowRateLimiterOptions { PermitLimit = 20, Window = TimeSpan.FromMinutes(1) }));
});

var app = builder.Build();
if (createAdmin)
{
    await using var scope = app.Services.CreateAsyncScope();
    var db = scope.ServiceProvider.GetRequiredService<AuthDbContext>();
    var hasher = scope.ServiceProvider.GetRequiredService<IPasswordHasher<Account>>();
    if (!await AuthEndpoints.CreateAdministrator(db, hasher, builder.Configuration))
        Environment.ExitCode = 1;
    return;
}

app.UseRateLimiter();
app.MapAuthEndpoints();
app.MapGet("/health/live", () => Results.Ok(new { service = "auth", status = "live" }));
app.MapGet("/health/ready", async (AuthDbContext db, CancellationToken cancellationToken) =>
    await db.Database.CanConnectAsync(cancellationToken)
        ? Results.Ok(new { service = "auth", status = "ready" })
        : Results.StatusCode(StatusCodes.Status503ServiceUnavailable));
app.Run();
