# TransitionZero UI

TransitionZero helps athletes plan travel around race day. The UI uses React, TypeScript, Fluent UI React, and Griffel.

The commands below use PowerShell. Run them from the repository root unless a step says otherwise.

## 1. Prerequisites

| Tool | Version | Verify |
| --- | --- | --- |
| Git | No version pinned by this repository | `git --version` |
| Node.js | 20, as used by frontend CI | `node --version` |
| .NET SDK | 10.0.x, for the `net10.0` API | `dotnet --version` |
| Azure CLI | No version pinned by this repository | `az version` |

Use an Azure account authorized to read the development Key Vault secret and access the development SQL, Data Protection, and Azure Communication Services (ACS) resources. Ask a project administrator for access if needed.

## 2. Clone and repository layout

```powershell
git clone https://github.com/miguelrodoma95/transitionZeroUi.git
cd transitionZeroUi
```

This is a monorepo. The React and TypeScript UI is at the root, with source in `src/`. The .NET solution is `api/TransitionZero.sln`; the API project is `api/TransitionZero.Api/`.

## 3. Frontend

Install the locked dependencies and configure the local API URL:

```powershell
npm ci
Copy-Item .env.example .env.local
```

The example sets `VITE_API_BASE_URL=http://localhost:5216`. The auth service reads this Vite environment variable when the frontend starts or builds. If it is missing, API calls fail. `.env.local` is ignored by Git; restart Vite after changing it.

```powershell
npm run dev
```

Open http://localhost:5173. Vite may choose another port if 5173 is occupied; the API's development CORS and email-link settings expect 5173, so free that port.

To type-check and build the frontend:

```powershell
npm run build
```

The browser stores the Identity access and refresh tokens and their access-token
expiry in local storage. It refreshes near expiry or after an authenticated 401,
and prompts for sign-in if the refresh token is rejected. Identity's default
one-hour access-token and 14-day refresh-token lifetimes are unchanged.

Run the focused session tests with:

```powershell
node --test scripts\auth-session.test.mjs
```

## 4. Backend local configuration

The API reads `ConnectionStrings:DefaultConnection` from .NET configuration. The checked-in `appsettings.json` intentionally leaves it empty. Use the API project's User Secrets, not a committed file. User Secrets are stored unencrypted on your machine.

Sign in to Azure first:

```powershell
az login
```

The API uses `DefaultAzureCredential` for Data Protection and ACS: locally it can use your Azure CLI login; when hosted it can use Managed Identity. Your account also needs the appropriate permissions on those resources.

Initialize User Secrets. The project already has a `UserSecretsId`, so initialization should leave the project file unchanged:

```powershell
dotnet user-secrets init --project api\TransitionZero.Api
```

An authorized account can retrieve `SqlConnectionString-dev` from `kv-tz-dev-1223` and pipe it into User Secrets without displaying the value or passing it as a command-line argument:

```powershell
$connection = az keyvault secret show --vault-name kv-tz-dev-1223 --name SqlConnectionString-dev --query value --output tsv
if ($LASTEXITCODE -ne 0 -or [string]::IsNullOrWhiteSpace($connection)) {
    throw 'Could not retrieve the dev SQL connection string.'
}
@{ 'ConnectionStrings:DefaultConnection' = $connection } |
    ConvertTo-Json -Compress |
    dotnet user-secrets set --project api\TransitionZero.Api
if ($LASTEXITCODE -ne 0) { throw 'Could not save the connection string.' }
Remove-Variable connection
```

**Never commit the connection string or put it in `appsettings.json`.** Do not print it, include it in shell history, or share it. Environment variables such as `ConnectionStrings__DefaultConnection` override User Secrets; remove stale overrides before running locally.

### Data Protection and email settings

On a fresh machine, copy the verified working application settings from the dev Web App `api-tz-dev-1223` in the Azure Portal into the API project's User Secrets, using the exact key names below. Azure application settings may use `__` where User Secrets use `:`. The checked-in `appsettings.Development.json` leaves these settings empty. Do not commit or print the values. The deployment workflow references a shared Data Protection blob and a production-named ACS endpoint even in the dev job; do not assume separate development resources. Ask a project administrator for access and the required permissions if needed.

