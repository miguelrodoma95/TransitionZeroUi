using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using TransitionZero.Api.Services;

namespace TransitionZero.Api.Controllers;

[ApiController]
[Authorize]
[Route("api/races")]
public sealed class RacesController(IRaceCatalogService catalog) : ControllerBase
{
    private static readonly HashSet<string> Disciplines = ["run", "triathlon", "hyrox", "cycling", "swim"];

    [HttpGet]
    public async Task<ActionResult<List<RaceEventResponse>>> Get(
        [FromQuery] string? discipline, [FromQuery] string? q, [FromQuery] bool featured,
        CancellationToken cancellationToken)
    {
        if ((Request.Query.ContainsKey("discipline") && discipline is null) ||
            (discipline is not null && !Disciplines.Contains(discipline)))
            return BadRequest(new ProblemDetails { Title = "Invalid discipline", Status = 400 });
        return Ok(await catalog.GetAllAsync(discipline, q, featured, cancellationToken));
    }

    [HttpGet("{id}")]
    public async Task<ActionResult<RaceEventResponse>> GetById(string id, CancellationToken cancellationToken)
    {
        var race = await catalog.GetByIdAsync(id, cancellationToken);
        return race is null ? NotFound() : Ok(race);
    }
}
