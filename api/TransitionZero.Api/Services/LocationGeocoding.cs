using System.Text.Json;
using TransitionZero.Api.Data;

namespace TransitionZero.Api.Services;

public static class LocationGeocoding
{
    public static bool TryReadCoordinates(JsonElement input, out (double Latitude, double Longitude)? coordinates)
    {
        coordinates = null;
        if (input.ValueKind != JsonValueKind.Object) return false;
        var hasLatitude = input.TryGetProperty("latitude", out var latitude);
        var hasLongitude = input.TryGetProperty("longitude", out var longitude);
        if (!hasLatitude && !hasLongitude) return true;
        if (!hasLatitude || !hasLongitude ||
            latitude.ValueKind != JsonValueKind.Number || longitude.ValueKind != JsonValueKind.Number ||
            !latitude.TryGetDouble(out var lat) || !longitude.TryGetDouble(out var lon) ||
            !double.IsFinite(lat) || !double.IsFinite(lon) || lat is < -90 or > 90 || lon is < -180 or > 180)
            return false;
        coordinates = (lat, lon);
        return true;
    }

    public static string CityQuery(Trip trip) =>
        string.Join(", ", new[] { trip.City, trip.Country }.Where(value => !string.IsNullOrWhiteSpace(value)));

    public static string BiasedQuery(string text, Trip trip)
    {
        var query = text.Trim();
        foreach (var part in new[] { trip.City, trip.Country })
        {
            if (!string.IsNullOrWhiteSpace(part) && !query.Contains(part.Trim(), StringComparison.OrdinalIgnoreCase))
                query += $", {part.Trim()}";
        }
        return query;
    }

    public static async Task<(double? Latitude, double? Longitude, string? Status)> ResolveAsync(
        IMapGeocodingService service, Trip trip, string? text, string? previousText, bool isNew,
        double? latitude, double? longitude, string? status, (double Latitude, double Longitude)? coordinates,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(text)) return (null, null, null);
        if (coordinates is { } picked) return (picked.Latitude, picked.Longitude, "resolved");
        if (!isNew && string.Equals(text, previousText, StringComparison.Ordinal) && status is not null)
            return (latitude, longitude, status);
        var result = await service.GeocodeAsync(BiasedQuery(text, trip), cancellationToken,
            new GeocodeContext(trip.City, CityQuery(trip), text));
        return (result?.Latitude, result?.Longitude, result?.Resolved == true ? "resolved" : "unresolved");
    }
}
