using System.Security.Claims;
using System.Data;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using TransitionZero.Api.Data;

namespace TransitionZero.Api.Controllers;

[ApiController]
[Authorize]
[Route("api/trips")]
public sealed class TripsController(AppDbContext db) : ControllerBase
{
    [HttpPost]
    public async Task<ActionResult<TripResponse>> Create(CreateTripRequest request, CancellationToken cancellationToken)
    {
        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (userId is null) return Unauthorized();
        if ((request.RaceId is not null ? 1 : 0) + (request.TrackerEntryId.HasValue ? 1 : 0) +
            (request.ManualRace is not null ? 1 : 0) != 1)
            return Invalid("Select exactly one race source.");

        RaceEvent? race = null;
        var status = "planning";
        if (request.RaceId is not null)
        {
            race = await db.RaceEvents.SingleOrDefaultAsync(r => r.Id == request.RaceId, cancellationToken);
            if (race is null) return NotFound();
            if (race.EntryType != "open") return Invalid("This race must be tracked before planning a trip.");
        }
        else if (request.TrackerEntryId is not null)
        {
            var entry = await db.TrackerEntries.Include(e => e.Race)
                .SingleOrDefaultAsync(e => e.Id == request.TrackerEntryId && e.UserId == userId, cancellationToken);
            if (entry is null) return NotFound();
            if (entry.Status is not ("entered" or "got-in"))
                return Invalid("The tracker entry must be entered or confirmed.");
            if (await db.Trips.AnyAsync(t => t.TrackerEntryId == entry.Id, cancellationToken))
                return Conflict(new ProblemDetails { Title = "A trip already exists for this tracker entry.", Status = 409 });
            race = entry.Race;
            status = entry.Status == "entered" ? "ballot-pending" : "planning";
        }
        else if (string.IsNullOrWhiteSpace(request.ManualRace!.Name) ||
                 string.IsNullOrWhiteSpace(request.ManualRace.City) || request.ManualRace.RaceDate is null)
            return Invalid("Race name, city and race date are required.");

        var raceName = race?.Name ?? request.ManualRace!.Name!.Trim();
        var city = race?.City ?? request.ManualRace!.City!.Trim();
        var raceStartDate = race is null ? request.ManualRace!.RaceDate : race.NextDate;
        var raceEndDate = race?.NextEndDate;
        var name = request.Name is null ? $"{raceName} — {city}" : request.Name.Trim();
        if (string.IsNullOrWhiteSpace(name)) return Invalid("Trip name is required.");
        if (request.IsLocal && (request.ArriveDate.HasValue || request.DepartDate.HasValue))
            return Invalid("Local trip creation does not accept arrival or departure dates.");
        if (!request.IsLocal && !raceStartDate.HasValue && (!request.ArriveDate.HasValue || !request.DepartDate.HasValue))
            return Invalid("Arrival and departure dates are required when the race date is unknown.");

        DateOnly? arriveDate;
        DateOnly? departDate;
        try
        {
            arriveDate = request.ArriveDate ?? raceStartDate?.AddDays(-1);
            departDate = request.IsLocal ? (raceStartDate.HasValue ? raceEndDate ?? raceStartDate : null)
                : request.DepartDate ?? (raceEndDate ?? raceStartDate)?.AddDays(2);
        }
        catch (ArgumentOutOfRangeException)
        {
            return Invalid("The race date cannot be used to calculate trip dates.");
        }
        if (departDate < arriveDate) return Invalid("Departure date must be on or after arrival date.");

        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, cancellationToken);
        // Serialize trip creation for this user, including requests from different creation paths.
        var owner = await db.Users.FromSqlInterpolated($"SELECT * FROM AspNetUsers WITH (UPDLOCK, HOLDLOCK) WHERE Id = {userId}")
            .AsNoTracking().SingleOrDefaultAsync(cancellationToken);
        if (owner is null) return Unauthorized();
        if (request.TrackerEntryId.HasValue &&
            await db.Trips.AnyAsync(t => t.TrackerEntryId == request.TrackerEntryId, cancellationToken))
            return Conflict(new ProblemDetails { Title = "A trip already exists for this tracker entry.", Status = 409 });

        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        var effectiveDate = raceStartDate ?? arriveDate;
        if (!effectiveDate.HasValue || effectiveDate >= today)
        {
            var candidates = db.Trips.AsNoTracking().Where(t => t.UserId == userId &&
                (t.Status == "planning" || t.Status == "ballot-pending") &&
                t.RaceStartDate == raceStartDate &&
                ((t.RaceStartDate ?? t.ArriveDate) == null || (t.RaceStartDate ?? t.ArriveDate) >= today));
            candidates = race is not null
                ? candidates.Where(t => t.RaceId == race.Id)
                : candidates.Where(t => t.RaceId == null && t.RaceName.Trim().ToLower() == raceName.ToLowerInvariant());
            var existingId = await candidates.OrderBy(t => t.CreatedAt).ThenBy(t => t.Id)
                .Select(t => (Guid?)t.Id).FirstOrDefaultAsync(cancellationToken);
            if (existingId is { } id)
            {
                var problem = new ProblemDetails { Title = "You already have a trip for this race", Status = 409 };
                problem.Extensions["existingTripId"] = id;
                return Conflict(problem);
            }
        }

