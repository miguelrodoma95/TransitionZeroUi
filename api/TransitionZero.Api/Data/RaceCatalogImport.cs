using System.Data;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;

namespace TransitionZero.Api.Data;

public static class RaceCatalogImport
{
    private static readonly string[] MajorIds =
    [
        "run-london-marathon", "run-tokyo-marathon", "run-boston-marathon",
        "run-sydney-marathon", "run-berlin-marathon", "run-chicago-marathon", "run-nyc-marathon"
    ];
    private static readonly Dictionary<string, string[]> DistanceClasses = new(StringComparer.Ordinal)
    {
        ["run"] = ["5k", "10k", "half", "marathon", "ultra"],
        ["triathlon"] = ["sprint", "olympic", "70.3", "full"],
        ["swim"] = ["1k", "2k", "5k", "10k-plus"],
        ["cycling"] = ["under-100k", "100k-plus", "160k-plus"],
        ["hyrox"] = []
    };

    public static async Task RunAsync(string[] args, string connectionString)
    {
        var catalogs = connectionString.Split(';')
            .Select(segment => segment.Split('=', 2))
            .Where(parts => parts.Length == 2 && parts[0].Trim().Equals("Initial Catalog", StringComparison.OrdinalIgnoreCase))
            .Select(parts => parts[1].Trim())
            .ToArray();
        var resolved = new SqlConnectionStringBuilder(connectionString);
        if (catalogs.Length != 1 || catalogs[0] != "tz-dev" || resolved.InitialCatalog != "tz-dev")
            throw new InvalidOperationException("Refusing operation: exactly one Initial Catalog must resolve to tz-dev.");

        if (args.Contains("--verify-dev-catalog"))
            return;

        var options = new DbContextOptionsBuilder<AppDbContext>().UseSqlServer(connectionString).Options;
        await using var db = new AppDbContext(options);
        await db.Database.OpenConnectionAsync();
        await using var command = db.Database.GetDbConnection().CreateCommand();
        command.CommandText = "SELECT DB_NAME()";
        if ((string?)await command.ExecuteScalarAsync() != "tz-dev")
            throw new InvalidOperationException("Refusing import: connected database is not tz-dev.");
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable);
        if (args.Contains("--update-major-windows"))
        {
            var updates = await JsonSerializer.DeserializeAsync<List<MajorWindow>>(Console.OpenStandardInput(),
                new JsonSerializerOptions(JsonSerializerDefaults.Web) { UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow })
                ?? throw new InvalidOperationException("Major window input is empty.");
            if (updates.Count != MajorIds.Length ||
                !updates.Select(update => update.Id).ToHashSet(StringComparer.Ordinal).SetEquals(MajorIds))
                throw new InvalidOperationException("Major window input must contain exactly the seven approved race IDs.");
            var racesToUpdate = await db.RaceEvents.Where(race => MajorIds.Contains(race.Id)).ToListAsync();
            if (racesToUpdate.Count != MajorIds.Length ||
                !racesToUpdate.Select(race => race.Id).ToHashSet(StringComparer.Ordinal).SetEquals(MajorIds))
                throw new InvalidOperationException("The catalog must contain exactly the seven approved races.");
            foreach (var update in updates)
            {
                var race = racesToUpdate.Single(race => race.Id == update.Id);
                race.EntryOpensAt = update.EntryOpensAt;
                race.EntryClosesAt = update.EntryClosesAt;
                race.ResultsDate = update.ResultsDate;
                race.LastVerified = update.LastVerified;
            }
            await db.SaveChangesAsync();
            await transaction.CommitAsync();
            Console.WriteLine($"Updated windows for {updates.Count} races in tz-dev.");
            return;
        }

        var races = await JsonSerializer.DeserializeAsync<List<RaceEvent>>(Console.OpenStandardInput(),
            new JsonSerializerOptions(JsonSerializerDefaults.Web) { UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow })
            ?? throw new InvalidOperationException("Race import input is empty.");
        if (races.Count == 0 || races.Any(r => string.IsNullOrWhiteSpace(r.Id)) ||
            races.Select(r => r.Id).Distinct(StringComparer.OrdinalIgnoreCase).Count() != races.Count)
            throw new InvalidOperationException("Race import must contain distinct, nonempty IDs.");
        foreach (var race in races)
        {
            if (!DistanceClasses.TryGetValue(race.Discipline, out var allowed) || race.DistanceClasses is null ||
                !race.DistanceClasses.SequenceEqual(allowed.Where(race.DistanceClasses.Contains)))
                throw new InvalidOperationException($"Invalid or unordered distance classes for {race.Id}.");
            race.Classes = race.DistanceClasses.Select((value, index) =>
                new RaceDistanceClass { RaceId = race.Id, Class = value, SortOrder = index }).ToList();
        }
        if (args.Contains("--sync-race-distances"))
        {
            var storedIds = await db.RaceEvents.Select(race => race.Id).ToListAsync();
            if (races.Count != 85 || !storedIds.ToHashSet(StringComparer.Ordinal).SetEquals(races.Select(race => race.Id)))
                throw new InvalidOperationException("Distance sync requires the exact 85 catalog IDs.");
            db.RaceDistanceClasses.RemoveRange(await db.RaceDistanceClasses.ToListAsync());
            await db.SaveChangesAsync();
            db.RaceDistanceClasses.AddRange(races.SelectMany(race => race.Classes));
            await db.SaveChangesAsync();
            await transaction.CommitAsync();
            Console.WriteLine($"Synced distance classes for {races.Count} races in tz-dev.");
            return;
        }
        if (args.Contains("--insert-missing-races"))
        {
            var inserted = 0;
            foreach (var race in races)
            {
                if (await db.RaceEvents.AnyAsync(existing => existing.Id == race.Id))
                {
                    Console.WriteLine($"Skipped existing race: {race.Id}");
                    continue;
                }
                db.RaceEvents.Add(race);
                inserted++;
            }
            await db.SaveChangesAsync();
            await transaction.CommitAsync();
            Console.WriteLine($"Inserted {inserted} races into tz-dev; skipped {races.Count - inserted} existing IDs.");
            return;
        }
        if (races.Count != 85)
            throw new InvalidOperationException("Race import must contain 85 distinct IDs.");
        if (await db.RaceEvents.AnyAsync())
            throw new InvalidOperationException("Refusing import: the race catalog is not empty.");
        db.RaceEvents.AddRange(races);
        await db.SaveChangesAsync();
        await transaction.CommitAsync();
        Console.WriteLine($"Imported {races.Count} races into tz-dev.");
    }

    private sealed class MajorWindow
    {
        public required string Id { get; init; }
        public required DateTimeOffset? EntryOpensAt { get; init; }
        public required DateTimeOffset? EntryClosesAt { get; init; }
        public required DateOnly? ResultsDate { get; init; }
        public required DateOnly LastVerified { get; init; }
    }
}
