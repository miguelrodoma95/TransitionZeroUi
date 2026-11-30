namespace TransitionZero.Api.Data;

public sealed class UserDiscipline
{
    public string UserId { get; set; } = null!;
    public string Discipline { get; set; } = null!;
    public ApplicationUser User { get; set; } = null!;
}
