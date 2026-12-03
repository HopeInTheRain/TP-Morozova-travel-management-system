using System.Globalization;
using System.Text;
using Microsoft.EntityFrameworkCore;
using TripService.Data;

namespace TripService.Routes;

public static class DirectionReports
{
    public static void MapDirectionReports(this WebApplication app)
    {
        var reports = app.MapGroup("/api/reports/directions")
            .RequireAuthorization(policy => policy.RequireRole("Administrator"));
        reports.MapGet("", GetReport);
        reports.MapGet("/export", Export);
    }

    private static async Task<IResult> GetReport(DateOnly from, DateOnly to, TripDbContext db, CancellationToken ct)
    {
        if (ValidatePeriod(from, to) is { } error) return error;
        var directions = await ReadDirections(from, to, db, ct);
        return Results.Ok(new { From = from, To = to, Directions = directions });
    }

    private static async Task<IResult> Export(DateOnly from, DateOnly to, TripDbContext db, CancellationToken ct)
    {
        if (ValidatePeriod(from, to) is { } error) return error;
        var directions = await ReadDirections(from, to, db, ct);
        var csv = new StringBuilder("\uFEFFСтрана;Поездки\r\n");
        foreach (var direction in directions)
        {
            csv.Append(EscapeCell(direction.CountryName)).Append(';')
                .Append(direction.TripCount.ToString(CultureInfo.InvariantCulture)).Append("\r\n");
        }

        return Results.File(Encoding.UTF8.GetBytes(csv.ToString()), "text/csv; charset=utf-8",
            $"directions-{from:yyyy-MM-dd}-{to:yyyy-MM-dd}.csv");
    }

    private static string EscapeCell(string value)
    {
        if (value.Length > 0 && (value[0] is '\t' or '\r' or '\n' ||
            value.TrimStart().FirstOrDefault() is '=' or '+' or '-' or '@'))
            value = "'" + value;
        return "\"" + value.Replace("\"", "\"\"") + "\"";
    }

    private static IResult? ValidatePeriod(DateOnly from, DateOnly to) =>
        from == default || to < from
            ? Results.Problem(statusCode: StatusCodes.Status400BadRequest, detail: "Укажите корректные даты начала и конца периода.")
            : null;

    private static async Task<List<DirectionView>> ReadDirections(DateOnly from, DateOnly to,
        TripDbContext db, CancellationToken ct)
    {
        var stops = db.Set<TripStop>();
        var matchingStops = db.Trips.Where(trip => trip.StartDate <= to && trip.EndDate >= from)
            .SelectMany(trip => trip.Stops);

        var counts = matchingStops.GroupBy(stop => stop.CountryId).Select(group => new
        {
            CountryId = group.Key,
            SnapshotId = group.Max(stop => stop.Id),
            Trips = group.Select(stop => stop.TripId).Distinct().Count()
        });

        return await (
            from count in counts
            join stop in stops on count.SnapshotId equals stop.Id
            orderby count.Trips descending, stop.CountryName, count.CountryId
            select new DirectionView(count.CountryId, stop.CountryName, count.Trips)
        ).ToListAsync(ct);
    }

    private sealed record DirectionView(int CountryId, string CountryName, int TripCount);
}
