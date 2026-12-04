using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using NUnit.Framework;
using TripService.Routes;

namespace TripService.Tests;

public sealed class RoutePricingTests
{
    [TestCase(2, 1, 2, 2000)]
    [TestCase(7, 1, 2, 2400)]
    [TestCase(5, 31, 2, 2200)]
    [TestCase(7, 1, 6, 7200)]
    [TestCase(7, 1, 7, 7560)]
    public async Task CalculatesSeasonAndDuration(int month, int day, int days, int expected)
    {
        var arrival = new DateOnly(2026, month, day);
        using var client = Catalog(_ => CatalogPlace());
        var result = await new RoutePricing(client).Calculate(new TripInput(arrival, arrival.AddDays(days - 1), 10000m,
            [new StopInput(1, 2, arrival, days)]), null, CancellationToken.None);
        Assert.That(result.Trip?.TotalCost, Is.EqualTo((decimal)expected));
    }

    [Test]
    public async Task RejectsOverlappingStopsBeforeCallingCatalog()
    {
        var arrival = new DateOnly(2026, 7, 1);
        using var client = Catalog(_ => throw new AssertionException("Invalid route accessed the catalog."));
        var result = await new RoutePricing(client).Calculate(new TripInput(arrival, arrival.AddDays(5), 10000m,
            [new StopInput(1, 2, arrival, 3), new StopInput(1, 2, arrival.AddDays(2), 1)]),
            null, CancellationToken.None);
        Assert.That(result.Status, Is.EqualTo(400));
        Assert.That(result.Trip, Is.Null);
    }

    [Test]
    public async Task UsesAuthorizedLookupForPersonalPlace()
    {
        var arrival = new DateOnly(2026, 7, 1);
        using var client = Catalog(request =>
        {
            Assert.That(request.RequestUri!.AbsolutePath, Is.EqualTo("/api/place-suggestions/mine/3"));
            Assert.That(request.Headers.Authorization?.Parameter, Is.EqualTo("test-token"));
            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = JsonContent.Create(new { id = 3, countryId = 1, countryName = "France", placeName = "Museum", baseCost = 500 })
            };
        });
        var result = await new RoutePricing(client).Calculate(new TripInput(arrival, arrival, 1000m,
            [new StopInput(1, null, arrival, 1, SuggestionId: 3)]),
            new AuthenticationHeaderValue("Bearer", "test-token"), CancellationToken.None);
        Assert.That(result.Trip?.TotalCost, Is.EqualTo(600m));
        Assert.That(result.Trip?.Stops.Single().SuggestionId, Is.EqualTo(3));
    }

    private static HttpClient Catalog(Func<HttpRequestMessage, HttpResponseMessage> reply) =>
        new(new StubHttpHandler(reply)) { BaseAddress = new Uri("http://catalog.test/") };

    private static HttpResponseMessage CatalogPlace() => new(HttpStatusCode.OK)
    {
        Content = JsonContent.Create(new
        {
            placeId = 2, countryId = 1, placeName = "Museum", baseCost = 1000,
            country = new { countryId = 1, countryName = "France" }
        })
    };
}
