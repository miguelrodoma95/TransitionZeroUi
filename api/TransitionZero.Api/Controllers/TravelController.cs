using System.Globalization;
using System.Security.Claims;
using System.Text.Json;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using TransitionZero.Api.Data;
using TransitionZero.Api.Services;

namespace TransitionZero.Api.Controllers;

[ApiController]
[Authorize]
[Route("api/trips/{tripId:guid}")]
public sealed class TravelController(AppDbContext db, IMapGeocodingService geocodingService) : ControllerBase
{
    private Task<bool> Owns(Guid tripId, CancellationToken ct) =>
        db.Trips.AnyAsync(t => t.Id == tripId && t.UserId == User.FindFirstValue(ClaimTypes.NameIdentifier), ct);

    private Task<Trip?> OwnedTrip(Guid tripId, CancellationToken ct) =>
        db.Trips.AsNoTracking().SingleOrDefaultAsync(
            t => t.Id == tripId && t.UserId == User.FindFirstValue(ClaimTypes.NameIdentifier), ct);

    private BadRequestObjectResult Invalid() =>
        BadRequest(new ProblemDetails { Title = "Invalid travel details.", Status = 400 });

    [HttpGet("travel")]
    public async Task<IActionResult> GetTravel(Guid tripId, CancellationToken ct)
    {
        if (!await Owns(tripId, ct)) return NotFound();
        var items = await db.TravelSegments.AsNoTracking().Where(x => x.TripId == tripId)
            .OrderBy(x => x.DepartAt).ThenBy(x => x.Id).ToListAsync(ct);
        return Ok(items.Select(TravelDto));
    }

    [HttpPost("travel")]
    public async Task<IActionResult> CreateTravel(Guid tripId, [FromBody] JsonElement input, CancellationToken ct)
    {
        if (!await Owns(tripId, ct)) return NotFound();
        var item = new TravelSegment { Id = Guid.NewGuid(), TripId = tripId };
        if (!ApplyTravel(item, input)) return Invalid();
        db.TravelSegments.Add(item);
        await db.SaveChangesAsync(ct);
        return Created($"/api/trips/{tripId}/travel/{item.Id}", TravelDto(item));
    }

    [HttpPatch("travel/{id:guid}")]
    public async Task<IActionResult> UpdateTravel(Guid tripId, Guid id, [FromBody] JsonElement input, CancellationToken ct)
    {
        if (!await Owns(tripId, ct)) return NotFound();
        var item = await db.TravelSegments.SingleOrDefaultAsync(x => x.TripId == tripId && x.Id == id, ct);
        if (item is null) return NotFound();
        if (!ApplyTravel(item, input)) return Invalid();
        await db.SaveChangesAsync(ct);
        return Ok(TravelDto(item));
    }

    [HttpDelete("travel/{id:guid}")]
    public async Task<IActionResult> DeleteTravel(Guid tripId, Guid id, CancellationToken ct)
    {
        if (!await Owns(tripId, ct)) return NotFound();
        var item = await db.TravelSegments.SingleOrDefaultAsync(x => x.TripId == tripId && x.Id == id, ct);
        if (item is null) return NotFound();
        db.TravelSegments.Remove(item);
        await db.SaveChangesAsync(ct);
        return NoContent();
    }

    [HttpGet("lodging")]
    public async Task<IActionResult> GetLodging(Guid tripId, CancellationToken ct)
    {
        if (!await Owns(tripId, ct)) return NotFound();
        var items = await db.Lodgings.AsNoTracking().Where(x => x.TripId == tripId)
            .OrderBy(x => x.CheckIn).ThenBy(x => x.Id).ToListAsync(ct);
        return Ok(items.Select(LodgingDto));
    }

    [HttpPost("lodging")]
    public async Task<IActionResult> CreateLodging(Guid tripId, [FromBody] JsonElement input, CancellationToken ct)
    {
        var trip = await OwnedTrip(tripId, ct);
        if (trip is null) return NotFound();
        var item = new Lodging { Id = Guid.NewGuid(), TripId = tripId };
        if (!LocationGeocoding.TryReadCoordinates(input, out var coordinates) || !ApplyLodging(item, input)) return Invalid();
        await UpdateLodgingGeocode(item, trip, null, true, coordinates, ct);
        db.Lodgings.Add(item);
        await db.SaveChangesAsync(ct);
        return Created($"/api/trips/{tripId}/lodging/{item.Id}", LodgingDto(item));
    }

