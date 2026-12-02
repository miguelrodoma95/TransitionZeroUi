using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using TransitionZero.Api.Data;

namespace TransitionZero.Api.Services;

public sealed record GeocodeResult(bool Resolved, double? Latitude, double? Longitude, string? FormattedAddress);

public interface IMapGeocodingService
{
    Task<GeocodeResult?> GeocodeAsync(string query, CancellationToken cancellationToken);
}

public sealed class MapGeocodingService(
    IDbContextFactory<AppDbContext> contextFactory,
    HttpClient httpClient,
    AzureMapsTokenService tokenService,
    ILogger<MapGeocodingService> logger) : IMapGeocodingService
{
    private const int MaxIndexedQueryLength = 450;

    public async Task<GeocodeResult?> GeocodeAsync(string query, CancellationToken cancellationToken)
    {
        await using var db = await contextFactory.CreateDbContextAsync(cancellationToken);
        var normalizedQuery = Normalize(query);
        if (normalizedQuery.Length == 0) return null;
        if (normalizedQuery.Length > MaxIndexedQueryLength)
        {
            logger.LogWarning("Skipping Azure Maps geocoding because the normalized query exceeds the cache index limit.");
            return null;
        }

        var cached = await db.GeocodeCache.AsNoTracking()
            .SingleOrDefaultAsync(item => item.Query == normalizedQuery, cancellationToken);
        if (cached is not null) return ToResult(cached);

        if (tokenService.ClientId is not { } clientId)
        {
            logger.LogWarning("Azure Maps geocoding is unavailable because AzureMaps:ClientId is not configured.");
            return null;
        }

        GeocodeResult result;
        try
        {
            var token = await tokenService.GetTokenAsync(cancellationToken);
            var uri = $"https://atlas.microsoft.com/search/address/json?api-version=1.0&limit=1&query={Uri.EscapeDataString(query)}";
            using var request = new HttpRequestMessage(HttpMethod.Get, uri);
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token.AccessToken);
            request.Headers.Add("x-ms-client-id", clientId);
            using var response = await httpClient.SendAsync(request, cancellationToken);
            response.EnsureSuccessStatusCode();

            var search = await response.Content.ReadFromJsonAsync<SearchResponse>(cancellationToken: cancellationToken);
            var first = search?.Results?.FirstOrDefault();
            result = first?.Position is { } position
                ? new GeocodeResult(true, position.Latitude, position.Longitude, first.Address?.FormattedAddress)
                : new GeocodeResult(false, null, null, null);
        }
        catch (Exception exception) when (!cancellationToken.IsCancellationRequested)
        {
            logger.LogError(exception, "Azure Maps geocoding failed.");
            return null;
        }

        var entry = new GeocodeCache
        {
            Id = Guid.NewGuid(),
            Query = normalizedQuery,
            Latitude = result.Latitude,
            Longitude = result.Longitude,
            FormattedAddress = result.FormattedAddress,
            Status = result.Resolved ? "resolved" : "unresolved",
            CreatedAtUtc = DateTimeOffset.UtcNow
        };
        db.GeocodeCache.Add(entry);
        try
        {
            await db.SaveChangesAsync(cancellationToken);
            return result;
        }
        catch (DbUpdateException exception) when (IsUniqueIndexViolation(exception))
        {
            db.Entry(entry).State = EntityState.Detached;
            var concurrent = await db.GeocodeCache.AsNoTracking()
                .SingleOrDefaultAsync(item => item.Query == normalizedQuery, cancellationToken);
            if (concurrent is not null) return ToResult(concurrent);
            throw;
        }
    }

    private static string Normalize(string query) =>
        string.Join(' ', query.Trim().Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)).ToLowerInvariant();

    private static GeocodeResult ToResult(GeocodeCache cache) =>
        new(cache.Status == "resolved", cache.Latitude, cache.Longitude, cache.FormattedAddress);

    private static bool IsUniqueIndexViolation(DbUpdateException exception) =>
        exception.InnerException is SqlException { Number: 2601 or 2627 };

    private sealed record SearchResponse([property: JsonPropertyName("results")] SearchResult[]? Results);
    private sealed record SearchResult(
        [property: JsonPropertyName("position")] SearchPosition? Position,
        [property: JsonPropertyName("address")] SearchAddress? Address);
    private sealed record SearchPosition(
        [property: JsonPropertyName("lat")] double Latitude,
        [property: JsonPropertyName("lon")] double Longitude);
    private sealed record SearchAddress([property: JsonPropertyName("freeformAddress")] string? FormattedAddress);
}
