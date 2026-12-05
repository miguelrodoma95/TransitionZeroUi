using System.Globalization;
using System.Security.Claims;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using TransitionZero.Api.Data;
using TransitionZero.Api.Services;

namespace TransitionZero.Api.Controllers;

[ApiController]
[Authorize]
[Route("api/trips/{tripId:guid}")]
public sealed class ItineraryController(AppDbContext db, IMapGeocodingService geocodingService) : ControllerBase
{
    private Task<Trip?> OwnedTrip(Guid tripId, CancellationToken ct) =>
        db.Trips.AsNoTracking().SingleOrDefaultAsync(
            t => t.Id == tripId && t.UserId == User.FindFirstValue(ClaimTypes.NameIdentifier), ct);

    [HttpGet("itinerary-items")]
    public async Task<IActionResult> GetItems(Guid tripId, CancellationToken ct)
    {
        if (await OwnedTrip(tripId, ct) is null) return NotFound();
        var items = await db.ItineraryItems.AsNoTracking().Where(x => x.TripId == tripId)
            .OrderBy(x => x.Date).ThenBy(x => x.StartTime != null).ThenBy(x => x.StartTime)
            .ThenBy(x => x.CreationOrder).ToListAsync(ct);
        return Ok(items.Select(ItemDto));
    }

    [HttpPost("itinerary-items")]
    public async Task<IActionResult> Create(Guid tripId, [FromBody] JsonElement input, CancellationToken ct)
    {
        var trip = await OwnedTrip(tripId, ct);
        if (trip is null) return NotFound();
        var item = new ItineraryItem { Id = Guid.NewGuid(), TripId = tripId };
        if (input.ValueKind != JsonValueKind.Object || !input.TryGetProperty("date", out _) ||
            !LocationGeocoding.TryReadCoordinates(input, out var coordinates) || !Apply(item, input, trip)) return Invalid();
        await UpdateItemGeocode(item, trip, null, true, coordinates, ct);
        db.ItineraryItems.Add(item);
        await db.SaveChangesAsync(ct);
        return Created($"/api/trips/{tripId}/itinerary-items/{item.Id}", ItemDto(item));
    }

    [HttpPatch("itinerary-items/{id:guid}")]
    public async Task<IActionResult> Update(Guid tripId, Guid id, [FromBody] JsonElement input, CancellationToken ct)
    {
        var trip = await OwnedTrip(tripId, ct);
        if (trip is null) return NotFound();
        var item = await db.ItineraryItems.SingleOrDefaultAsync(x => x.TripId == tripId && x.Id == id, ct);
        if (item is null) return NotFound();
        var previousLocation = item.Location;
        if (!LocationGeocoding.TryReadCoordinates(input, out var coordinates) || !Apply(item, input, trip)) return Invalid();
        await UpdateItemGeocode(item, trip, previousLocation, false, coordinates, ct);
        await db.SaveChangesAsync(ct);
        return Ok(ItemDto(item));
    }

    [HttpDelete("itinerary-items/{id:guid}")]
    public async Task<IActionResult> Delete(Guid tripId, Guid id, CancellationToken ct)
    {
        if (await OwnedTrip(tripId, ct) is null) return NotFound();
        var item = await db.ItineraryItems.SingleOrDefaultAsync(x => x.TripId == tripId && x.Id == id, ct);
        if (item is null) return NotFound();
        db.ItineraryItems.Remove(item);
        await db.SaveChangesAsync(ct);
        return NoContent();
    }

