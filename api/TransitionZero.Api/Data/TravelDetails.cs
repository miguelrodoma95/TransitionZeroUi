namespace TransitionZero.Api.Data;

public sealed class TravelSegment
{
    public Guid Id { get; set; }
    public Guid TripId { get; set; }
    public Trip Trip { get; set; } = null!;
    public string Type { get; set; } = "";
    public string? Carrier { get; set; }
    public string? Number { get; set; }
    public string FromLocation { get; set; } = "";
    public string ToLocation { get; set; } = "";
    public string DepartAt { get; set; } = "";
    public string ArriveAt { get; set; } = "";
    public string? ConfirmationCode { get; set; }
}

public sealed class Lodging
{
    public Guid Id { get; set; }
    public Guid TripId { get; set; }
    public Trip Trip { get; set; } = null!;
    public string Name { get; set; } = "";
    public string? Address { get; set; }
    public double? Latitude { get; set; }
    public double? Longitude { get; set; }
    public string? GeocodeStatus { get; set; }
    public DateOnly CheckIn { get; set; }
    public DateOnly CheckOut { get; set; }
    public DateOnly? FreeCancellationUntil { get; set; }
    public string? ConfirmationCode { get; set; }
}

public sealed class CrewMember
{
    public Guid Id { get; set; }
    public Guid TripId { get; set; }
    public Trip Trip { get; set; } = null!;
    public long CreationOrder { get; set; }
    public string Name { get; set; } = "";
}
