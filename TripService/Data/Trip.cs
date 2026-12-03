namespace TripService.Data;

public sealed class Trip
{
    public int Id { get; set; }
    public int TravelerId { get; set; }
    public DateOnly StartDate { get; set; }
    public DateOnly EndDate { get; set; }
    public decimal PlannedBudget { get; set; }
    public decimal TotalCost { get; set; }
    public List<TripStop> Stops { get; set; } = [];
}

public sealed class TripStop
{
    public int Id { get; set; }
    public int TripId { get; set; }
    public int Order { get; set; }
    public int CountryId { get; set; }
    public string CountryName { get; set; } = "";
    public int? PlaceId { get; set; }
    public int? SuggestionId { get; set; }
    public string PlaceName { get; set; } = "";
    public DateOnly ArrivalDate { get; set; }
    public int Days { get; set; }
    public decimal DailyBaseCost { get; set; }
    public decimal Cost { get; set; }
}
