namespace TransitionZero.Api.Data;

public sealed class GeocodeCache
{
    public Guid Id { get; set; }
    public string Query { get; set; } = "";
    public double? Latitude { get; set; }
    public double? Longitude { get; set; }
    public string? FormattedAddress { get; set; }
    public string Status { get; set; } = "";
    public DateTimeOffset CreatedAtUtc { get; set; }
}
