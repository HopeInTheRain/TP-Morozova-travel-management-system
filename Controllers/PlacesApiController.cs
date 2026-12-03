
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Authorization;
using Microsoft.EntityFrameworkCore;
using TravelManagement.Data;
using TravelManagement.Models;

namespace TravelManagement.Controllers
{
    [Route("api/[controller]")]
    [ApiController]
    public class PlacesApiController : ControllerBase
    {
        private readonly ApplicationDbContext _context;

        public PlacesApiController(ApplicationDbContext context)
        {
            _context = context;
        }

        // Получение списка всех мест
        [HttpGet]
        public async Task<IActionResult> GetPlaces()
        {
            var places = await _context.Places
                .Include(p => p.Country)
                .ToListAsync();

            return Ok(places.Select(PlaceResponse.From));
        }

        // Получение одного места
        [HttpGet("{id}")]
        public async Task<IActionResult> GetPlace(int id)
        {
            var place = await _context.Places
                .Include(p => p.Country)
                .FirstOrDefaultAsync(p => p.PlaceId == id);

            if (place == null)
                return NotFound();

            return Ok(PlaceResponse.From(place));
        }

        // Добавление места
        [HttpPost]
        [Authorize(Roles = "Administrator")]
        public async Task<IActionResult> CreatePlace(PlaceRequest input)
        {
            var country = await _context.Countries
                .FindAsync(input.CountryId);

            if (country == null)
                return BadRequest("Указанная страна не найдена");

            var place = new Place
            {
                PlaceName = input.PlaceName,
                PlaceDescription = input.PlaceDescription,
                BaseCost = input.BaseCost,
                CountryId = country.CountryId,
                Country = country
            };
            _context.Places.Add(place);
            await _context.SaveChangesAsync();

            return CreatedAtAction(
                nameof(GetPlace),
                new { id = place.PlaceId },
                PlaceResponse.From(place)
            );
        }

        // Редактирование места
        [HttpPut("{id}")]
        [Authorize(Roles = "Administrator")]
        public async Task<IActionResult> UpdatePlace(int id, PlaceRequest place)
        {
            if (id != place.PlaceId)
                return BadRequest();

            var existingPlace = await _context.Places
                .FindAsync(id);

            if (existingPlace == null)
                return NotFound();

            var country = await _context.Countries
                .FindAsync(place.CountryId);

            if (country == null)
                return BadRequest("Указанная страна не найдена");

            existingPlace.PlaceName = place.PlaceName;
            existingPlace.PlaceDescription = place.PlaceDescription;
            existingPlace.BaseCost = place.BaseCost;
            existingPlace.CountryId = place.CountryId;

            await _context.SaveChangesAsync();

            return NoContent();
        }

        // Удаление места
        [HttpDelete("{id}")]
        [Authorize(Roles = "Administrator")]
        public async Task<IActionResult> DeletePlace(int id)
        {
            var place = await _context.Places.FindAsync(id);

            if (place == null)
                return NotFound();

            _context.Places.Remove(place);
            await _context.SaveChangesAsync();

            return NoContent();
        }
    }
}
