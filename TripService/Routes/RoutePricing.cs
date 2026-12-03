using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using TripService.Data;

namespace TripService.Routes;

public sealed record TripInput(DateOnly StartDate, DateOnly EndDate, decimal PlannedBudget, StopInput?[]? Stops);
public sealed record StopInput(int CountryId, int? PlaceId, DateOnly ArrivalDate, int Days, int? SuggestionId = null);
public sealed record PricingResult(Trip? Trip, int Status = 200, string? Error = null);

public sealed class RoutePricing(HttpClient catalog)
{
    public async Task<PricingResult> Calculate(TripInput input, AuthenticationHeaderValue? authorization, CancellationToken cancellationToken)
    {
        if (input.StartDate == default || input.EndDate < input.StartDate ||
            input.EndDate.DayNumber - input.StartDate.DayNumber > 365)
            return Invalid("Укажите начало и конец поездки продолжительностью до 366 дней.");
        if (input.PlannedBudget is < 0 or > 1_000_000_000m)
            return Invalid("Укажите плановый бюджет от 0 до 1 000 000 000 рублей.");
        if (input.Stops is not { Length: >= 1 and <= 30 } stops)
            return Invalid("Добавьте от 1 до 30 остановок.");

        int nextDay = input.StartDate.DayNumber;
        for (int index = 0; index < stops.Length; index++)
        {
            var stop = stops[index];
            var number = index + 1;
            if (stop is null || stop.CountryId <= 0 ||
                (!(stop.PlaceId is > 0 && stop.SuggestionId is null) && !(stop.PlaceId is null && stop.SuggestionId is > 0)))
                return Invalid($"Остановка {number}: выберите страну и одно место.");
            if (stop.Days is < 1 or > 366)
                return Invalid($"Остановка {number}: укажите количество дней от 1 до 366.");
            if (stop.ArrivalDate < input.StartDate || stop.ArrivalDate.DayNumber + stop.Days - 1 > input.EndDate.DayNumber)
                return Invalid($"Остановка {number}: дата прибытия и все дни остановки должны попадать в даты поездки.");
            if (stop.ArrivalDate.DayNumber < nextDay)
                return Invalid($"Остановка {number}: дата прибытия пересекается с предыдущей остановкой.");
            nextDay = stop.ArrivalDate.DayNumber + stop.Days;
        }

        var trip = new Trip
        {
            StartDate = input.StartDate, EndDate = input.EndDate, PlannedBudget = Round(input.PlannedBudget)
        };
        var cache = new Dictionary<(int? PlaceId, int? SuggestionId), PricedPlace>();
        foreach (var inputStop in stops)
        {
            var stop = inputStop!;
            var key = (stop.PlaceId, stop.SuggestionId);
            if (!cache.TryGetValue(key, out var place))
            {
                try
                {
                    var path = stop.SuggestionId is int suggestionId
                        ? $"api/place-suggestions/mine/{suggestionId}"
                        : $"api/PlacesApi/{stop.PlaceId}";
                    using var request = new HttpRequestMessage(HttpMethod.Get, path);
                    if (stop.SuggestionId.HasValue) request.Headers.Authorization = authorization;
                    using var response = await catalog.SendAsync(request, cancellationToken);
                    if (response.StatusCode is HttpStatusCode.NotFound or HttpStatusCode.Forbidden)
                        return Invalid(stop.SuggestionId.HasValue
                            ? "Личное место недоступно. Проверьте, что вошли под аккаунтом автора и страна места есть в справочнике."
                            : "Место не найдено в справочнике.");
                    if (response.StatusCode == HttpStatusCode.Unauthorized)
                        return new PricingResult(null, 401, "Войдите заново.");
                    if (!response.IsSuccessStatusCode) return CatalogUnavailable();

                    var fetched = await ReadPlace(response, stop, cancellationToken);
                    if (fetched is null || string.IsNullOrWhiteSpace(fetched.PlaceName) ||
                        string.IsNullOrWhiteSpace(fetched.CountryName) || fetched.BaseCost is < 0 or > 99_999_999.99m)
                        return CatalogUnavailable();
                    cache.Add(key, place = fetched);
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
                Order = trip.Stops.Count + 1, CountryId = place.CountryId, CountryName = place.CountryName,
                PlaceId = stop.PlaceId, SuggestionId = stop.SuggestionId, PlaceName = place.PlaceName, ArrivalDate = stop.ArrivalDate,
                Days = stop.Days, DailyBaseCost = place.BaseCost, Cost = cost
            });
            trip.TotalCost += cost;
        }
        return new PricingResult(trip);
    }

    private static async Task<PricedPlace?> ReadPlace(HttpResponseMessage response, StopInput stop, CancellationToken ct)
    {
        if (stop.SuggestionId is int suggestionId)
        {
            var suggestion = await response.Content.ReadFromJsonAsync<PrivatePlace>(ct);
            return suggestion is { CountryId: int countryId } && suggestion.Id == suggestionId
                ? new PricedPlace(countryId, suggestion.CountryName, suggestion.PlaceName, suggestion.BaseCost)
                : null;
        }
        var place = await response.Content.ReadFromJsonAsync<CatalogPlace>(ct);
        return place?.Country is { } country && place.PlaceId == stop.PlaceId && place.CountryId == country.CountryId
            ? new PricedPlace(country.CountryId, country.CountryName, place.PlaceName, place.BaseCost)
            : null;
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
    private sealed record PrivatePlace(int Id, int? CountryId, string CountryName, string PlaceName, decimal BaseCost);
    private sealed record PricedPlace(int CountryId, string CountryName, string PlaceName, decimal BaseCost);
}
