namespace TransitionZero.Api.Data;

public sealed class TrackerEntry
{
    public Guid Id { get; set; }
    public required string UserId { get; set; }
    public required string RaceId { get; set; }
    public required string Status { get; set; }
    public long CreationOrder { get; set; }
    public string? RaceName { get; set; }
    public string? Discipline { get; set; }
    public string? City { get; set; }
    public string? Country { get; set; }
    public string? EntryType { get; set; }
    public DateOnly? RaceStartDate { get; set; }
    public DateOnly? RaceEndDate { get; set; }
    public int? TypicalMonth { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
    public ApplicationUser User { get; set; } = null!;
    public RaceEvent Race { get; set; } = null!;
}
