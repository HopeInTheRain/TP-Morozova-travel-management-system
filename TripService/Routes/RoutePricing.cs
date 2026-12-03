using System.Net;
using System.Text.Json;
using TripService.Data;

namespace TripService.Routes;

public sealed record TripInput(DateOnly StartDate, DateOnly EndDate, decimal PlannedBudget, StopInput?[]? Stops);
public sealed record StopInput(int CountryId, int PlaceId, DateOnly ArrivalDate, int Days);
public sealed record PricingResult(Trip? Trip, int Status = 200, string? Error = null);

public sealed class RoutePricing(HttpClient catalog)
{
    public async Task<PricingResult> Calculate(TripInput input, CancellationToken cancellationToken)
    {
        if (input.StartDate == default || input.EndDate < input.StartDate ||
            input.EndDate.DayNumber - input.StartDate.DayNumber > 365)
            return Invalid("Укажите начало и конец поездки продолжительностью до 366 дней.");
        if (input.PlannedBudget is < 0 or > 1_000_000_000m)
            return Invalid("Укажите плановый бюджет от 0 до 1 000 000 000 рублей.");
        if (input.Stops is not { Length: >= 1 and <= 30 } stops)
            return Invalid("Добавьте от 1 до 30 остановок.");

        int nextDay = input.StartDate.DayNumber;
        foreach (var stop in stops)
        {
            if (stop is null || stop.CountryId <= 0 || stop.PlaceId <= 0 || stop.Days is < 1 or > 366
                || stop.ArrivalDate.DayNumber < nextDay || stop.ArrivalDate.DayNumber + stop.Days - 1 > input.EndDate.DayNumber)
                return Invalid("Проверьте страны, места, порядок и длительность остановок. Даты остановок не должны пересекаться.");
            nextDay = stop.ArrivalDate.DayNumber + stop.Days;
        }

        var trip = new Trip
        {
            StartDate = input.StartDate, EndDate = input.EndDate, PlannedBudget = Round(input.PlannedBudget)
        };
        var cachedPlaces = new Dictionary<int, CatalogPlace>();
        foreach (var inputStop in stops)
        {
            var stop = inputStop!;
            if (!cachedPlaces.TryGetValue(stop.PlaceId, out var place))
            {
                try
                {
                    using var response = await catalog.GetAsync($"api/PlacesApi/{stop.PlaceId}", cancellationToken);
                    if (response.StatusCode == HttpStatusCode.NotFound) return Invalid("Место не найдено в справочнике.");
                    if (!response.IsSuccessStatusCode) return CatalogUnavailable();
                    var fetched = await response.Content.ReadFromJsonAsync<CatalogPlace>(cancellationToken);
                    if (fetched?.Country is null || fetched.PlaceId != stop.PlaceId || fetched.CountryId != fetched.Country.CountryId
                        || string.IsNullOrWhiteSpace(fetched.PlaceName) || string.IsNullOrWhiteSpace(fetched.Country.CountryName)
                        || fetched.BaseCost is < 0 or > 99_999_999.99m)
                        return CatalogUnavailable();
                    place = fetched;
                    cachedPlaces.Add(stop.PlaceId, place);
                }
                catch (Exception error) when (!cancellationToken.IsCancellationRequested &&
                    (error is HttpRequestException or OperationCanceledException or JsonException or NotSupportedException))
                {
                    return CatalogUnavailable();
                }
            }
            if (place.CountryId != stop.CountryId) return Invalid("Место не относится к выбранной стране.");

            var cost = CalculateStop(place.BaseCost, stop.ArrivalDate, stop.Days);
            trip.Stops.Add(new TripStop
            {
                Order = trip.Stops.Count + 1, CountryId = place.CountryId, CountryName = place.Country!.CountryName,
                PlaceId = place.PlaceId, PlaceName = place.PlaceName, ArrivalDate = stop.ArrivalDate, Days = stop.Days,
                DailyBaseCost = place.BaseCost, Cost = cost
            });
            trip.TotalCost += cost;
        }
        return new PricingResult(trip);
    }

    private static decimal CalculateStop(decimal dailyPrice, DateOnly arrival, int days)
    {
        decimal total = 0;
        for (int day = 0; day < days; day++)
            total += dailyPrice * (arrival.AddDays(day).Month is >= 6 and <= 8 ? 1.20m : 1m);
        return Round(total * (days >= 7 ? 0.90m : 1m));
    }

    private static decimal Round(decimal value) => decimal.Round(value, 2, MidpointRounding.AwayFromZero);
    private static PricingResult Invalid(string error) => new(null, 400, error);
    private static PricingResult CatalogUnavailable() => new(null, 503, "Справочник временно недоступен.");

    private sealed record CatalogPlace(int PlaceId, string PlaceName, decimal BaseCost, int CountryId, CatalogCountry? Country);
    private sealed record CatalogCountry(int CountryId, string CountryName);
}
