using System.Net;
using System.Text;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging.Abstractions;
using NUnit.Framework;
using TripService.Routes;

namespace TripService.Tests;

public sealed class CbrRatesTests
{
    [Test]
    public async Task ReadsHistoricalNominalAndCachesTheResult()
    {
        int requests = 0;
        using var cache = new MemoryCache(new MemoryCacheOptions());
        using var client = Client(request =>
        {
            requests++;
            Assert.That(request.RequestUri!.PathAndQuery, Is.EqualTo("/scripts/XML_daily.asp?date_req=02/06/2025"));
            return Xml("31.05.2025");
        });
        var rates = new CbrRates(client, cache, NullLogger<CbrRates>.Instance);
        var date = new DateOnly(2025, 6, 2);
        var result = await rates.Find(date, CancellationToken.None);
        Assert.That(result?.EffectiveDate, Is.EqualTo(new DateOnly(2025, 5, 31)));
        Assert.That(result?.RubPerUnit["JPY"], Is.EqualTo(0.60m));
        Assert.That(ExpenseBudget.ConvertToRubles(100m, result?.RubPerUnit["JPY"]), Is.EqualTo(60m));
        Assert.That(await rates.Find(date, CancellationToken.None), Is.SameAs(result));
        Assert.That(requests, Is.EqualTo(1));
    }

    [Test]
    public async Task IgnoresRatePublishedAfterExpenseDate()
    {
        using var cache = new MemoryCache(new MemoryCacheOptions());
        using var client = Client(_ => Xml("03.06.2025"));
        var rates = new CbrRates(client, cache, NullLogger<CbrRates>.Instance);
        Assert.That(await rates.Find(new DateOnly(2025, 6, 2), CancellationToken.None), Is.Null);
    }

    [Test]
    public async Task ReportsUnavailableServiceWithoutInventingARate()
    {
        using var cache = new MemoryCache(new MemoryCacheOptions());
        using var client = Client(_ => new HttpResponseMessage(HttpStatusCode.ServiceUnavailable));
        var rates = new CbrRates(client, cache, NullLogger<CbrRates>.Instance);
        Assert.That(await rates.Find(new DateOnly(2025, 6, 2), CancellationToken.None), Is.Null);
    }

    private static HttpClient Client(Func<HttpRequestMessage, HttpResponseMessage> reply) =>
        new(new StubHttpHandler(reply)) { BaseAddress = new Uri("http://rates.test/") };

    private static HttpResponseMessage Xml(string date) => new(HttpStatusCode.OK)
    {
        Content = new StringContent(
            $"<ValCurs Date=\"{date}\"><Valute><CharCode>JPY</CharCode><Nominal>100</Nominal><Value>60,0000</Value></Valute></ValCurs>",
            Encoding.UTF8, "application/xml")
    };
}
