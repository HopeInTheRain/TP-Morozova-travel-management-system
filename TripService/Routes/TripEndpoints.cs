using System.Net.Http.Headers;
using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
using TripService.Data;

namespace TripService.Routes;

public static class TripEndpoints
{
    public static void MapTripEndpoints(this WebApplication app)
    {
        var trips = app.MapGroup("/api/trips").RequireAuthorization(policy => policy.RequireRole("Traveler"));
        trips.MapPost("/quote", Quote);
        trips.MapPost("", Create);
        trips.MapGet("", History);
        trips.MapGet("/{id:int}", Find);
        trips.MapTripExpenses();
        trips.MapTripJournal();
    }

    private static async Task<IResult> Quote(TripInput input, HttpRequest request, RoutePricing pricing, CancellationToken cancellationToken)
    {
        AuthenticationHeaderValue.TryParse(request.Headers.Authorization, out var authorization);
        var result = await pricing.Calculate(input, authorization, cancellationToken);
        return result.Trip is null ? Failure(result) : Results.Ok(new
        {
            result.Trip.TotalCost, result.Trip.PlannedBudget, Stops = result.Trip.Stops.Select(StopView)
        });
    }

    private static async Task<IResult> Create(TripInput input, HttpRequest request, ClaimsPrincipal user, RoutePricing pricing,
        TripDbContext db, CancellationToken cancellationToken)
    {
        AuthenticationHeaderValue.TryParse(request.Headers.Authorization, out var authorization);
        var result = await pricing.Calculate(input, authorization, cancellationToken);
        if (result.Trip is not { } trip) return Failure(result);
        trip.TravelerId = TravelerId(user);
        db.Trips.Add(trip);
        await db.SaveChangesAsync(cancellationToken);
        return Results.Created($"/api/trips/{trip.Id}", TripView(trip));
    }

    private static async Task<IResult> History(ClaimsPrincipal user, TripDbContext db, CancellationToken cancellationToken)
    {
        var trips = await OwnedTrips(user, db).Include(trip => trip.Stops).OrderByDescending(trip => trip.StartDate)
            .ThenByDescending(trip => trip.Id).ToListAsync(cancellationToken);
        return Results.Ok(trips.Select(TripView));
    }

    private static async Task<IResult> Find(int id, ClaimsPrincipal user, TripDbContext db, CancellationToken cancellationToken)
    {
        var trip = await OwnedTrips(user, db).Include(trip => trip.Stops)
            .SingleOrDefaultAsync(trip => trip.Id == id, cancellationToken);
        return trip is null ? Results.NotFound() : Results.Ok(TripView(trip));
    }

    internal static IQueryable<Trip> OwnedTrips(ClaimsPrincipal user, TripDbContext db)
    {
        int travelerId = TravelerId(user);
        return db.Trips.AsNoTracking().Where(trip => trip.TravelerId == travelerId);
    }

    private static int TravelerId(ClaimsPrincipal user) => int.Parse(user.FindFirstValue(ClaimTypes.NameIdentifier)!,
        System.Globalization.CultureInfo.InvariantCulture);

    private static IResult Failure(PricingResult result) =>
        Results.Problem(statusCode: result.Status, detail: result.Error);

    internal static string TripStatus(DateOnly startDate, DateOnly endDate, DateOnly today)
    {
        if (today < startDate) return "planned";
        return today <= endDate ? "inProgress" : "completed";
    }

    private static object TripView(Trip trip) => new
    {
        trip.Id, trip.StartDate, trip.EndDate, trip.PlannedBudget, trip.TotalCost, Status = TripStatus(trip.StartDate, trip.EndDate,
            DateOnly.FromDateTime(DateTime.UtcNow.AddHours(3))),
        Stops = trip.Stops.OrderBy(stop => stop.Order).Select(StopView)
    };

    private static object StopView(TripStop stop) => new
    {
        stop.Order, stop.CountryId, stop.CountryName, stop.PlaceId, stop.SuggestionId, stop.PlaceName,
        stop.ArrivalDate, stop.Days, stop.DailyBaseCost, stop.Cost
    };
}
