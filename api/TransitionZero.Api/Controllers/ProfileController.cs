using System.Security.Claims;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using TransitionZero.Api.Data;

namespace TransitionZero.Api.Controllers;

[ApiController]
[Authorize]
[Route("api/profile")]
public sealed class ProfileController(AppDbContext db) : ControllerBase
{
    private static readonly HashSet<string> Disciplines = ["run", "triathlon", "hyrox", "cycling", "swim"];

    [HttpGet]
    public async Task<ActionResult<ProfileResponse>> Get(CancellationToken cancellationToken)
    {
        var user = await FindUser(cancellationToken);
        return user is null ? Unauthorized() : Ok(await CreateResponse(user, cancellationToken));
    }

    [HttpPut]
    public async Task<ActionResult<ProfileResponse>> Put(ProfileUpdate request, CancellationToken cancellationToken)
    {
        if (request.Disciplines is null || request.Disciplines.Any(d => d is null || !Disciplines.Contains(d)))
            return BadRequest(new ProblemDetails { Title = "Invalid discipline", Status = 400 });

        var user = await FindUser(cancellationToken);
        if (user is null) return Unauthorized();
        var desired = request.Disciplines.ToHashSet(StringComparer.Ordinal);
        var existing = await db.UserDisciplines.Where(d => d.UserId == user.Id).ToListAsync(cancellationToken);
        db.UserDisciplines.RemoveRange(existing.Where(d => !desired.Contains(d.Discipline)));
        var current = existing.Select(d => d.Discipline).ToHashSet(StringComparer.Ordinal);
        db.UserDisciplines.AddRange(desired.Except(current).Select(d => new UserDiscipline { UserId = user.Id, Discipline = d }));
        user.DisplayName = string.IsNullOrWhiteSpace(request.DisplayName) ? null : request.DisplayName.Trim();
        if (request.HasHomeAirport)
            user.HomeAirport = string.IsNullOrWhiteSpace(request.HomeAirport) ? null : request.HomeAirport.Trim();
        await db.SaveChangesAsync(cancellationToken);
        return Ok(await CreateResponse(user, cancellationToken));
    }

    [HttpDelete]
    public async Task<IActionResult> Delete(CancellationToken cancellationToken)
    {
        var user = await FindUser(cancellationToken);
        if (user is null) return Unauthorized();

        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        var tripIds = await db.Trips.Where(trip => trip.UserId == user.Id)
            .Select(trip => trip.Id).ToArrayAsync(cancellationToken);

        await db.TravelSegments.Where(item => tripIds.Contains(item.TripId)).ExecuteDeleteAsync(cancellationToken);
        await db.Lodgings.Where(item => tripIds.Contains(item.TripId)).ExecuteDeleteAsync(cancellationToken);
        await db.CrewMembers.Where(item => tripIds.Contains(item.TripId)).ExecuteDeleteAsync(cancellationToken);
        await db.ItineraryItems.Where(item => tripIds.Contains(item.TripId)).ExecuteDeleteAsync(cancellationToken);
        await db.GearItems.Where(item => tripIds.Contains(item.TripId)).ExecuteDeleteAsync(cancellationToken);
        await db.Trips.Where(trip => trip.UserId == user.Id).ExecuteDeleteAsync(cancellationToken);
        await db.TrackerEntries.Where(entry => entry.UserId == user.Id).ExecuteDeleteAsync(cancellationToken);
        await db.UserDisciplines.Where(discipline => discipline.UserId == user.Id).ExecuteDeleteAsync(cancellationToken);
        db.Users.Remove(user);
        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);

        return NoContent();
    }

    [HttpPost("complete-onboarding")]
    public async Task<ActionResult<ProfileResponse>> CompleteOnboarding(CancellationToken cancellationToken)
    {
        var user = await FindUser(cancellationToken);
        if (user is null) return Unauthorized();
        await db.Users.Where(u => u.Id == user.Id && u.OnboardingCompletedAt == null)
            .ExecuteUpdateAsync(setters => setters.SetProperty(u => u.OnboardingCompletedAt, DateTimeOffset.UtcNow), cancellationToken);
        await db.Entry(user).ReloadAsync(cancellationToken);
        return Ok(await CreateResponse(user, cancellationToken));
    }

    private Task<ApplicationUser?> FindUser(CancellationToken cancellationToken)
    {
        var id = User.FindFirstValue(ClaimTypes.NameIdentifier);
        return db.Users.SingleOrDefaultAsync(user => user.Id == id, cancellationToken);
    }

    private async Task<ProfileResponse> CreateResponse(ApplicationUser user, CancellationToken cancellationToken) =>
        new(user.Email!, user.DisplayName,
            await db.UserDisciplines.Where(d => d.UserId == user.Id).OrderBy(d => d.Discipline)
                .Select(d => d.Discipline).ToArrayAsync(cancellationToken),
            user.OnboardingCompletedAt is not null, user.HomeAirport);
}

public sealed class ProfileUpdate
{
    private string? homeAirport;
    public string? DisplayName { get; set; }
    public string[]? Disciplines { get; set; }
    public string? HomeAirport { get => homeAirport; set { homeAirport = value; HasHomeAirport = true; } }
    [JsonIgnore] public bool HasHomeAirport { get; private set; }
}
public sealed record ProfileResponse(string Email, string? DisplayName, string[] Disciplines, bool OnboardingCompleted, string? HomeAirport);
