using NUnit.Framework;
using TripService.Routes;

namespace TripService.Tests;

public sealed class TripRulesTests
{
    [TestCase(31, "planned")]
    [TestCase(32, "inProgress")]
    [TestCase(34, "inProgress")]
    [TestCase(35, "completed")]
    public void TripStatusIncludesBothTripDates(int dayOfYear, string expected)
    {
        var firstDay = new DateOnly(2026, 1, 1);
        Assert.That(TripEndpoints.TripStatus(firstDay.AddDays(31), firstDay.AddDays(33),
            firstDay.AddDays(dayOfYear - 1)), Is.EqualTo(expected));
    }

    [Test]
    public void ConversionRoundsHalfAKopeckAwayFromZero() =>
        Assert.That(ExpenseBudget.ConvertToRubles(1m, 1.005m), Is.EqualTo(1.01m));

    [Test]
    public void ConversionKeepsUnknownAmountsUnknown() =>
        Assert.That(ExpenseBudget.ConvertToRubles(50m, null), Is.Null);

    [Test]
    public void BudgetSubtractsBothRublesAndConvertedEuros()
    {
        var euroExpense = ExpenseBudget.ConvertToRubles(50m, 100m);
        var budget = ExpenseBudget.Summarize(5000m, new[] { 4500m, euroExpense });
        Assert.That(budget, Is.EqualTo((9500m, 0, (decimal?)-4500m)));
    }

    [Test]
    public void BudgetWithUnknownRateReportsUnknownBalance()
    {
        var budget = ExpenseBudget.Summarize(5000m, new decimal?[] { 4500m, null });
        Assert.That(budget, Is.EqualTo((4500m, 1, (decimal?)null)));
    }

    [Test]
    public void EmptyBudgetKeepsPlannedAmount()
    {
        var budget = ExpenseBudget.Summarize(5000m, Array.Empty<decimal?>());
        Assert.That(budget, Is.EqualTo((0m, 0, (decimal?)5000m)));
    }
}
