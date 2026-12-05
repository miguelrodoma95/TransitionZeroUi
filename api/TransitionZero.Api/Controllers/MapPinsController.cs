using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using TransitionZero.Api.Data;
using TransitionZero.Api.Services;

namespace TransitionZero.Api.Controllers;

[ApiController]
[Authorize]
[Route("api/trips")]
public sealed class MapPinsController(
    AppDbContext db,
    AzureMapsTokenService tokenService,
    IMapGeocodingService geocodingService) : ControllerBase
{
    [HttpGet("{tripId:guid}/map-pins")]
    public async Task<IActionResult> GetPins(Guid tripId, CancellationToken cancellationToken)
    {
        if (tokenService.ClientId is null)
        {
            return StatusCode(StatusCodes.Status503ServiceUnavailable, new ProblemDetails
            {
                Title = "Azure Maps is not configured.",
                Detail = "Set AzureMaps:ClientId to enable map features.",
                Status = StatusCodes.Status503ServiceUnavailable
            });
        }

        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        var trip = await db.Trips.AsNoTracking()
            .SingleOrDefaultAsync(item => item.Id == tripId && item.UserId == userId, cancellationToken);
        if (trip is null) return NotFound();

        var pins = new List<MapPinResponse>();
        var lodgings = await db.Lodgings.AsNoTracking()
            .Where(item => item.TripId == tripId && item.Latitude != null && item.Longitude != null)
            .ToListAsync(cancellationToken);
        pins.AddRange(lodgings.Select(item =>
            new MapPinResponse("lodging", item.Id, item.Name, item.Latitude!.Value, item.Longitude!.Value)));

        var itineraryItems = await db.ItineraryItems.AsNoTracking()
            .Where(item => item.TripId == tripId && item.Latitude != null && item.Longitude != null)
            .ToListAsync(cancellationToken);
        pins.AddRange(itineraryItems.Select(item =>
            new MapPinResponse("item", item.Id, item.Title, item.Latitude!.Value, item.Longitude!.Value)));

        if (!string.IsNullOrWhiteSpace(trip.City))
        {
            var cityQuery = LocationGeocoding.CityQuery(trip);
            var raceQuery = string.Join(" ", new[] { trip.RaceName, trip.City, trip.Country }
                .Where(value => !string.IsNullOrWhiteSpace(value)));
            var raceLocation = await geocodingService.GeocodeAsync(raceQuery, cancellationToken,
                new GeocodeContext(trip.City, cityQuery, trip.RaceName, RequireRaceMatch: true));
            if (raceLocation is not { Resolved: true, Latitude: not null, Longitude: not null })
                raceLocation = await geocodingService.GeocodeAsync(cityQuery, cancellationToken);
            if (raceLocation is { Resolved: true, Latitude: { } latitude, Longitude: { } longitude })
                pins.Add(new MapPinResponse("race", null, trip.RaceName, latitude, longitude));
        }

        return Ok(pins);
    }
}

public sealed record MapPinResponse(string Kind, Guid? SourceId, string Title, double Latitude, double Longitude);
