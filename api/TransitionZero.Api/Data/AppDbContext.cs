using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;

namespace TransitionZero.Api.Data;

public sealed class AppDbContext(DbContextOptions<AppDbContext> options)
    : IdentityDbContext<ApplicationUser>(options)
{
    public DbSet<RaceEvent> RaceEvents => Set<RaceEvent>();
    public DbSet<UserDiscipline> UserDisciplines => Set<UserDiscipline>();

    protected override void OnModelCreating(ModelBuilder builder)
    {
        base.OnModelCreating(builder);
        builder.Entity<RaceEvent>().HasKey(race => race.Id);
        builder.Entity<UserDiscipline>(entity =>
        {
            entity.HasKey(item => new { item.UserId, item.Discipline });
            entity.Property(item => item.Discipline).HasMaxLength(32);
            entity.HasOne(item => item.User).WithMany().HasForeignKey(item => item.UserId)
                .OnDelete(DeleteBehavior.Cascade);
        });
    }
}
