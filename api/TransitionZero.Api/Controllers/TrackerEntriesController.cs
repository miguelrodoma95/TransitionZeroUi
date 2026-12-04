using System.Security.Claims;
using System.Text.Json;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using TransitionZero.Api.Data;

namespace TransitionZero.Api.Controllers;

[ApiController]
[Authorize]
[Route("api/tracker-entries")]
public sealed class TrackerEntriesController(AppDbContext db) : ControllerBase
{
    [HttpGet]
    public async Task<ActionResult<List<TrackerEntryResponse>>> Get(CancellationToken ct)
    {
        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (userId is null) return Unauthorized();
        var entries = await db.TrackerEntries.AsNoTracking().Include(e => e.Race)
            .Where(e => e.UserId == userId).ToListAsync(ct);
        var trips = await db.Trips.AsNoTracking()
            .Where(t => t.UserId == userId && t.TrackerEntryId != null)
            .ToDictionaryAsync(t => t.TrackerEntryId!.Value, ct);
        var responses = OrderResponses(entries.Select(e => ToResponse(e, trips.GetValueOrDefault(e.Id)))).ToList();
        return Ok(responses);
    }

    [HttpPost]
    public async Task<ActionResult<TrackerEntryResponse>> Create(CreateTrackerEntryRequest request, CancellationToken ct)
    {
        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (userId is null) return Unauthorized();
        var race = await db.RaceEvents.SingleOrDefaultAsync(r => r.Id == request.RaceId, ct);
        if (race is null) return Invalid("Select a valid race.");
        if (await db.TrackerEntries.AnyAsync(e => e.UserId == userId && e.RaceId == race.Id, ct))
            return Conflict(new ProblemDetails { Title = "This race is already tracked.", Status = 409 });

        var now = DateTimeOffset.UtcNow;
        var entry = new TrackerEntry
        {
            Id = Guid.NewGuid(), UserId = userId, RaceId = race.Id, Race = race, Status = "watching",
            RaceName = race.Name, Discipline = race.Discipline, City = race.City, Country = race.Country,
            EntryType = race.EntryType, RaceStartDate = race.NextDate, RaceEndDate = race.NextEndDate,
            TypicalMonth = race.TypicalMonth, CreatedAt = now, UpdatedAt = now
        };
        db.TrackerEntries.Add(entry);
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException ex) when (ex.InnerException is SqlException { Number: 2601 or 2627 })
        {
            if (!await db.TrackerEntries.AsNoTracking().AnyAsync(e => e.UserId == userId && e.RaceId == race.Id, ct))
                throw;
            return Conflict(new ProblemDetails { Title = "This race is already tracked.", Status = 409 });
        }
        return Created("/api/tracker-entries", ToResponse(entry, null));
    }

    [HttpPatch("{id:guid}")]
    public async Task<ActionResult<TrackerEntryResponse>> Update(Guid id, [FromBody] JsonElement input, CancellationToken ct)
    {
        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (userId is null) return Unauthorized();
        var entry = await db.TrackerEntries.Include(e => e.Race)
            .SingleOrDefaultAsync(e => e.Id == id && e.UserId == userId, ct);
        if (entry is null) return NotFound();
        if (input.ValueKind != JsonValueKind.Object || !input.TryGetProperty("status", out var value) ||
            value.ValueKind != JsonValueKind.String ||
            value.GetString() is not ("watching" or "entered" or "got-in" or "didnt-get-in"))
            return Invalid("Select a valid tracker status.");

        entry.Status = value.GetString()!;
        entry.UpdatedAt = DateTimeOffset.UtcNow;
        var trip = await db.Trips.SingleOrDefaultAsync(t => t.TrackerEntryId == id && t.UserId == userId, ct);
        if (entry.Status == "got-in" && trip?.Status == "ballot-pending")
            trip.Status = "planning";
        await db.SaveChangesAsync(ct);
        return Ok(ToResponse(entry, trip));
    }

    [HttpDelete("{id:guid}")]
    public async Task<IActionResult> Delete(Guid id, CancellationToken ct)
    {
        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (userId is null) return Unauthorized();
        var entry = await db.TrackerEntries.SingleOrDefaultAsync(e => e.Id == id && e.UserId == userId, ct);
        if (entry is null) return NotFound();
        var trip = await db.Trips.SingleOrDefaultAsync(t => t.TrackerEntryId == id && t.UserId == userId, ct);
        if (trip is not null)
        {
            trip.TrackerEntryId = null;
            if (trip.Status == "ballot-pending") trip.Status = "planning";
        }
        db.TrackerEntries.Remove(entry);
        await db.SaveChangesAsync(ct);
        return NoContent();
    }

    private BadRequestObjectResult Invalid(string message) =>
        BadRequest(new ProblemDetails { Title = message, Status = 400 });

    internal static IOrderedEnumerable<TrackerEntryResponse> OrderResponses(IEnumerable<TrackerEntryResponse> entries) =>
        entries.OrderBy(e => e.RaceStartDate is null)
            .ThenBy(e => e.RaceStartDate)
            .ThenBy(e => e.RaceName, StringComparer.OrdinalIgnoreCase)
            .ThenBy(e => e.CreationOrder);

    internal static TrackerEntryResponse ToResponse(TrackerEntry entry, Trip? trip) =>
        new(entry.Id, entry.RaceId, entry.Status, entry.RaceName ?? entry.Race.Name,
            entry.Discipline ?? entry.Race.Discipline, entry.City ?? entry.Race.City,
            entry.Country ?? entry.Race.Country, entry.EntryType ?? entry.Race.EntryType,
            entry.RaceStartDate ?? entry.Race.NextDate, entry.RaceEndDate ?? entry.Race.NextEndDate,
            entry.TypicalMonth ?? entry.Race.TypicalMonth, entry.Race.EntryOpensAt, entry.Race.EntryClosesAt,
            entry.Race.ResultsDate, entry.Race.OfficialUrl, trip?.Id, trip?.Status, entry.CreationOrder);
}

public sealed record CreateTrackerEntryRequest(string? RaceId);
public sealed record TrackerEntryResponse(Guid Id, string RaceId, string Status, string RaceName,
    string Discipline, string City, string Country, string EntryType, DateOnly? RaceStartDate,
    DateOnly? RaceEndDate, int TypicalMonth, DateTimeOffset? EntryOpensAt, DateTimeOffset? EntryClosesAt,
    DateOnly? ResultsDate, string? OfficialUrl, Guid? LinkedTripId, string? LinkedTripStatus, long CreationOrder);
