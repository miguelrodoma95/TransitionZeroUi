using Microsoft.EntityFrameworkCore;
using TransitionZero.Api.Data;

namespace TransitionZero.Api.Services;

/// <summary>A race in the public catalog.</summary>
public sealed record RaceEventResponse(
    string Id, string Name, string Discipline, string? Series, string City, string Country,
    string DistanceLabel, string[] DistanceClasses, string EntryType, DateOnly? NextDate, DateOnly? NextEndDate,
    int TypicalMonth, DateTimeOffset? EntryOpensAt, DateTimeOffset? EntryClosesAt, DateOnly? ResultsDate,
    string? OfficialUrl, int? FeaturedRank);

public interface IRaceCatalogService
{
    Task<List<RaceEventResponse>> GetAllAsync(string? discipline, string? query, bool featured, CancellationToken cancellationToken);
    Task<RaceEventResponse?> GetByIdAsync(string id, CancellationToken cancellationToken);
}

public sealed class RaceCatalogService(AppDbContext db) : IRaceCatalogService
{
    private static readonly System.Linq.Expressions.Expression<Func<RaceEvent, RaceEventResponse>> Projection =
        race => new RaceEventResponse(race.Id, race.Name, race.Discipline, race.Series,
            race.City, race.Country, race.DistanceLabel,
            race.Classes.OrderBy(item => item.SortOrder).Select(item => item.Class).ToArray(), race.EntryType, race.NextDate,
            race.NextEndDate, race.TypicalMonth, race.EntryOpensAt, race.EntryClosesAt, race.ResultsDate,
            race.OfficialUrl, race.FeaturedRank);

    public async Task<List<RaceEventResponse>> GetAllAsync(string? discipline, string? query, bool featured, CancellationToken cancellationToken)
    {
        var races = db.RaceEvents.AsNoTracking().AsQueryable();
        if (discipline is not null)
            races = races.Where(race => race.Discipline == discipline);
        if (!string.IsNullOrEmpty(query))
            races = races.Where(race =>
                EF.Functions.Collate(race.Name, "Latin1_General_100_CI_AS").Contains(query) ||
                EF.Functions.Collate(race.City, "Latin1_General_100_CI_AS").Contains(query));
        if (featured)
            races = races.Where(race => race.FeaturedRank != null).OrderBy(race => race.FeaturedRank);
        return await races.Select(Projection).ToListAsync(cancellationToken);
    }

    public Task<RaceEventResponse?> GetByIdAsync(string id, CancellationToken cancellationToken) =>
        db.RaceEvents.AsNoTracking().Where(race => race.Id == id)
            .Select(Projection).SingleOrDefaultAsync(cancellationToken);
}
