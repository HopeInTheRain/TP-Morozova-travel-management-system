using AuthService.Data;
using Microsoft.EntityFrameworkCore;

var builder = WebApplication.CreateBuilder(args);
var connectionString = builder.Configuration.GetConnectionString("AuthConnection");
if (string.IsNullOrWhiteSpace(connectionString))
    throw new InvalidOperationException("Set ConnectionStrings:AuthConnection for the separate auth MySQL database.");

var version = ServerVersion.Parse(builder.Configuration["Auth:MySqlVersion"] ?? "8.0.0-mysql");
builder.Services.AddDbContext<AuthDbContext>(options => options.UseMySql(connectionString, version));

var app = builder.Build();
app.MapGet("/health/live", () => Results.Ok(new { service = "auth", status = "live" }));
app.MapGet("/health/ready", async (AuthDbContext db, CancellationToken cancellationToken) =>
    await db.Database.CanConnectAsync(cancellationToken)
        ? Results.Ok(new { service = "auth", status = "ready" })
        : Results.StatusCode(StatusCodes.Status503ServiceUnavailable));
app.Run();
