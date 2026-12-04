namespace TripService.Data;

public sealed class TripExpense
{
    public int Id { get; set; }
    public int TripId { get; set; }
    public int CategoryId { get; set; }
    public decimal Amount { get; set; }
    public decimal? RubRate { get; set; }
    public string Currency { get; set; } = "";
    public DateOnly ExpenseDate { get; set; }
    public string? Comment { get; set; }
}

public sealed class ExpenseCategory
{
    public int Id { get; set; }
    public string Name { get; set; } = "";
}