    [HttpPatch("lodging/{id:guid}")]
    public async Task<IActionResult> UpdateLodging(Guid tripId, Guid id, [FromBody] JsonElement input, CancellationToken ct)
    {
        var trip = await OwnedTrip(tripId, ct);
        if (trip is null) return NotFound();
        var item = await db.Lodgings.SingleOrDefaultAsync(x => x.TripId == tripId && x.Id == id, ct);
        if (item is null) return NotFound();
        var previousAddress = item.Address;
        if (!LocationGeocoding.TryReadCoordinates(input, out var coordinates) || !ApplyLodging(item, input)) return Invalid();
        await UpdateLodgingGeocode(item, trip, previousAddress, false, coordinates, ct);
        await db.SaveChangesAsync(ct);
        return Ok(LodgingDto(item));
    }

    [HttpDelete("lodging/{id:guid}")]
    public async Task<IActionResult> DeleteLodging(Guid tripId, Guid id, CancellationToken ct)
    {
        if (!await Owns(tripId, ct)) return NotFound();
        var item = await db.Lodgings.SingleOrDefaultAsync(x => x.TripId == tripId && x.Id == id, ct);
        if (item is null) return NotFound();
        db.Lodgings.Remove(item);
        await db.SaveChangesAsync(ct);
        return NoContent();
    }

    [HttpGet("crew")]
    public async Task<IActionResult> GetCrew(Guid tripId, CancellationToken ct)
    {
        if (!await Owns(tripId, ct)) return NotFound();
        var items = await db.CrewMembers.AsNoTracking().Where(x => x.TripId == tripId)
            .OrderBy(x => x.CreationOrder).ToListAsync(ct);
        return Ok(items.Select(CrewDto));
    }

    [HttpPost("crew")]
    public async Task<IActionResult> CreateCrew(Guid tripId, [FromBody] JsonElement input, CancellationToken ct)
    {
        if (!await Owns(tripId, ct)) return NotFound();
        var item = new CrewMember { Id = Guid.NewGuid(), TripId = tripId };
        if (!ApplyCrew(item, input)) return Invalid();
        db.CrewMembers.Add(item);
        await db.SaveChangesAsync(ct);
        return Created($"/api/trips/{tripId}/crew/{item.Id}", CrewDto(item));
    }

    [HttpPatch("crew/{id:guid}")]
    public async Task<IActionResult> UpdateCrew(Guid tripId, Guid id, [FromBody] JsonElement input, CancellationToken ct)
    {
        if (!await Owns(tripId, ct)) return NotFound();
        var item = await db.CrewMembers.SingleOrDefaultAsync(x => x.TripId == tripId && x.Id == id, ct);
        if (item is null) return NotFound();
        if (!ApplyCrew(item, input)) return Invalid();
        await db.SaveChangesAsync(ct);
        return Ok(CrewDto(item));
    }

    [HttpDelete("crew/{id:guid}")]
    public async Task<IActionResult> DeleteCrew(Guid tripId, Guid id, CancellationToken ct)
    {
        if (!await Owns(tripId, ct)) return NotFound();
        var item = await db.CrewMembers.SingleOrDefaultAsync(x => x.TripId == tripId && x.Id == id, ct);
        if (item is null) return NotFound();
        db.CrewMembers.Remove(item);
        await db.SaveChangesAsync(ct);
        return NoContent();
    }

    private static bool ReadString(JsonElement input, string name, ref string? value)
    {
        if (!input.TryGetProperty(name, out var property)) return true;
        if (property.ValueKind == JsonValueKind.Null) { value = null; return true; }
        if (property.ValueKind != JsonValueKind.String) return false;
        value = property.GetString();
        return true;
    }

