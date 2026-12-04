using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
using TripService.Data;

namespace TripService.Routes;

public static class ExpenseEndpoints
{
    public static void MapTripExpenses(this RouteGroupBuilder trips)
    {
        trips.MapGet("/expense-categories", Categories);
        var expenses = trips.MapGroup("/{tripId:int}/expenses");
        expenses.MapGet("", GetExpenses);
        expenses.MapPost("", Create);
        expenses.MapPut("/{expenseId:int}", Update);
        expenses.MapDelete("/{expenseId:int}", Delete);
    }

    private static async Task<IResult> Categories(TripDbContext db, CancellationToken cancellationToken) =>
        Results.Ok(await db.ExpenseCategories.AsNoTracking().OrderBy(item => item.Id).ToListAsync(cancellationToken));

    private static async Task<IResult> GetExpenses(int tripId, ClaimsPrincipal user, TripDbContext db,
        CbrRates rates, CancellationToken cancellationToken)
    {
        var trip = await FindTrip(tripId, user, db, cancellationToken);
        return trip is null ? Results.NotFound() : Results.Ok(await ReadBudget(trip, db, rates, cancellationToken));
    }

    private static Task<IResult> Create(int tripId, ExpenseInput input, ClaimsPrincipal user,
        TripDbContext db, CbrRates rates, CancellationToken cancellationToken) =>
        Save(tripId, null, input, user, db, rates, cancellationToken);

    private static Task<IResult> Update(int tripId, int expenseId, ExpenseInput input, ClaimsPrincipal user,
        TripDbContext db, CbrRates rates, CancellationToken cancellationToken) =>
        Save(tripId, expenseId, input, user, db, rates, cancellationToken);

    private static async Task<IResult> Save(int tripId, int? expenseId, ExpenseInput input, ClaimsPrincipal user,
        TripDbContext db, CbrRates rates, CancellationToken cancellationToken)
    {
        var trip = await FindTrip(tripId, user, db, cancellationToken);
        if (trip is null) return Results.NotFound();

        var currency = input.Currency?.Trim().ToUpperInvariant();
        if (currency is not { Length: 3 } || !currency.All(char.IsAsciiLetter) ||
            input.Amount is < 0.01m or > 1_000_000_000m || decimal.Round(input.Amount, 2) != input.Amount ||
            input.Comment?.Length > 1000)
            return Invalid("Проверьте сумму, трёхбуквенный код валюты и комментарий длиной до 1000 символов.");

        var today = DateOnly.FromDateTime(DateTime.UtcNow.AddHours(3));
        if (input.ExpenseDate < trip.StartDate || input.ExpenseDate > trip.EndDate || input.ExpenseDate > today)
            return Invalid("Дата расхода должна попадать в даты поездки и не может быть в будущем.");
        if (!await db.ExpenseCategories.AnyAsync(item => item.Id == input.CategoryId, cancellationToken))
            return Invalid("Выберите категорию из справочника расходов.");

        var expense = expenseId is int id
            ? await db.Expenses.SingleOrDefaultAsync(item => item.TripId == tripId && item.Id == id, cancellationToken)
            : new TripExpense { TripId = tripId };
        if (expense is null) return Results.NotFound();

        if (currency == "RUB")
        {
            expense.RubRate = 1;
        }
        else if (expense.Currency != currency || expense.ExpenseDate != input.ExpenseDate || expense.RubRate is null)
        {
            var daily = await rates.Find(input.ExpenseDate, cancellationToken);
            if (daily is null)
                return Results.Problem(statusCode: 503, detail: "Курс валют на дату расхода сейчас недоступен.");
            if (!daily.RubPerUnit.TryGetValue(currency, out var rate))
                return Invalid("Для выбранной валюты нет курса на дату расхода.");
            expense.RubRate = rate;
        }

        expense.CategoryId = input.CategoryId;
        expense.Amount = input.Amount;
        expense.Currency = currency;
        expense.ExpenseDate = input.ExpenseDate;
        expense.Comment = input.Comment?.Trim();
        if (expenseId is null) db.Expenses.Add(expense);
        try { await db.SaveChangesAsync(cancellationToken); }
        catch (DbUpdateConcurrencyException) { return Results.NotFound(); }

        var budget = await ReadBudget(trip, db, rates, cancellationToken);
        return expenseId is null
            ? Results.Json(new { ExpenseId = expense.Id, Budget = budget }, statusCode: StatusCodes.Status201Created)
            : Results.Ok(budget);
    }

