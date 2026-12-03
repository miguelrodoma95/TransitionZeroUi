using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using TransitionZero.Api.Data;

namespace TransitionZero.Api.Controllers;

[ApiController]
[Authorize]
[Route("api/dashboard")]
public sealed class DashboardController(AppDbContext db) : ControllerBase
{
    [HttpGet]
    public async Task<ActionResult<DashboardResponse>> Get(CancellationToken ct)
    {
        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (userId is null) return Unauthorized();
        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        var trips = await db.Trips.AsNoTracking().Include(t => t.Race)
            .Where(t => t.UserId == userId &&
                (t.Status == "planning" || t.Status == "ballot-pending") &&
                ((t.RaceStartDate ?? t.ArriveDate) == null || (t.RaceStartDate ?? t.ArriveDate) >= today))
            .OrderBy(t => (t.RaceStartDate ?? t.ArriveDate) == null)
            .ThenBy(t => t.RaceStartDate ?? t.ArriveDate)
            .ToListAsync(ct);

        var lodgings = await db.Lodgings.AsNoTracking()
            .Where(l => l.Trip.UserId == userId &&
                (l.Trip.Status == "planning" || l.Trip.Status == "ballot-pending") &&
                ((l.Trip.RaceStartDate ?? l.Trip.ArriveDate) == null || (l.Trip.RaceStartDate ?? l.Trip.ArriveDate) >= today) &&
                l.FreeCancellationUntil != null && l.FreeCancellationUntil >= today)
            .ToListAsync(ct);
        var comingUp = lodgings.Select(l => new DashboardDeadline(l.FreeCancellationUntil!.Value, "cancellation",
                $"{l.Name} — free cancellation ends", l.TripId))
            .OrderBy(d => d.Date).Take(5).ToList();

        var entries = await db.TrackerEntries.AsNoTracking().Include(e => e.Race)
            .Where(e => e.UserId == userId).ToListAsync(ct);
        var orderedEntries = TrackerEntriesController.OrderResponses(
            entries.Select(e => TrackerEntriesController.ToResponse(e, null))).ToList();
        var next = orderedEntries.FirstOrDefault();
        var tracker = next is null ? null : new DashboardTracker(orderedEntries.Count, next.RaceName, next.Status);
        return Ok(new DashboardResponse(trips.FirstOrDefault() is { } first ? TripsController.ToResponse(first) : null,
            trips.Skip(1).Select(TripsController.ToResponse).ToList(), comingUp, tracker));
    }
}

public sealed record DashboardResponse(TripResponse? NextTrip, List<TripResponse> UpcomingTrips,
    List<DashboardDeadline> ComingUp, DashboardTracker? Tracker);
public sealed record DashboardDeadline(DateOnly Date, string Kind, string Label, Guid TripId);
public sealed record DashboardTracker(int Count, string NextEntryName, string NextEntryStatus);
