namespace TransitionZero.Api.Data;

public sealed class Trip
{
    public Guid Id { get; set; }
    public required string UserId { get; set; }
    public string? RaceId { get; set; }
    public Guid? TrackerEntryId { get; set; }
    public required string Status { get; set; }
    public required string Name { get; set; }
    public required string RaceName { get; set; }
    public required string City { get; set; }
    public string? Country { get; set; }
    public DateOnly? RaceStartDate { get; set; }
    public DateOnly? RaceEndDate { get; set; }
    public DateOnly? ArriveDate { get; set; }
    public DateOnly? DepartDate { get; set; }
    public bool IsLocal { get; set; }
    public string? Result { get; set; }
    public string? FinishTime { get; set; }
    public DateTimeOffset? ResultPromptDismissedAt { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public ApplicationUser User { get; set; } = null!;
    public RaceEvent? Race { get; set; }
    public TrackerEntry? TrackerEntry { get; set; }
}
