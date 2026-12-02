using System.Data;
using System.Security.Claims;
using System.Text.Json;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using TransitionZero.Api.Data;

namespace TransitionZero.Api.Controllers;

[ApiController]
[Authorize]
[Route("api/trips/{tripId:guid}/gear-items")]
public sealed class GearController(AppDbContext db) : ControllerBase
{
    private Task<Trip?> OwnedTrip(Guid tripId, CancellationToken ct) =>
        db.Trips.AsNoTracking().SingleOrDefaultAsync(
            t => t.Id == tripId && t.UserId == User.FindFirstValue(ClaimTypes.NameIdentifier), ct);

    [HttpGet]
    public async Task<IActionResult> Get(Guid tripId, CancellationToken ct)
    {
        if (await OwnedTrip(tripId, ct) is null) return NotFound();
        var items = await db.GearItems.AsNoTracking().Where(x => x.TripId == tripId)
            .OrderBy(x => x.CreationOrder).ToListAsync(ct);
        return Ok(items.Select(Dto));
    }

    [HttpPost]
    public async Task<IActionResult> Create(Guid tripId, [FromBody] JsonElement input, CancellationToken ct)
    {
        if (await OwnedTrip(tripId, ct) is null) return NotFound();
        var item = new GearItem { Id = Guid.NewGuid(), TripId = tripId };
        if (input.ValueKind != JsonValueKind.Object || !input.TryGetProperty("name", out _) ||
            !input.TryGetProperty("category", out _) || !Apply(item, input)) return Invalid();
        item.IsChecked = false;
        db.GearItems.Add(item);
        await db.SaveChangesAsync(ct);
        return Created($"/api/trips/{tripId}/gear-items/{item.Id}", Dto(item));
    }

    [HttpPatch("{id:guid}")]
    public async Task<IActionResult> Update(Guid tripId, Guid id, [FromBody] JsonElement input, CancellationToken ct)
    {
        if (await OwnedTrip(tripId, ct) is null) return NotFound();
        var item = await db.GearItems.SingleOrDefaultAsync(x => x.TripId == tripId && x.Id == id, ct);
        if (item is null) return NotFound();
        if (!Apply(item, input)) return Invalid();
        await db.SaveChangesAsync(ct);
        return Ok(Dto(item));
    }

    [HttpDelete("{id:guid}")]
    public async Task<IActionResult> Delete(Guid tripId, Guid id, CancellationToken ct)
    {
        if (await OwnedTrip(tripId, ct) is null) return NotFound();
        var item = await db.GearItems.SingleOrDefaultAsync(x => x.TripId == tripId && x.Id == id, ct);
        if (item is null) return NotFound();
        db.GearItems.Remove(item);
        await db.SaveChangesAsync(ct);
        return NoContent();
    }

    [HttpPost("seed-template")]
    public async Task<IActionResult> Seed(Guid tripId, CancellationToken ct)
    {
        var trip = await OwnedTrip(tripId, ct);
        if (trip is null) return NotFound();
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct);
        // Lock the parent so concurrent seeds for the same trip serialize before checking its items.
        var lockedTrip = await db.Trips.FromSqlInterpolated($"SELECT * FROM Trips WITH (UPDLOCK, HOLDLOCK) WHERE Id = {tripId}")
            .AsNoTracking().SingleOrDefaultAsync(ct);
        if (lockedTrip is null) return NotFound();
        if (await db.GearItems.AnyAsync(x => x.TripId == tripId, ct)) return Conflict();
        var discipline = trip.RaceId is null ? null :
            await db.RaceEvents.Where(x => x.Id == trip.RaceId).Select(x => x.Discipline).FirstOrDefaultAsync(ct);
        var template = GearTemplates.ByDiscipline.GetValueOrDefault(discipline ?? "generic")
            ?? GearTemplates.ByDiscipline["generic"];
        var items = template.SelectMany(group => group.Items.Select(name =>
            new GearItem { Id = Guid.NewGuid(), TripId = tripId, Name = name, Category = group.Category })).ToArray();
        // Save sequentially to ensure the database identities reflect the template order.
        foreach (var item in items)
        {
            db.GearItems.Add(item);
            await db.SaveChangesAsync(ct);
        }
        await transaction.CommitAsync(ct);
        return Created($"/api/trips/{tripId}/gear-items", items.Select(Dto));
    }

    private BadRequestObjectResult Invalid() =>
        BadRequest(new ProblemDetails { Title = "Invalid gear item.", Status = 400 });

    private static bool Apply(GearItem item, JsonElement input)
    {
        if (input.ValueKind != JsonValueKind.Object || !input.EnumerateObject().Any(p =>
            p.Name is "name" or "category" or "isChecked")) return false;
        var name = item.Name;
        var category = item.Category;
        var isChecked = item.IsChecked;
        if (input.TryGetProperty("name", out var n))
        {
            if (n.ValueKind != JsonValueKind.String) return false;
            name = n.GetString()!.Trim();
        }
        if (input.TryGetProperty("category", out var c))
        {
            if (c.ValueKind != JsonValueKind.String) return false;
            category = c.GetString()!.Trim();
        }
        if (input.TryGetProperty("isChecked", out var check))
        {
            if (check.ValueKind is not (JsonValueKind.True or JsonValueKind.False)) return false;
            isChecked = check.GetBoolean();
        }
        if (string.IsNullOrWhiteSpace(name) || name.Length > 120 ||
            string.IsNullOrWhiteSpace(category) || category.Length > 60) return false;
        item.Name = name;
        item.Category = category;
        item.IsChecked = isChecked;
        return true;
    }

    private static object Dto(GearItem item) =>
        new { item.Id, item.Name, item.Category, item.IsChecked, item.CreationOrder };
}
