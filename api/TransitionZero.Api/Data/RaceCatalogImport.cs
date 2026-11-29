using System.Data;
using System.Text.Json;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;

namespace TransitionZero.Api.Data;

public static class RaceCatalogImport
{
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

        var races = await JsonSerializer.DeserializeAsync<List<RaceEvent>>(Console.OpenStandardInput(),
            new JsonSerializerOptions(JsonSerializerDefaults.Web))
            ?? throw new InvalidOperationException("Race import input is empty.");
        if (races.Count != 74 || races.Select(r => r.Id).Distinct(StringComparer.Ordinal).Count() != 74)
            throw new InvalidOperationException("Race import must contain 74 distinct IDs.");

        var options = new DbContextOptionsBuilder<AppDbContext>().UseSqlServer(connectionString).Options;
        await using var db = new AppDbContext(options);
        await db.Database.OpenConnectionAsync();
        await using var command = db.Database.GetDbConnection().CreateCommand();
        command.CommandText = "SELECT DB_NAME()";
        if ((string?)await command.ExecuteScalarAsync() != "tz-dev")
            throw new InvalidOperationException("Refusing import: connected database is not tz-dev.");
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable);
        if (await db.RaceEvents.AnyAsync())
            throw new InvalidOperationException("Refusing import: the race catalog is not empty.");
        db.RaceEvents.AddRange(races);
        await db.SaveChangesAsync();
        await transaction.CommitAsync();
        Console.WriteLine($"Imported {races.Count} races into tz-dev.");
    }
}
