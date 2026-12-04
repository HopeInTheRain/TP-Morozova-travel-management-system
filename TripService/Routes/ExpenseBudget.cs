namespace TripService.Routes;

internal static class ExpenseBudget
{
    public static decimal? ConvertToRubles(decimal amount, decimal? rate) => rate is decimal rublesPerUnit
        ? decimal.Round(amount * rublesPerUnit, 2, MidpointRounding.AwayFromZero)
        : null;

    public static (decimal SpentRub, int UnconvertedCount, decimal? RemainingRub) Summarize(
        decimal plannedBudget, IEnumerable<decimal?> convertedAmounts)
    {
        decimal spentRub = 0;
        int unconvertedCount = 0;
        foreach (var amount in convertedAmounts)
        {
            if (amount.HasValue) spentRub += amount.Value;
            else unconvertedCount++;
        }

        return (spentRub, unconvertedCount, unconvertedCount == 0 ? plannedBudget - spentRub : null);
    }
}
