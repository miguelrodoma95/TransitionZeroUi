using System.Globalization;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using TransitionZero.Api.Data;
using TransitionZero.Api.Services;

namespace TransitionZero.Api.Controllers;

[ApiController]
[Authorize]
[Route("api/maps")]
public sealed class MapsController(
    AzureMapsTokenService tokenService,
    IMapGeocodingService geocodingService,
    AppDbContext db,
    IHttpClientFactory httpClientFactory,
    ILogger<MapsController> logger) : ControllerBase
{
    [HttpGet("token")]
    public async Task<IActionResult> GetToken(CancellationToken cancellationToken)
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

        var token = await tokenService.GetTokenAsync(cancellationToken);
        return Ok(token);
    }

    [HttpGet("search")]
    public async Task<IActionResult> Search([FromQuery] string? q, [FromQuery] Guid tripId, CancellationToken cancellationToken)
    {
        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        var trip = await db.Trips.AsNoTracking()
            .SingleOrDefaultAsync(item => item.Id == tripId && item.UserId == userId, cancellationToken);
        if (trip is null) return NotFound();
        var query = q?.Trim() ?? "";
        if (query.Length < 3) return Ok(Array.Empty<PlaceCandidate>());
        if (tokenService.ClientId is null)
        {
            logger.LogWarning("Azure Maps search is unavailable because AzureMaps:ClientId is not configured.");
            return Ok(Array.Empty<PlaceCandidate>());
        }

        try
        {
            var city = await geocodingService.GeocodeAsync(LocationGeocoding.CityQuery(trip), cancellationToken);
            var uri = $"https://atlas.microsoft.com/search/fuzzy/json?api-version=1.0&query={Uri.EscapeDataString(query)}&limit=5";
            if (city is { Resolved: true, Latitude: { } latitude, Longitude: { } longitude })
                uri += $"&lat={latitude.ToString(CultureInfo.InvariantCulture)}&lon={longitude.ToString(CultureInfo.InvariantCulture)}";
            var token = await tokenService.GetTokenAsync(cancellationToken);
            using var request = new HttpRequestMessage(HttpMethod.Get, uri);
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token.AccessToken);
            request.Headers.Add("x-ms-client-id", token.ClientId);
            using var response = await httpClientFactory.CreateClient().SendAsync(request, cancellationToken);
            response.EnsureSuccessStatusCode();
            var result = await response.Content.ReadFromJsonAsync<SearchResponse>(cancellationToken: cancellationToken);
            return Ok((result?.Results ?? [])
                .Where(item => item.Position?.Latitude is not null && item.Position.Longitude is not null)
                .Select(item => new PlaceCandidate(item.Poi?.Name, item.Address?.FreeformAddress,
                    item.Position!.Latitude!.Value, item.Position.Longitude!.Value)).ToArray());
        }
        catch (Exception exception) when (!cancellationToken.IsCancellationRequested)
        {
            logger.LogError(exception, "Azure Maps place search failed.");
            return Ok(Array.Empty<PlaceCandidate>());
        }
    }

    private sealed record PlaceCandidate(string? Name, string? Address, double Latitude, double Longitude);
    private sealed record SearchResponse([property: JsonPropertyName("results")] SearchResult[]? Results);
    private sealed record SearchResult(
        [property: JsonPropertyName("poi")] SearchPoi? Poi,
        [property: JsonPropertyName("address")] SearchAddress? Address,
        [property: JsonPropertyName("position")] SearchPosition? Position);
    private sealed record SearchPoi([property: JsonPropertyName("name")] string? Name);
    private sealed record SearchAddress([property: JsonPropertyName("freeformAddress")] string? FreeformAddress);
    private sealed record SearchPosition(
        [property: JsonPropertyName("lat")] double? Latitude,
        [property: JsonPropertyName("lon")] double? Longitude);
}