Replace the placeholders locally:

```powershell
@{
    'DataProtection:BlobUri' = '<development blob URL>'
    'DataProtection:KeyVaultKeyUri' = '<development Key Vault key URL>'
    'AcsEmail:Endpoint' = '<development ACS endpoint URL>'
    'AcsEmail:SenderAddress' = '<authorized ACS sender address>'
} | ConvertTo-Json -Compress | dotnet user-secrets set --project api\TransitionZero.Api
if ($LASTEXITCODE -ne 0) { throw 'Could not save the local API settings.' }
```

The two Data Protection URLs and ACS endpoint must be absolute URLs; the API does not start if they are missing or invalid. A missing sender prevents confirmation and reset email from being sent. Incorrect values or insufficient permissions can also cause Data Protection or email to fail after startup. Development settings already set `Frontend:BaseUrl` and the allowed CORS origin to `http://localhost:5173`.

The `sql-tz-1223` firewall must allow your current public IP. Ask a project administrator to check the server firewall and add a rule for your IP if needed. If your network changes, check again.

## 5. Run the API

In a separate terminal, from the API project directory:

```powershell
cd api\TransitionZero.Api
dotnet run
```

The HTTP launch profile listens at http://localhost:5216. The `https` profile also offers https://localhost:7196:

```powershell
dotnet run --launch-profile https
```

Check `GET http://localhost:5216/health`; it returns `{"status":"ok"}`. This endpoint does not test the database or email service.

## 6. Database migrations

Install the same EF tool version as API CI:

```powershell
dotnet tool install --global dotnet-ef --version 10.0.15
```

Ensure the global .NET tools directory is on your `PATH`. If `dotnet-ef` is already installed, use `dotnet tool update --global dotnet-ef --version 10.0.15` instead.

**Before every `dotnet ef database update`, verify that the resolved connection string contains exactly one `Initial Catalog`, resolving to exactly `tz-dev`; abort otherwise. NEVER run migrations against `tz-prod`.**

From the repository root, run the guard and update together in the same PowerShell session. Do not change configuration between the two commands or add a `--connection` override:

```powershell
$env:ASPNETCORE_ENVIRONMENT = 'Development'
$env:DOTNET_ENVIRONMENT = 'Development'
dotnet run --project api\TransitionZero.Api --configuration Debug --no-launch-profile -- --verify-dev-catalog
if ($LASTEXITCODE -ne 0) { throw 'Catalog verification failed; migration aborted.' }
dotnet ef database update --project api\TransitionZero.Api --startup-project api\TransitionZero.Api --configuration Debug
if ($LASTEXITCODE -ne 0) { throw 'Database migration failed.' }
```

The API guard checks the resolved connection string, including environment-variable overrides, without printing it. The deployment workflow has its own separate inline guard.

## 7. Fresh-machine smoke test

1. Start the API and check `GET /health` returns `{"status":"ok"}`.
2. Start the UI and open http://localhost:5173.
3. Register with an email address you can access, open the confirmation email, confirm the account, and sign in.
4. With the signed-in UI open, run this in the browser developer console. It sends the stored bearer token without printing it:

   ```javascript
   const token = localStorage.getItem("transitionzero.auth.access-token");
   if (!token) throw new Error("Sign in first.");
   const response = await fetch("http://localhost:5216/api/races", {
     headers: { Authorization: `Bearer ${token}` }
   });
   if (!response.ok) throw new Error(`Race request failed: ${response.status}`);
   console.log((await response.json()).length); // Expected: 88
   ```

The expected count assumes the development catalog remains populated. ACS managed-domain sending is capped at 10 emails per hour; coordinate tests so you do not exhaust the limit.

