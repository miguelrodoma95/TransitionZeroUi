using Microsoft.AspNetCore.Identity;

namespace TransitionZero.Api.Data;

public sealed class ApplicationUser : IdentityUser
{
    public string? DisplayName { get; set; }
    public string? HomeAirport { get; set; }
    public DateTimeOffset? OnboardingCompletedAt { get; set; }
}
