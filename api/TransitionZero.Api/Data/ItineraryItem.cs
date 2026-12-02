namespace TransitionZero.Api.Data;

public sealed class ItineraryItem
{
    public Guid Id { get; set; }
    public Guid TripId { get; set; }
    public Trip Trip { get; set; } = null!;
    public string Title { get; set; } = "";
    public DateOnly Date { get; set; }
    public string? StartTime { get; set; }
    public string? EndTime { get; set; }
    public string? Tag { get; set; }
    public string? Location { get; set; }
    public double? Latitude { get; set; }
    public double? Longitude { get; set; }
    public string? GeocodeStatus { get; set; }
    public string? Details { get; set; }
    public long CreationOrder { get; set; }
}