The authenticated profile is stored server-side. `GET /api/profile` returns the email, nullable display name, disciplines and onboarding status. `PUT /api/profile` replaces the display name and disciplines; allowed discipline values are `run`, `triathlon`, `hyrox`, `cycling` and `swim`. `POST /api/profile/complete-onboarding` marks onboarding complete idempotently. The user is always identified from the bearer token. Onboarding saves step 1 before the race picker; skipping step 1 also saves the entered details and completes onboarding.

## 8. Troubleshooting

- **`npm ci` fails with EPERM, or `tsc`/`vite` is missing:** an earlier install may have been interrupted or Vite may still be running. Stop the dev server, remove `node_modules`, and rerun `npm ci` from the root:

  ```powershell
  Remove-Item -Recurse -Force node_modules
  npm ci
  ```

- **SQL login error 18456 with a correct-looking password:** PowerShell expands `$` in double-quoted strings. Prefer retrieving the complete value from Key Vault as above. If you must reconstruct it, use a `SqlConnectionStringBuilder`, single-quoted non-secret values, and a password prompt; copy any other required connection options from the approved development configuration:

  ```powershell
  $builder = [System.Data.SqlClient.SqlConnectionStringBuilder]::new()
  $builder['Data Source'] = '<development SQL server address>'
  $builder['Initial Catalog'] = 'tz-dev'
  $builder['User ID'] = '<development SQL user>'
  $password = Read-Host 'SQL password' -AsSecureString
  $builder['Password'] = [System.Net.NetworkCredential]::new('', $password).Password
  $builder['Encrypt'] = $true
  @{'ConnectionStrings:DefaultConnection' = $builder.ConnectionString} |
      ConvertTo-Json -Compress |
      dotnet user-secrets set --project api\TransitionZero.Api
  if ($LASTEXITCODE -ne 0) { throw 'Could not save the connection string.' }
  Remove-Variable builder, password
  ```

  Do not type a real password into a command or print the builder's connection string.
- **Data Protection or credential errors from Visual Studio:** its environment may be stale. Run `az login`, open a fresh terminal, and run the API with `dotnet run`.
- **Confirmation email does not arrive:** check spam first for the new sender, then check the ACS managed-domain 10-emails-per-hour cap.

## Race catalog

The authenticated `GET /api/races` accepts optional `discipline`, `q` (name or city substring), and `featured=true` filters. `GET /api/races/{id}` returns one race or 404. Missing dates stay null. Each race's `distanceClasses` is a non-null, canonically ordered set; `distanceLabel` remains display-only.

The canonical seed for development and the Phase 7 production load is [race-catalog.json](scripts/race-catalog.json). It includes all 88 races, the verified major windows, and human-curated distance sets. The historical [major windows](scripts/major-entry-windows.json) and [11-race addition](scripts/verified-races-2026-12-03.json) document reconciliation; they are not separate import sources. The future item 17b refresh extractor must emit `distanceClasses` as a set; neither the importer nor the extractor should derive classes from `distanceLabel`.

The development catalog has already been populated; do not rerun the importer as part of normal setup. For an authorized one-time import into an empty `tz-dev` catalog, validate and then import the checked-in seed:

```powershell
node scripts\import-race-catalog.cjs --validate-only
node scripts\import-race-catalog.cjs
```

The importer resolves the API's Development configuration, checks the catalog and connected database, and refuses a nonempty catalog. It does not run migrations or deploy. The schema migration contains no race data.

The seven major windows were verified against official race pages on 2026-12-03; their dates are organizer-local calendar dates. An authorized development update is:

```powershell
node scripts\import-race-catalog.cjs --update-majors
```

This idempotent update requires exactly the seven approved IDs, verifies both the configured and connected database are `tz-dev`, and changes only entry windows, results dates, and `lastVerified`. It does not update production.

To add the checked-in 11-race seed to an existing development catalog without changing existing rows:

```powershell
node scripts\import-race-catalog.cjs --insert-missing
```

This mode checks both the configured and connected database are `tz-dev`, inserts only missing IDs, and reports each skipped existing ID. Never run it against production.