    private static async Task<IResult> Delete(int tripId, int expenseId, ClaimsPrincipal user, TripDbContext db,
        CbrRates rates, CancellationToken cancellationToken)
    {
        var trip = await FindTrip(tripId, user, db, cancellationToken);
        if (trip is null) return Results.NotFound();
        int removed = await db.Expenses.Where(item => item.TripId == tripId && item.Id == expenseId)
            .ExecuteDeleteAsync(cancellationToken);
        return removed == 0 ? Results.NotFound() : Results.Ok(await ReadBudget(trip, db, rates, cancellationToken));
    }

    private static Task<Trip?> FindTrip(int tripId, ClaimsPrincipal user, TripDbContext db, CancellationToken cancellationToken) =>
        TripEndpoints.OwnedTrips(user, db).SingleOrDefaultAsync(trip => trip.Id == tripId, cancellationToken);

    private static async Task<BudgetView> ReadBudget(Trip trip, TripDbContext db, CbrRates rates, CancellationToken cancellationToken)
    {
        var expenses = await db.Expenses.AsNoTracking().Where(item => item.TripId == trip.Id)
            .OrderByDescending(item => item.ExpenseDate).ThenByDescending(item => item.Id).ToListAsync(cancellationToken);
        var totals = expenses.GroupBy(item => item.Currency).ToDictionary(group => group.Key, group => group.Sum(item => item.Amount));
        var historicalRates = new Dictionary<DateOnly, CbrRates.DailyRates?>();
        var entries = new List<ExpenseView>(expenses.Count);
        foreach (var expense in expenses)
        {
            decimal? rate = expense.Currency == "RUB" ? 1m : expense.RubRate;
            if (rate is null)
            {
                if (!historicalRates.TryGetValue(expense.ExpenseDate, out var daily))
                {
                    daily = await rates.Find(expense.ExpenseDate, cancellationToken);
                    historicalRates.Add(expense.ExpenseDate, daily);
                }
                if (daily is not null && daily.RubPerUnit.TryGetValue(expense.Currency, out var historicalRate))
                    rate = historicalRate;
            }

            var amountRub = rate is decimal rubPerUnit
                ? decimal.Round(expense.Amount * rubPerUnit, 2, MidpointRounding.AwayFromZero)
                : (decimal?)null;
            entries.Add(new ExpenseView(expense.Id, expense.TripId, expense.CategoryId, expense.Amount, expense.Currency,
                expense.ExpenseDate, expense.Comment, amountRub));
        }

        var spentRub = entries.Sum(item => item.AmountRub ?? 0);
        var unconvertedCount = entries.Count(item => item.AmountRub is null);
        return new BudgetView(trip.PlannedBudget, unconvertedCount == 0 ? trip.PlannedBudget - spentRub : null,
            spentRub, unconvertedCount, totals, entries);
    }

    private static IResult Invalid(string detail) => Results.Problem(statusCode: 400, detail: detail);

    private sealed record ExpenseInput(int CategoryId, decimal Amount, string? Currency, DateOnly ExpenseDate, string? Comment);
    private sealed record ExpenseView(int Id, int TripId, int CategoryId, decimal Amount, string Currency,
        DateOnly ExpenseDate, string? Comment, decimal? AmountRub);
    private sealed record BudgetView(decimal PlannedBudget, decimal? RemainingRub, decimal SpentRub, int UnconvertedCount,
        Dictionary<string, decimal> TotalsByCurrency, IReadOnlyList<ExpenseView> Expenses);
}