    private static bool ApplyTravel(TravelSegment item, JsonElement input)
    {
        if (input.ValueKind != JsonValueKind.Object || !input.EnumerateObject().Any(p =>
            p.Name is "type" or "carrier" or "number" or "fromLocation" or "toLocation" or "departAt" or "arriveAt" or "confirmationCode")) return false;
        string? type = item.Type, carrier = item.Carrier, number = item.Number,
            from = item.FromLocation, to = item.ToLocation, depart = item.DepartAt,
            arrive = item.ArriveAt, confirmation = item.ConfirmationCode;
        if (!ReadString(input, "type", ref type) || !ReadString(input, "carrier", ref carrier) ||
            !ReadString(input, "number", ref number) || !ReadString(input, "fromLocation", ref from) ||
            !ReadString(input, "toLocation", ref to) || !ReadString(input, "departAt", ref depart) ||
            !ReadString(input, "arriveAt", ref arrive) || !ReadString(input, "confirmationCode", ref confirmation) ||
            type is not ("flight" or "train" or "drive" or "ferry") || string.IsNullOrWhiteSpace(from) ||
            string.IsNullOrWhiteSpace(to) || !WallClock(depart, out var departDate) ||
            !WallClock(arrive, out var arriveDate) || arriveDate < departDate) return false;
        item.Type = type; item.Carrier = carrier; item.Number = number;
        item.FromLocation = from.Trim(); item.ToLocation = to.Trim();
        item.DepartAt = depart!; item.ArriveAt = arrive!; item.ConfirmationCode = confirmation;
        return true;
    }

    private static bool WallClock(string? value, out DateTime result) =>
        DateTime.TryParseExact(value, "yyyy-MM-dd'T'HH:mm:ss", CultureInfo.InvariantCulture,
            DateTimeStyles.None, out result);

    private static bool ApplyLodging(Lodging item, JsonElement input)
    {
        if (input.ValueKind != JsonValueKind.Object || !input.EnumerateObject().Any(p =>
            p.Name is "name" or "address" or "checkIn" or "checkOut" or "freeCancellationUntil" or "confirmationCode" or "latitude" or "longitude")) return false;
        string? name = item.Name, address = item.Address, confirmation = item.ConfirmationCode;
        string? checkIn = item.CheckIn == default ? null : item.CheckIn.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        string? checkOut = item.CheckOut == default ? null : item.CheckOut.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        string? cancellation = item.FreeCancellationUntil?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        if (!ReadString(input, "name", ref name) || !ReadString(input, "address", ref address) ||
            !ReadString(input, "checkIn", ref checkIn) || !ReadString(input, "checkOut", ref checkOut) ||
            !ReadString(input, "freeCancellationUntil", ref cancellation) ||
            !ReadString(input, "confirmationCode", ref confirmation) || string.IsNullOrWhiteSpace(name) ||
            !DateOnly.TryParseExact(checkIn, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var start) ||
            !DateOnly.TryParseExact(checkOut, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var end) ||
            end <= start) return false;
        DateOnly? cancelDate = null;
        if (cancellation is not null)
        {
            if (!DateOnly.TryParseExact(cancellation, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var parsed)) return false;
            cancelDate = parsed;
        }
        item.Name = name.Trim(); item.Address = address; item.CheckIn = start; item.CheckOut = end;
        item.FreeCancellationUntil = cancelDate; item.ConfirmationCode = confirmation;
        return true;
    }

    private async Task UpdateLodgingGeocode(Lodging item, Trip trip, string? previousAddress, bool isNew,
        (double Latitude, double Longitude)? coordinates, CancellationToken cancellationToken)
    {
        (item.Latitude, item.Longitude, item.GeocodeStatus) = await LocationGeocoding.ResolveAsync(
            geocodingService, trip, item.Address, previousAddress, isNew,
            item.Latitude, item.Longitude, item.GeocodeStatus, coordinates, cancellationToken);
    }

    private static bool ApplyCrew(CrewMember item, JsonElement input)
    {
        if (input.ValueKind != JsonValueKind.Object || !input.TryGetProperty("name", out _)) return false;
        string? name = item.Name;
        if (!ReadString(input, "name", ref name) || string.IsNullOrWhiteSpace(name)) return false;
        item.Name = name.Trim();
        return true;
    }

    private static object TravelDto(TravelSegment x) => new
        { x.Id, x.TripId, x.Type, x.Carrier, x.Number, x.FromLocation, x.ToLocation, x.DepartAt, x.ArriveAt, x.ConfirmationCode };
    private static object LodgingDto(Lodging x) => new
        { x.Id, x.TripId, x.Name, x.Address, x.CheckIn, x.CheckOut, x.FreeCancellationUntil, x.ConfirmationCode,
            x.Latitude, x.Longitude, x.GeocodeStatus };
    private static object CrewDto(CrewMember x) => new { x.Id, x.TripId, x.Name };
}