After applying `AddRaceDistanceClasses` using the migration guard above, synchronize only the distance sets for an existing, complete `tz-dev` catalog:

```powershell
node scripts\import-race-catalog.cjs --sync-distances
```

The sync checks the configured and connected database, requires the seed and database to contain the same 88 IDs, and updates the child rows transactionally without changing the race records.

For an authorized full catalog replacement in `tz-dev`, first inspect the removal candidates and their tracker and trip reference counts:

```powershell
node scripts\import-race-catalog.cjs --audit
node scripts\import-race-catalog.cjs --sync
```

Both operations check the configured and connected database. The sync rechecks references in a serializable transaction and aborts without changes if any removal candidate is referenced; the current schema restricts those deletions. It never deletes user data. Otherwise it upserts the full seed, removes absent races and their distance classes, and sets `source` to the official URL hostname and `lastVerified` to 2026-12-05. It rejects missing URLs and past next dates. Charlottesville and Medford deliberately have no next date because official sources conflict.

The HTTP integration checks use a test authentication scheme, not a real user login:

```powershell
dotnet run --project api\TransitionZero.Api.Tests -c Release
```

## Dashboard

Authenticated `GET /api/dashboard` returns the caller's `nextTrip` and remaining
`upcomingTrips` as trip DTOs, ordered by race start date or arrival date when
the race date is unknown; trips with neither date sort last. Planning or
ballot-pending trips on or after the current UTC date, and trips without either
date, are included. `comingUp` contains up to five future or current
lodging cancellation deadlines, and `tracker` is either null or
the count and first entry from the same ordering used by the tracker list.
The Overview computes its countdown from the browser's local date.

## Trips

Authenticated users can create trips with `POST /api/trips`, supplying exactly one of
`raceId`, `trackerEntryId`, or `manualRace` (`name`, `city`, and `raceDate`).
Catalog creation is limited to open-entry races; tracker entries must be entered
or confirmed. `GET /api/trips` lists the caller's trips and
`GET /api/trips/{id}` returns an owned trip. Race details are snapshots, not live
catalog values. Dates use `YYYY-MM-DD`.

Race start and end dates are nullable by design. A month-only catalog race has
no announced start date, so the trip's `raceStartDate` remains null. Traveling
trips require arrival and departure in that case; local trips are created with
both dates null and collect their window in the Itinerary tab when needed.
Travel dates never establish the race date.
The trip list sorts by race start date, falling back to arrival for an undated
race and placing trips with neither date last. By default trips are traveling:
for a dated race, omitted arrival defaults to one day before the start, and
omitted departure to two days after the end (or start). Passing `isLocal: true`
instead derives arrival as start minus one day and departure as the end (or
start), and rejects supplied travel dates for any local creation. Race dates
remain snapshots; catalog updates do not alter existing trips automatically.
The nullable `typicalMonth` in trip responses comes from the current catalog
race (or is null for manual races) and is shown for dateless trips.

Trip creation rejects duplicate active editions for the same user: planning
and ballot-pending trips conflict when their catalog race and race date match,
including two null race dates. Manual races instead match trimmed,
case-insensitive race names. Past trips (race date, or arrival if undated,
before today's UTC date) and inactive statuses do not block or get blocked.
The 409 response includes `existingTripId`; the existing tracker-entry 409
remains unchanged.

`PATCH /api/trips/{id}` updates any supplied `name`, `arriveDate`, and
`departDate`, or switches to traveling with `isLocal: false`. At least one
field is required, supplied values cannot be null, dates must both exist or both
be absent, and the resulting departure must be on or after arrival. Switching
mode preserves existing dates and travel data. `DELETE /api/trips/{id}`
deletes an owned trip (204), leaving its tracker entry intact so a new trip can
be created from it. Both endpoints return 404 for missing or unowned trips.

`PATCH /api/trips/{id}/result` records the owner's `result` (`finished`, `dnf`,
`dns`, or null) and optional `finishTime`. Only a finished result can have a
time, in `H:MM:SS` or `MM:SS` format; null clears both fields. My Trips splits
trips by their race start date (or arrival when unannounced), using the browser's
local date. Trips without either date stay in Upcoming. Past trips appear in
Race History, where results can be recorded.

