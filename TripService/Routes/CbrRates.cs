using System.Globalization;
using System.Text;
using System.Xml;
using System.Xml.Linq;
using Microsoft.Extensions.Caching.Memory;

namespace TripService.Routes;

internal sealed class CbrRates(HttpClient client, IMemoryCache cache, ILogger<CbrRates> logger)
{
    public async Task<DailyRates?> Find(DateOnly date, CancellationToken cancellationToken)
    {
        if (cache.TryGetValue(date, out DailyRates? cached)) return cached;

        try
        {
            var requestedDate = date.ToString("dd'/'MM'/'yyyy", CultureInfo.InvariantCulture);
            await using var stream = await client.GetStreamAsync("scripts/XML_daily.asp?date_req=" + requestedDate, cancellationToken);
            Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
            using var reader = XmlReader.Create(stream, new XmlReaderSettings
            {
                Async = true,
                DtdProcessing = DtdProcessing.Prohibit,
                MaxCharactersInDocument = 500_000
            });
            var document = await XDocument.LoadAsync(reader, LoadOptions.None, cancellationToken);
            var root = document.Root;
            if (root?.Name != "ValCurs" ||
                !DateOnly.TryParseExact((string?)root.Attribute("Date"), "dd.MM.yyyy", CultureInfo.InvariantCulture,
                    DateTimeStyles.None, out var effectiveDate) || effectiveDate > date)
                return null;

            var rates = new Dictionary<string, decimal>(StringComparer.Ordinal);
            var culture = CultureInfo.GetCultureInfo("ru-RU");
            foreach (var item in root.Elements("Valute"))
            {
                var code = (string?)item.Element("CharCode");
                if (code is { Length: 3 } &&
                    decimal.TryParse((string?)item.Element("Nominal"), NumberStyles.Integer, culture, out var nominal) &&
                    decimal.TryParse((string?)item.Element("Value"), NumberStyles.Number, culture, out var value) &&
                    nominal > 0 && value > 0)
                    rates[code] = value / nominal;
            }

            if (rates.Count == 0) return null;
            var result = new DailyRates(effectiveDate, rates);
            cache.Set(date, result, TimeSpan.FromHours(1));
            return result;
        }
        catch (Exception exception) when (exception is HttpRequestException or IOException or XmlException ||
            exception is OperationCanceledException && !cancellationToken.IsCancellationRequested)
        {
            logger.LogWarning(exception, "Could not load CBR exchange rates for {ExpenseDate}", date);
            return null;
        }
    }

    internal sealed record DailyRates(DateOnly EffectiveDate, IReadOnlyDictionary<string, decimal> RubPerUnit);
}
