# TransitionZero UI

The TransitionZero MVP helps athletes plan travel around race day. This repository currently contains the responsive app shell, demo sign-in/sign-up flows, athlete onboarding, and a profile-based dashboard. Styling uses Fluent UI React with Griffel `makeStyles`; each component has its own folder and keeps its styles in a colocated `.styles.ts` file. The app root is in `src/App`, and reusable UI components are in individual folders under `src/components`. The sign-in landing page uses the four race photos in `public/images` as its stacked background gallery.

## Run locally

```sh
npm install
npm run dev
```

Use the **Create account** tab and any valid email/password (8+ characters) to try onboarding. Step 1 collects a display name and disciplines; Step 2 lets the athlete add a first race or continue while still deciding. The demo app saves the completed profile in browser storage through its existing mock-auth flow. The marked `completeOnboarding` stub is the single future API wiring point; it currently resolves without making a network request. No live authentication or trip-creation service is connected.

## Checks

```sh
npm run typecheck
npm run build
```

## Race catalog API

The authenticated `GET /api/races` endpoint accepts optional `discipline`, `q`
(name or city substring), and `featured=true` filters. `GET /api/races/{id}`
returns one race or 404. Dates are calendar dates, and missing dates stay null.

The schema is managed by EF migrations. To populate an empty **tz-dev** catalog
once, with the original seed file outside the frontend:

```powershell
node scripts\import-race-catalog.cjs C:\path\to\transitionzero-race-catalog-seed.ts --validate-only
node scripts\import-race-catalog.cjs C:\path\to\transitionzero-race-catalog-seed.ts
```

The importer reads `ConnectionStrings:DefaultConnection` from the API project's
development user secrets. It shares the migration workflow's catalog guard,
checks the connected database, and refuses to import into a nonempty catalog.
It does not run migrations or deploy the application. The schema migration
contains no race data and does not populate production.

Run the HTTP integration checks against the populated tz-dev database with
`dotnet run --project api\TransitionZero.Api.Tests -c Release`. The checks use a
test authentication scheme, not a real user login.