## Race Tracker

The tracker is the source of truth for user-asserted entry status: `watching`,
`entered`, `got-in`, or `didnt-get-in`. Each user can track a race once. An
entered or confirmed entry can create a linked trip; changing a linked
ballot-pending entry to `got-in` moves the trip to planning. Changing it to
`didnt-get-in` offers a choice to remove or keep the ballot-pending trip.
Removing an entry keeps its linked trip as a regular trip.
The tracker groups entries by status: Watching, Entered, Got in, then Didn't
get in. Watching sorts by entry opening, then undated windows by race date or
next typical-month occurrence; Entered sorts by result date, then race date.
Got in sorts by race date ascending and Didn't get in by race date descending.
Unknown dates follow known dates and names break ties. The dashboard's tracker
card shows the nearest upcoming opening or result, or the first tracker row
when no upcoming event is dated.

## Travel and lodging

Each owned trip has `travel`, `lodging`, and `crew` collections at
`/api/trips/{tripId}/{collection}`. GET lists entries, POST creates one,
and PATCH or DELETE on `/{id}` updates or removes it. Unowned trips and
children belonging to another trip return 404. Deleting a trip cascades to
all three collections.

Travel types are `flight`, `train`, `drive`, and `ferry`. Ferry segments use
the same optional carrier and number fields as trains, with free-text terminals.
Departure and arrival are
local wall-clock strings in `YYYY-MM-DDTHH:mm:ss` format, without timezone
conversion. Lodging dates use `YYYY-MM-DD`; checkout must follow check-in.
PATCH leaves omitted fields unchanged, and validates the merged result.
The profile includes nullable `homeAirport`. PUT accepts it; omitting it
preserves the existing value. A flight can optionally save a home airport
for future departure prefills.

## Itinerary

Each owned trip has an `itinerary-items` collection at
`/api/trips/{tripId}/itinerary-items`, with GET, POST, PATCH and DELETE.
Dates must be within the trip's current arrival and departure dates when a
window exists; without one, an item can use a user-supplied date. Optional
times use 24-hour `HH:mm`, with an end time no earlier than the start.
The `race` tag is reserved for projected race anchors. PATCH validates the
merged values, and deleting a trip cascades to its custom items.

`GET /api/trips/{tripId}/timeline` combines custom items with travel, lodging,
and dated race anchors. With no window and no items it returns no days; otherwise,
it includes every day in the trip window and extends
to include anchors or previously saved items outside it. Within each day,
check-out anchors come first, timed items follow in time order, other untimed
items follow, and check-in anchors come last. Equal times use race, lodging,
segment, then custom kind order; custom ties use creation order, and anchor
ties use source ID then kind. Anchor edits belong in Travel & Lodging.

## Gear checklist

Each trip has its own gear items at `/api/trips/{tripId}/gear-items`.
From an empty list, athletes can seed a static starter template on request;
the catalog race's discipline selects the template, while manual trips use a
generic one. Items can be edited, checked, or removed, and deleting the trip
cascades to its gear list.

## Map

The itinerary map uses one shared Gen2 Azure Maps account for dev and prod.
Authentication is Entra-only; subscription keys are disabled and never used.
Configure its public `AzureMaps:ClientId` in app settings or local User Secrets.
Authenticated clients obtain short-lived tokens from `GET /api/maps/token`.
Lodging addresses and itinerary locations offer place picks whose coordinates
are stored on save. Free text falls back to trip-city-biased geocoding, with
results cached, including unresolved searches. `GET /api/trips/{tripId}/map-pins` projects
existing lodging, itinerary-item, and race locations as pins. Travel segments
are not pinned in V1.
Race pins search the race name with its city and country, accepting a matching
result near the city; otherwise they retain the city pin. Races whose venue is
not discoverable from their name remain at city precision.
