using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using TravelManagement.Data;
using TravelManagement.Models;

namespace TravelManagement.Controllers;

[ApiController]
[Route("api/place-suggestions")]
public sealed class PlaceSuggestionsController(ApplicationDbContext db) : ControllerBase
{
    private int AuthorId => int.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!, System.Globalization.CultureInfo.InvariantCulture);

    [HttpPost]
    [Authorize(Roles = "Traveler")]
    [ProducesResponseType(typeof(SuggestionView), StatusCodes.Status201Created)]
    public async Task<IActionResult> Submit(PlaceRequest input, CancellationToken cancellationToken)
    {
        var country = await db.Countries.FindAsync([input.CountryId], cancellationToken);
        if (country is null) return BadRequest("Выберите страну из справочника.");

        var suggestion = new PlaceSuggestion
        {
            AuthorId = AuthorId,
            CountryId = country.CountryId,
            CountryName = country.CountryName,
            Name = input.PlaceName.Trim(),
            Description = input.PlaceDescription?.Trim(),
            BaseCost = decimal.Round(input.BaseCost, 2, MidpointRounding.AwayFromZero),
            CreatedUtc = DateTime.UtcNow,
            Status = PlaceSuggestionStatus.Pending
        };
        db.PlaceSuggestions.Add(suggestion);
        try { await db.SaveChangesAsync(cancellationToken); }
        catch (DbUpdateException error) when (error.InnerException is MySqlConnector.MySqlException { Number: 1452 })
        {
            return Conflict("Страна уже удалена из справочника.");
        }
        return StatusCode(StatusCodes.Status201Created, ToView(suggestion));
    }

    [HttpGet("mine")]
    [Authorize(Roles = "Traveler")]
    public async Task<SuggestionView[]> Mine(CancellationToken cancellationToken)
    {
        var suggestions = await db.PlaceSuggestions.AsNoTracking().Where(item => item.AuthorId == AuthorId)
            .OrderByDescending(item => item.Id).ToListAsync(cancellationToken);
        return suggestions.Select(ToView).ToArray();
    }

    [HttpGet("mine/{id:int}")]
    [Authorize(Roles = "Traveler")]
    public async Task<ActionResult<SuggestionView>> FindMine(int id, CancellationToken cancellationToken)
    {
        var suggestion = await db.PlaceSuggestions.AsNoTracking()
            .SingleOrDefaultAsync(item => item.AuthorId == AuthorId && item.Id == id && item.CountryId != null, cancellationToken);
        if (suggestion is null) return NotFound();
        return ToView(suggestion);
    }

    [HttpGet("pending")]
    [Authorize(Roles = "Administrator")]
    public async Task<SuggestionView[]> Pending(CancellationToken cancellationToken)
    {
        var suggestions = await db.PlaceSuggestions.AsNoTracking().Where(item => item.Status == PlaceSuggestionStatus.Pending)
            .OrderBy(item => item.Id).ToListAsync(cancellationToken);
        return suggestions.Select(ToView).ToArray();
    }

    [HttpPost("{id:int}/approve")]
    [Authorize(Roles = "Administrator")]
    public Task<IActionResult> Approve(int id, CancellationToken cancellationToken) =>
        Review(id, PlaceSuggestionStatus.Approved, cancellationToken);

    [HttpPost("{id:int}/reject")]
    [Authorize(Roles = "Administrator")]
    public Task<IActionResult> Reject(int id, CancellationToken cancellationToken) =>
        Review(id, PlaceSuggestionStatus.Rejected, cancellationToken);

    private async Task<IActionResult> Review(int id, PlaceSuggestionStatus decision, CancellationToken cancellationToken)
    {
        var suggestion = await db.PlaceSuggestions.FindAsync([id], cancellationToken);
        if (suggestion is null) return NotFound();
        if (suggestion.Status == decision) return Ok(ToView(suggestion));
        if (suggestion.Status != PlaceSuggestionStatus.Pending) return Conflict("По заявке уже принято решение.");

        if (decision == PlaceSuggestionStatus.Approved)
        {
            if (suggestion.CountryId is not int countryId) return Conflict("Страна удалена из справочника.");
            suggestion.PublishedPlace = new Place
            {
                CountryId = countryId,
                PlaceName = suggestion.Name,
                PlaceDescription = suggestion.Description,
                BaseCost = suggestion.BaseCost
            };
        }
        suggestion.Status = decision;
        suggestion.ReviewedUtc = DateTime.UtcNow;

        // EF Core сохраняет решение и новое место в одной транзакции.
        try { await db.SaveChangesAsync(cancellationToken); }
        catch (DbUpdateConcurrencyException) { return Conflict("По заявке уже принято решение. Обновите список."); }
        catch (DbUpdateException error) when (error.InnerException is MySqlConnector.MySqlException { Number: 1452 })
        {
            return Conflict("Страна уже удалена из справочника.");
        }
        return Ok(ToView(suggestion));
    }

    private static SuggestionView ToView(PlaceSuggestion item) => new(item.Id, item.CountryId, item.CountryName,
        item.Name, item.Description, item.BaseCost, item.Status.ToString(),
        DateTime.SpecifyKind(item.CreatedUtc, DateTimeKind.Utc),
        item.ReviewedUtc is DateTime reviewed ? DateTime.SpecifyKind(reviewed, DateTimeKind.Utc) : null,
        item.PublishedPlaceId);

    public sealed record SuggestionView(int Id, int? CountryId, string CountryName, string PlaceName,
        string? PlaceDescription, decimal BaseCost, string Status, DateTime CreatedUtc, DateTime? ReviewedUtc,
        int? PublishedPlaceId);
}
