using System.Data.Common;
using System.Diagnostics;
using System.Net;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text.Encodings.Web;
using System.Text.Json;
using Azure.Identity;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Options;
using TransitionZero.Api.Controllers;
using TransitionZero.Api.Data;
using TransitionZero.Api.Services;

var builder = WebApplication.CreateBuilder(args);
builder.Configuration.AddUserSecrets("97d4e68c-d29f-4503-ae59-9d68506b25a5");
var sectionPasses = new Dictionary<string, int>();
var currentSection = "authorization and race catalog";
void Check(bool condition, string name)
{
    if (!condition) throw new InvalidOperationException($"Failed: {name}");
    sectionPasses[currentSection] = sectionPasses.GetValueOrDefault(currentSection) + 1;
}
var connection = builder.Configuration.GetConnectionString("DefaultConnection")
    ?? throw new InvalidOperationException("The tz-dev connection is required.");
await RaceCatalogImport.RunAsync(["--verify-dev-catalog"], connection);
builder.WebHost.UseUrls("http://127.0.0.1:0");
builder.Logging.ClearProviders();
builder.Services.AddDbContextFactory<AppDbContext>(options => options.UseSqlServer(connection));
builder.Services.AddIdentityApiEndpoints<ApplicationUser>(options =>
{
    options.SignIn.RequireConfirmedEmail = true;
}).AddEntityFrameworkStores<AppDbContext>();
var mapsCredential = new DefaultAzureCredential();
builder.Services.AddSingleton(mapsCredential);
builder.Services.AddSingleton<AzureMapsTokenService>();
builder.Services.AddHttpClient<IMapGeocodingService, MapGeocodingService>();
builder.Services.AddScoped<IRaceCatalogService, RaceCatalogService>();
builder.Services.AddControllers().AddApplicationPart(typeof(RacesController).Assembly);
builder.Services.AddAuthentication("test").AddScheme<AuthenticationSchemeOptions, TestAuth>("test", _ => { });
builder.Services.AddAuthorization();
await using var app = builder.Build();
app.UseAuthentication();
app.UseAuthorization();
app.MapControllers();
app.MapGroup("/api/auth").MapIdentityApi<ApplicationUser>();
await app.StartAsync();
try
{
    var address = app.Services.GetRequiredService<IServer>().Features.Get<IServerAddressesFeature>()!.Addresses.Single();
    using var client = new HttpClient { BaseAddress = new Uri(address) };
    Check((await client.GetAsync("/api/races")).StatusCode == HttpStatusCode.Unauthorized, "authorization");
    Check((await client.GetAsync("/api/maps/token")).StatusCode == HttpStatusCode.Unauthorized, "maps token authorization");
    Check((await client.GetAsync("/api/profile")).StatusCode == HttpStatusCode.Unauthorized, "profile authorization");
    Check((await client.GetAsync("/api/tracker-entries")).StatusCode == HttpStatusCode.Unauthorized, "tracker list authorization");
    Check((await client.PostAsJsonAsync("/api/tracker-entries", new { raceId = "run-london-marathon" })).StatusCode == HttpStatusCode.Unauthorized, "tracker create authorization");
    Check((await client.PatchAsJsonAsync($"/api/tracker-entries/{Guid.NewGuid()}", new { status = "entered" })).StatusCode == HttpStatusCode.Unauthorized, "tracker update authorization");
    Check((await client.DeleteAsync($"/api/tracker-entries/{Guid.NewGuid()}")).StatusCode == HttpStatusCode.Unauthorized, "tracker delete authorization");
    Check((await client.PostAsJsonAsync("/api/trips", new { raceId = "hyrox-chicago" })).StatusCode == HttpStatusCode.Unauthorized, "trip authorization");
    Check((await client.PatchAsJsonAsync($"/api/trips/{Guid.NewGuid()}", new { name = "Trip" })).StatusCode == HttpStatusCode.Unauthorized, "trip update authorization");
    Check((await client.DeleteAsync($"/api/trips/{Guid.NewGuid()}")).StatusCode == HttpStatusCode.Unauthorized, "trip delete authorization");
    Check((await client.PatchAsJsonAsync($"/api/trips/{Guid.NewGuid()}/result", new { result = "dnf", finishTime = (string?)null })).StatusCode == HttpStatusCode.Unauthorized, "result authorization");
    Check((await client.PostAsync($"/api/trips/{Guid.NewGuid()}/result-prompt/dismiss", null)).StatusCode == HttpStatusCode.Unauthorized, "result prompt dismissal authorization");
    Check((await client.GetAsync($"/api/trips/{Guid.NewGuid()}/timeline")).StatusCode == HttpStatusCode.Unauthorized, "timeline authorization");
    foreach (var collection in new[] { "travel", "lodging", "crew", "itinerary-items" })
    {
        var uri = $"/api/trips/{Guid.NewGuid()}/{collection}";
        Check((await client.GetAsync(uri)).StatusCode == HttpStatusCode.Unauthorized, $"{collection} GET authorization");
        Check((await client.PostAsJsonAsync(uri, new { })).StatusCode == HttpStatusCode.Unauthorized, $"{collection} POST authorization");
        Check((await client.PatchAsJsonAsync($"{uri}/{Guid.NewGuid()}", new { })).StatusCode == HttpStatusCode.Unauthorized, $"{collection} PATCH authorization");
        Check((await client.DeleteAsync($"{uri}/{Guid.NewGuid()}")).StatusCode == HttpStatusCode.Unauthorized, $"{collection} DELETE authorization");
    }
    client.DefaultRequestHeaders.Add("X-Test-Auth", "yes");
    var all = await GetArray("/api/races");
    Check(all.Length == 88, "total count");
    Check(all.All(item => item.GetProperty("distanceClasses").ValueKind == JsonValueKind.Array), "distance classes are arrays");
    Check(all.Single(item => item.GetProperty("id").GetString() == "tri-lake-wilderness-triathlon")
        .GetProperty("distanceClasses").EnumerateArray().Select(value => value.GetString())
        .SequenceEqual(new[] { "sprint", "olympic" }), "multi-distance canonical order");
    Check(all.Single(item => item.GetProperty("id").GetString() == "hyrox-chicago")
        .GetProperty("distanceClasses").GetArrayLength() == 0, "HYROX has no distance classes");
    var eugene = await client.GetFromJsonAsync<JsonElement>("/api/races/run-eugene-marathon");
    Check(eugene.GetProperty("distanceClasses").EnumerateArray().Select(value => value.GetString())
        .SequenceEqual(new[] { "half", "marathon" }), "single race distance classes");
    Check(all.Count(x => x.GetProperty("nextDate").ValueKind != JsonValueKind.Null) == 81, "dated count");
    Check(all.All(x => x.GetProperty("officialUrl").ValueKind == JsonValueKind.String &&
        Uri.TryCreate(x.GetProperty("officialUrl").GetString(), UriKind.Absolute, out _)), "all races have official URLs");
    Check(all.All(x => x.GetProperty("nextDate").ValueKind == JsonValueKind.Null ||
        DateOnly.Parse(x.GetProperty("nextDate").GetString()!) >= DateOnly.FromDateTime(DateTime.UtcNow)), "no past next dates");
    foreach (var id in new[] { "swim-usms-ownc-charlottesville", "swim-usms-ownc-medford" })
        Check(all.Single(x => x.GetProperty("id").GetString() == id).GetProperty("nextDate").ValueKind == JsonValueKind.Null,
            $"conflicting USMS dates remain unknown for {id}");
    await using (var db = await app.Services.GetRequiredService<IDbContextFactory<AppDbContext>>().CreateDbContextAsync())
    {
        var storedRaces = await db.RaceEvents.AsNoTracking().ToListAsync();
        Check(storedRaces.Count == 88 && storedRaces.All(item =>
            item.LastVerified == new DateOnly(2026, 12, 5) && item.OfficialUrl != null &&
            Uri.TryCreate(item.OfficialUrl, UriKind.Absolute, out var url) && item.Source == url.Host),
            "source and verification metadata");
    }
    var expectedWindows = new Dictionary<string, (string? opens, string? closes, string? results)>
    {
        ["run-london-marathon"] = ("2026-04-24", "2026-05-01", "2026-07-09"),
        ["run-tokyo-marathon"] = ("2026-08-14", "2026-08-28", "2026-09-18"),
        ["run-boston-marathon"] = ("2026-09-14", "2026-09-18", null),
        ["run-sydney-marathon"] = ("2026-09-29", "2026-10-19", "2026-11-03"),
        ["run-berlin-marathon"] = ("2026-10-01", "2026-11-12", "2026-12-03"),
        ["run-chicago-marathon"] = ("2026-10-08", "2026-10-29", "2026-12-08"),
        ["run-nyc-marathon"] = (null, null, null),
        ["run-paris-marathon"] = (null, null, null),
        ["run-eugene-marathon"] = ("2026-09-01", null, null),
        ["tri-703-victoria"] = ("2026-08-27", null, null)
    };
    foreach (var (id, expected) in expectedWindows)
    {
        var item = all.Single(x => x.GetProperty("id").GetString() == id);
        Check(item.GetProperty("entryOpensAt").GetString()?[..10] == expected.opens &&
            item.GetProperty("entryClosesAt").GetString()?[..10] == expected.closes &&
            item.GetProperty("resultsDate").GetString() == expected.results, $"entry window and results for {id}");
    }
    Check(all.Where(x => !expectedWindows.ContainsKey(x.GetProperty("id").GetString()!))
        .All(x => x.GetProperty("entryOpensAt").ValueKind == JsonValueKind.Null &&
            x.GetProperty("entryClosesAt").ValueKind == JsonValueKind.Null &&
            x.GetProperty("resultsDate").ValueKind == JsonValueKind.Null), "other races have no entry dates");
    foreach (var (id, month) in new[] { ("tri-chelanathon", 9), ("run-monterrey-marathon", 12) })
    {
        var item = await client.GetFromJsonAsync<JsonElement>($"/api/races/{id}");
        Check(item.GetProperty("nextDate").ValueKind == JsonValueKind.Null &&
            item.GetProperty("typicalMonth").GetInt32() == month, $"month-only race {id}");
    }
    foreach (var (id, date) in new[] { ("run-eugene-marathon", "2026-09-01"), ("tri-703-victoria", "2026-08-27") })
    {
        var item = await client.GetFromJsonAsync<JsonElement>($"/api/races/{id}");
        Check(item.GetProperty("entryOpensAt").GetString()?[..10] == date, $"entry opening for {id}");
    }
    Check(all.Count(x => x.GetProperty("entryType").GetString() == "ballot") == 9, "ballot and lottery mapping");
    Check(all.Count(x => x.GetProperty("nextEndDate").ValueKind != JsonValueKind.Null) == 9, "end date count");
    var expectedEndDates = new Dictionary<string, string>
    {
        ["run-london-marathon"] = "2027-04-25",
        ["tri-703-world-championship-chattanooga"] = "2027-08-29",
        ["hyrox-world-championship-hong-kong"] = "2027-06-13",
        ["swim-great-north-swim"] = "2027-06-13",
        ["bike-gran-fondo-worlds"] = "2027-08-24",
        ["bike-cyprus-gran-fondo"] = "2027-03-28",
        ["hyrox-london"] = "2027-05-02",
        ["hyrox-paris"] = "2026-12-20",
        ["swim-usms-ownc-sarasota"] = "2027-04-03"
    };
    Check(all.Where(x => x.GetProperty("nextEndDate").ValueKind != JsonValueKind.Null)
        .All(x => expectedEndDates.TryGetValue(x.GetProperty("id").GetString()!, out var end) &&
            x.GetProperty("nextEndDate").GetString() == end), "end date mapping");
    Check(all.Single(x => x.GetProperty("id").GetString() == "hyrox-london")
        .GetProperty("nextDate").GetString() == "2027-04-24" &&
        all.Single(x => x.GetProperty("id").GetString() == "hyrox-paris")
        .GetProperty("nextDate").GetString() == "2026-12-12", "HYROX dates");
    Check((await GetArray("/api/races?discipline=run")).Length == 19, "run count");
    var featured = await GetArray("/api/races?featured=true");
    Check(featured.Length == 10 && featured.Select(x => x.GetProperty("featuredRank").GetInt32())
        .SequenceEqual(Enumerable.Range(1, 10)), "featured order");
    string[] featuredIds = ["run-london-marathon", "run-boston-marathon", "run-berlin-marathon",
        "run-chicago-marathon", "run-nyc-marathon", "run-tokyo-marathon",
        "tri-kona-world-championship", "hyrox-world-championship-hong-kong",
        "bike-gran-fondo-worlds", "swim-bosphorus"];
    Check(featured.Select(x => x.GetProperty("id").GetString()).SequenceEqual(featuredIds), "featured IDs");
    var london = await GetArray("/api/races?q=LoNdOn");
    Check(london.Select(x => x.GetProperty("id").GetString()).Order().SequenceEqual(
        new[] { "hyrox-london", "run-london-marathon", "swim-serpentine" }.Order()), "London search");
    var combined = await GetArray("/api/races?discipline=run&q=london&featured=true");
    Check(combined.Length == 1 && combined[0].GetProperty("id").GetString() == "run-london-marathon", "combined filters");
    var race = await client.GetFromJsonAsync<JsonElement>("/api/races/run-london-marathon");
    string[] fields = ["id", "name", "discipline", "series", "city", "country", "distanceLabel", "distanceClasses",
        "entryType", "nextDate", "nextEndDate", "typicalMonth", "entryOpensAt",
        "entryClosesAt", "resultsDate", "officialUrl", "featuredRank"];
    Check(race.EnumerateObject().Select(x => x.Name).Order().SequenceEqual(fields.Order()), "exact contract");
    Check(race.GetProperty("nextDate").GetString() == "2027-04-24" &&
        race.GetProperty("nextEndDate").GetString() == "2027-04-25", "London dates");
    Check((await client.GetAsync("/api/races/nope")).StatusCode == HttpStatusCode.NotFound, "unknown ID");
    Check((await client.GetAsync("/api/races?discipline=bike")).StatusCode == HttpStatusCode.BadRequest, "invalid discipline");
    Check((await client.GetAsync("/api/races?discipline=")).StatusCode == HttpStatusCode.BadRequest, "empty discipline");
    foreach (var invalid in new[]
    {
        "Server=localhost;Initial Catalog=tz-prod",
        "Server=localhost;Initial Catalog=tz-dev;Initial Catalog=tz-dev",
        "Server=localhost;Initial Catalog=tz-dev;Database=tz-prod",
        "Server=localhost;Database=tz-dev"
    })
    {
        try
        {
            await RaceCatalogImport.RunAsync(["--insert-missing-races"], invalid);
            throw new Exception("Invalid catalog accepted.");
        }
        catch (InvalidOperationException)
        {
        }
    }
    currentSection = "profile";
    await TestProfile();
    currentSection = "TestProfileDeletion";
    await TestProfileDeletion();
    currentSection = "trips";
    await TestTrips();
    currentSection = "TestTracker";
    await TestTracker();
    currentSection = "TestDashboard";
    await TestDashboard();
    currentSection = "travel and lodging";
    await TestTravelDetails();
    currentSection = "itinerary";
    await TestItinerary();
    currentSection = "TestGear";
    await TestGear();
    currentSection = "TestMap";
    await TestMap();
    currentSection = "catalog sync safeguards";
    await TestCatalogSyncSafeguards();
    Console.WriteLine("Harness results:");
    foreach (var section in sectionPasses)
        Console.WriteLine($"{section.Key}: {section.Value} passed, 0 failed.");
    Console.WriteLine($"Total: {sectionPasses.Values.Sum()} passed, 0 failed.");

    async Task<JsonElement[]> GetArray(string uri) =>
        await client.GetFromJsonAsync<JsonElement[]>(uri) ?? throw new InvalidOperationException($"Empty response: {uri}");

    async Task TestCatalogSyncSafeguards()
    {
        var root = new DirectoryInfo(AppContext.BaseDirectory);
        while (root is not null && !File.Exists(Path.Combine(root.FullName, "scripts", "import-race-catalog.cjs")))
            root = root.Parent;
        if (root is null) throw new InvalidOperationException("Could not locate catalog import script.");
        await using var db = await app.Services.GetRequiredService<IDbContextFactory<AppDbContext>>().CreateDbContextAsync();
        var owner = Guid.NewGuid().ToString();
        var raceId = $"sync-guard-test-{Guid.NewGuid():N}";
        var entryId = Guid.NewGuid();
        var tripId = Guid.NewGuid();
        db.Users.Add(new ApplicationUser { Id = owner, UserName = owner, Email = $"{owner}@example.invalid" });
        db.RaceEvents.Add(new RaceEvent { Id = raceId, Name = "Sync guard test", Discipline = "run",
            City = "Test", Country = "Test", DistanceLabel = "Test", EntryType = "open",
            TypicalMonth = 1, Source = "test", LastVerified = new DateOnly(2026, 12, 5) });
        await db.SaveChangesAsync();
        try
        {
            db.TrackerEntries.Add(new TrackerEntry { Id = entryId, UserId = owner, RaceId = raceId,
                Status = "watching", CreatedAt = DateTimeOffset.UtcNow, UpdatedAt = DateTimeOffset.UtcNow });
            await db.SaveChangesAsync();
            await AssertBlocked("1 tracker entries, 0 trips");
            db.TrackerEntries.Remove(await db.TrackerEntries.SingleAsync(e => e.Id == entryId));
            db.Trips.Add(new Trip { Id = tripId, UserId = owner, RaceId = raceId, Status = "planning",
                Name = "Sync guard test", RaceName = "Sync guard test", City = "Test", CreatedAt = DateTimeOffset.UtcNow });
            await db.SaveChangesAsync();
            await AssertBlocked("0 tracker entries, 1 trips");
            Check(await db.Trips.AnyAsync(t => t.Id == tripId), "referenced trip survives blocked sync");
        }
        finally
        {
            db.ChangeTracker.Clear();
            db.Trips.RemoveRange(await db.Trips.Where(t => t.UserId == owner).ToListAsync());
            db.TrackerEntries.RemoveRange(await db.TrackerEntries.Where(e => e.UserId == owner).ToListAsync());
            await db.SaveChangesAsync();
            db.RaceEvents.RemoveRange(await db.RaceEvents.Where(r => r.Id == raceId).ToListAsync());
            db.Users.RemoveRange(await db.Users.Where(u => u.Id == owner).ToListAsync());
            await db.SaveChangesAsync();
        }

        async Task AssertBlocked(string referenceCounts)
        {
            var start = new ProcessStartInfo("node") { WorkingDirectory = root.FullName,
                RedirectStandardOutput = true, RedirectStandardError = true };
            start.ArgumentList.Add(Path.Combine("scripts", "import-race-catalog.cjs"));
            start.ArgumentList.Add("--sync");
            using var process = Process.Start(start) ?? throw new InvalidOperationException("Could not start sync.");
            var outputTask = process.StandardOutput.ReadToEndAsync();
            var errorTask = process.StandardError.ReadToEndAsync();
            await process.WaitForExitAsync();
            var output = await outputTask;
            var error = await errorTask;
            Check(process.ExitCode != 0 && output.Contains($"{raceId}: {referenceCounts}") &&
                error.Contains("Refusing sync: removal candidates are referenced"), "referenced removal blocks sync");
            Check(await db.RaceEvents.AnyAsync(r => r.Id == raceId) && await db.RaceEvents.CountAsync() == 89,
                "blocked sync leaves catalog unchanged");
        }
    }

    async Task TestGear()
    {
        await using var scope = app.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var owner = Guid.NewGuid().ToString();
        var other = Guid.NewGuid().ToString();
        var unknownRaceId = $"gear-test-{Guid.NewGuid():N}";
        db.Users.AddRange(new ApplicationUser { Id = owner, UserName = owner, Email = $"{owner}@example.invalid" },
            new ApplicationUser { Id = other, UserName = other, Email = $"{other}@example.invalid" });
        await db.SaveChangesAsync();
        try
        {
            var anonymousPath = $"/api/trips/{Guid.NewGuid()}/gear-items";
            client.DefaultRequestHeaders.Remove("X-Test-Auth");
            Check((await client.GetAsync(anonymousPath)).StatusCode == HttpStatusCode.Unauthorized, "gear anonymous GET");
            Check((await client.PostAsJsonAsync(anonymousPath, new { name = "X", category = "Y" })).StatusCode == HttpStatusCode.Unauthorized, "gear anonymous POST");
            client.DefaultRequestHeaders.Add("X-Test-Auth", "yes");
            client.DefaultRequestHeaders.Add("X-Test-User", owner);

            var gearTripNumber = 0;
            var usedGearRaces = new HashSet<string>();
            async Task<Guid> NewTrip(string? discipline = null)
            {
                object input = discipline is null
                    ? new { manualRace = new { name = $"Gear test {++gearTripNumber}", city = "Chicago", raceDate = "2027-02-12" }, arriveDate = "2027-02-10", departDate = "2027-02-14" }
                    : new { raceId = all.First(x => x.GetProperty("discipline").GetString() == discipline &&
                        x.GetProperty("entryType").GetString() == "open" && usedGearRaces.Add(x.GetProperty("id").GetString()!)).GetProperty("id").GetString(),
                        arriveDate = "2027-02-10", departDate = "2027-02-14" };
                var response = await client.PostAsJsonAsync("/api/trips", input);
                Check(response.StatusCode == HttpStatusCode.Created, "gear test trip");
                return (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();
            }

            var trip = await NewTrip();
            var anotherTrip = await NewTrip();
            var path = $"/api/trips/{trip}/gear-items";
            foreach (var invalid in new object[] {
                new { name = " ", category = "Kit" }, new { name = "Shoe", category = " " },
                new { name = new string('x', 121), category = "Kit" },
                new { name = "Shoe", category = new string('x', 61) }
            })
                Check((await client.PostAsJsonAsync(path, invalid)).StatusCode == HttpStatusCode.BadRequest, "gear invalid create");
            var created = await client.PostAsJsonAsync(path, new { name = " Shoes ", category = " Kit " });
            var item = await created.Content.ReadFromJsonAsync<JsonElement>();
            string[] fields = ["id", "name", "category", "isChecked", "creationOrder"];
            Check(created.StatusCode == HttpStatusCode.Created &&
                item.EnumerateObject().Select(x => x.Name).Order().SequenceEqual(fields.Order()) &&
                item.GetProperty("name").GetString() == "Shoes" && item.GetProperty("category").GetString() == "Kit" &&
                !item.GetProperty("isChecked").GetBoolean(), "gear create DTO and trim");
            var id = item.GetProperty("id").GetGuid();
            Check((await client.PostAsync($"{path}/seed-template", null)).StatusCode == HttpStatusCode.Conflict, "manual item prevents seed");
            Check((await client.PatchAsJsonAsync($"{path}/{id}", new { name = " Trainers ", category = " Run " })).StatusCode == HttpStatusCode.OK, "gear rename");
            Check((await client.PatchAsJsonAsync($"{path}/{id}", new { isChecked = true })).StatusCode == HttpStatusCode.OK, "gear check");
            var reloaded = (await GetArray(path)).Single();
            Check(reloaded.GetProperty("name").GetString() == "Trainers" && reloaded.GetProperty("category").GetString() == "Run" &&
                reloaded.GetProperty("isChecked").GetBoolean(), "gear patch persisted");
            Check((await client.PatchAsJsonAsync($"{path}/{id}", new { name = (string?)null })).StatusCode == HttpStatusCode.BadRequest, "gear null name");
            Check((await client.PatchAsJsonAsync($"{path}/{id}", new { category = (string?)null })).StatusCode == HttpStatusCode.BadRequest, "gear null category");
            Check((await client.PatchAsJsonAsync($"{path}/{id}", new { isChecked = (bool?)null })).StatusCode == HttpStatusCode.BadRequest, "gear null check");
            Check((await client.PatchAsJsonAsync($"{path}/{id}", new { isChecked = "true" })).StatusCode == HttpStatusCode.BadRequest, "gear invalid check type");
            Check((await client.PatchAsJsonAsync($"/api/trips/{anotherTrip}/gear-items/{id}", new { name = "X" })).StatusCode == HttpStatusCode.NotFound, "gear wrong trip PATCH");
            Check((await client.DeleteAsync($"/api/trips/{anotherTrip}/gear-items/{id}")).StatusCode == HttpStatusCode.NotFound, "gear wrong trip DELETE");

            client.DefaultRequestHeaders.Remove("X-Test-User"); client.DefaultRequestHeaders.Add("X-Test-User", other);
            Check((await client.GetAsync(path)).StatusCode == HttpStatusCode.NotFound, "gear wrong owner GET");
            Check((await client.PostAsJsonAsync(path, new { name = "X", category = "Y" })).StatusCode == HttpStatusCode.NotFound, "gear wrong owner POST");
            Check((await client.PatchAsJsonAsync($"{path}/{id}", new { name = "X" })).StatusCode == HttpStatusCode.NotFound, "gear wrong owner PATCH");
            Check((await client.DeleteAsync($"{path}/{id}")).StatusCode == HttpStatusCode.NotFound, "gear wrong owner DELETE");
            Check((await client.PostAsync($"{path}/seed-template", null)).StatusCode == HttpStatusCode.NotFound, "gear wrong owner seed");
            client.DefaultRequestHeaders.Remove("X-Test-User"); client.DefaultRequestHeaders.Add("X-Test-User", owner);
            Check((await client.DeleteAsync($"{path}/{id}")).StatusCode == HttpStatusCode.NoContent, "gear delete");
            Check((await GetArray(path)).All(x => x.GetProperty("id").GetGuid() != id), "gear delete persisted");

            var run = await NewTrip("run");
            var runPath = $"/api/trips/{run}/gear-items";
            var seeded = await client.PostAsync($"{runPath}/seed-template", null);
            var runItems = (await seeded.Content.ReadFromJsonAsync<JsonElement[]>())!;
            Check(seeded.StatusCode == HttpStatusCode.Created, "run seed created");
            Check(runItems.Length == 16, "run seed count");
            Check(runItems.All(x => x.GetProperty("name").GetString() != "Wetsuit") &&
                runItems.Any(x => x.GetProperty("name").GetString() == "Blister plasters"), "run template contents");
            Check((await GetArray(runPath)).Select(x => x.GetProperty("id").GetGuid()).SequenceEqual(
                runItems.Select(x => x.GetProperty("id").GetGuid())), "run seed ordering");
            Check((await client.PostAsync($"{runPath}/seed-template", null)).StatusCode == HttpStatusCode.Conflict, "repeat seed conflict");
            var generic = await client.PostAsync($"/api/trips/{anotherTrip}/gear-items/seed-template", null);
            Check(generic.StatusCode == HttpStatusCode.Created &&
                (await generic.Content.ReadFromJsonAsync<JsonElement[]>())!.Length == 12, "generic seed count");
            var tri = await NewTrip("triathlon");
            var triSeed = await client.PostAsync($"/api/trips/{tri}/gear-items/seed-template", null);
            var triItems = (await triSeed.Content.ReadFromJsonAsync<JsonElement[]>())!;
            Check(triSeed.StatusCode == HttpStatusCode.Created && triItems.Any(x =>
                x.GetProperty("name").GetString() == "Wetsuit" && x.GetProperty("category").GetString() == "Swim"), "triathlon wetsuit");
            Check(triItems.Select(x => x.GetProperty("category").GetString()).Distinct()
                .SequenceEqual(new[] { "Swim", "Bike", "Run", "Nutrition", "Transition", "Documents" }), "triathlon category order");
            foreach (var (discipline, count) in new[] { ("hyrox", 14), ("cycling", 17), ("swim", 15) })
            {
                var catalogTrip = await NewTrip(discipline);
                var result = await client.PostAsync($"/api/trips/{catalogTrip}/gear-items/seed-template", null);
                Check(result.StatusCode == HttpStatusCode.Created &&
                    (await result.Content.ReadFromJsonAsync<JsonElement[]>())!.Length == count, $"{discipline} seed count");
            }
            db.RaceEvents.Add(new RaceEvent
            {
                Id = unknownRaceId, Name = "Gear test race", Discipline = "unknown", City = "Chicago",
                Country = "USA", DistanceLabel = "Test", EntryType = "open", TypicalMonth = 2,
                Source = "integration test", LastVerified = new DateOnly(2027, 1, 1)
            });
            await db.SaveChangesAsync();
            var unknownTripResponse = await client.PostAsJsonAsync("/api/trips", new
            {
                raceId = unknownRaceId, arriveDate = "2027-02-10", departDate = "2027-02-14"
            });
            Check(unknownTripResponse.StatusCode == HttpStatusCode.Created, "unknown discipline trip");
            var unknownTrip = (await unknownTripResponse.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();
            var unknownSeed = await client.PostAsync($"/api/trips/{unknownTrip}/gear-items/seed-template", null);
            Check(unknownSeed.StatusCode == HttpStatusCode.Created &&
                (await unknownSeed.Content.ReadFromJsonAsync<JsonElement[]>())!.Length == 12, "unknown discipline generic fallback");
            var missingRaceTrip = await NewTrip("run");
            var interceptor = new MissingRaceLookupInterceptor();
            var options = new DbContextOptionsBuilder<AppDbContext>().UseSqlServer(connection)
                .AddInterceptors(interceptor).Options;
            await using var missingRaceDb = new AppDbContext(options);
            var controller = new GearController(missingRaceDb)
            {
                ControllerContext = new ControllerContext
                {
                    HttpContext = new DefaultHttpContext
                    {
                        User = new ClaimsPrincipal(new ClaimsIdentity(
                            [new Claim(ClaimTypes.NameIdentifier, owner)], "test"))
                    }
                }
            };
            var missingSeed = await controller.Seed(missingRaceTrip, CancellationToken.None);
            Check(interceptor.Applied && missingSeed is CreatedResult &&
                await db.GearItems.AsNoTracking().CountAsync(x => x.TripId == missingRaceTrip) == 12,
                "missing race generic fallback");
            Check((await client.DeleteAsync($"/api/trips/{run}")).StatusCode == HttpStatusCode.NoContent, "gear cascade trip delete");
            await using var fresh = await scope.ServiceProvider.GetRequiredService<IDbContextFactory<AppDbContext>>().CreateDbContextAsync();
            Check(!await fresh.GearItems.AnyAsync(x => x.TripId == run), "gear cascade fresh context");
            Console.WriteLine("Checked: gear authorization, CRUD, validation, templates, order and cascade.");
        }
        finally
        {
            client.DefaultRequestHeaders.Remove("X-Test-User");
            if (!client.DefaultRequestHeaders.Contains("X-Test-Auth")) client.DefaultRequestHeaders.Add("X-Test-Auth", "yes");
            db.ChangeTracker.Clear();
            db.Trips.RemoveRange(await db.Trips.Where(t => t.UserId == owner || t.UserId == other).ToListAsync());
            await db.SaveChangesAsync();
            db.Users.RemoveRange(await db.Users.Where(u => u.Id == owner || u.Id == other).ToListAsync());
            await db.SaveChangesAsync();
            db.RaceEvents.RemoveRange(await db.RaceEvents.Where(r => r.Id == unknownRaceId).ToListAsync());
            await db.SaveChangesAsync();
        }
    }

    async Task TestMap()
    {
        await using var scope = app.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var mapsTokenResponse = await client.GetAsync("/api/maps/token");
        Check(mapsTokenResponse.StatusCode == HttpStatusCode.OK, "maps token available");
        var mapsToken = await mapsTokenResponse.Content.ReadFromJsonAsync<JsonElement>();
        Check(!string.IsNullOrWhiteSpace(mapsToken.GetProperty("accessToken").GetString()) &&
            mapsToken.GetProperty("clientId").GetString() == builder.Configuration["AzureMaps:ClientId"],
            "maps token response");
        var owner = Guid.NewGuid().ToString();
        var other = Guid.NewGuid().ToString();
        db.Users.AddRange(
            new ApplicationUser { Id = owner, UserName = owner, Email = $"{owner}@example.invalid" },
            new ApplicationUser { Id = other, UserName = other, Email = $"{other}@example.invalid" });
        await db.SaveChangesAsync();

        async Task<Guid> CreateChicagoTrip(string userId)
        {
            client.DefaultRequestHeaders.Remove("X-Test-User");
            client.DefaultRequestHeaders.Add("X-Test-User", userId);
            var response = await client.PostAsJsonAsync("/api/trips", new
            {
                manualRace = new { name = "Chicago Map Fixture", city = "Chicago", raceDate = "2027-02-12" },
                arriveDate = "2027-02-10", departDate = "2027-02-14"
            });
            Check(response.StatusCode == HttpStatusCode.Created, "map fixture trip");
            return (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();
        }

        var trip = await CreateChicagoTrip(owner);
        var otherTrip = await CreateChicagoTrip(other);
        client.DefaultRequestHeaders.Remove("X-Test-User");
        client.DefaultRequestHeaders.Add("X-Test-User", owner);
        Check((await client.GetAsync($"/api/trips/{otherTrip}/map-pins")).StatusCode == HttpStatusCode.NotFound,
            "map pins ownership");

        var root = $"/api/trips/{trip}";
        try
        {
            client.DefaultRequestHeaders.Remove("X-Test-Auth");
            Check((await client.GetAsync($"/api/maps/search?q=Chicago&tripId={trip}")).StatusCode == HttpStatusCode.Unauthorized,
                "place search authorization");
            client.DefaultRequestHeaders.Add("X-Test-Auth", "yes");
            Check((await client.GetAsync($"/api/maps/search?q=Chicago&tripId={otherTrip}")).StatusCode == HttpStatusCode.NotFound,
                "place search ownership");
            var shortSearch = await client.GetAsync($"/api/maps/search?q=%20ab%20&tripId={trip}");
            Check(shortSearch.StatusCode == HttpStatusCode.OK &&
                (await shortSearch.Content.ReadFromJsonAsync<JsonElement[]>())!.Length == 0, "short place search");
            var places = await GetArray($"/api/maps/search?q=McCormick%20Place&tripId={trip}");
            Check(places.Length > 0 && places[0].GetProperty("address").GetString()!.Contains("Chicago", StringComparison.OrdinalIgnoreCase),
                "Chicago place search first result");

            var fixtureTrip = await db.Trips.AsNoTracking().SingleAsync(x => x.Id == trip);
            fixtureTrip.Country = "United States";
            Check(LocationGeocoding.BiasedQuery("McCormick Place", fixtureTrip) == "McCormick Place, Chicago, United States" &&
                LocationGeocoding.BiasedQuery("McCormick Place, CHICAGO, United States", fixtureTrip) == "McCormick Place, CHICAGO, United States",
                "city and country query composition");
            var pickedText = $"Picked {Guid.NewGuid():N}";
            var pickedResponse = await client.PostAsJsonAsync($"{root}/itinerary-items", new
            {
                title = "Picked location", date = "2027-02-11", location = pickedText,
                latitude = 41.8512, longitude = -87.6167
            });
            var picked = await pickedResponse.Content.ReadFromJsonAsync<JsonElement>();
            Check(pickedResponse.StatusCode == HttpStatusCode.Created &&
                picked.GetProperty("latitude").GetDouble() == 41.8512 &&
                picked.GetProperty("longitude").GetDouble() == -87.6167 &&
                picked.GetProperty("geocodeStatus").GetString() == "resolved", "picked itinerary coordinates");
            Check(!await db.GeocodeCache.AsNoTracking().AnyAsync(x => x.Query == (pickedText + ", chicago").ToLowerInvariant()),
                "picked itinerary skips geocoding");
            var pickedId = picked.GetProperty("id").GetGuid();
            var unchanged = await client.PatchAsJsonAsync($"{root}/itinerary-items/{pickedId}", new { title = "Still picked" });
            var unchangedItem = await unchanged.Content.ReadFromJsonAsync<JsonElement>();
            Check(unchanged.StatusCode == HttpStatusCode.OK &&
                unchangedItem.GetProperty("latitude").GetDouble() == 41.8512 &&
                unchangedItem.GetProperty("longitude").GetDouble() == -87.6167, "unchanged itinerary location preserves coordinates");
            var repicked = await client.PatchAsJsonAsync($"{root}/itinerary-items/{pickedId}", new { latitude = 40.1, longitude = -80.2 });
            var repickedItem = await repicked.Content.ReadFromJsonAsync<JsonElement>();
            Check(repicked.StatusCode == HttpStatusCode.OK && repickedItem.GetProperty("latitude").GetDouble() == 40.1 &&
                repickedItem.GetProperty("longitude").GetDouble() == -80.2, "repicked itinerary coordinates");
            Check((await client.PostAsJsonAsync($"{root}/itinerary-items", new
                { title = "One coordinate", date = "2027-02-11", location = "Chicago", latitude = 41.0 })).StatusCode == HttpStatusCode.BadRequest,
                "itinerary incomplete coordinates");
            Check((await client.PatchAsJsonAsync($"{root}/itinerary-items/{pickedId}", new { latitude = 91, longitude = 0 })).StatusCode == HttpStatusCode.BadRequest &&
                (await client.PatchAsJsonAsync($"{root}/itinerary-items/{pickedId}", new { latitude = 0, longitude = 181 })).StatusCode == HttpStatusCode.BadRequest &&
                (await client.PatchAsJsonAsync($"{root}/itinerary-items/{pickedId}", new { latitude = (double?)null, longitude = 0 })).StatusCode == HttpStatusCode.BadRequest,
                "itinerary invalid coordinates");
            var textResponse = await client.PostAsJsonAsync($"{root}/itinerary-items", new
            {
                title = "Free-text location", date = "2027-02-11", location = "McCormick Place"
            });
            var textItem = await textResponse.Content.ReadFromJsonAsync<JsonElement>();
            Check(textResponse.StatusCode == HttpStatusCode.Created &&
                textItem.GetProperty("geocodeStatus").GetString() == "resolved" &&
                Math.Abs(textItem.GetProperty("latitude").GetDouble() - 41.88) < 0.2 &&
                Math.Abs(textItem.GetProperty("longitude").GetDouble() - (-87.63)) < 0.2,
                "free-text itinerary location biased to Chicago");
            var pickedLodgingResponse = await client.PostAsJsonAsync($"{root}/lodging", new
            {
                name = "Picked lodging", address = "Chicago", checkIn = "2027-02-10", checkOut = "2027-02-13",
                latitude = 41.7, longitude = -87.7
            });
            var pickedLodging = await pickedLodgingResponse.Content.ReadFromJsonAsync<JsonElement>();
            Check(pickedLodgingResponse.StatusCode == HttpStatusCode.Created &&
                pickedLodging.GetProperty("latitude").GetDouble() == 41.7 &&
                pickedLodging.GetProperty("longitude").GetDouble() == -87.7 &&
                pickedLodging.GetProperty("geocodeStatus").GetString() == "resolved", "picked lodging coordinates");
            var pickedLodgingId = pickedLodging.GetProperty("id").GetGuid();
            Check((await client.PatchAsJsonAsync($"{root}/lodging/{pickedLodgingId}", new { longitude = -87.7 })).StatusCode == HttpStatusCode.BadRequest,
                "lodging incomplete coordinates");
            var repickedLodging = await client.PatchAsJsonAsync($"{root}/lodging/{pickedLodgingId}", new { latitude = -90, longitude = 180 });
            var repickedLodgingBody = await repickedLodging.Content.ReadFromJsonAsync<JsonElement>();
            Check(repickedLodging.StatusCode == HttpStatusCode.OK &&
                repickedLodgingBody.GetProperty("latitude").GetDouble() == -90 &&
                repickedLodgingBody.GetProperty("longitude").GetDouble() == 180, "lodging coordinate boundaries and patch");
            Check((await client.PatchAsJsonAsync($"{root}/lodging/{pickedLodgingId}", new { latitude = -90.1, longitude = 0 })).StatusCode == HttpStatusCode.BadRequest,
                "lodging invalid coordinates");
            var clearPicked = await client.PatchAsJsonAsync($"{root}/itinerary-items/{pickedId}", new { location = (string?)null });
            var clearPickedItem = await clearPicked.Content.ReadFromJsonAsync<JsonElement>();
            Check(clearPicked.StatusCode == HttpStatusCode.OK &&
                clearPickedItem.GetProperty("latitude").ValueKind == JsonValueKind.Null &&
                clearPickedItem.GetProperty("longitude").ValueKind == JsonValueKind.Null &&
                clearPickedItem.GetProperty("geocodeStatus").ValueKind == JsonValueKind.Null, "clear picked itinerary location");

            var lodgingResponse = await client.PostAsJsonAsync($"{root}/lodging", new
            {
                name = "Michigan Avenue Hotel", address = "875 N Michigan Ave, Chicago, IL 60611",
                checkIn = "2027-02-10", checkOut = "2027-02-13"
            });
            var lodging = await lodgingResponse.Content.ReadFromJsonAsync<JsonElement>();
            Check(lodgingResponse.StatusCode == HttpStatusCode.Created &&
                lodging.GetProperty("geocodeStatus").GetString() == "resolved" &&
                lodging.GetProperty("latitude").ValueKind == JsonValueKind.Number &&
                lodging.GetProperty("longitude").ValueKind == JsonValueKind.Number, "map lodging geocoded");
            var lodgingId = lodging.GetProperty("id").GetGuid();
            var ferryResponse = await client.PostAsJsonAsync($"{root}/travel", new
            {
                type = "ferry", fromLocation = "Terminal A", toLocation = "Terminal B",
                departAt = "2027-02-10T08:00:00", arriveAt = "2027-02-10T09:00:00"
            });
            Check(ferryResponse.StatusCode == HttpStatusCode.Created, "map ferry fixture");
            var ferryId = (await ferryResponse.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();
            var pins = await GetArray($"{root}/map-pins");
            Check(pins.All(pin => pin.GetProperty("sourceId").ValueKind != JsonValueKind.String ||
                pin.GetProperty("sourceId").GetGuid() != ferryId), "ferry segment has no map pin");
            Check(pins.Any(pin => pin.GetProperty("kind").GetString() == "lodging" &&
                pin.GetProperty("sourceId").GetGuid() == lodgingId), "lodging map pin");
            Check(pins.Any(pin => pin.GetProperty("kind").GetString() == "race" &&
                pin.GetProperty("sourceId").ValueKind == JsonValueKind.Null &&
                pin.GetProperty("title").GetString() == "Chicago Map Fixture"), "Chicago race map pin");

            var itemResponse = await client.PostAsJsonAsync($"{root}/itinerary-items", new
            {
                title = "Packet pickup", date = "2027-02-11", location = "McCormick Place, Chicago, IL"
            });
            var item = await itemResponse.Content.ReadFromJsonAsync<JsonElement>();
            Check(itemResponse.StatusCode == HttpStatusCode.Created &&
                item.GetProperty("geocodeStatus").GetString() == "resolved" &&
                item.GetProperty("latitude").ValueKind == JsonValueKind.Number &&
                item.GetProperty("longitude").ValueKind == JsonValueKind.Number, "map itinerary item geocoded");
            var itemId = item.GetProperty("id").GetGuid();
            pins = await GetArray($"{root}/map-pins");
            Check(pins.Any(pin => pin.GetProperty("kind").GetString() == "item" &&
                pin.GetProperty("sourceId").GetGuid() == itemId), "itinerary map pin");

            var unresolvedResponse = await client.PostAsJsonAsync($"{root}/itinerary-items", new
            {
                title = "Unresolved location", date = "2027-02-11", location = "asdfqwer nowhere land"
            });
            var unresolved = await unresolvedResponse.Content.ReadFromJsonAsync<JsonElement>();
            var unresolvedId = unresolved.GetProperty("id").GetGuid();
            Check(unresolvedResponse.StatusCode == HttpStatusCode.Created &&
                unresolved.GetProperty("geocodeStatus").GetString() == "unresolved", "unresolved item save");
            pins = await GetArray($"{root}/map-pins");
            Check(pins.All(pin => pin.GetProperty("sourceId").ValueKind != JsonValueKind.String ||
                pin.GetProperty("sourceId").GetGuid() != unresolvedId), "unresolved item has no pin");

            const string normalizedQuery = "875 n michigan ave, chicago, il 60611";
            db.ChangeTracker.Clear();
            var cacheCount = await db.GeocodeCache.CountAsync(entry => entry.Query == normalizedQuery);
            Check(cacheCount == 1, "normalized geocode cache row");
            var duplicate = await client.PostAsJsonAsync($"{root}/lodging", new
            {
                name = "Duplicate address", address = "  875   N MICHIGAN Ave,   Chicago, IL 60611  ",
                checkIn = "2027-02-10", checkOut = "2027-02-13"
            });
            Check(duplicate.StatusCode == HttpStatusCode.Created, "same normalized address lodging");
            db.ChangeTracker.Clear();
            Check(await db.GeocodeCache.CountAsync(entry => entry.Query == normalizedQuery) == cacheCount,
                "normalized cache reuse");

            var cleared = await client.PatchAsJsonAsync($"{root}/lodging/{lodgingId}", new { address = (string?)null });
            var clearedBody = await cleared.Content.ReadFromJsonAsync<JsonElement>();
            Check(cleared.StatusCode == HttpStatusCode.OK &&
                clearedBody.GetProperty("latitude").ValueKind == JsonValueKind.Null &&
                clearedBody.GetProperty("longitude").ValueKind == JsonValueKind.Null &&
                clearedBody.GetProperty("geocodeStatus").ValueKind == JsonValueKind.Null, "cleared lodging coordinates");
            pins = await GetArray($"{root}/map-pins");
            Check(pins.All(pin => pin.GetProperty("sourceId").ValueKind != JsonValueKind.String ||
                pin.GetProperty("sourceId").GetGuid() != lodgingId), "cleared lodging pin removed");

            var cityName = $"FixtureCity{Guid.NewGuid():N}";
            var raceFixture = new Trip { Id = Guid.NewGuid(), UserId = owner, Status = "planning", Name = "Race pin",
                RaceName = "Pioneer Marathon", City = cityName, Country = "USA", CreatedAt = DateTimeOffset.UtcNow };
            var cityKey = $"{cityName}, USA".ToLowerInvariant();
            var raceKeys = new[] { "Pioneer Marathon", "Remote Unique", $"Unknown Unique {cityName}" }
                .Select(name => $"race|{name} {cityName} USA".ToLowerInvariant()).ToArray();
            db.Trips.Add(raceFixture);
            db.GeocodeCache.Add(new GeocodeCache { Id = Guid.NewGuid(), Query = cityKey, Status = "resolved",
                Latitude = 41.88, Longitude = -87.63, FormattedAddress = $"{cityName}, USA", CreatedAtUtc = DateTimeOffset.UtcNow });
            await db.SaveChangesAsync();
            try
            {
                var mode = 0;
                var requests = new List<string>();
                using var handler = new FakeMapHandler(request =>
                {
                    requests.Add(Uri.UnescapeDataString(request.RequestUri!.ToString()));
                    if (mode == 3) return new HttpResponseMessage(HttpStatusCode.ServiceUnavailable);
                    var poi = mode == 0 ? "Pioneer Marathon" : mode == 1 ? "Remote Unique" : "Different Place";
                    var lat = mode == 1 ? 45.0 : 41.91;
                    return new HttpResponseMessage(HttpStatusCode.OK) { Content = JsonContent.Create(new {
                        results = new[] { new { position = new { lat, lon = -87.63 },
                            poi = new { name = poi }, address = new { freeformAddress = $"{cityName}, USA" } } }
                    }) };
                });
                using var mapClient = new HttpClient(handler);
                var tokenService = scope.ServiceProvider.GetRequiredService<AzureMapsTokenService>();
                var service = new MapGeocodingService(scope.ServiceProvider.GetRequiredService<IDbContextFactory<AppDbContext>>(),
                    mapClient, tokenService, scope.ServiceProvider.GetRequiredService<ILogger<MapGeocodingService>>());
                var controller = new MapPinsController(db, tokenService, service)
                {
                    ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext {
                        User = new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, owner)], "test"))
                    } }
                };
                async Task<MapPinResponse> RacePin()
                {
                    var result = await controller.GetPins(raceFixture.Id, CancellationToken.None);
                    return ((List<MapPinResponse>)((OkObjectResult)result).Value!).Single(pin => pin.Kind == "race");
                }
                var venue = await RacePin();
                Check(venue.Latitude == 41.91 && requests.Count == 1 &&
                    requests[0].Contains($"query=Pioneer Marathon {cityName} USA", StringComparison.Ordinal) &&
                    requests[0].Contains("/search/fuzzy/", StringComparison.Ordinal),
                    "race query selects matching nearby venue");
                Check((await RacePin()).Latitude == 41.91 && requests.Count == 1,
                    "validated race geocode uses cache");
                mode = 1; raceFixture.RaceName = "Remote Unique"; await db.SaveChangesAsync();
                Check((await RacePin()).Latitude == 41.88, "distant race result falls back to city");
                mode = 2; raceFixture.RaceName = $"Unknown Unique {cityName}"; await db.SaveChangesAsync();
                Check((await RacePin()).Latitude == 41.88, "city name alone does not match race; falls back to city");
                Check(await db.GeocodeCache.AsNoTracking().CountAsync(x => raceKeys.Contains(x.Query)) == 3,
                    "race searches use isolated cache entries");
                mode = 3; raceFixture.RaceName = "Failure Unique"; await db.SaveChangesAsync();
                Check((await RacePin()).Latitude == 41.88, "race search failure falls back to city");
            }
            finally
            {
                await db.GeocodeCache.Where(x => x.Query == cityKey || raceKeys.Contains(x.Query)).ExecuteDeleteAsync();
            }

            Check((await client.DeleteAsync(root)).StatusCode == HttpStatusCode.NoContent, "map trip cascade delete");
            db.ChangeTracker.Clear();
            Check(!await db.Lodgings.AnyAsync(entry => entry.TripId == trip) &&
                !await db.ItineraryItems.AnyAsync(entry => entry.TripId == trip), "map trip children cascaded");
            Console.WriteLine("Passed: token auth/config, map-pin ownership, geocoding, cache reuse, unresolved and clear behavior.");
        }
        finally
        {
            client.DefaultRequestHeaders.Remove("X-Test-User");
            db.ChangeTracker.Clear();
            db.Trips.RemoveRange(await db.Trips.Where(entry => entry.UserId == owner || entry.UserId == other).ToListAsync());
            await db.SaveChangesAsync();
            db.Users.RemoveRange(await db.Users.Where(user => user.Id == owner || user.Id == other).ToListAsync());
            await db.SaveChangesAsync();
        }
    }

    async Task TestItinerary()
    {
        await using var scope = app.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var owner = Guid.NewGuid().ToString();
        var other = Guid.NewGuid().ToString();
        db.Users.AddRange(new ApplicationUser { Id = owner, UserName = owner, Email = $"{owner}@example.invalid" },
            new ApplicationUser { Id = other, UserName = other, Email = $"{other}@example.invalid" });
        await db.SaveChangesAsync();
        client.DefaultRequestHeaders.Add("X-Test-User", owner);
        try
        {
            var itineraryTripNumber = 0;
            async Task<Guid> NewTrip()
            {
                var response = await client.PostAsJsonAsync("/api/trips", new {
                    manualRace = new { name = ++itineraryTripNumber == 1 ? "Chicago Race" : "Other Race", city = "Chicago", raceDate = "2027-02-12" },
                    arriveDate = "2027-02-10", departDate = "2027-02-14"
                });
                Check(response.StatusCode == HttpStatusCode.Created, "itinerary test trip");
                return (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();
            }
            var trip = await NewTrip();
            var anotherTrip = await NewTrip();
            var root = $"/api/trips/{trip}";
            var path = $"{root}/itinerary-items";
            foreach (var invalid in new object[] {
                new { title = "Before", date = "2027-02-09" }, new { title = "After", date = "2027-02-15" },
                new { title = "Race", date = "2027-02-10", tag = "race" },
                new { title = "End", date = "2027-02-10", endTime = "12:00" },
                new { title = "Earlier", date = "2027-02-10", startTime = "14:00", endTime = "13:59" },
                new { title = "Bad time", date = "2027-02-10", startTime = "24:00" },
                new { title = " ", date = "2027-02-10" }
            })
                Check((await client.PostAsJsonAsync(path, invalid)).StatusCode == HttpStatusCode.BadRequest, "itinerary invalid input");
            var created = await client.PostAsJsonAsync(path, new {
                title = "Packet pickup", date = "2027-02-10", startTime = "14:00", endTime = "16:00",
                tag = "packet-pickup", location = "Expo", details = "Bring ID"
            });
            var item = await created.Content.ReadFromJsonAsync<JsonElement>();
            string[] itemFields = ["id", "tripId", "title", "date", "startTime", "endTime", "tag", "location",
                "latitude", "longitude", "geocodeStatus", "details", "creationOrder"];
            Check(created.StatusCode == HttpStatusCode.Created && item.EnumerateObject().Select(x => x.Name).Order().SequenceEqual(itemFields.Order()) &&
                item.GetProperty("title").GetString() == "Packet pickup", "itinerary create DTO");
            var id = item.GetProperty("id").GetGuid();
            Check((await client.PostAsJsonAsync(path, new { title = "Untimed", date = "2027-02-10" })).StatusCode == HttpStatusCode.Created, "untimed item");
            Check((await client.PostAsJsonAsync(path, new { title = "Same time", date = "2027-02-10", startTime = "14:00" })).StatusCode == HttpStatusCode.Created, "same time item");
            Check((await client.PostAsJsonAsync(path, new { title = "Race note", date = "2027-02-12" })).StatusCode == HttpStatusCode.Created, "race day note");
            Check((await GetArray(path)).Select(x => x.GetProperty("title").GetString()).SequenceEqual(new[] { "Untimed", "Packet pickup", "Same time", "Race note" }), "item ordering");
            Check((await client.PatchAsJsonAsync($"{path}/{id}", new { startTime = "17:00" })).StatusCode == HttpStatusCode.BadRequest, "merged time validation");
            Check((await client.PatchAsJsonAsync($"{path}/{id}", new { endTime = (string?)null, startTime = "17:00" })).StatusCode == HttpStatusCode.OK, "partial update and nullable field");
            Check((await client.PatchAsJsonAsync($"{path}/{id}", new { tag = "race" })).StatusCode == HttpStatusCode.BadRequest, "patch race tag rejected");
            Check((await client.PatchAsJsonAsync($"{path}/{id}", new { date = "2027-02-15" })).StatusCode == HttpStatusCode.BadRequest, "patch window validation");
            Check((await GetArray(path)).Select(x => x.GetProperty("title").GetString()).SequenceEqual(new[] { "Untimed", "Same time", "Packet pickup", "Race note" }), "updated order");

            var flight = await client.PostAsJsonAsync($"{root}/travel", new { type = "flight", fromLocation = "SFO", toLocation = "ORD",
                departAt = "2027-02-10T08:00:00", arriveAt = "2027-02-11T01:00:00", confirmationCode = "ABC" });
            Check(flight.StatusCode == HttpStatusCode.Created, "timeline flight");
            var hotel = await client.PostAsJsonAsync($"{root}/lodging", new { name = "Hotel", checkIn = "2027-02-10", checkOut = "2027-02-14", confirmationCode = "XYZ" });
            Check(hotel.StatusCode == HttpStatusCode.Created, "timeline lodging");
            Check((await client.PostAsJsonAsync($"{root}/lodging", new { name = "Race Hotel", checkIn = "2027-02-12", checkOut = "2027-02-13" })).StatusCode == HttpStatusCode.Created, "race day lodging");
            Check((await client.PostAsJsonAsync($"{root}/travel", new { type = "train", fromLocation = "A", toLocation = "B", departAt = "2027-02-09T10:00:00", arriveAt = "2027-02-09T11:00:00" })).StatusCode == HttpStatusCode.Created, "timeline outside window");
            Check((await client.PostAsJsonAsync($"{root}/travel", new { type = "drive", fromLocation = "Hotel", toLocation = "Home", departAt = "2027-02-14T09:00:00", arriveAt = "2027-02-14T10:00:00" })).StatusCode == HttpStatusCode.Created, "departure day travel");
            Check((await client.PostAsJsonAsync(path, new { title = "First untimed", date = "2027-02-14" })).StatusCode == HttpStatusCode.Created &&
                (await client.PostAsJsonAsync(path, new { title = "Second untimed", date = "2027-02-14" })).StatusCode == HttpStatusCode.Created, "departure day untimed items");
            var timeline = await client.GetFromJsonAsync<JsonElement>($"{root}/timeline");
            var days = timeline.GetProperty("days").EnumerateArray().ToArray();
            Check(days.Select(x => x.GetProperty("date").GetString()).SequenceEqual(new[] { "2027-02-09", "2027-02-10", "2027-02-11", "2027-02-12", "2027-02-13", "2027-02-14" }), "timeline days including extended and empty");
            var items = days[1].GetProperty("items").EnumerateArray().ToArray();
            Check(items.Select(x => x.GetProperty("kind").GetString()).SequenceEqual(new[] { "segment", "custom", "custom", "custom", "lodging-checkin" }), "timeline timed items before untimed and check-in");
            var projectedFlight = items.Single(x => x.GetProperty("kind").GetString() == "segment");
            string[] timelineFields = ["kind", "sourceId", "title", "date", "startTime", "endTime", "endDate",
                "tag", "location", "details", "confirmationCode", "geocodeStatus"];
            Check(projectedFlight.EnumerateObject().Select(x => x.Name).Order().SequenceEqual(timelineFields.Order()) &&
                projectedFlight.GetProperty("title").GetString() == "Flight · SFO → ORD" &&
                projectedFlight.GetProperty("tag").GetString() == "travel" &&
                projectedFlight.GetProperty("startTime").GetString() == "08:00" &&
                projectedFlight.GetProperty("endTime").GetString() == "01:00" &&
                projectedFlight.GetProperty("endDate").GetString() == "2027-02-11" &&
                projectedFlight.GetProperty("confirmationCode").GetString() == "ABC", "flight projection");
            Check(items[^1].GetProperty("title").GetString() == "Check in · Hotel" && items[^1].GetProperty("confirmationCode").GetString() == "XYZ", "check-in projection");
            var departureItems = days[5].GetProperty("items").EnumerateArray().ToArray();
            var checkout = departureItems[0];
            Check(checkout.GetProperty("kind").GetString() == "lodging-checkout" && checkout.GetProperty("title").GetString() == "Check out · Hotel" &&
                checkout.GetProperty("confirmationCode").ValueKind == JsonValueKind.Null, "checkout projection");
            Check(departureItems.Select(x => x.GetProperty("title").GetString()).SequenceEqual(new[]
                { "Check out · Hotel", "Drive · Hotel → Home", "First untimed", "Second untimed" }),
                "checkout before travel and stable untimed items");
            var race = days[3].GetProperty("items")[0];
            Check(race.GetProperty("kind").GetString() == "race" && race.GetProperty("tag").GetString() == "race" &&
                race.GetProperty("sourceId").ValueKind == JsonValueKind.Null && race.GetProperty("title").GetString() == "Chicago Race", "race projection");
            Check(days[3].GetProperty("items").EnumerateArray().Select(x => x.GetProperty("kind").GetString())
                .SequenceEqual(new[] { "race", "custom", "lodging-checkin" }), "race day untimed order");
            Check(days[2].GetProperty("items").GetArrayLength() == 0, "empty days");
            Check((await client.PatchAsJsonAsync(root, new { arriveDate = "2027-02-11" })).StatusCode == HttpStatusCode.OK, "change trip window");
            Check((await client.PatchAsJsonAsync($"{path}/{id}", new { title = "Outside current window" })).StatusCode == HttpStatusCode.BadRequest, "current window on patch");
            var extended = await client.GetFromJsonAsync<JsonElement>($"{root}/timeline");
            Check(extended.GetProperty("days").EnumerateArray().Any(day => day.GetProperty("date").GetString() == "2027-02-10" &&
                day.GetProperty("items").EnumerateArray().Any(x => x.GetProperty("sourceId").ValueKind == JsonValueKind.String && x.GetProperty("sourceId").GetGuid() == id)), "previous item outside window remains visible");
            Check((await client.PatchAsJsonAsync($"/api/trips/{anotherTrip}/itinerary-items/{id}", new { title = "X" })).StatusCode == HttpStatusCode.NotFound &&
                (await client.DeleteAsync($"/api/trips/{anotherTrip}/itinerary-items/{id}")).StatusCode == HttpStatusCode.NotFound, "wrong trip child");
            client.DefaultRequestHeaders.Remove("X-Test-User"); client.DefaultRequestHeaders.Add("X-Test-User", other);
            Check((await client.GetAsync(path)).StatusCode == HttpStatusCode.NotFound &&
                (await client.PostAsJsonAsync(path, new { title = "X", date = "2027-02-10" })).StatusCode == HttpStatusCode.NotFound &&
                (await client.PatchAsJsonAsync($"{path}/{id}", new { title = "X" })).StatusCode == HttpStatusCode.NotFound &&
                (await client.DeleteAsync($"{path}/{id}")).StatusCode == HttpStatusCode.NotFound &&
                (await client.GetAsync($"{root}/timeline")).StatusCode == HttpStatusCode.NotFound, "itinerary ownership");
            client.DefaultRequestHeaders.Remove("X-Test-User"); client.DefaultRequestHeaders.Add("X-Test-User", owner);
            Check((await client.DeleteAsync($"{path}/{id}")).StatusCode == HttpStatusCode.NoContent &&
                (await GetArray(path)).All(x => x.GetProperty("id").GetGuid() != id), "itinerary delete");

            var undatedRace = all.First(x => x.GetProperty("nextDate").ValueKind == JsonValueKind.Null && x.GetProperty("entryType").GetString() == "open");
            var undated = await client.PostAsJsonAsync("/api/trips", new { raceId = undatedRace.GetProperty("id").GetString(), arriveDate = "2027-02-10", departDate = "2027-02-14" });
            Check(undated.StatusCode == HttpStatusCode.Created, "month-only trip");
            var undatedId = (await undated.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();
            var undatedTimeline = await client.GetFromJsonAsync<JsonElement>($"/api/trips/{undatedId}/timeline");
            Check(undatedTimeline.GetProperty("days").EnumerateArray().All(day =>
                day.GetProperty("items").EnumerateArray().All(x => x.GetProperty("kind").GetString() != "race")), "month-only has no race anchor");
            Check((await client.DeleteAsync(root)).StatusCode == HttpStatusCode.NoContent, "delete trip with itinerary");
            db.ChangeTracker.Clear();
            Check(!await db.ItineraryItems.AnyAsync(x => x.TripId == trip), "itinerary cascade");
            Console.WriteLine("Passed: itinerary CRUD, validation, ownership, timeline projections, sorting, empty days and cascade.");
        }
        finally
        {
            client.DefaultRequestHeaders.Remove("X-Test-User");
            db.ChangeTracker.Clear();
            db.Trips.RemoveRange(await db.Trips.Where(t => t.UserId == owner || t.UserId == other).ToListAsync());
            await db.SaveChangesAsync();
            db.Users.RemoveRange(await db.Users.Where(u => u.Id == owner || u.Id == other).ToListAsync());
            await db.SaveChangesAsync();
        }
    }

    async Task TestTravelDetails()
    {
        await using var scope = app.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var owner = Guid.NewGuid().ToString();
        var other = Guid.NewGuid().ToString();
        db.Users.AddRange(new ApplicationUser { Id = owner, UserName = owner, Email = $"{owner}@example.invalid" },
            new ApplicationUser { Id = other, UserName = other, Email = $"{other}@example.invalid" });
        await db.SaveChangesAsync();
        client.DefaultRequestHeaders.Add("X-Test-User", owner);
        try
        {
            var profile = await client.PutAsJsonAsync("/api/profile", new { displayName = "Athlete", disciplines = new[] { "run" }, homeAirport = " SFO " });
            Check(profile.StatusCode == HttpStatusCode.OK && (await profile.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("homeAirport").GetString() == "SFO", "home airport saved");
            await client.PutAsJsonAsync("/api/profile", new { displayName = "Athlete", disciplines = new[] { "run" } });
            Check((await client.GetFromJsonAsync<JsonElement>("/api/profile")).GetProperty("homeAirport").GetString() == "SFO", "home airport preserved on older profile PUT");
            var travelTripNumber = 0;
            async Task<Guid> NewTrip()
            {
                var response = await client.PostAsJsonAsync("/api/trips", new { manualRace = new { name = $"Test {++travelTripNumber}", city = "Chicago", raceDate = "2027-02-11" } });
                Check(response.StatusCode == HttpStatusCode.Created, "create travel test trip");
                return (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();
            }
            var trip = await NewTrip();
            var anotherTrip = await NewTrip();
            var root = $"/api/trips/{trip}";
            var flight = new { type = "flight", carrier = "Air", number = "123", fromLocation = "SFO", toLocation = "ORD", departAt = "2027-02-10T08:05:00", arriveAt = "2027-02-10T14:00:00", confirmationCode = "ABC" };
            var flightResponse = await client.PostAsJsonAsync($"{root}/travel", flight);
            var flightBody = await flightResponse.Content.ReadFromJsonAsync<JsonElement>();
            string[] flightFields = ["id", "tripId", "type", "carrier", "number", "fromLocation", "toLocation", "departAt", "arriveAt", "confirmationCode"];
            Check(flightResponse.StatusCode == HttpStatusCode.Created && flightBody.EnumerateObject().Select(x => x.Name).Order().SequenceEqual(flightFields.Order()) &&
                flightBody.GetProperty("departAt").GetString() == flight.departAt, "flight DTO and wall-clock preservation");
            var flightId = flightBody.GetProperty("id").GetGuid();
            var early = await client.PostAsJsonAsync($"{root}/travel", new { type = "train", fromLocation = "A", toLocation = "B", departAt = "2027-02-09T08:00:00", arriveAt = "2027-02-09T08:00:00" });
            Check(early.StatusCode == HttpStatusCode.Created && (await GetArray($"{root}/travel"))[0].GetProperty("type").GetString() == "train", "travel sorted");
            var ferryResponse = await client.PostAsJsonAsync($"{root}/travel", new
            {
                type = "ferry", fromLocation = "Seattle terminal", toLocation = "Victoria terminal",
                departAt = "2027-02-10T12:45:00", arriveAt = "2027-02-10T14:00:00"
            });
            var ferry = await ferryResponse.Content.ReadFromJsonAsync<JsonElement>();
            Check(ferryResponse.StatusCode == HttpStatusCode.Created && ferry.GetProperty("type").GetString() == "ferry" &&
                ferry.GetProperty("carrier").ValueKind == JsonValueKind.Null && ferry.GetProperty("number").ValueKind == JsonValueKind.Null,
                "ferry create with optional operator and number");
            var ferryId = ferry.GetProperty("id").GetGuid();
            var ferryUpdate = await client.PatchAsJsonAsync($"{root}/travel/{ferryId}", new { carrier = "Operator", number = "123" });
            var updatedFerry = await ferryUpdate.Content.ReadFromJsonAsync<JsonElement>();
            Check(ferryUpdate.StatusCode == HttpStatusCode.OK && updatedFerry.GetProperty("carrier").GetString() == "Operator" &&
                updatedFerry.GetProperty("number").GetString() == "123", "ferry optional fields update");
            var ferryTimeline = await client.GetFromJsonAsync<JsonElement>($"{root}/timeline");
            Check(ferryTimeline.GetProperty("days").EnumerateArray().SelectMany(day => day.GetProperty("items").EnumerateArray())
                .Any(item => item.GetProperty("kind").GetString() == "segment" &&
                    item.GetProperty("sourceId").GetGuid() == ferryId &&
                    item.GetProperty("title").GetString() == "Ferry · Seattle terminal → Victoria terminal" &&
                    item.GetProperty("startTime").GetString() == "12:45"), "ferry timeline projection");
            Check((await client.DeleteAsync($"{root}/travel/{ferryId}")).StatusCode == HttpStatusCode.NoContent &&
                (await GetArray($"{root}/travel")).All(item => item.GetProperty("id").GetGuid() != ferryId), "ferry delete");
            Check((await client.PatchAsJsonAsync($"{root}/travel/{flightId}", new { toLocation = "MDW" })).StatusCode == HttpStatusCode.OK, "travel partial update");
            Check((await client.PatchAsJsonAsync($"{root}/travel/{flightId}", new { arriveAt = "2027-02-10T07:00:00" })).StatusCode == HttpStatusCode.BadRequest, "travel merged date rule");
            Check((await client.PatchAsJsonAsync($"{root}/travel/{flightId}", new { departAt = "2027-02-10T15:00:00" })).StatusCode == HttpStatusCode.BadRequest, "travel merged departure rule");
            Check((await client.PatchAsJsonAsync($"{root}/travel/{flightId}", new { fromLocation = (string?)null })).StatusCode == HttpStatusCode.BadRequest, "travel null required");
            Check((await client.PatchAsJsonAsync($"{root}/travel/{flightId}", new { confirmationCode = (string?)null })).StatusCode == HttpStatusCode.OK, "travel optional null");
            Check((await client.PostAsJsonAsync($"{root}/travel", new { type = "ship", fromLocation = "A", toLocation = "B", departAt = flight.departAt, arriveAt = flight.arriveAt })).StatusCode == HttpStatusCode.BadRequest, "invalid travel type");
            Check((await client.PostAsJsonAsync($"{root}/travel", new { type = "flight", fromLocation = "A", toLocation = "B", departAt = "2027-02-10T08:05:00Z", arriveAt = flight.arriveAt })).StatusCode == HttpStatusCode.BadRequest, "timezone rejected");
            var hotel = await client.PostAsJsonAsync($"{root}/lodging", new { name = "Hotel", address = "Street", checkIn = "2027-02-10", checkOut = "2027-02-12", freeCancellationUntil = "2027-02-01", confirmationCode = "XYZ" });
            var hotelBody = await hotel.Content.ReadFromJsonAsync<JsonElement>();
            string[] hotelFields = ["id", "tripId", "name", "address", "checkIn", "checkOut",
                "freeCancellationUntil", "confirmationCode", "latitude", "longitude", "geocodeStatus"];
            Check(hotel.StatusCode == HttpStatusCode.Created && hotelBody.EnumerateObject().Select(x => x.Name).Order().SequenceEqual(hotelFields.Order()), "lodging DTO");
            var hotelId = hotelBody.GetProperty("id").GetGuid();
            Check((await client.PostAsJsonAsync($"{root}/lodging", new { name = "Earlier", checkIn = "2027-02-09", checkOut = "2027-02-10" })).StatusCode == HttpStatusCode.Created &&
                (await GetArray($"{root}/lodging"))[0].GetProperty("name").GetString() == "Earlier", "lodging sorted");
            Check((await client.PatchAsJsonAsync($"{root}/lodging/{hotelId}", new { address = "New" })).StatusCode == HttpStatusCode.OK, "lodging partial update");
            Check((await client.PatchAsJsonAsync($"{root}/lodging/{hotelId}", new { checkOut = "2027-02-10" })).StatusCode == HttpStatusCode.BadRequest, "lodging merged date rule");
            Check((await client.PatchAsJsonAsync($"{root}/lodging/{hotelId}", new { checkIn = "2027-02-12" })).StatusCode == HttpStatusCode.BadRequest, "lodging merged check-in rule");
            Check((await client.PatchAsJsonAsync($"{root}/lodging/{hotelId}", new { name = (string?)null })).StatusCode == HttpStatusCode.BadRequest, "lodging null required");
            Check((await client.PatchAsJsonAsync($"{root}/lodging/{hotelId}", new { freeCancellationUntil = (string?)null })).StatusCode == HttpStatusCode.OK, "lodging optional null");
            var crewResponse = await client.PostAsJsonAsync($"{root}/crew", new { name = "  Alex  " });
            var crewBody = await crewResponse.Content.ReadFromJsonAsync<JsonElement>();
            Check(crewResponse.StatusCode == HttpStatusCode.Created && crewBody.GetProperty("name").GetString() == "Alex" &&
                crewBody.EnumerateObject().Select(x => x.Name).Order().SequenceEqual(new[] { "id", "tripId", "name" }.Order()), "crew DTO");
            var crewId = crewBody.GetProperty("id").GetGuid();
            Check((await client.PostAsJsonAsync($"{root}/crew", new { name = "Blake" })).StatusCode == HttpStatusCode.Created &&
                (await GetArray($"{root}/crew")).Select(x => x.GetProperty("name").GetString()).SequenceEqual(new[] { "Alex", "Blake" }), "crew creation order");
            Check((await client.PatchAsJsonAsync($"{root}/crew/{crewId}", new { name = " Sam " })).StatusCode == HttpStatusCode.OK, "crew update");
            Check((await client.PatchAsJsonAsync($"{root}/crew/{crewId}", new { name = (string?)null })).StatusCode == HttpStatusCode.BadRequest &&
                (await client.PostAsJsonAsync($"{root}/crew", new { name = "  " })).StatusCode == HttpStatusCode.BadRequest, "crew validation");
            foreach (var (collection, childId) in new[] { ("travel", flightId), ("lodging", hotelId), ("crew", crewId) })
            {
                var wrong = $"/api/trips/{anotherTrip}/{collection}/{childId}";
                Check((await client.PatchAsJsonAsync(wrong, new { name = "X" })).StatusCode == HttpStatusCode.NotFound, $"{collection} wrong trip patch");
                Check((await client.DeleteAsync(wrong)).StatusCode == HttpStatusCode.NotFound, $"{collection} wrong trip delete");
                client.DefaultRequestHeaders.Remove("X-Test-User"); client.DefaultRequestHeaders.Add("X-Test-User", other);
                Check((await client.GetAsync($"{root}/{collection}")).StatusCode == HttpStatusCode.NotFound, $"{collection} wrong owner GET");
                Check((await client.PostAsJsonAsync($"{root}/{collection}", new { name = "X" })).StatusCode == HttpStatusCode.NotFound, $"{collection} wrong owner POST");
                Check((await client.PatchAsJsonAsync($"{root}/{collection}/{childId}", new { name = "X" })).StatusCode == HttpStatusCode.NotFound, $"{collection} wrong owner PATCH");
                Check((await client.DeleteAsync($"{root}/{collection}/{childId}")).StatusCode == HttpStatusCode.NotFound, $"{collection} wrong owner DELETE");
                client.DefaultRequestHeaders.Remove("X-Test-User"); client.DefaultRequestHeaders.Add("X-Test-User", owner);
                Check((await client.DeleteAsync($"{root}/{collection}/{childId}")).StatusCode == HttpStatusCode.NoContent &&
                    (await GetArray($"{root}/{collection}")).All(x => x.GetProperty("id").GetGuid() != childId), $"{collection} delete");
            }
            Check((await client.DeleteAsync(root)).StatusCode == HttpStatusCode.NoContent, "delete trip with travel details");
            db.ChangeTracker.Clear();
            Check(!await db.TravelSegments.AnyAsync(x => x.TripId == trip) &&
                !await db.Lodgings.AnyAsync(x => x.TripId == trip) &&
                !await db.CrewMembers.AnyAsync(x => x.TripId == trip), "travel lodging crew cascades");
            Console.WriteLine("Passed: travel, lodging, crew auth, DTOs, order, PATCH validation, ownership, delete and cascades; home airport.");
        }
        finally
        {
            client.DefaultRequestHeaders.Remove("X-Test-User");
            db.ChangeTracker.Clear();
            db.Trips.RemoveRange(await db.Trips.Where(t => t.UserId == owner || t.UserId == other).ToListAsync());
            await db.SaveChangesAsync();
            db.Users.RemoveRange(await db.Users.Where(u => u.Id == owner || u.Id == other).ToListAsync());
            await db.SaveChangesAsync();
        }
    }

    async Task TestTrips()
    {
        await using var scope = app.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var id = Guid.NewGuid().ToString();
        var otherId = Guid.NewGuid().ToString();
        db.Users.AddRange(
            new ApplicationUser { Id = id, Email = $"{id}@example.invalid", UserName = id },
            new ApplicationUser { Id = otherId, Email = $"{otherId}@example.invalid", UserName = otherId });
        var chicago = await db.RaceEvents.SingleAsync(r => r.Name == "HYROX Chicago");
        var monthOnly = await db.RaceEvents.FirstAsync(r => r.EntryType == "open" && r.NextDate == null);
        var now = DateTimeOffset.UtcNow;
        var entered = new TrackerEntry { Id = Guid.NewGuid(), UserId = id, RaceId = "run-london-marathon", Status = "entered", CreatedAt = now, UpdatedAt = now };
        var watching = new TrackerEntry { Id = Guid.NewGuid(), UserId = id, RaceId = "hyrox-paris", Status = "watching", CreatedAt = now, UpdatedAt = now };
        var gotIn = new TrackerEntry { Id = Guid.NewGuid(), UserId = id, RaceId = "swim-great-north-swim", Status = "got-in", CreatedAt = now, UpdatedAt = now };
        var didntGetIn = new TrackerEntry { Id = Guid.NewGuid(), UserId = id, RaceId = "hyrox-chicago", Status = "didnt-get-in", CreatedAt = now, UpdatedAt = now };
        var otherEntry = new TrackerEntry { Id = Guid.NewGuid(), UserId = otherId, RaceId = "run-london-marathon", Status = "entered", CreatedAt = now, UpdatedAt = now };
        var concurrent = new TrackerEntry { Id = Guid.NewGuid(), UserId = id, RaceId = "hyrox-london", Status = "entered", CreatedAt = now, UpdatedAt = now };
        db.TrackerEntries.AddRange(entered, watching, gotIn, didntGetIn, otherEntry, concurrent);
        await db.SaveChangesAsync();
        client.DefaultRequestHeaders.Add("X-Test-User", id);
        try
        {
            var response = await client.PostAsJsonAsync("/api/trips", new { raceId = chicago.Id });
            Check(response.StatusCode == HttpStatusCode.Created, "create Chicago");
            var trip = await response.Content.ReadFromJsonAsync<JsonElement>();
            var tripId = trip.GetProperty("id").GetGuid();
            string[] tripFields = ["id", "raceId", "trackerEntryId", "status", "name", "raceName", "city",
                "country", "raceStartDate", "raceEndDate", "arriveDate", "departDate", "result", "finishTime", "resultPromptDismissedAt", "isLocal", "typicalMonth", "officialUrl"];
            Check(trip.EnumerateObject().Select(x => x.Name).Order().SequenceEqual(tripFields.Order()), "trip response shape");
            Check(trip.GetProperty("status").GetString() == "planning" &&
                trip.GetProperty("name").GetString() == "HYROX Chicago — Chicago" &&
                trip.GetProperty("raceStartDate").GetString() == "2027-02-11" &&
                trip.GetProperty("arriveDate").GetString() == "2027-02-10" &&
                trip.GetProperty("departDate").GetString() == "2027-02-13" &&
                !trip.GetProperty("isLocal").GetBoolean(), "Chicago defaults");
            Check(trip.GetProperty("result").ValueKind == JsonValueKind.Null &&
                trip.GetProperty("finishTime").ValueKind == JsonValueKind.Null, "new trip result defaults");
            Check(trip.GetProperty("resultPromptDismissedAt").ValueKind == JsonValueKind.Null, "new trip prompt not dismissed");
            var finished = await client.PatchAsJsonAsync($"/api/trips/{tripId}/result", new { result = "finished", finishTime = " 3:41:07 " });
            var finishedTrip = await finished.Content.ReadFromJsonAsync<JsonElement>();
            Check(finished.StatusCode == HttpStatusCode.OK && finishedTrip.GetProperty("result").GetString() == "finished" &&
                finishedTrip.GetProperty("finishTime").GetString() == "3:41:07" &&
                finishedTrip.EnumerateObject().Select(x => x.Name).Order().SequenceEqual(tripFields.Order()), "finished result and DTO");
            var persisted = await client.GetFromJsonAsync<JsonElement>($"/api/trips/{tripId}");
            Check(persisted.GetProperty("result").GetString() == "finished" && persisted.GetProperty("finishTime").GetString() == "3:41:07" &&
                persisted.EnumerateObject().Select(x => x.Name).Order().SequenceEqual(tripFields.Order()), "result persisted in GET");
            foreach (var invalid in new (string result, string? finishTime)[]
            {
                ("dnf", "3:41:07"),
                ("dns", ""),
                ("completed", null),
                ("finished", "3:99:07"),
                ("finished", "58:60"),
                ("finished", "5:12"),
                ("finished", "")
            })
                Check((await client.PatchAsJsonAsync($"/api/trips/{tripId}/result", new { invalid.result, invalid.finishTime })).StatusCode == HttpStatusCode.BadRequest, "invalid result or finish time");
            var minutes = await client.PatchAsJsonAsync($"/api/trips/{tripId}/result", new { result = "finished", finishTime = "58:12" });
            Check(minutes.StatusCode == HttpStatusCode.OK && (await minutes.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("finishTime").GetString() == "58:12", "minute finish time");
            var dnf = await client.PatchAsJsonAsync($"/api/trips/{tripId}/result", new { result = "dnf", finishTime = (string?)null });
            var dnfTrip = await dnf.Content.ReadFromJsonAsync<JsonElement>();
            Check(dnf.StatusCode == HttpStatusCode.OK && dnfTrip.GetProperty("result").GetString() == "dnf" &&
                dnfTrip.GetProperty("finishTime").ValueKind == JsonValueKind.Null, "dnf clears previous time");
            Check((await client.PatchAsJsonAsync($"/api/trips/{tripId}/result", new { result = "dns", finishTime = (string?)null })).StatusCode == HttpStatusCode.OK, "dns result");
            Check((await client.PatchAsJsonAsync($"/api/trips/{tripId}/result", new { result = "finished", finishTime = "3:41:07" })).StatusCode == HttpStatusCode.OK, "set finish time before clearing");
            var cleared = await client.PatchAsJsonAsync($"/api/trips/{tripId}/result", new { result = (string?)null, finishTime = "3:41:07" });
            var clearedTrip = await cleared.Content.ReadFromJsonAsync<JsonElement>();
            Check(cleared.StatusCode == HttpStatusCode.OK && clearedTrip.GetProperty("result").ValueKind == JsonValueKind.Null &&
                clearedTrip.GetProperty("finishTime").ValueKind == JsonValueKind.Null, "clear result and time");
            db.ChangeTracker.Clear();
            var row = await db.Trips.SingleAsync(t => t.Id == tripId);
            Check(row.UserId == id && row.RaceId == chicago.Id && row.Name == "HYROX Chicago — Chicago" &&
                row.RaceName == "HYROX Chicago" && row.City == "Chicago" &&
                row.RaceStartDate == new DateOnly(2027, 2, 11) && row.ArriveDate == new DateOnly(2027, 2, 10) &&
                row.DepartDate == new DateOnly(2027, 2, 13) && row.Status == "planning", "Chicago row snapshot");
            var swim = await client.PostAsJsonAsync("/api/trips", new { raceId = "swim-great-north-swim" });
            var swimTrip = await swim.Content.ReadFromJsonAsync<JsonElement>();
            Check(swim.StatusCode == HttpStatusCode.Created &&
                swimTrip.GetProperty("arriveDate").GetString() == "2027-06-10" &&
                swimTrip.GetProperty("departDate").GetString() == "2027-06-15", "Great North Swim defaults");
            Check((await client.PostAsync($"/api/trips/{tripId}/result-prompt/dismiss", null)).StatusCode == HttpStatusCode.NoContent, "dismiss result prompt");
            var dismissed = await client.GetFromJsonAsync<JsonElement>($"/api/trips/{tripId}");
            var dismissedAt = dismissed.GetProperty("resultPromptDismissedAt");
            Check(dismissedAt.ValueKind == JsonValueKind.String && dismissedAt.GetDateTimeOffset().Offset == TimeSpan.Zero, "dismissal timestamp persisted in UTC");
            Check((await client.PostAsync($"/api/trips/{tripId}/result-prompt/dismiss", null)).StatusCode == HttpStatusCode.NoContent, "repeat dismissal");
            var dismissedAgain = await client.GetFromJsonAsync<JsonElement>($"/api/trips/{tripId}");
            Check(dismissedAgain.GetProperty("resultPromptDismissedAt").GetDateTimeOffset() == dismissedAt.GetDateTimeOffset(), "dismissal timestamp unchanged");
            var unaffectedTrip = await client.GetFromJsonAsync<JsonElement>($"/api/trips/{swimTrip.GetProperty("id").GetGuid()}");
            Check(unaffectedTrip.GetProperty("resultPromptDismissedAt").ValueKind == JsonValueKind.Null, "dismissal leaves other trip untouched");
            Check((await client.DeleteAsync($"/api/trips/{swimTrip.GetProperty("id").GetGuid()}")).StatusCode == HttpStatusCode.NoContent, "remove swim fixture before alternate window");
            var customArrival = await client.PostAsJsonAsync("/api/trips",
                new { raceId = "swim-great-north-swim", arriveDate = "2027-06-09" });
            var customArrivalTrip = await customArrival.Content.ReadFromJsonAsync<JsonElement>();
            Check(customArrival.StatusCode == HttpStatusCode.Created &&
                customArrivalTrip.GetProperty("arriveDate").GetString() == "2027-06-09" &&
                customArrivalTrip.GetProperty("departDate").GetString() == "2027-06-15", "multi-day custom arrival");
            Check((await client.DeleteAsync($"/api/trips/{customArrivalTrip.GetProperty("id").GetGuid()}")).StatusCode == HttpStatusCode.NoContent, "remove custom arrival fixture");
            var customDeparture = await client.PostAsJsonAsync("/api/trips",
                new { raceId = "swim-great-north-swim", departDate = "2027-06-16" });
            var customDepartureTrip = await customDeparture.Content.ReadFromJsonAsync<JsonElement>();
            Check(customDeparture.StatusCode == HttpStatusCode.Created &&
                customDepartureTrip.GetProperty("arriveDate").GetString() == "2027-06-10" &&
                customDepartureTrip.GetProperty("departDate").GetString() == "2027-06-16", "multi-day custom departure");
            Check((await client.DeleteAsync($"/api/trips/{customDepartureTrip.GetProperty("id").GetGuid()}")).StatusCode == HttpStatusCode.NoContent, "remove custom departure fixture");
            Check((await client.PostAsJsonAsync("/api/trips", new { raceId = "run-london-marathon" })).StatusCode == HttpStatusCode.BadRequest, "ballot blocked");
            Check((await client.PostAsJsonAsync("/api/trips", new { raceId = "unknown" })).StatusCode == HttpStatusCode.NotFound, "unknown race");
            var tracked = await client.PostAsJsonAsync("/api/trips", new { trackerEntryId = entered.Id });
            var trackedTrip = await tracked.Content.ReadFromJsonAsync<JsonElement>();
            Check(tracked.StatusCode == HttpStatusCode.Created &&
                trackedTrip.GetProperty("status").GetString() == "ballot-pending", "entered tracker");
            Check((await client.PostAsJsonAsync("/api/trips", new { trackerEntryId = entered.Id })).StatusCode == HttpStatusCode.Conflict, "duplicate tracker");
            var concurrentResults = await Task.WhenAll(
                client.PostAsJsonAsync("/api/trips", new { trackerEntryId = concurrent.Id }),
                client.PostAsJsonAsync("/api/trips", new { trackerEntryId = concurrent.Id }));
            Check(concurrentResults.Count(r => r.StatusCode == HttpStatusCode.Created) == 1 &&
                concurrentResults.Count(r => r.StatusCode == HttpStatusCode.Conflict) == 1, "concurrent duplicate tracker");
            Check((await client.PostAsJsonAsync("/api/trips", new { trackerEntryId = watching.Id })).StatusCode == HttpStatusCode.BadRequest, "watching tracker");
            Check((await client.PostAsJsonAsync("/api/trips", new { trackerEntryId = didntGetIn.Id })).StatusCode == HttpStatusCode.BadRequest, "unsuccessful tracker");
            Check((await client.PostAsJsonAsync("/api/trips", new { trackerEntryId = otherEntry.Id })).StatusCode == HttpStatusCode.NotFound, "other user's tracker");
            var confirmed = await client.PostAsJsonAsync("/api/trips", new { trackerEntryId = gotIn.Id });
            var confirmedTrip = await confirmed.Content.ReadFromJsonAsync<JsonElement>();
            Check(confirmed.StatusCode == HttpStatusCode.Created && confirmedTrip.GetProperty("status").GetString() == "planning" &&
                confirmedTrip.GetProperty("arriveDate").GetString() == "2027-06-10" &&
                confirmedTrip.GetProperty("departDate").GetString() == "2027-06-15", "confirmed tracker multi-day defaults");
            var manual = await client.PostAsJsonAsync("/api/trips", new { manualRace = new { name = "  Local race ", city = "  Seattle ", raceDate = "2028-05-01" } });
            var manualTrip = await manual.Content.ReadFromJsonAsync<JsonElement>();
            Check(manual.StatusCode == HttpStatusCode.Created && manualTrip.GetProperty("status").GetString() == "planning" &&
                manualTrip.GetProperty("raceName").GetString() == "Local race" && manualTrip.GetProperty("city").GetString() == "Seattle" &&
                manualTrip.GetProperty("raceId").ValueKind == JsonValueKind.Null &&
                manualTrip.GetProperty("officialUrl").ValueKind == JsonValueKind.Null &&
                manualTrip.GetProperty("arriveDate").GetString() == "2028-04-30" &&
                manualTrip.GetProperty("departDate").GetString() == "2028-05-03", "manual race");
            var linkedRace = await client.PostAsJsonAsync("/api/trips", new { raceId = "run-eugene-marathon" });
            var linkedTrip = await linkedRace.Content.ReadFromJsonAsync<JsonElement>();
            var linkedTripId = linkedTrip.GetProperty("id").GetGuid();
            var expectedUrl = all.Single(r => r.GetProperty("id").GetString() == "run-eugene-marathon").GetProperty("officialUrl").GetString();
            Check(linkedRace.StatusCode == HttpStatusCode.Created && linkedTrip.GetProperty("officialUrl").GetString() == expectedUrl &&
                (await client.GetFromJsonAsync<JsonElement>($"/api/trips/{linkedTripId}")).GetProperty("officialUrl").GetString() == expectedUrl,
                "catalog trip create and detail carry official URL");
            Check(trip.GetProperty("officialUrl").GetString() == chicago.OfficialUrl &&
                persisted.GetProperty("officialUrl").GetString() == chicago.OfficialUrl, "catalog trip carries official URL");
            Check((await client.DeleteAsync($"/api/trips/{linkedTripId}")).StatusCode == HttpStatusCode.NoContent, "delete official URL trip fixture");
            Check((await client.PostAsJsonAsync("/api/trips", new { manualRace = new { name = "", city = "Seattle", raceDate = "2028-05-01" } })).StatusCode == HttpStatusCode.BadRequest, "invalid manual race");
            Check((await client.PostAsJsonAsync("/api/trips", new { raceId = monthOnly.Id })).StatusCode == HttpStatusCode.BadRequest, "month-only dates required");
            var monthTrip = await client.PostAsJsonAsync("/api/trips", new { raceId = monthOnly.Id, arriveDate = "2028-05-01", departDate = "2028-05-03" });
            var monthTripBody = await monthTrip.Content.ReadFromJsonAsync<JsonElement>();
            Check(monthTrip.StatusCode == HttpStatusCode.Created &&
                monthTripBody.GetProperty("raceStartDate").ValueKind == JsonValueKind.Null, "month-only explicit dates");
            Check((await client.PostAsJsonAsync("/api/trips", new { raceId = chicago.Id, arriveDate = "2027-02-12", departDate = "2027-02-11" })).StatusCode == HttpStatusCode.BadRequest, "date order");
            Check((await client.PostAsJsonAsync("/api/trips", new { raceId = chicago.Id, name = "  " })).StatusCode == HttpStatusCode.BadRequest, "blank name");
            Check((await client.PostAsJsonAsync("/api/trips", new { raceId = chicago.Id, trackerEntryId = entered.Id })).StatusCode == HttpStatusCode.BadRequest, "multiple sources");
            var listed = await GetArray("/api/trips");
            Check(listed.Length == 6 && listed.All(x => x.GetProperty("id").GetGuid() != Guid.Empty &&
                x.EnumerateObject().Select(field => field.Name).Order().SequenceEqual(tripFields.Order())), "list trips and response shape");
            var sortKeys = listed.Select(x => x.GetProperty("raceStartDate").ValueKind == JsonValueKind.Null
                ? x.GetProperty("arriveDate").GetString()
                : x.GetProperty("raceStartDate").GetString()).ToArray();
            Check(sortKeys.SequenceEqual(sortKeys.Order(StringComparer.Ordinal)) &&
                Array.FindIndex(listed, x => x.GetProperty("id").GetGuid() == tripId) <
                Array.FindIndex(listed, x => x.GetProperty("id").GetGuid() == monthTripBody.GetProperty("id").GetGuid()),
                "trip order uses arrival for undated race");
            Check((await client.DeleteAsync($"/api/trips/{confirmedTrip.GetProperty("id").GetGuid()}")).StatusCode == HttpStatusCode.NoContent, "remove confirmed fixture before local creation");
            Check((await client.DeleteAsync($"/api/trips/{monthTripBody.GetProperty("id").GetGuid()}")).StatusCode == HttpStatusCode.NoContent, "remove month-only fixture before local creation");
            var localPicker = await client.PostAsJsonAsync("/api/trips", new { raceId = "swim-great-north-swim", isLocal = true });
            var localPickerTrip = await localPicker.Content.ReadFromJsonAsync<JsonElement>();
            Check(localPicker.StatusCode == HttpStatusCode.Created && localPickerTrip.GetProperty("isLocal").GetBoolean() &&
                localPickerTrip.GetProperty("arriveDate").GetString() == "2027-06-10" &&
                localPickerTrip.GetProperty("departDate").GetString() == "2027-06-13", "local picker multi-day window");
            Check((await client.PostAsJsonAsync("/api/trips", new { raceId = chicago.Id, isLocal = true, arriveDate = "2027-02-01" })).StatusCode == HttpStatusCode.BadRequest,
                "local creation rejects supplied travel dates");
            var localManual = await client.PostAsJsonAsync("/api/trips", new { manualRace = new { name = "Home race", city = "Seattle", raceDate = "2028-05-01" }, isLocal = true });
            var localManualTrip = await localManual.Content.ReadFromJsonAsync<JsonElement>();
            Check(localManual.StatusCode == HttpStatusCode.Created && localManualTrip.GetProperty("isLocal").GetBoolean() &&
                localManualTrip.GetProperty("arriveDate").GetString() == "2028-04-30" &&
                localManualTrip.GetProperty("departDate").GetString() == "2028-05-01", "local manual single-day window");
            var availableRace = await db.RaceEvents.FirstAsync(r => r.NextDate != null &&
                r.Id != entered.RaceId && r.Id != watching.RaceId && r.Id != gotIn.RaceId &&
                r.Id != didntGetIn.RaceId && r.Id != concurrent.RaceId);
            var localEntry = new TrackerEntry { Id = Guid.NewGuid(), UserId = id, RaceId = availableRace.Id, Status = "entered", CreatedAt = now, UpdatedAt = now };
            db.TrackerEntries.Add(localEntry);
            await db.SaveChangesAsync();
            var localTracked = await client.PostAsJsonAsync("/api/trips", new { trackerEntryId = localEntry.Id, isLocal = true });
            var localTrackedTrip = await localTracked.Content.ReadFromJsonAsync<JsonElement>();
            Check(localTracked.StatusCode == HttpStatusCode.Created && localTrackedTrip.GetProperty("isLocal").GetBoolean() &&
                localTrackedTrip.GetProperty("status").GetString() == "ballot-pending" &&
                localTrackedTrip.GetProperty("arriveDate").GetString() == availableRace.NextDate!.Value.AddDays(-1).ToString("yyyy-MM-dd") &&
                localTrackedTrip.GetProperty("departDate").GetString() == (availableRace.NextEndDate ?? availableRace.NextDate).Value.ToString("yyyy-MM-dd"), "local tracker window and status");
            var localId = localPickerTrip.GetProperty("id").GetGuid();
            Check((await client.PostAsJsonAsync($"/api/trips/{localId}/gear-items", new { name = "Race shoes", category = "Race" })).StatusCode == HttpStatusCode.Created, "local trip gear");
            Check((await client.GetAsync($"/api/trips/{localId}/timeline")).StatusCode == HttpStatusCode.OK &&
                (await client.GetAsync($"/api/trips/{localId}/map-pins")).StatusCode == HttpStatusCode.OK, "local trip itinerary and map");
            var addTravel = await client.PatchAsJsonAsync($"/api/trips/{localId}", new { isLocal = false });
            Check(addTravel.StatusCode == HttpStatusCode.OK && !(await addTravel.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("isLocal").GetBoolean() &&
                !(await client.GetFromJsonAsync<JsonElement>($"/api/trips/{localId}")).GetProperty("isLocal").GetBoolean(), "add travel persists mode");
            Check((await client.PostAsJsonAsync("/api/trips", new { raceId = monthOnly.Id, isLocal = true, arriveDate = "2028-04-30" })).StatusCode == HttpStatusCode.BadRequest &&
                (await client.PostAsJsonAsync("/api/trips", new { raceId = monthOnly.Id, isLocal = true, departDate = "2028-05-01" })).StatusCode == HttpStatusCode.BadRequest,
                "local month-only rejects either supplied date");
            Check((await client.PostAsJsonAsync("/api/trips", new { raceId = monthOnly.Id, isLocal = true, arriveDate = "2028-05-02", departDate = "2028-05-01" })).StatusCode == HttpStatusCode.BadRequest,
                "local month-only rejects reversed dates");
            Check((await client.PostAsJsonAsync("/api/trips", new { raceId = monthOnly.Id, isLocal = true, arriveDate = "2028-04-30", departDate = "2028-05-01" })).StatusCode == HttpStatusCode.BadRequest,
                "local month-only rejects supplied window");
            var localMonth = await client.PostAsJsonAsync("/api/trips", new { raceId = monthOnly.Id, isLocal = true });
            var localMonthTrip = await localMonth.Content.ReadFromJsonAsync<JsonElement>();
            Check(localMonth.StatusCode == HttpStatusCode.Created && localMonthTrip.GetProperty("isLocal").GetBoolean() &&
                localMonthTrip.GetProperty("raceStartDate").ValueKind == JsonValueKind.Null &&
                localMonthTrip.GetProperty("arriveDate").ValueKind == JsonValueKind.Null &&
                localMonthTrip.GetProperty("departDate").ValueKind == JsonValueKind.Null &&
                localMonthTrip.GetProperty("typicalMonth").GetInt32() == monthOnly.TypicalMonth, "local month-only dateless creation");
            var localMonthId = localMonthTrip.GetProperty("id").GetGuid();
            Check((await client.PatchAsJsonAsync($"/api/trips/{localMonthId}", new { arriveDate = "2028-05-02", departDate = "2028-05-01" })).StatusCode == HttpStatusCode.BadRequest,
                "local month-only patch rejects reversed dates");
            var localMonthPatch = await client.PatchAsJsonAsync($"/api/trips/{localMonthId}", new { arriveDate = "2028-04-30", departDate = "2028-05-01" });
            var localMonthPatched = await localMonthPatch.Content.ReadFromJsonAsync<JsonElement>();
            var localMonthGet = await client.GetFromJsonAsync<JsonElement>($"/api/trips/{localMonthId}");
            Check(localMonthPatch.StatusCode == HttpStatusCode.OK && localMonthPatched.GetProperty("isLocal").GetBoolean() &&
                localMonthPatched.GetProperty("arriveDate").GetString() == "2028-04-30" &&
                localMonthPatched.GetProperty("departDate").GetString() == "2028-05-01" &&
                localMonthGet.GetProperty("arriveDate").GetString() == "2028-04-30" &&
                localMonthGet.GetProperty("departDate").GetString() == "2028-05-01", "local month-only patch persists window and mode");
            var localMonthTimeline = await client.GetFromJsonAsync<JsonElement>($"/api/trips/{localMonthId}/timeline");
            Check(localMonthTimeline.GetProperty("days").GetArrayLength() == 2 &&
                localMonthTimeline.GetProperty("days")[0].GetProperty("date").GetString() == "2028-04-30" &&
                localMonthTimeline.GetProperty("days")[1].GetProperty("date").GetString() == "2028-05-01", "local month-only patched timeline days");
            Check((await client.DeleteAsync($"/api/trips/{localMonthId}")).StatusCode == HttpStatusCode.NoContent, "remove local month-only fixture before tracker creation");
            var monthEntry = new TrackerEntry { Id = Guid.NewGuid(), UserId = id, RaceId = monthOnly.Id, Status = "entered", CreatedAt = now, UpdatedAt = now };
            db.TrackerEntries.Add(monthEntry);
            await db.SaveChangesAsync();
            Check((await client.PostAsJsonAsync("/api/trips", new { trackerEntryId = monthEntry.Id, isLocal = true, arriveDate = "2028-04-30", departDate = "2028-05-01" })).StatusCode == HttpStatusCode.BadRequest,
                "local month-only tracker rejects supplied dates");
            var localMonthTracked = await client.PostAsJsonAsync("/api/trips", new { trackerEntryId = monthEntry.Id, isLocal = true });
            var localMonthTrackedTrip = await localMonthTracked.Content.ReadFromJsonAsync<JsonElement>();
            Check(localMonthTracked.StatusCode == HttpStatusCode.Created && localMonthTrackedTrip.GetProperty("isLocal").GetBoolean() &&
                localMonthTrackedTrip.GetProperty("arriveDate").ValueKind == JsonValueKind.Null &&
                localMonthTrackedTrip.GetProperty("departDate").ValueKind == JsonValueKind.Null, "local month-only tracker dateless creation");
            var undatedLocalId = Guid.NewGuid();
            db.Trips.Add(new Trip { Id = undatedLocalId, UserId = id, RaceId = monthOnly.Id, Status = "planning",
                Name = "Existing undated trip", RaceName = monthOnly.Name, City = monthOnly.City, IsLocal = true, CreatedAt = now });
            await db.SaveChangesAsync();
            var undatedLocalTrip = await client.GetFromJsonAsync<JsonElement>($"/api/trips/{undatedLocalId}");
            Check(undatedLocalTrip.GetProperty("isLocal").GetBoolean() &&
                undatedLocalTrip.GetProperty("arriveDate").ValueKind == JsonValueKind.Null &&
                undatedLocalTrip.GetProperty("departDate").ValueKind == JsonValueKind.Null, "existing undated local trip remains readable");
            Check((await client.PatchAsJsonAsync($"/api/trips/{undatedLocalId}", new { arriveDate = "2028-04-30" })).StatusCode == HttpStatusCode.BadRequest,
                "undated trip cannot have a partial window");
            var tripsWithUndated = await GetArray("/api/trips");
            var undatedIndex = Array.FindIndex(tripsWithUndated, t => t.GetProperty("id").GetGuid() == undatedLocalId);
            Check(undatedIndex >= 0 && tripsWithUndated.Skip(undatedIndex).All(t =>
                t.GetProperty("arriveDate").ValueKind == JsonValueKind.Null && t.GetProperty("raceStartDate").ValueKind == JsonValueKind.Null),
                "undated trip listed after dated trips");
            var undatedDashboard = await client.GetFromJsonAsync<JsonElement>("/api/dashboard");
            Check(undatedDashboard.GetProperty("upcomingTrips").EnumerateArray().Any(t => t.GetProperty("id").GetGuid() == undatedLocalId &&
                t.GetProperty("typicalMonth").GetInt32() == monthOnly.TypicalMonth), "undated trip appears on dashboard with typical month");
            var emptyTimeline = await client.GetFromJsonAsync<JsonElement>($"/api/trips/{undatedLocalId}/timeline");
            Check(emptyTimeline.GetProperty("days").GetArrayLength() == 0, "undated trip has empty timeline");
            Check((await client.PostAsJsonAsync($"/api/trips/{undatedLocalId}/itinerary-items", new { title = "Packet pickup", date = "2028-05-01" })).StatusCode == HttpStatusCode.Created, "undated trip accepts dated itinerary item");
            var populatedTimeline = await client.GetFromJsonAsync<JsonElement>($"/api/trips/{undatedLocalId}/timeline");
            Check(populatedTimeline.GetProperty("days").GetArrayLength() == 1 &&
                populatedTimeline.GetProperty("days")[0].GetProperty("date").GetString() == "2028-05-01", "undated trip timeline uses item date");
            Check((await client.PatchAsJsonAsync($"/api/trips/{undatedLocalId}", new { isLocal = false })).StatusCode == HttpStatusCode.OK, "undated trip can add travel");
            Check((await client.GetAsync($"/api/trips/{tripId}")).StatusCode == HttpStatusCode.OK, "own trip");
            Check((await client.PatchAsJsonAsync($"/api/trips/{tripId}", new { })).StatusCode == HttpStatusCode.BadRequest, "empty trip patch");
            Check((await client.PatchAsJsonAsync($"/api/trips/{tripId}", new { name = "  " })).StatusCode == HttpStatusCode.BadRequest, "blank trip name");
            Check((await client.PatchAsJsonAsync($"/api/trips/{tripId}", new { name = (string?)null })).StatusCode == HttpStatusCode.BadRequest, "null trip name");
            Check((await client.PatchAsJsonAsync($"/api/trips/{tripId}", new { arriveDate = (string?)null })).StatusCode == HttpStatusCode.BadRequest, "null trip date");
            Check((await client.PatchAsJsonAsync($"/api/trips/{tripId}", new { arriveDate = "2027-02-14" })).StatusCode == HttpStatusCode.BadRequest, "arrival merged with departure");
            Check((await client.PatchAsJsonAsync($"/api/trips/{tripId}", new { departDate = "2027-02-09" })).StatusCode == HttpStatusCode.BadRequest, "departure merged with arrival");
            Check((await client.PatchAsJsonAsync($"/api/trips/{tripId}", new { name = "Rejected", arriveDate = "2027-02-14" })).StatusCode == HttpStatusCode.BadRequest, "invalid patch atomic");
            var unchanged = await client.GetFromJsonAsync<JsonElement>($"/api/trips/{tripId}");
            Check(unchanged.GetProperty("name").GetString() == "HYROX Chicago — Chicago" &&
                unchanged.GetProperty("arriveDate").GetString() == "2027-02-10", "invalid patch not persisted");
            var renamed = await client.PatchAsJsonAsync($"/api/trips/{tripId}", new { name = "  Chicago renamed  " });
            Check(renamed.StatusCode == HttpStatusCode.OK &&
                (await renamed.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("name").GetString() == "Chicago renamed", "rename-only update");
            var updated = await client.PatchAsJsonAsync($"/api/trips/{tripId}",
                new { name = "  Chicago weekend  ", arriveDate = "2027-02-14", departDate = "2027-02-14" });
            var updatedTrip = await updated.Content.ReadFromJsonAsync<JsonElement>();
            Check(updated.StatusCode == HttpStatusCode.OK &&
                updatedTrip.EnumerateObject().Select(x => x.Name).Order().SequenceEqual(tripFields.Order()) &&
                updatedTrip.GetProperty("name").GetString() == "Chicago weekend" &&
                updatedTrip.GetProperty("arriveDate").GetString() == "2027-02-14" &&
                updatedTrip.GetProperty("departDate").GetString() == "2027-02-14" &&
                updatedTrip.GetProperty("raceName").GetString() == "HYROX Chicago", "update DTO and snapshot");
            Check((await client.PatchAsJsonAsync($"/api/trips/{tripId}", new { departDate = "2027-02-16" })).StatusCode == HttpStatusCode.OK, "partial trip update");
            var updatedGet = await client.GetFromJsonAsync<JsonElement>($"/api/trips/{tripId}");
            Check(updatedGet.GetProperty("name").GetString() == "Chicago weekend" &&
                updatedGet.GetProperty("arriveDate").GetString() == "2027-02-14" &&
                updatedGet.GetProperty("departDate").GetString() == "2027-02-16", "trip update persisted");
            var missingId = Guid.NewGuid();
            Check((await client.PatchAsJsonAsync($"/api/trips/{missingId}", new { name = "Trip" })).StatusCode == HttpStatusCode.NotFound, "missing trip update");
            Check((await client.DeleteAsync($"/api/trips/{missingId}")).StatusCode == HttpStatusCode.NotFound, "missing trip delete");
            Check((await client.PostAsync($"/api/trips/{missingId}/result-prompt/dismiss", null)).StatusCode == HttpStatusCode.NotFound, "missing trip dismissal");
            client.DefaultRequestHeaders.Remove("X-Test-User");
            client.DefaultRequestHeaders.Add("X-Test-User", otherId);
            Check((await client.GetAsync($"/api/trips/{tripId}")).StatusCode == HttpStatusCode.NotFound, "other user's trip");
            Check((await client.PostAsync($"/api/trips/{tripId}/result-prompt/dismiss", null)).StatusCode == HttpStatusCode.NotFound, "other user's trip dismissal");
            Check((await client.PatchAsJsonAsync($"/api/trips/{tripId}/result", new { result = "dnf", finishTime = (string?)null })).StatusCode == HttpStatusCode.NotFound, "other user's trip result");
            Check((await client.PatchAsJsonAsync($"/api/trips/{tripId}", new { name = "Other" })).StatusCode == HttpStatusCode.NotFound, "other user's trip update");
            Check((await client.PatchAsJsonAsync($"/api/trips/{undatedLocalId}", new { isLocal = false })).StatusCode == HttpStatusCode.NotFound, "other user's travel mode update");
            Check((await client.DeleteAsync($"/api/trips/{tripId}")).StatusCode == HttpStatusCode.NotFound, "other user's trip delete");
            Check((await GetArray("/api/trips")).Length == 0, "list isolation");
            client.DefaultRequestHeaders.Remove("X-Test-User");
            client.DefaultRequestHeaders.Add("X-Test-User", id);
            Check((await client.GetAsync($"/api/trips/{tripId}")).StatusCode == HttpStatusCode.OK, "other user did not delete trip");
            var trackedId = trackedTrip.GetProperty("id").GetGuid();
            Check((await client.DeleteAsync($"/api/trips/{trackedId}")).StatusCode == HttpStatusCode.NoContent, "delete tracked trip");
            Check((await client.GetAsync($"/api/trips/{trackedId}")).StatusCode == HttpStatusCode.NotFound, "deleted trip absent");
            Check((await GetArray("/api/trips")).All(t => t.GetProperty("id").GetGuid() != trackedId), "deleted trip absent from list");
            Check(await db.TrackerEntries.AsNoTracking().AnyAsync(e => e.Id == entered.Id && e.UserId == id && e.Status == "entered"), "tracker survives deletion");
            Check((await client.PostAsJsonAsync("/api/trips", new { trackerEntryId = entered.Id })).StatusCode == HttpStatusCode.Created, "recreate tracked trip");
            var duplicate = await client.PostAsJsonAsync("/api/trips", new { raceId = chicago.Id, isLocal = true });
            Check(duplicate.StatusCode == HttpStatusCode.Conflict &&
                (await duplicate.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("existingTripId").GetGuid() == tripId,
                "same dated catalog race returns existing trip");
            var manualDuplicate = await client.PostAsJsonAsync("/api/trips",
                new { manualRace = new { name = "  LOCAL RACE  ", city = "Elsewhere", raceDate = "2028-05-01" } });
            Check(manualDuplicate.StatusCode == HttpStatusCode.Conflict &&
                (await manualDuplicate.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("existingTripId").GetGuid() == manualTrip.GetProperty("id").GetGuid(),
                "manual duplicate uses trimmed case-insensitive race name");
            Check((await client.PostAsJsonAsync("/api/trips",
                new { manualRace = new { name = "Local race", city = "Seattle", raceDate = "2029-05-01" } })).StatusCode == HttpStatusCode.Created,
                "different dated edition allowed");
            var pastDate = DateOnly.FromDateTime(DateTime.UtcNow).AddYears(-1).ToString("yyyy-MM-dd");
            var pastRequest = new { manualRace = new { name = "Past race", city = "Seattle", raceDate = pastDate } };
            Check((await client.PostAsJsonAsync("/api/trips", pastRequest)).StatusCode == HttpStatusCode.Created &&
                (await client.PostAsJsonAsync("/api/trips", pastRequest)).StatusCode == HttpStatusCode.Created &&
                (await client.PostAsJsonAsync("/api/trips",
                    new { manualRace = new { name = "Past race", city = "Seattle", raceDate = "2029-05-01" } })).StatusCode == HttpStatusCode.Created,
                "past trips neither block nor are blocked");
            Check((await client.DeleteAsync($"/api/trips/{undatedLocalId}")).StatusCode == HttpStatusCode.NoContent,
                "remove additional undated fixture before conflict check");
            var monthConflict = await client.PostAsJsonAsync("/api/trips", new { raceId = monthOnly.Id, isLocal = true });
            Check(monthConflict.StatusCode == HttpStatusCode.Conflict &&
                (await monthConflict.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("existingTripId").GetGuid() == localMonthTrackedTrip.GetProperty("id").GetGuid(),
                "dateless tracker trip blocks dateless direct creation");
            var competing = await Task.WhenAll(
                client.PostAsJsonAsync("/api/trips", new { manualRace = new { name = "Concurrent race", city = "Seattle", raceDate = "2029-06-01" } }),
                client.PostAsJsonAsync("/api/trips", new { manualRace = new { name = "Concurrent race", city = "Seattle", raceDate = "2029-06-01" } }));
            Check(competing.Count(r => r.StatusCode == HttpStatusCode.Created) == 1 &&
                competing.Count(r => r.StatusCode == HttpStatusCode.Conflict) == 1, "concurrent duplicate direct creation");
            var separateRace = await db.RaceEvents.FirstAsync(r => r.EntryType == "open" && r.NextDate == null && r.Id != monthOnly.Id);
            db.Trips.Add(new Trip { Id = Guid.NewGuid(), UserId = id, RaceId = separateRace.Id, Status = "planning",
                Name = "Dated edition", RaceName = separateRace.Name, City = separateRace.City,
                RaceStartDate = new DateOnly(2029, 1, 1), CreatedAt = now });
            await db.SaveChangesAsync();
            Check((await client.PostAsJsonAsync("/api/trips", new { raceId = separateRace.Id, isLocal = true })).StatusCode == HttpStatusCode.Created,
                "dated edition does not block dateless edition");
            var separateTracked = new TrackerEntry { Id = Guid.NewGuid(), UserId = id, RaceId = separateRace.Id,
                Status = "entered", CreatedAt = now, UpdatedAt = now };
            db.TrackerEntries.Add(separateTracked);
            await db.SaveChangesAsync();
            var trackerConflict = await client.PostAsJsonAsync("/api/trips", new { trackerEntryId = separateTracked.Id, isLocal = true });
            Check(trackerConflict.StatusCode == HttpStatusCode.Conflict &&
                (await trackerConflict.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("existingTripId").ValueKind == JsonValueKind.String,
                "direct trip blocks tracker creation");
            db.Trips.Add(new Trip { Id = Guid.NewGuid(), UserId = id, Status = "archived", Name = "Archived",
                RaceName = "Archived test", City = "Seattle", RaceStartDate = new DateOnly(2029, 7, 1), CreatedAt = now });
            db.Trips.Add(new Trip { Id = Guid.NewGuid(), UserId = id, Status = "planning", Name = "Dateless manual",
                RaceName = "Mixed edition", City = "Seattle", CreatedAt = now });
            await db.SaveChangesAsync();
            Check((await client.PostAsJsonAsync("/api/trips", new { manualRace = new { name = "Archived test", city = "Seattle", raceDate = "2029-07-01" } })).StatusCode == HttpStatusCode.Created,
                "archived trip does not block creation");
            Check((await client.PostAsJsonAsync("/api/trips", new { manualRace = new { name = "Mixed edition", city = "Seattle", raceDate = "2029-07-01" } })).StatusCode == HttpStatusCode.Created,
                "dateless edition does not block dated edition");
            client.DefaultRequestHeaders.Remove("X-Test-User");
            client.DefaultRequestHeaders.Add("X-Test-User", otherId);
            Check((await client.PostAsJsonAsync("/api/trips", new { raceId = chicago.Id })).StatusCode == HttpStatusCode.Created,
                "another user's trip does not block creation");
            client.DefaultRequestHeaders.Remove("X-Test-User");
            client.DefaultRequestHeaders.Add("X-Test-User", id);
            Console.WriteLine("Passed: trip auth, Chicago and Great North Swim defaults, London tracker defaults, custom dates, row, ballot, unknown race, tracker statuses/ownership/duplicate, manual, month-only, ordering, validation, GET isolation.");
        }
        finally
        {
            client.DefaultRequestHeaders.Remove("X-Test-User");
            db.ChangeTracker.Clear();
            db.Trips.RemoveRange(await db.Trips.Where(t => t.UserId == id || t.UserId == otherId).ToListAsync());
            await db.SaveChangesAsync();
            db.TrackerEntries.RemoveRange(await db.TrackerEntries.Where(t => t.UserId == id || t.UserId == otherId).ToListAsync());
            db.Users.RemoveRange(await db.Users.Where(u => u.Id == id || u.Id == otherId).ToListAsync());
            await db.SaveChangesAsync();
        }
    }

    async Task TestDashboard()
    {
        client.DefaultRequestHeaders.Remove("X-Test-Auth");
        try
        {
            Check((await client.GetAsync("/api/dashboard")).StatusCode == HttpStatusCode.Unauthorized, "dashboard authorization");
        }
        finally
        {
            client.DefaultRequestHeaders.Add("X-Test-Auth", "yes");
        }

        await using var scope = app.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var owner = Guid.NewGuid().ToString();
        var other = Guid.NewGuid().ToString();
        db.Users.AddRange(
            new ApplicationUser { Id = owner, Email = $"{owner}@example.invalid", UserName = owner },
            new ApplicationUser { Id = other, Email = $"{other}@example.invalid", UserName = other });
        await db.SaveChangesAsync();
        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        var now = DateTimeOffset.UtcNow;
        Trip NewTrip(string userId, string name, DateOnly? raceDate, DateOnly arrival, string status = "planning") =>
            new() { Id = Guid.NewGuid(), UserId = userId, Status = status, Name = name, RaceName = name,
                City = "Test city", RaceStartDate = raceDate, ArriveDate = arrival, DepartDate = arrival.AddDays(1), CreatedAt = now };
        Lodging NewLodging(Trip trip, string name, DateOnly date) =>
            new() { Id = Guid.NewGuid(), TripId = trip.Id, Name = name, CheckIn = trip.ArriveDate!.Value,
                CheckOut = trip.DepartDate!.Value, FreeCancellationUntil = date };
        client.DefaultRequestHeaders.Add("X-Test-User", owner);
        try
        {
            var empty = await client.GetFromJsonAsync<JsonElement>("/api/dashboard");
            Check(empty.EnumerateObject().Select(x => x.Name).Order().SequenceEqual(
                new[] { "nextTrip", "upcomingTrips", "comingUp", "tracker" }.Order()), "dashboard response shape");
            Check(empty.GetProperty("nextTrip").ValueKind == JsonValueKind.Null &&
                empty.GetProperty("upcomingTrips").GetArrayLength() == 0 &&
                empty.GetProperty("comingUp").GetArrayLength() == 0 &&
                empty.GetProperty("tracker").ValueKind == JsonValueKind.Null, "empty dashboard");

            var past = NewTrip(owner, "Past", today.AddDays(-1), today.AddDays(-2));
            db.Trips.Add(past);
            await db.SaveChangesAsync();
            var pastOnly = await client.GetFromJsonAsync<JsonElement>("/api/dashboard");
            Check(pastOnly.GetProperty("nextTrip").ValueKind == JsonValueKind.Null &&
                pastOnly.GetProperty("upcomingTrips").GetArrayLength() == 0, "past trips do not populate dashboard");

            var later = NewTrip(owner, "Later race", today.AddDays(20), today.AddDays(19));
            later.CreatedAt = now.AddMinutes(-1);
            var earlier = NewTrip(owner, "Earlier race", today.AddDays(5), today.AddDays(4), "ballot-pending");
            var monthOnly = NewTrip(owner, "Month only", null, today.AddDays(10));
            var cancelled = NewTrip(owner, "Inactive", today.AddDays(1), today, "cancelled");
            var otherTrip = NewTrip(other, "Other user's race", today, today);
            db.Trips.AddRange(later, earlier, monthOnly, cancelled, otherTrip);
            await db.SaveChangesAsync();
            var racesWithoutDeadlines = await client.GetFromJsonAsync<JsonElement>("/api/dashboard");
            Check(racesWithoutDeadlines.GetProperty("comingUp").GetArrayLength() == 0,
                "race dates alone do not create dashboard deadlines");
            db.Lodgings.AddRange(
                NewLodging(earlier, "Hotel", today.AddDays(2)),
                NewLodging(later, "Later hotel", today.AddDays(7)),
                NewLodging(earlier, "Expired hotel", today.AddDays(-1)),
                NewLodging(past, "Past trip hotel", today),
                NewLodging(cancelled, "Inactive hotel", today),
                NewLodging(otherTrip, "Other hotel", today));
            await db.SaveChangesAsync();

            var dashboard = await client.GetFromJsonAsync<JsonElement>("/api/dashboard");
            var nextTrip = dashboard.GetProperty("nextTrip");
            Check(nextTrip.GetProperty("id").GetGuid() == earlier.Id &&
                nextTrip.GetProperty("status").GetString() == "ballot-pending", "earlier race wins despite later creation and preserves pending status");
            var directTrip = await client.GetFromJsonAsync<JsonElement>($"/api/trips/{earlier.Id}");
            Check(nextTrip.ToString() == directTrip.ToString(), "next trip uses existing trip DTO");
            var upcoming = dashboard.GetProperty("upcomingTrips").EnumerateArray().ToArray();
            Check(upcoming.Select(t => t.GetProperty("id").GetGuid()).SequenceEqual(new[] { monthOnly.Id, later.Id }),
                "remaining upcoming trips ordered by race or arrival and owner scoped");
            var deadlines = dashboard.GetProperty("comingUp").EnumerateArray().ToArray();
            Check(deadlines.Length == 2 && deadlines.Select(d => d.GetProperty("date").GetString()).SequenceEqual(
                new[] { today.AddDays(2).ToString("yyyy-MM-dd"), today.AddDays(7).ToString("yyyy-MM-dd") }),
                "cancellation deadlines sorted and filtered without race dates");
            Check(deadlines[0].GetProperty("kind").GetString() == "cancellation" &&
                deadlines[0].GetProperty("label").GetString() == "Hotel — free cancellation ends" &&
                deadlines[0].GetProperty("tripId").GetGuid() == earlier.Id &&
                deadlines[1].GetProperty("kind").GetString() == "cancellation" &&
                deadlines[1].GetProperty("label").GetString() == "Later hotel — free cancellation ends" &&
                deadlines[1].GetProperty("tripId").GetGuid() == later.Id, "deadline kinds labels and trip IDs");
            Check(deadlines.All(d => d.GetProperty("tripId").GetGuid() != monthOnly.Id &&
                d.EnumerateObject().Select(x => x.Name).Order().SequenceEqual(new[] { "date", "kind", "label", "tripId" }.Order())),
                "month-only race has no race day and deadlines have exact shape");

            db.Lodgings.AddRange(Enumerable.Range(0, 5).Select(i => NewLodging(earlier, $"Extra {i}", today.AddDays(i))));
            await db.SaveChangesAsync();
            var capped = (await client.GetFromJsonAsync<JsonElement>("/api/dashboard")).GetProperty("comingUp").EnumerateArray().ToArray();
            Check(capped.Length == 5 && capped[0].GetProperty("date").GetString() == today.ToString("yyyy-MM-dd") &&
                capped.Select(d => d.GetProperty("date").GetString()).SequenceEqual(capped.Select(d => d.GetProperty("date").GetString()).Order(StringComparer.Ordinal)),
                "deadline cap includes today and earliest five");

            var legacyRace = await db.RaceEvents.Where(r => r.NextDate != null).OrderBy(r => r.NextDate).FirstAsync();
            var otherRace = await db.RaceEvents.FirstAsync(r => r.Id != legacyRace.Id);
            var legacy = new TrackerEntry { Id = Guid.NewGuid(), UserId = owner, RaceId = legacyRace.Id,
                Status = "entered", CreatedAt = now, UpdatedAt = now };
            db.TrackerEntries.AddRange(legacy,
                new TrackerEntry { Id = Guid.NewGuid(), UserId = owner, RaceId = otherRace.Id, Status = "watching",
                    RaceName = "Snapshot later", RaceStartDate = new DateOnly(9998, 1, 1), CreatedAt = now, UpdatedAt = now },
                new TrackerEntry { Id = Guid.NewGuid(), UserId = other, RaceId = legacyRace.Id, Status = "watching", CreatedAt = now, UpdatedAt = now });
            await db.SaveChangesAsync();
            var tracker = (await client.GetFromJsonAsync<JsonElement>("/api/dashboard")).GetProperty("tracker");
            var list = await GetArray("/api/tracker-entries");
            Check(legacy.RaceStartDate is null && tracker.GetProperty("count").GetInt32() == 2 &&
                tracker.GetProperty("nextEntryName").GetString() == legacyRace.Name &&
                tracker.GetProperty("nextEntryStatus").GetString() == "entered", "tracker summary coalesces legacy catalog date and scopes count");
            Check(tracker.GetProperty("nextEntryName").GetString() == list[0].GetProperty("raceName").GetString() &&
                tracker.GetProperty("nextEntryStatus").GetString() == list[0].GetProperty("status").GetString(),
                "dashboard tracker agrees with tracker list ordering");
        }
        finally
        {
            client.DefaultRequestHeaders.Remove("X-Test-User");
            db.ChangeTracker.Clear();
            db.Trips.RemoveRange(await db.Trips.Where(t => t.UserId == owner || t.UserId == other).ToListAsync());
            await db.SaveChangesAsync();
            db.TrackerEntries.RemoveRange(await db.TrackerEntries.Where(e => e.UserId == owner || e.UserId == other).ToListAsync());
            db.Users.RemoveRange(await db.Users.Where(u => u.Id == owner || u.Id == other).ToListAsync());
            await db.SaveChangesAsync();
        }
    }

    async Task TestTracker()
    {
        await using var scope = app.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var owner = Guid.NewGuid().ToString();
        var other = Guid.NewGuid().ToString();
        db.Users.AddRange(
            new ApplicationUser { Id = owner, Email = $"{owner}@example.invalid", UserName = owner },
            new ApplicationUser { Id = other, Email = $"{other}@example.invalid", UserName = other });
        await db.SaveChangesAsync();

        void SetUser(string userId)
        {
            client.DefaultRequestHeaders.Remove("X-Test-User");
            client.DefaultRequestHeaders.Add("X-Test-User", userId);
        }

        async Task<JsonElement> CreateEntry(string raceId)
        {
            var response = await client.PostAsJsonAsync("/api/tracker-entries", new { raceId });
            Check(response.StatusCode == HttpStatusCode.Created, $"create tracker entry for {raceId}");
            return await response.Content.ReadFromJsonAsync<JsonElement>();
        }

        async Task<JsonElement> SetStatus(Guid entryId, string status)
        {
            var response = await client.PatchAsJsonAsync($"/api/tracker-entries/{entryId}", new { status });
            Check(response.StatusCode == HttpStatusCode.OK, $"set tracker status {status}");
            return await response.Content.ReadFromJsonAsync<JsonElement>();
        }

        try
        {
            SetUser(owner);
            Check((await GetArray("/api/tracker-entries")).Length == 0, "tracker initially empty");
            Check((await client.PostAsJsonAsync("/api/tracker-entries", new { raceId = "unknown-race" })).StatusCode == HttpStatusCode.BadRequest, "unknown tracker race");
            var ballotRace = all.Single(r => r.GetProperty("id").GetString() == "run-london-marathon");
            var ballot = await CreateEntry("run-london-marathon");
            var ballotId = ballot.GetProperty("id").GetGuid();
            string[] trackerFields = ["id", "raceId", "status", "raceName", "discipline", "city", "country",
                "entryType", "raceStartDate", "raceEndDate", "typicalMonth", "entryOpensAt", "entryClosesAt",
                "resultsDate", "officialUrl", "linkedTripId", "linkedTripStatus", "creationOrder"];
            Check(ballot.EnumerateObject().Select(x => x.Name).Order().SequenceEqual(trackerFields.Order()), "tracker DTO shape");
            Check(ballot.GetProperty("raceId").GetString() == "run-london-marathon" &&
                ballot.GetProperty("status").GetString() == "watching" &&
                ballot.GetProperty("linkedTripId").ValueKind == JsonValueKind.Null &&
                ballot.GetProperty("linkedTripStatus").ValueKind == JsonValueKind.Null &&
                ballot.GetProperty("creationOrder").GetInt64() > 0, "new tracker defaults");
            var snapshotFields = new (string entry, string race)[]
            {
                ("raceName", "name"), ("discipline", "discipline"), ("city", "city"), ("country", "country"),
                ("entryType", "entryType"), ("raceStartDate", "nextDate"), ("raceEndDate", "nextEndDate"),
                ("typicalMonth", "typicalMonth")
            };
            Check(snapshotFields.All(pair => ballot.GetProperty(pair.entry).ToString() == ballotRace.GetProperty(pair.race).ToString()),
                "tracker snapshots match catalog");
            string[] liveFields = ["entryOpensAt", "entryClosesAt", "resultsDate"];
            Check(liveFields.All(field => ballot.GetProperty(field).ToString() == ballotRace.GetProperty(field).ToString()),
                "created tracker entry carries catalog entry dates");
            db.ChangeTracker.Clear();
            var stored = await db.TrackerEntries.SingleAsync(e => e.Id == ballotId);
            Check(stored.UserId == owner && stored.RaceId == "run-london-marathon" && stored.Status == "watching", "tracker owner and status persisted");
            Check(stored.RaceName == ballotRace.GetProperty("name").GetString() &&
                stored.Discipline == ballotRace.GetProperty("discipline").GetString() &&
                stored.City == ballotRace.GetProperty("city").GetString() &&
                stored.Country == ballotRace.GetProperty("country").GetString() &&
                stored.EntryType == ballotRace.GetProperty("entryType").GetString() &&
                stored.RaceStartDate == DateOnly.Parse(ballotRace.GetProperty("nextDate").GetString()!) &&
                stored.RaceEndDate == DateOnly.Parse(ballotRace.GetProperty("nextEndDate").GetString()!) &&
                stored.TypicalMonth == ballotRace.GetProperty("typicalMonth").GetInt32(), "tracker snapshots persisted");
            stored.RaceName = "Saved race snapshot";
            await db.SaveChangesAsync();
            Check((await GetArray("/api/tracker-entries")).Single(e => e.GetProperty("id").GetGuid() == ballotId)
                .GetProperty("raceName").GetString() == "Saved race snapshot", "stored snapshot takes precedence over catalog");
            Check((await client.PostAsJsonAsync("/api/tracker-entries", new { raceId = "run-london-marathon" })).StatusCode == HttpStatusCode.Conflict, "duplicate tracker race");
            var open = await CreateEntry("hyrox-chicago");
            Check(open.GetProperty("entryType").GetString() == "open", "open race can be tracked");
            Check(liveFields.All(field => open.GetProperty(field).ValueKind == JsonValueKind.Null),
                "tracker entry without catalog dates returns nulls");
            var liveRace = new RaceEvent
            {
                Id = $"tracker-window-test-{Guid.NewGuid():N}", Name = "Tracker window test", Discipline = "run",
                City = "Test", Country = "Test", DistanceLabel = "Test", EntryType = "ballot",
                TypicalMonth = 1, Source = "test", LastVerified = new DateOnly(2026, 12, 3)
            };
            db.RaceEvents.Add(liveRace);
            await db.SaveChangesAsync();
            try
            {
                var liveEntry = await CreateEntry(liveRace.Id);
                var liveId = liveEntry.GetProperty("id").GetGuid();
                Check(liveEntry.GetProperty("officialUrl").ValueKind == JsonValueKind.Null, "tracker without official URL stays null");
                liveRace.EntryOpensAt = DateTimeOffset.Parse("2026-10-08T00:00:00+00:00");
                liveRace.EntryClosesAt = DateTimeOffset.Parse("2026-10-29T00:00:00+00:00");
                liveRace.ResultsDate = new DateOnly(2026, 12, 8);
                liveRace.OfficialUrl = "https://example.invalid/race";
                await db.SaveChangesAsync();
                var liveList = (await GetArray("/api/tracker-entries")).Single(e => e.GetProperty("id").GetGuid() == liveId);
                Check(liveList.GetProperty("entryOpensAt").GetString()![..10] == "2026-10-08" &&
                    liveList.GetProperty("entryClosesAt").GetString()![..10] == "2026-10-29" &&
                    liveList.GetProperty("resultsDate").GetString() == "2026-12-08", "tracker list reads updated catalog dates");
                var livePatch = await SetStatus(liveId, "entered");
                Check(liveList.GetProperty("officialUrl").GetString() == liveRace.OfficialUrl &&
                    livePatch.GetProperty("officialUrl").GetString() == liveRace.OfficialUrl,
                    "tracker list and update read current official URL");
                Check(liveFields.All(field => livePatch.GetProperty(field).ToString() == liveList.GetProperty(field).ToString()),
                    "tracker update reads catalog dates");
                Check((await client.DeleteAsync($"/api/tracker-entries/{liveId}")).StatusCode == HttpStatusCode.NoContent,
                    "delete live window tracker fixture");
            }
            finally
            {
                db.ChangeTracker.Clear();
                db.TrackerEntries.RemoveRange(await db.TrackerEntries.Where(e => e.RaceId == liveRace.Id).ToListAsync());
                await db.SaveChangesAsync();
                db.RaceEvents.Remove(await db.RaceEvents.SingleAsync(r => r.Id == liveRace.Id));
                await db.SaveChangesAsync();
            }
            var duplicates = await Task.WhenAll(
                client.PostAsJsonAsync("/api/tracker-entries", new { raceId = "hyrox-paris" }),
                client.PostAsJsonAsync("/api/tracker-entries", new { raceId = "hyrox-paris" }));
            Check(duplicates.Count(r => r.StatusCode == HttpStatusCode.Created) == 1 &&
                duplicates.Count(r => r.StatusCode == HttpStatusCode.Conflict) == 1, "concurrent duplicate tracker race");
            var concurrentEntry = await duplicates.Single(r => r.StatusCode == HttpStatusCode.Created).Content.ReadFromJsonAsync<JsonElement>();
            Check((await client.DeleteAsync($"/api/tracker-entries/{concurrentEntry.GetProperty("id").GetGuid()}")).StatusCode == HttpStatusCode.NoContent,
                "delete concurrent tracker fixture");
            foreach (var invalid in new[] { "", "Entered", "invalid" })
                Check((await client.PatchAsJsonAsync($"/api/tracker-entries/{ballotId}", new { status = invalid })).StatusCode == HttpStatusCode.BadRequest, "invalid tracker status");
            Check((await client.PatchAsJsonAsync($"/api/tracker-entries/{ballotId}", new { status = (string?)null })).StatusCode == HttpStatusCode.BadRequest, "null tracker status");
            Check((await client.PatchAsJsonAsync($"/api/tracker-entries/{Guid.NewGuid()}", new { status = "entered" })).StatusCode == HttpStatusCode.NotFound, "missing tracker update");
            Check((await client.DeleteAsync($"/api/tracker-entries/{Guid.NewGuid()}")).StatusCode == HttpStatusCode.NotFound, "missing tracker delete");

            SetUser(other);
            var otherEntry = await CreateEntry("run-london-marathon");
            var otherEntryId = otherEntry.GetProperty("id").GetGuid();
            Check((await GetArray("/api/tracker-entries")).Select(e => e.GetProperty("id").GetGuid()).SequenceEqual(new[] { otherEntryId }), "other user's list isolated");
            Check((await client.PatchAsJsonAsync($"/api/tracker-entries/{ballotId}", new { status = "entered" })).StatusCode == HttpStatusCode.NotFound, "other user's tracker update");
            Check((await client.DeleteAsync($"/api/tracker-entries/{ballotId}")).StatusCode == HttpStatusCode.NotFound, "other user's tracker delete");
            SetUser(owner);
            Check((await GetArray("/api/tracker-entries")).All(e => e.GetProperty("id").GetGuid() != otherEntryId), "owner list excludes other user's entry");
            Check((await client.PatchAsJsonAsync($"/api/tracker-entries/{otherEntryId}", new { status = "entered" })).StatusCode == HttpStatusCode.NotFound &&
                (await client.DeleteAsync($"/api/tracker-entries/{otherEntryId}")).StatusCode == HttpStatusCode.NotFound, "owner cannot modify other user's entry");

            var legacyRace = all.Single(r => r.GetProperty("id").GetString() == "hyrox-paris");
            var now = DateTimeOffset.UtcNow;
            var legacy = new TrackerEntry { Id = Guid.NewGuid(), UserId = other, RaceId = "hyrox-paris",
                Status = "watching", CreatedAt = now, UpdatedAt = now };
            db.TrackerEntries.Add(legacy);
            await db.SaveChangesAsync();
            SetUser(other);
            var legacyResponse = (await GetArray("/api/tracker-entries")).Single(e => e.GetProperty("id").GetGuid() == legacy.Id);
            Check(snapshotFields.All(pair => legacyResponse.GetProperty(pair.entry).ToString() == legacyRace.GetProperty(pair.race).ToString()),
                "legacy null snapshots fall back to catalog");
            SetUser(owner);

            var entered = await SetStatus(ballotId, "entered");
            Check(entered.GetProperty("status").GetString() == "entered", "entered response");
            var tripResponse = await client.PostAsJsonAsync("/api/trips", new { trackerEntryId = ballotId });
            Check(tripResponse.StatusCode == HttpStatusCode.Created, "create trip from tracker");
            var trip = await tripResponse.Content.ReadFromJsonAsync<JsonElement>();
            var tripId = trip.GetProperty("id").GetGuid();
            Check(trip.GetProperty("status").GetString() == "ballot-pending" && trip.GetProperty("trackerEntryId").GetGuid() == ballotId, "entered trip pending");
            Check((await client.PostAsJsonAsync("/api/trips", new { trackerEntryId = ballotId })).StatusCode == HttpStatusCode.Conflict, "duplicate linked trip");
            var gotIn = await SetStatus(ballotId, "got-in");
            Check(gotIn.GetProperty("status").GetString() == "got-in" &&
                gotIn.GetProperty("linkedTripId").GetGuid() == tripId &&
                gotIn.GetProperty("linkedTripStatus").GetString() == "planning", "got-in response links planning trip");
            Check((await client.GetFromJsonAsync<JsonElement>($"/api/trips/{tripId}")).GetProperty("status").GetString() == "planning", "got-in persists trip status");
            var listedLinked = (await GetArray("/api/tracker-entries")).Single(e => e.GetProperty("id").GetGuid() == ballotId);
            Check(listedLinked.GetProperty("linkedTripId").GetGuid() == tripId &&
                listedLinked.GetProperty("linkedTripStatus").GetString() == "planning", "list includes linked trip");
            var watching = await SetStatus(ballotId, "watching");
            Check(watching.GetProperty("linkedTripStatus").GetString() == "planning", "other transitions do not reverse planning");

            var secondRace = all.First(r => r.GetProperty("entryType").GetString() == "ballot" &&
                r.GetProperty("nextDate").ValueKind != JsonValueKind.Null &&
                r.GetProperty("id").GetString() != "run-london-marathon");
            var second = await CreateEntry(secondRace.GetProperty("id").GetString()!);
            var secondId = second.GetProperty("id").GetGuid();
            await SetStatus(secondId, "entered");
            var pendingResponse = await client.PostAsJsonAsync("/api/trips", new { trackerEntryId = secondId });
            Check(pendingResponse.StatusCode == HttpStatusCode.Created, "create second ballot trip");
            var pendingTrip = await pendingResponse.Content.ReadFromJsonAsync<JsonElement>();
            var pendingId = pendingTrip.GetProperty("id").GetGuid();
            Check(pendingTrip.GetProperty("status").GetString() == "ballot-pending", "second trip pending");
            var unsuccessful = await SetStatus(secondId, "didnt-get-in");
            Check(unsuccessful.GetProperty("linkedTripId").GetGuid() == pendingId &&
                unsuccessful.GetProperty("linkedTripStatus").GetString() == "ballot-pending", "unsuccessful entry retains pending trip");
            Check((await client.GetFromJsonAsync<JsonElement>($"/api/trips/{pendingId}")).GetProperty("status").GetString() == "ballot-pending", "unsuccessful trip not deleted or changed");
            Check((await client.DeleteAsync($"/api/tracker-entries/{secondId}")).StatusCode == HttpStatusCode.NoContent, "delete linked tracker entry");
            Check((await GetArray("/api/tracker-entries")).All(e => e.GetProperty("id").GetGuid() != secondId) &&
                (await client.PatchAsJsonAsync($"/api/tracker-entries/{secondId}", new { status = "entered" })).StatusCode == HttpStatusCode.NotFound, "deleted tracker entry absent");
            var unlinked = await client.GetFromJsonAsync<JsonElement>($"/api/trips/{pendingId}");
            Check(unlinked.GetProperty("trackerEntryId").ValueKind == JsonValueKind.Null &&
                unlinked.GetProperty("status").GetString() == "planning", "pending trip survives deletion unlinked and planning");
            Check((await client.DeleteAsync($"/api/tracker-entries/{ballotId}")).StatusCode == HttpStatusCode.NoContent, "delete entry with planning trip");
            var unlinkedPlanning = await client.GetFromJsonAsync<JsonElement>($"/api/trips/{tripId}");
            Check(unlinkedPlanning.GetProperty("trackerEntryId").ValueKind == JsonValueKind.Null &&
                unlinkedPlanning.GetProperty("status").GetString() == "planning", "planning trip survives deletion");

            var months = all.Where(r => r.GetProperty("nextDate").ValueKind == JsonValueKind.Null)
                .OrderBy(r => r.GetProperty("name").GetString(), StringComparer.Ordinal).Take(2).ToArray();
            Check(months.Length == 2, "month-only catalog fixtures");
            await CreateEntry(months[1].GetProperty("id").GetString()!);
            await CreateEntry(months[0].GetProperty("id").GetString()!);
            var dated = all.First(r => r.GetProperty("nextDate").ValueKind != JsonValueKind.Null &&
                r.GetProperty("id").GetString() != "hyrox-chicago" && r.GetProperty("id").GetString() != secondRace.GetProperty("id").GetString() &&
                r.GetProperty("id").GetString() != "run-london-marathon" && r.GetProperty("id").GetString() != "hyrox-paris");
            await CreateEntry(dated.GetProperty("id").GetString()!);
            var legacyDated = new TrackerEntry { Id = Guid.NewGuid(), UserId = owner, RaceId = "hyrox-paris",
                Status = "watching", CreatedAt = now, UpdatedAt = now };
            db.TrackerEntries.Add(legacyDated);
            await db.SaveChangesAsync();
            var list = await GetArray("/api/tracker-entries");
            var datedEntries = list.Where(e => e.GetProperty("raceStartDate").ValueKind != JsonValueKind.Null).ToArray();
            var monthEntries = list.Where(e => e.GetProperty("raceStartDate").ValueKind == JsonValueKind.Null).ToArray();
            Check(legacyDated.RaceStartDate is null &&
                datedEntries.Any(e => e.GetProperty("id").GetGuid() == legacyDated.Id &&
                    e.GetProperty("raceStartDate").GetString() == legacyRace.GetProperty("nextDate").GetString()),
                "legacy dated tracker entry uses catalog date");
            Check(Array.FindIndex(list, e => e.GetProperty("id").GetGuid() == legacyDated.Id) <
                Array.FindIndex(list, e => e.GetProperty("raceStartDate").ValueKind == JsonValueKind.Null),
                "legacy dated tracker entry precedes month-only entries");
            Check(list.Length == 5 && list.Take(datedEntries.Length).All(e => e.GetProperty("raceStartDate").ValueKind != JsonValueKind.Null),
                "dated entries precede month-only entries");
            var dates = datedEntries.Select(e => e.GetProperty("raceStartDate").GetString()).ToArray();
            Check(dates.SequenceEqual(dates.Order(StringComparer.Ordinal)), "tracker dates ascending");
            var names = monthEntries.Select(e => e.GetProperty("raceName").GetString()).ToArray();
            Check(names.SequenceEqual(names.Order(StringComparer.OrdinalIgnoreCase)), "month-only entries ordered by name");
            Check(list.All(e => e.EnumerateObject().Select(x => x.Name).Order().SequenceEqual(trackerFields.Order())), "tracker list DTO shape");
            Console.WriteLine("Passed: tracker auth, snapshots, duplicate, owner isolation, status, trip lifecycle, unlink and ordering.");
        }
        finally
        {
            client.DefaultRequestHeaders.Remove("X-Test-User");
            db.ChangeTracker.Clear();
            db.Trips.RemoveRange(await db.Trips.Where(t => t.UserId == owner || t.UserId == other).ToListAsync());
            await db.SaveChangesAsync();
            db.TrackerEntries.RemoveRange(await db.TrackerEntries.Where(e => e.UserId == owner || e.UserId == other).ToListAsync());
            db.Users.RemoveRange(await db.Users.Where(u => u.Id == owner || u.Id == other).ToListAsync());
            await db.SaveChangesAsync();
        }
    }

    async Task TestProfile()
    {
        await using var scope = app.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var id = Guid.NewGuid().ToString();
        var otherId = Guid.NewGuid().ToString();
        var user = new ApplicationUser { Id = id, Email = $"{id}@example.invalid", UserName = id };
        var other = new ApplicationUser { Id = otherId, Email = $"{otherId}@example.invalid", UserName = otherId };
        db.Users.AddRange(user, other);
        await db.SaveChangesAsync();
        try
        {
            client.DefaultRequestHeaders.Add("X-Test-User", id);
            var fresh = await client.GetFromJsonAsync<JsonElement>("/api/profile");
            Check(!fresh.GetProperty("onboardingCompleted").GetBoolean() &&
                fresh.GetProperty("displayName").ValueKind == JsonValueKind.Null &&
                fresh.GetProperty("disciplines").GetArrayLength() == 0, "fresh profile");
            var put = await client.PutAsJsonAsync("/api/profile", new { displayName = "  Athlete  ", disciplines = new[] { "run", "swim" } });
            Check(put.IsSuccessStatusCode, "save profile");
            var saved = await put.Content.ReadFromJsonAsync<JsonElement>();
            Check(saved.GetProperty("displayName").GetString() == "Athlete" &&
                saved.GetProperty("disciplines").EnumerateArray().Select(x => x.GetString()).SequenceEqual(new[] { "run", "swim" }),
                "saved profile values");
            Check((await client.PutAsJsonAsync("/api/profile", new { displayName = "wrong", disciplines = new[] { "open-water-swim" } })).StatusCode == HttpStatusCode.BadRequest,
                "invalid profile discipline");
            var complete = await client.PostAsync("/api/profile/complete-onboarding", null);
            Check(complete.IsSuccessStatusCode && (await complete.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("onboardingCompleted").GetBoolean(),
                "complete onboarding");
            db.ChangeTracker.Clear();
            var timestamp = (await db.Users.FindAsync(id))!.OnboardingCompletedAt;
            await client.PostAsync("/api/profile/complete-onboarding", null);
            db.ChangeTracker.Clear();
            Check((await db.Users.FindAsync(id))!.OnboardingCompletedAt == timestamp && timestamp is not null,
                "completion is idempotent");
            client.DefaultRequestHeaders.Remove("X-Test-User");
            client.DefaultRequestHeaders.Add("X-Test-User", otherId);
            var isolated = await client.GetFromJsonAsync<JsonElement>("/api/profile");
            Check(isolated.GetProperty("disciplines").GetArrayLength() == 0 && !isolated.GetProperty("onboardingCompleted").GetBoolean(), "user isolation");
            client.DefaultRequestHeaders.Remove("X-Test-User");
            client.DefaultRequestHeaders.Add("X-Test-User", id);
            Check((await client.PutAsJsonAsync("/api/profile", new { displayName = " ", disciplines = new[] { "cycling", "swim" } })).IsSuccessStatusCode, "replace profile");
            var replaced = await client.GetFromJsonAsync<JsonElement>("/api/profile");
            Check(replaced.GetProperty("displayName").ValueKind == JsonValueKind.Null &&
                replaced.GetProperty("disciplines").EnumerateArray().Select(x => x.GetString()).SequenceEqual(new[] { "cycling", "swim" }),
                "replacement and blank name");
            Console.WriteLine("Passed: profile authorization, save, validation, completion, idempotence, isolation, replacement.");
        }
        finally
        {
            client.DefaultRequestHeaders.Remove("X-Test-User");
            db.ChangeTracker.Clear();
            db.Users.RemoveRange(await db.Users.Where(u => u.Id == id || u.Id == otherId).ToListAsync());
            await db.SaveChangesAsync();
        }
    }

    async Task TestProfileDeletion()
    {
        await using var scope = app.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var ownerId = Guid.NewGuid().ToString();
        var otherId = Guid.NewGuid().ToString();
        var ownerEmail = $"{ownerId}@example.invalid";
        const string password = "ProfileDelete123!";
        var owner = new ApplicationUser
        {
            Id = ownerId, Email = ownerEmail, UserName = ownerEmail, EmailConfirmed = true
        };
        var other = new ApplicationUser
        {
            Id = otherId, Email = $"{otherId}@example.invalid", UserName = otherId, EmailConfirmed = true
        };
        var ownerCreate = await userManager.CreateAsync(owner, password);
        var otherCreate = await userManager.CreateAsync(other, password);
        Check(ownerCreate.Succeeded && otherCreate.Succeeded, "deletion fixture users created");

        var raceId = "run-london-marathon";
        var now = DateTimeOffset.UtcNow;
        var ownerTracker = new TrackerEntry
        {
            Id = Guid.NewGuid(), UserId = ownerId, RaceId = raceId, Status = "entered",
            CreatedAt = now, UpdatedAt = now
        };
        var otherTracker = new TrackerEntry
        {
            Id = Guid.NewGuid(), UserId = otherId, RaceId = raceId, Status = "entered",
            CreatedAt = now, UpdatedAt = now
        };
        var ownerTrip = new Trip
        {
            Id = Guid.NewGuid(), UserId = ownerId, TrackerEntryId = ownerTracker.Id,
            Status = "planned", Name = "Owner trip", RaceName = "London Marathon", City = "London",
            ArriveDate = new DateOnly(2027, 4, 22), DepartDate = new DateOnly(2027, 4, 27), CreatedAt = now
        };
        var otherTrip = new Trip
        {
            Id = Guid.NewGuid(), UserId = otherId, TrackerEntryId = otherTracker.Id,
            Status = "planned", Name = "Other trip", RaceName = "London Marathon", City = "London",
            ArriveDate = new DateOnly(2027, 4, 22), DepartDate = new DateOnly(2027, 4, 27), CreatedAt = now
        };
        db.TrackerEntries.AddRange(ownerTracker, otherTracker);
        db.Trips.AddRange(ownerTrip, otherTrip);
        db.UserDisciplines.AddRange(
            new UserDiscipline { UserId = ownerId, Discipline = "run" },
            new UserDiscipline { UserId = otherId, Discipline = "triathlon" });
        db.TravelSegments.AddRange(
            new TravelSegment { Id = Guid.NewGuid(), TripId = ownerTrip.Id, Type = "flight", FromLocation = "SFO", ToLocation = "LHR" },
            new TravelSegment { Id = Guid.NewGuid(), TripId = otherTrip.Id, Type = "flight", FromLocation = "JFK", ToLocation = "LHR" });
        db.Lodgings.AddRange(
            new Lodging { Id = Guid.NewGuid(), TripId = ownerTrip.Id, Name = "Owner hotel", CheckIn = new DateOnly(2027, 4, 22), CheckOut = new DateOnly(2027, 4, 27) },
            new Lodging { Id = Guid.NewGuid(), TripId = otherTrip.Id, Name = "Other hotel", CheckIn = new DateOnly(2027, 4, 22), CheckOut = new DateOnly(2027, 4, 27) });
        db.CrewMembers.AddRange(
            new CrewMember { Id = Guid.NewGuid(), TripId = ownerTrip.Id, Name = "Owner crew" },
            new CrewMember { Id = Guid.NewGuid(), TripId = otherTrip.Id, Name = "Other crew" });
        db.ItineraryItems.AddRange(
            new ItineraryItem { Id = Guid.NewGuid(), TripId = ownerTrip.Id, Title = "Owner event", Date = new DateOnly(2027, 4, 24) },
            new ItineraryItem { Id = Guid.NewGuid(), TripId = otherTrip.Id, Title = "Other event", Date = new DateOnly(2027, 4, 24) });
        db.GearItems.AddRange(
            new GearItem { Id = Guid.NewGuid(), TripId = ownerTrip.Id, Name = "Owner shoes", Category = "Run" },
            new GearItem { Id = Guid.NewGuid(), TripId = otherTrip.Id, Name = "Other shoes", Category = "Run" });
        await db.SaveChangesAsync();

        try
        {
            client.DefaultRequestHeaders.Remove("X-Test-Auth");
            Check((await client.DeleteAsync("/api/profile")).StatusCode == HttpStatusCode.Unauthorized, "profile deletion authorization");
            client.DefaultRequestHeaders.Add("X-Test-Auth", "yes");
            client.DefaultRequestHeaders.Add("X-Test-User", ownerId);
            Check((await client.DeleteAsync("/api/profile")).StatusCode == HttpStatusCode.NoContent, "profile deletion returns 204");
            Check((await client.GetAsync("/api/profile")).StatusCode == HttpStatusCode.Unauthorized, "deleted profile token rejected");

            var deletedLogin = await client.PostAsJsonAsync("/api/auth/login?useCookies=false",
                new { email = ownerEmail, password });
            Check(deletedLogin.StatusCode == HttpStatusCode.Unauthorized, "deleted account sign-in rejected");

            db.ChangeTracker.Clear();
            Check(!await db.Trips.AnyAsync(trip => trip.UserId == ownerId), "deleted account trips removed");
            Check(!await db.TrackerEntries.AnyAsync(entry => entry.UserId == ownerId), "deleted account tracker entries removed");
            Check(!await db.UserDisciplines.AnyAsync(discipline => discipline.UserId == ownerId), "deleted account disciplines removed");
            Check(!await db.TravelSegments.AnyAsync(item => item.TripId == ownerTrip.Id) &&
                !await db.Lodgings.AnyAsync(item => item.TripId == ownerTrip.Id) &&
                !await db.CrewMembers.AnyAsync(item => item.TripId == ownerTrip.Id) &&
                !await db.ItineraryItems.AnyAsync(item => item.TripId == ownerTrip.Id) &&
                !await db.GearItems.AnyAsync(item => item.TripId == ownerTrip.Id), "deleted account trip children removed");
            Check(!await db.Users.AnyAsync(user => user.Id == ownerId), "deleted identity user removed");

            var otherDataIntact = await db.Users.AnyAsync(user => user.Id == otherId) &&
                await db.Trips.AnyAsync(trip => trip.Id == otherTrip.Id && trip.UserId == otherId) &&
                await db.TrackerEntries.AnyAsync(entry => entry.Id == otherTracker.Id && entry.UserId == otherId) &&
                await db.UserDisciplines.AnyAsync(discipline => discipline.UserId == otherId && discipline.Discipline == "triathlon") &&
                await db.TravelSegments.AnyAsync(item => item.TripId == otherTrip.Id) &&
                await db.Lodgings.AnyAsync(item => item.TripId == otherTrip.Id) &&
                await db.CrewMembers.AnyAsync(item => item.TripId == otherTrip.Id) &&
                await db.ItineraryItems.AnyAsync(item => item.TripId == otherTrip.Id) &&
                await db.GearItems.AnyAsync(item => item.TripId == otherTrip.Id);
            Check(otherDataIntact, "second account data untouched");

            client.DefaultRequestHeaders.Remove("X-Test-User");
            client.DefaultRequestHeaders.Add("X-Test-User", otherId);
            Check((await client.GetAsync("/api/profile")).StatusCode == HttpStatusCode.OK, "other account profile remains accessible");
            Console.WriteLine("Passed: profile deletion authorization, transactional cleanup, identity removal, sign-in rejection and account isolation.");
        }
        finally
        {
            client.DefaultRequestHeaders.Remove("X-Test-User");
            client.DefaultRequestHeaders.Remove("X-Test-Auth");
            client.DefaultRequestHeaders.Add("X-Test-Auth", "yes");
            db.ChangeTracker.Clear();
            db.Trips.RemoveRange(await db.Trips.Where(trip => trip.UserId == ownerId || trip.UserId == otherId).ToListAsync());
            await db.SaveChangesAsync();
            db.TrackerEntries.RemoveRange(await db.TrackerEntries.Where(entry => entry.UserId == ownerId || entry.UserId == otherId).ToListAsync());
            db.UserDisciplines.RemoveRange(await db.UserDisciplines.Where(discipline => discipline.UserId == ownerId || discipline.UserId == otherId).ToListAsync());
            db.Users.RemoveRange(await db.Users.Where(user => user.Id == ownerId || user.Id == otherId).ToListAsync());
            await db.SaveChangesAsync();
        }
    }
}
finally
{
    await app.StopAsync();
}

public sealed class TestAuth(IOptionsMonitor<AuthenticationSchemeOptions> options, ILoggerFactory logger, UrlEncoder encoder)
    : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
{
    protected override Task<AuthenticateResult> HandleAuthenticateAsync()
    {
        if (Request.Headers["X-Test-Auth"] != "yes")
            return Task.FromResult(AuthenticateResult.NoResult());
        var userId = Request.Headers["X-Test-User"].FirstOrDefault() ?? "integration-test";
        var identity = new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, userId)], Scheme.Name);
        return Task.FromResult(AuthenticateResult.Success(new AuthenticationTicket(new ClaimsPrincipal(identity), Scheme.Name)));
    }
}

public sealed class MissingRaceLookupInterceptor : DbCommandInterceptor
{
    public bool Applied { get; private set; }

    public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(
        DbCommand command, CommandEventData eventData, InterceptionResult<DbDataReader> result,
        CancellationToken cancellationToken = default)
    {
        if (command.CommandText.Contains("FROM [RaceEvents] AS [r]", StringComparison.Ordinal) &&
            command.CommandText.Contains("[r].[Discipline]", StringComparison.Ordinal))
        {
            command.CommandText += " AND 1 = 0";
            Applied = true;
        }

        return base.ReaderExecutingAsync(command, eventData, result, cancellationToken);
    }
}

public sealed class FakeMapHandler(Func<HttpRequestMessage, HttpResponseMessage> response) : HttpMessageHandler
{
    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
        Task.FromResult(response(request));
}