        var trip = new Trip
        {
            Id = Guid.NewGuid(), UserId = userId, RaceId = race?.Id, Race = race,
            TrackerEntryId = request.TrackerEntryId, Status = status, Name = name,
            RaceName = raceName, City = city, Country = race?.Country,
            RaceStartDate = raceStartDate, RaceEndDate = raceEndDate,
            ArriveDate = arriveDate, DepartDate = departDate, IsLocal = request.IsLocal, CreatedAt = DateTimeOffset.UtcNow
        };
        db.Trips.Add(trip);
        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException ex) when (request.TrackerEntryId.HasValue &&
            ex.InnerException is SqlException { Number: 2601 or 2627 })
        {
            if (!await db.Trips.AsNoTracking().AnyAsync(t => t.TrackerEntryId == request.TrackerEntryId, cancellationToken))
                throw;
            return Conflict(new ProblemDetails { Title = "A trip already exists for this tracker entry.", Status = 409 });
        }
        await transaction.CommitAsync(cancellationToken);
        return CreatedAtAction(nameof(GetById), new { id = trip.Id }, ToResponse(trip));
    }

    [HttpGet]
    public async Task<ActionResult<List<TripResponse>>> Get(CancellationToken cancellationToken)
    {
        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (userId is null) return Unauthorized();
        var trips = await db.Trips.AsNoTracking().Include(t => t.Race).Where(t => t.UserId == userId)
            .OrderBy(t => (t.RaceStartDate ?? t.ArriveDate) == null)
            .ThenBy(t => t.RaceStartDate ?? t.ArriveDate).ToListAsync(cancellationToken);
        return Ok(trips.Select(ToResponse).ToList());
    }

    [HttpGet("{id:guid}")]
    public async Task<ActionResult<TripResponse>> GetById(Guid id, CancellationToken cancellationToken)
    {
        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (userId is null) return Unauthorized();
        var trip = await db.Trips.AsNoTracking().Include(t => t.Race)
            .SingleOrDefaultAsync(t => t.Id == id && t.UserId == userId, cancellationToken);
        return trip is null ? NotFound() : Ok(ToResponse(trip));
    }

    [HttpPatch("{id:guid}")]
    public async Task<ActionResult<TripResponse>> Update(Guid id, UpdateTripRequest request, CancellationToken cancellationToken)
    {
        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (userId is null) return Unauthorized();
        var trip = await db.Trips.Include(t => t.Race).SingleOrDefaultAsync(t => t.Id == id && t.UserId == userId, cancellationToken);
        if (trip is null) return NotFound();

        if (!request.HasName && !request.HasArriveDate && !request.HasDepartDate && !request.HasIsLocal)
            return Invalid("At least one trip field is required.");
        if (request.HasName && string.IsNullOrWhiteSpace(request.Name))
            return Invalid("Trip name is required.");
        if ((request.HasArriveDate && !request.ArriveDate.HasValue) ||
            (request.HasDepartDate && !request.DepartDate.HasValue))
            return Invalid("Arrival and departure dates cannot be null.");
        if (request.HasIsLocal && request.IsLocal != false)
            return Invalid("Only switching to traveling is supported.");

        var arriveDate = request.ArriveDate ?? trip.ArriveDate;
        var departDate = request.DepartDate ?? trip.DepartDate;
        if (arriveDate.HasValue != departDate.HasValue)
            return Invalid("Arrival and departure dates must both be provided.");
        if (departDate < arriveDate) return Invalid("Departure date must be on or after arrival date.");

        if (request.HasName) trip.Name = request.Name!.Trim();
        trip.ArriveDate = arriveDate;
        trip.DepartDate = departDate;
        if (request.HasIsLocal) trip.IsLocal = false;
        await db.SaveChangesAsync(cancellationToken);
        return Ok(ToResponse(trip));
    }

    [HttpDelete("{id:guid}")]
    public async Task<IActionResult> Delete(Guid id, CancellationToken cancellationToken)
    {
        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (userId is null) return Unauthorized();
        var trip = await db.Trips.SingleOrDefaultAsync(t => t.Id == id && t.UserId == userId, cancellationToken);
        if (trip is null) return NotFound();
        db.Trips.Remove(trip);
        await db.SaveChangesAsync(cancellationToken);
        return NoContent();
    }

    [HttpPost("{id:guid}/result-prompt/dismiss")]
    public async Task<IActionResult> DismissResultPrompt(Guid id, CancellationToken cancellationToken)
    {
        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (userId is null) return Unauthorized();
        var trips = db.Trips.Where(t => t.Id == id && t.UserId == userId);
        var dismissedAt = DateTimeOffset.UtcNow;
        var updated = await trips.Where(t => t.ResultPromptDismissedAt == null)
            .ExecuteUpdateAsync(setters => setters.SetProperty(t => t.ResultPromptDismissedAt, dismissedAt), cancellationToken);
        if (updated == 0 && !await trips.AnyAsync(cancellationToken)) return NotFound();
        return NoContent();
    }

    [HttpPatch("{id:guid}/result")]
    public async Task<ActionResult<TripResponse>> RecordResult(Guid id, RecordTripResultRequest request, CancellationToken cancellationToken)
    {
        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (userId is null) return Unauthorized();
        var trip = await db.Trips.Include(t => t.Race).SingleOrDefaultAsync(t => t.Id == id && t.UserId == userId, cancellationToken);
        if (trip is null) return NotFound();

        if (request.Result is not (null or "finished" or "dnf" or "dns"))
            return Invalid("Select a valid result.");
        var finishTime = request.FinishTime?.Trim();
        if (request.Result is not null && request.Result != "finished" && finishTime is not null)
            return Invalid("A finish time is only allowed for a finished race.");
        if (request.Result == "finished" && finishTime is not null &&
            !Regex.IsMatch(finishTime, @"\A(?:[0-9]+:[0-5][0-9]:[0-5][0-9]|[0-5][0-9]:[0-5][0-9])\z"))
            return Invalid("Enter a finish time in H:MM:SS or MM:SS format.");

        trip.Result = request.Result;
        trip.FinishTime = request.Result == "finished" ? finishTime : null;
        await db.SaveChangesAsync(cancellationToken);
        return Ok(ToResponse(trip));
    }

    private BadRequestObjectResult Invalid(string message) =>
        BadRequest(new ProblemDetails { Title = message, Status = 400 });

    internal static TripResponse ToResponse(Trip trip) =>
        new(trip.Id, trip.RaceId, trip.TrackerEntryId, trip.Status, trip.Name, trip.RaceName,
            trip.City, trip.Country, trip.RaceStartDate, trip.RaceEndDate, trip.ArriveDate, trip.DepartDate,
            trip.Result, trip.FinishTime, trip.ResultPromptDismissedAt, trip.IsLocal, trip.Race?.TypicalMonth, trip.Race?.OfficialUrl);
}

