namespace TransitionZero.Api.Data;

public sealed class TrackerEntry
{
    public Guid Id { get; set; }
    public required string UserId { get; set; }
    public required string RaceId { get; set; }
    public required string Status { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
    public ApplicationUser User { get; set; } = null!;
    public RaceEvent Race { get; set; } = null!;
}
