namespace TransitionZero.Api.Data;

public sealed class RaceEvent
{
    public required string Id { get; set; }
    public required string Name { get; set; }
    public required string Discipline { get; set; }
    public string? Series { get; set; }
    public required string City { get; set; }
    public required string Country { get; set; }
    public required string DistanceLabel { get; set; }
    public required string EntryType { get; set; }
    public DateOnly? NextDate { get; set; }
    public DateOnly? NextEndDate { get; set; }
    public int TypicalMonth { get; set; }
    public DateTimeOffset? EntryOpensAt { get; set; }
    public DateTimeOffset? EntryClosesAt { get; set; }
    public DateOnly? ResultsDate { get; set; }
    public string? OfficialUrl { get; set; }
    public int? FeaturedRank { get; set; }
    public required string Source { get; set; }
    public DateOnly LastVerified { get; set; }
}
