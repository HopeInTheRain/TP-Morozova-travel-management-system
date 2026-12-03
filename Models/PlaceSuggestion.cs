namespace TravelManagement.Models;

public enum PlaceSuggestionStatus
{
    Pending = 0,
    Approved = 1,
    Rejected = 2
}

public sealed class PlaceSuggestion
{
    public int Id { get; set; }
    public int AuthorId { get; set; }
    public int? CountryId { get; set; }
    public string CountryName { get; set; } = "";
    public string Name { get; set; } = "";
    public string? Description { get; set; }
    public decimal BaseCost { get; set; }
    public DateTime CreatedUtc { get; set; }
    public DateTime? ReviewedUtc { get; set; }
    public int? PublishedPlaceId { get; set; }
    public Place? PublishedPlace { get; set; }
    public PlaceSuggestionStatus Status { get; set; }
}
