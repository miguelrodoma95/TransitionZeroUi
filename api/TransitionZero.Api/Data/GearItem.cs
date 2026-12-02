namespace TransitionZero.Api.Data;

public sealed class GearItem
{
    public Guid Id { get; set; }
    public Guid TripId { get; set; }
    public Trip Trip { get; set; } = null!;
    public string Name { get; set; } = "";
    public string Category { get; set; } = "";
    public bool IsChecked { get; set; }
    public long CreationOrder { get; set; }
}