    [HttpGet("timeline")]
    public async Task<IActionResult> Timeline(Guid tripId, CancellationToken ct)
    {
        var trip = await OwnedTrip(tripId, ct);
        if (trip is null) return NotFound();
        var custom = await db.ItineraryItems.AsNoTracking().Where(x => x.TripId == tripId).ToListAsync(ct);
        var segments = await db.TravelSegments.AsNoTracking().Where(x => x.TripId == tripId).ToListAsync(ct);
        var lodgings = await db.Lodgings.AsNoTracking().Where(x => x.TripId == tripId).ToListAsync(ct);
        var rows = new List<TimelineRow>();
        rows.AddRange(custom.Select(x => new TimelineRow(new TimelineItem("custom", x.Id, x.Title, x.Date,
            x.StartTime, x.EndTime, null, x.Tag, x.Location, x.Details, null, x.GeocodeStatus), 3, x.CreationOrder)));
        foreach (var x in segments)
        {
            var depart = DateTime.ParseExact(x.DepartAt, "yyyy-MM-dd'T'HH:mm:ss", CultureInfo.InvariantCulture);
            var arrive = DateTime.ParseExact(x.ArriveAt, "yyyy-MM-dd'T'HH:mm:ss", CultureInfo.InvariantCulture);
            rows.Add(new TimelineRow(new TimelineItem("segment", x.Id,
                $"{char.ToUpperInvariant(x.Type[0])}{x.Type[1..]} · {x.FromLocation} → {x.ToLocation}",
                DateOnly.FromDateTime(depart), depart.ToString("HH:mm", CultureInfo.InvariantCulture),
                arrive.ToString("HH:mm", CultureInfo.InvariantCulture), DateOnly.FromDateTime(arrive),
                "travel", null, null, x.ConfirmationCode, null), 2, 0));
        }
        foreach (var x in lodgings)
        {
            rows.Add(new TimelineRow(new TimelineItem("lodging-checkin", x.Id, $"Check in · {x.Name}", x.CheckIn,
                null, null, null, "lodging", null, null, x.ConfirmationCode, null), 1, 0));
            rows.Add(new TimelineRow(new TimelineItem("lodging-checkout", x.Id, $"Check out · {x.Name}", x.CheckOut,
                null, null, null, "lodging", null, null, null, null), 1, 0));
        }
        if (trip.RaceStartDate is { } raceDate)
            rows.Add(new TimelineRow(new TimelineItem("race", null, trip.RaceName, raceDate,
                null, null, null, "race", null, null, null, null), 0, 0));

        var dates = rows.Select(x => x.Item.Date).ToList();
        if (trip.ArriveDate is { } arrival) dates.Add(arrival);
        if (trip.DepartDate is { } departure) dates.Add(departure);
        var grouped = rows.OrderBy(x => x.Item.Kind == "lodging-checkout" ? 0
                : x.Item.Kind == "lodging-checkin" ? 3 : x.Item.StartTime is not null ? 1 : 2)
            .ThenBy(x => x.Item.StartTime, StringComparer.Ordinal)
            .ThenBy(x => x.KindOrder).ThenBy(x => x.CreationOrder).ThenBy(x => x.Item.SourceId)
            .ThenBy(x => x.Item.Kind, StringComparer.Ordinal).GroupBy(x => x.Item.Date)
            .ToDictionary(g => g.Key, g => g.Select(x => x.Item).ToArray());
        var days = new List<object>();
        if (dates.Count == 0) return Ok(new { days });
        var last = dates.Max();
        for (var date = dates.Min(); ; date = date.AddDays(1))
        {
            days.Add(new { date, items = grouped.GetValueOrDefault(date) ?? [] });
            if (date == last) break;
        }
        return Ok(new { days });
    }

    private BadRequestObjectResult Invalid() =>
        BadRequest(new ProblemDetails { Title = "Invalid itinerary item.", Status = 400 });

    private static bool ReadString(JsonElement input, string name, ref string? value)
    {
        if (!input.TryGetProperty(name, out var property)) return true;
        if (property.ValueKind == JsonValueKind.Null) { value = null; return true; }
        if (property.ValueKind != JsonValueKind.String) return false;
        value = property.GetString();
        return true;
    }

    private static bool Apply(ItineraryItem item, JsonElement input, Trip trip)
    {
        if (input.ValueKind != JsonValueKind.Object || !input.EnumerateObject().Any(p =>
            p.Name is "title" or "date" or "startTime" or "endTime" or "tag" or "location" or "details" or "latitude" or "longitude")) return false;
        string? title = item.Title, date = item.Date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            start = item.StartTime, end = item.EndTime, tag = item.Tag, location = item.Location, details = item.Details;
        if (!ReadString(input, "title", ref title) || !ReadString(input, "date", ref date) ||
            !ReadString(input, "startTime", ref start) || !ReadString(input, "endTime", ref end) ||
            !ReadString(input, "tag", ref tag) || !ReadString(input, "location", ref location) ||
            !ReadString(input, "details", ref details) || string.IsNullOrWhiteSpace(title) ||
            !DateOnly.TryParseExact(date, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var parsed) ||
            (trip.ArriveDate.HasValue && parsed < trip.ArriveDate.Value) ||
            (trip.DepartDate.HasValue && parsed > trip.DepartDate.Value) ||
            tag is not (null or "travel" or "lodging" or "packet-pickup" or "gear-check" or "dining" or "tourism" or "spectator-spot") ||
            !ValidTime(start) || !ValidTime(end) || (end is not null && (start is null || string.CompareOrdinal(end, start) < 0)))
            return false;
        item.Title = title.Trim(); item.Date = parsed; item.StartTime = start; item.EndTime = end;
        item.Tag = tag; item.Location = location; item.Details = details;
        return true;
    }

    private async Task UpdateItemGeocode(ItineraryItem item, Trip trip, string? previousLocation, bool isNew,
        (double Latitude, double Longitude)? coordinates, CancellationToken cancellationToken)
    {
        (item.Latitude, item.Longitude, item.GeocodeStatus) = await LocationGeocoding.ResolveAsync(
            geocodingService, trip, item.Location, previousLocation, isNew,
            item.Latitude, item.Longitude, item.GeocodeStatus, coordinates, cancellationToken);
    }

    private static bool ValidTime(string? value) =>
        value is null || Regex.IsMatch(value, @"\A(?:[01][0-9]|2[0-3]):[0-5][0-9]\z");

    private static object ItemDto(ItineraryItem x) =>
        new { x.Id, x.TripId, x.Title, x.Date, x.StartTime, x.EndTime, x.Tag, x.Location,
            x.Latitude, x.Longitude, x.GeocodeStatus, x.Details, x.CreationOrder };

    private sealed record TimelineItem(string Kind, Guid? SourceId, string Title, DateOnly Date, string? StartTime,
        string? EndTime, DateOnly? EndDate, string? Tag, string? Location, string? Details, string? ConfirmationCode,
        string? GeocodeStatus);
    private sealed record TimelineRow(TimelineItem Item, int KindOrder, long CreationOrder);
}
