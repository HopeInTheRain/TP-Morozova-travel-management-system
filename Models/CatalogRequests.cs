using System.ComponentModel.DataAnnotations;

namespace TravelManagement.Models;

public sealed class CountryRequest
{
    public int CountryId { get; set; }
    [Required, StringLength(100)] public string CountryName { get; set; } = "";
    [StringLength(1000)] public string? CountryDescription { get; set; }
}

public sealed class PlaceRequest
{
    public int PlaceId { get; set; }
    [Required, StringLength(100)] public string PlaceName { get; set; } = "";
    [StringLength(1000)] public string? PlaceDescription { get; set; }
    [Range(typeof(decimal), "0", "99999999.99", ParseLimitsInInvariantCulture = true)]
    public decimal BaseCost { get; set; }
    [Range(1, int.MaxValue)] public int CountryId { get; set; }
}

public sealed record PlaceResponse(int PlaceId, string PlaceName, string? PlaceDescription,
    decimal BaseCost, int CountryId, PlaceCountryResponse Country)
{
    public static PlaceResponse From(Place place) => new(place.PlaceId, place.PlaceName, place.PlaceDescription,
        place.BaseCost, place.CountryId, new(place.Country.CountryId, place.Country.CountryName, place.Country.CountryDescription));
}

public sealed record PlaceCountryResponse(int CountryId, string CountryName, string? CountryDescription);
