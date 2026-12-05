using System.Globalization;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using TransitionZero.Api.Data;

namespace TransitionZero.Api.Services;

public sealed record GeocodeResult(bool Resolved, double? Latitude, double? Longitude, string? FormattedAddress);
public sealed record GeocodeContext(string City, string CityQuery, string SourceText, bool RequireRaceMatch = false);

public interface IMapGeocodingService
{
    Task<GeocodeResult?> GeocodeAsync(string query, CancellationToken cancellationToken, GeocodeContext? context = null);
}

public sealed class MapGeocodingService(
    IDbContextFactory<AppDbContext> contextFactory,
    HttpClient httpClient,
    AzureMapsTokenService tokenService,
    ILogger<MapGeocodingService> logger) : IMapGeocodingService
{
    private const int MaxIndexedQueryLength = 450;

    public async Task<GeocodeResult?> GeocodeAsync(string query, CancellationToken cancellationToken, GeocodeContext? context = null)
    {
        await using var db = await contextFactory.CreateDbContextAsync(cancellationToken);
        var normalizedQuery = Normalize(query);
        if (normalizedQuery.Length == 0) return null;
        if (context?.RequireRaceMatch == true) normalizedQuery = $"race|{normalizedQuery}";
        if (normalizedQuery.Length > MaxIndexedQueryLength)
        {
            logger.LogWarning("Skipping Azure Maps geocoding because the normalized query exceeds the cache index limit.");
            return null;
        }

        var cached = await db.GeocodeCache.AsNoTracking()
            .SingleOrDefaultAsync(item => item.Query == normalizedQuery, cancellationToken);
        if (cached is not null && (context?.RequireRaceMatch == true || !NeedsCityRetry(ToResult(cached), context?.City)))
            return ToResult(cached);

        if (tokenService.ClientId is not { } clientId)
        {
            logger.LogWarning("Azure Maps geocoding is unavailable because AzureMaps:ClientId is not configured.");
            return null;
        }

        GeocodeResult result;
        try
        {
            var token = await tokenService.GetTokenAsync(cancellationToken);
            if (context?.RequireRaceMatch == true)
            {
                var city = await GeocodeAsync(context.CityQuery, cancellationToken);
                if (city is not { Resolved: true, Latitude: { }, Longitude: { } }) return null;
                result = await SearchAsync("fuzzy", query, token.AccessToken, clientId, city, context.SourceText,
                    cancellationToken, context.CityQuery);
                if (!NearCity(result, city)) result = new GeocodeResult(false, null, null, null);
            }
            else
            {
                result = cached is null
                    ? await SearchAsync("address", query, token.AccessToken, clientId, null, null, cancellationToken)
                    : ToResult(cached);
                if (NeedsCityRetry(result, context?.City))
                {
                    var city = await GeocodeAsync(context!.CityQuery, cancellationToken);
                    result = await SearchAsync("fuzzy", query, token.AccessToken, clientId, city, context.SourceText, cancellationToken);
                }
            }
        }
        catch (Exception exception) when (!cancellationToken.IsCancellationRequested)
        {
            logger.LogError(exception, "Azure Maps geocoding failed.");
            return null;
        }

        if (cached is not null)
        {
            await db.GeocodeCache.Where(item => item.Id == cached.Id).ExecuteUpdateAsync(setters => setters
                .SetProperty(item => item.Latitude, result.Latitude)
                .SetProperty(item => item.Longitude, result.Longitude)
                .SetProperty(item => item.FormattedAddress, result.FormattedAddress)
                .SetProperty(item => item.Status, result.Resolved ? "resolved" : "unresolved"), cancellationToken);
            return result;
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

    private async Task<GeocodeResult> SearchAsync(string kind, string query, string token, string clientId,
        GeocodeResult? city, string? sourceText, CancellationToken cancellationToken, string? excludedText = null)
    {
        var uri = $"https://atlas.microsoft.com/search/{kind}/json?api-version=1.0&limit=1&query={Uri.EscapeDataString(query)}";
        if (city is { Resolved: true, Latitude: { } latitude, Longitude: { } longitude })
            uri += $"&lat={latitude.ToString(CultureInfo.InvariantCulture)}&lon={longitude.ToString(CultureInfo.InvariantCulture)}";
        using var request = new HttpRequestMessage(HttpMethod.Get, uri);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        request.Headers.Add("x-ms-client-id", clientId);
        using var response = await httpClient.SendAsync(request, cancellationToken);
        response.EnsureSuccessStatusCode();
        var search = await response.Content.ReadFromJsonAsync<SearchResponse>(cancellationToken: cancellationToken);
        var first = search?.Results?.FirstOrDefault();
        return first?.Position is { } position && (sourceText is null || MatchesSource(sourceText, first, excludedText))
            ? new GeocodeResult(true, position.Latitude, position.Longitude, first.Address?.FormattedAddress)
            : new GeocodeResult(false, null, null, null);
    }

    private static bool NeedsCityRetry(GeocodeResult result, string? city)
    {
        if (!result.Resolved || string.IsNullOrWhiteSpace(city) || string.IsNullOrWhiteSpace(result.FormattedAddress))
            return false;
        var parts = result.FormattedAddress.Split(',');
        return !parts.Any(part => part.Trim().Equals(city.Trim(), StringComparison.OrdinalIgnoreCase)) &&
            !parts.Skip(1).Any(part => part.Trim().StartsWith(city.Trim() + " ", StringComparison.OrdinalIgnoreCase));
    }

    private static bool MatchesSource(string sourceText, SearchResult result, string? excludedText)
    {
        static string[] Words(string value) => Regex.Matches(value, @"[\p{L}\p{Nd}]+")
            .Select(match => match.Value.ToLowerInvariant()).ToArray();
        var excluded = excludedText is null ? [] : Words(excludedText);
        var significant = Words(sourceText.Split(',')[0])
            .Where(word => (word.Length >= 3 || word.All(char.IsDigit)) &&
                (excludedText is null || (word.Any(char.IsLetter) && !excluded.Contains(word, StringComparer.Ordinal))));
        var found = Words($"{result.Poi?.Name} {result.Address?.FormattedAddress}");
        return significant.Any(word => found.Contains(word, StringComparer.Ordinal));
    }

    private static bool NearCity(GeocodeResult result, GeocodeResult city)
    {
        if (result is not { Resolved: true, Latitude: { } lat, Longitude: { } lon } ||
            city is not { Resolved: true, Latitude: { } cityLat, Longitude: { } cityLon }) return false;
        static double Radians(double degrees) => degrees * Math.PI / 180;
        var dLat = Radians(lat - cityLat);
        var dLon = Radians(lon - cityLon);
        var a = Math.Pow(Math.Sin(dLat / 2), 2) +
            Math.Cos(Radians(lat)) * Math.Cos(Radians(cityLat)) * Math.Pow(Math.Sin(dLon / 2), 2);
        return 2 * 6371 * Math.Asin(Math.Sqrt(Math.Clamp(a, 0, 1))) <= 50;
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
        [property: JsonPropertyName("address")] SearchAddress? Address,
        [property: JsonPropertyName("poi")] SearchPoi? Poi);
    private sealed record SearchPoi([property: JsonPropertyName("name")] string? Name);
    private sealed record SearchPosition(
        [property: JsonPropertyName("lat")] double Latitude,
        [property: JsonPropertyName("lon")] double Longitude);
    private sealed record SearchAddress([property: JsonPropertyName("freeformAddress")] string? FormattedAddress);
}
