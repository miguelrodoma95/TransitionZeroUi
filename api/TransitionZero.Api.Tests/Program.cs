using System.Net;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text.Encodings.Web;
using System.Text.Json;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using TransitionZero.Api.Controllers;
using TransitionZero.Api.Data;
using TransitionZero.Api.Services;

var builder = WebApplication.CreateBuilder(args);
builder.Configuration.AddUserSecrets("97d4e68c-d29f-4503-ae59-9d68506b25a5");
var connection = builder.Configuration.GetConnectionString("DefaultConnection")
    ?? throw new InvalidOperationException("The tz-dev connection is required.");
await RaceCatalogImport.RunAsync(["--verify-dev-catalog"], connection);
builder.WebHost.UseUrls("http://127.0.0.1:0");
builder.Logging.ClearProviders();
builder.Services.AddDbContext<AppDbContext>(options => options.UseSqlServer(connection));
builder.Services.AddScoped<IRaceCatalogService, RaceCatalogService>();
builder.Services.AddControllers().AddApplicationPart(typeof(RacesController).Assembly);
builder.Services.AddAuthentication("test").AddScheme<AuthenticationSchemeOptions, TestAuth>("test", _ => { });
builder.Services.AddAuthorization();
await using var app = builder.Build();
app.UseAuthentication();
app.UseAuthorization();
app.MapControllers();
await app.StartAsync();
try
{
    var address = app.Services.GetRequiredService<IServer>().Features.Get<IServerAddressesFeature>()!.Addresses.Single();
    using var client = new HttpClient { BaseAddress = new Uri(address) };
    Check((await client.GetAsync("/api/races")).StatusCode == HttpStatusCode.Unauthorized, "authorization");
    Check((await client.GetAsync("/api/profile")).StatusCode == HttpStatusCode.Unauthorized, "profile authorization");
    client.DefaultRequestHeaders.Add("X-Test-Auth", "yes");
    var all = await GetArray("/api/races");
    Check(all.Length == 74, "total count");
    Check(all.Count(x => x.GetProperty("nextDate").ValueKind != JsonValueKind.Null) == 52, "dated count");
    Check(all.All(x => x.GetProperty("entryOpensAt").ValueKind == JsonValueKind.Null &&
        x.GetProperty("entryClosesAt").ValueKind == JsonValueKind.Null &&
        x.GetProperty("officialUrl").ValueKind == JsonValueKind.Null), "unset entry details");
    Check(all.Count(x => x.GetProperty("entryType").GetString() == "ballot") == 10, "ballot and lottery mapping");
    Check(all.Count(x => x.GetProperty("nextEndDate").ValueKind != JsonValueKind.Null) == 5, "end date count");
    var expectedEndDates = new Dictionary<string, string>
    {
        ["run-london-marathon"] = "2027-04-25",
        ["tri-703-world-championship-chattanooga"] = "2027-08-29",
        ["hyrox-world-championship-hong-kong"] = "2027-06-13",
        ["swim-great-north-swim"] = "2027-06-13",
        ["bike-gran-fondo-worlds"] = "2027-08-24"
    };
    Check(all.Where(x => x.GetProperty("nextEndDate").ValueKind != JsonValueKind.Null)
        .All(x => expectedEndDates.TryGetValue(x.GetProperty("id").GetString()!, out var end) &&
            x.GetProperty("nextEndDate").GetString() == end), "end date mapping");
    Check(all.Single(x => x.GetProperty("id").GetString() == "hyrox-london")
        .GetProperty("nextDate").GetString() == "2026-12-02" &&
        all.Single(x => x.GetProperty("id").GetString() == "hyrox-paris")
        .GetProperty("nextDate").GetString() == "2026-12-12", "2026 HYROX dates");
    Check((await GetArray("/api/races?discipline=run")).Length == 14, "run count");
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
    string[] fields = ["id", "name", "discipline", "series", "city", "country", "distanceLabel",
        "entryType", "nextDate", "nextEndDate", "typicalMonth", "entryOpensAt",
        "entryClosesAt", "officialUrl", "featuredRank"];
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
            await RaceCatalogImport.RunAsync(["--verify-dev-catalog"], invalid);
            throw new Exception("Invalid catalog accepted.");
        }
        catch (InvalidOperationException)
        {
        }
    }
    await TestProfile();
    Console.WriteLine("Passed: authorization, 74 total, 14 run, 10 featured, 3 London, combined filters, contract, dates, 404, 400.");

    async Task<JsonElement[]> GetArray(string uri) =>
        await client.GetFromJsonAsync<JsonElement[]>(uri) ?? throw new InvalidOperationException($"Empty response: {uri}");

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
}
finally
{
    await app.StopAsync();
}

static void Check(bool condition, string name)
{
    if (!condition) throw new InvalidOperationException($"Failed: {name}");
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
