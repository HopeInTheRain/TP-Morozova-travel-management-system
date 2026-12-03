using Microsoft.EntityFrameworkCore;
using MySqlConnector;
using TripService.Data;

var builder = WebApplication.CreateBuilder(args);
var connection = builder.Configuration.GetConnectionString("TripConnection");
if (string.IsNullOrWhiteSpace(connection))
    throw new InvalidOperationException("Set ConnectionStrings:TripConnection for the separate trips MySQL database.");

var database = new MySqlConnectionStringBuilder(connection).Database;
if (string.IsNullOrWhiteSpace(database) || database.Equals("TravelManagement", StringComparison.OrdinalIgnoreCase)
    || database.Equals("travel_auth", StringComparison.OrdinalIgnoreCase))
    throw new InvalidOperationException("Configure a dedicated trips database, for example travel_trips.");

var version = ServerVersion.Parse(builder.Configuration["Trips:MySqlVersion"] ?? "8.0.0-mysql");
builder.Services.AddDbContext<TripDbContext>(options => options.UseMySql(connection, version));

var app = builder.Build();
app.MapGet("/health/live", () => Results.Ok(new { service = "trips", status = "live" }));
app.MapGet("/health/ready", async (TripDbContext db, CancellationToken cancellationToken) =>
    await db.Database.CanConnectAsync(cancellationToken)
        ? Results.Ok(new { service = "trips", status = "ready" })
        : Results.StatusCode(StatusCodes.Status503ServiceUnavailable));
app.Run();