public sealed record CreateTripRequest(string? RaceId, Guid? TrackerEntryId, ManualRaceRequest? ManualRace,
    string? Name, DateOnly? ArriveDate, DateOnly? DepartDate, bool IsLocal = false);
public sealed record ManualRaceRequest(string? Name, string? City, DateOnly? RaceDate);
public sealed class UpdateTripRequest
{
    private string? name;
    private DateOnly? arriveDate;
    private DateOnly? departDate;
    private bool? isLocal;

    public string? Name { get => name; set { name = value; HasName = true; } }
    public DateOnly? ArriveDate { get => arriveDate; set { arriveDate = value; HasArriveDate = true; } }
    public DateOnly? DepartDate { get => departDate; set { departDate = value; HasDepartDate = true; } }
    public bool? IsLocal { get => isLocal; set { isLocal = value; HasIsLocal = true; } }
    [JsonIgnore] public bool HasName { get; private set; }
    [JsonIgnore] public bool HasArriveDate { get; private set; }
    [JsonIgnore] public bool HasDepartDate { get; private set; }
    [JsonIgnore] public bool HasIsLocal { get; private set; }
}
public sealed record RecordTripResultRequest(string? Result, string? FinishTime);
public sealed record TripResponse(Guid Id, string? RaceId, Guid? TrackerEntryId, string Status, string Name,
    string RaceName, string City, string? Country, DateOnly? RaceStartDate, DateOnly? RaceEndDate,
    DateOnly? ArriveDate, DateOnly? DepartDate, string? Result, string? FinishTime, DateTimeOffset? ResultPromptDismissedAt, bool IsLocal, int? TypicalMonth, string? OfficialUrl);
