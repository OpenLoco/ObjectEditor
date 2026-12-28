

# OpenLoco Object Service
An HTTP(S) "minimal API" made with ASP.NET Core. It serves information about the object repository as well as objects from the repository. It is currently hosted at `openloco.leftofzen.dev`

> **Always consult [`DESIGN.md`](DESIGN.md) before doing any UI, frontend, or design work.**

## Running locally (Aspire)
The service is orchestrated by the .NET Aspire AppHost. From the repository root:
- `dotnet run --project src/Service/ObjectService.AppHost` (or `aspire run`) starts the API (`objectservice-api`) and the Blazor web frontend (`objectservice-web`) and opens the Aspire dashboard
- The API project is `src/Service/ObjectService.Api/ObjectService.Api.csproj`; standalone `dotnet run --project src/Service/ObjectService.Api` also works (see `Properties/launchSettings.json` for ports)
- Shared service defaults live in `src/Service/ObjectService.ServiceDefaults`, and the client shared with the Object Editor is `src/Service/ObjectService.Client`

## Web frontend (`ObjectService.Web`)
A Blazor Web App (interactive server rendering) that calls the API only through its `/v2` endpoints over Aspire service discovery (`https+http://objectservice-api`). It replaces the old Razor Pages frontend and was written from scratch; the API's [`DESIGN.md`](DESIGN.md) is the styling source of truth (CSS custom properties and a light/dark theme persisted in `localStorage` with a pre-paint script so the initial render does not flash).

### Pages
- `/` - landing page with server status, health indicator and navigation
- Objects: `/objects` (filter by object type, source, downloadability and vehicle type; case-insensitive text search; sorted downloadable first, then newest, then name; paged 12..100, default 48), `/objects/{id}` (file entries, download links, image gallery, string tables grouped by language, sub-object JSON, API URL), `/objects/{id}/edit` (admin only), `/objects/missing` and `/objects/missing/{id}`
- Catalogue indexes and detail/edit/delete pages: `/objectpacks`, `/scenariopacks`, `/scenarios`, `/music`, `/soundeffects`, `/tutorials`, `/graphics`, `/authors`, `/tags`, `/licences`
- Account: `/account/login`, `/account/register`, `/account/manage`, `/account/forgot-password`, `/account/reset-password`, `/account/confirm-email`, `/account/resend-confirmation`, `/account/access-denied`
- Admin: `/manage/users` and `/manage/users/{id}` (admin only)
- Development only: `/dev/quick-login` and the developer diagnostics panel (backed by `/bff/diagnostics`, admin only)

### Authentication (BFF)
The Web host is a separate process from the API, so it acts as a backend-for-frontend:
- Login, registration, password reset, email confirmation and profile management call the API's `/v2/identity/*` endpoints server-side.
- API bearer tokens stay server-side in an in-memory session store; the browser only receives the opaque `objectservice.session` cookie (`HttpOnly`, `SameSite=Lax`, `Secure` over HTTPS, 7-day lifetime). Restarting the Web host signs everyone out.
- The session authentication scheme forwards the bearer token on API calls and refreshes it once through `/v2/identity/refresh` when a call returns `401`.
- Mutating forms and `/bff/*` POST endpoints validate antiforgery tokens. Protected pages redirect anonymous users to `/account/login?returnUrl=...`; authenticated users lacking a role are redirected to `/account/access-denied`.
- `/bff/health` and `/bff/status` expose API health and `DtoServerStatus` (`FrontendReadOnly`/`BackendReadOnly`) to the shell. `/bff/logout` clears the session and cookie.
- In Development, `/dev/quick-login` posts to `/bff/dev-login`, which signs in as the system admin through the standard Identity login flow. The developer diagnostics panel (admin-only) calls `/bff/diagnostics`, which is only mapped in Development and returns the safe `DtoServerDiagnostics` DTO.
- Anonymous GET passthroughs proxy API Scalar (`/api`, `/openapi/*`), `/v2/*` JSON links and `/files/*` downloads (including object images) so links work directly in the browser. They never accept mutations.

### Frontend tests
`dotnet test tests/ObjectService.Web.Tests/ObjectService.Web.Tests.csproj --filter "TestCategory!=RequiresGameData"` covers object filtering/sorting/paging, detail display-name and string-table language ordering, BFF session/token handling, authentication policies, client error handling and catalog edit models.

## Terminology
- dat file - the actual byte[] of a dat file
- object - a wrapper object around a dat file containing metadata such as tags, authors, dates, etc.
- S5Header - the first 16 bytes of a dat file, which provide the object name, object type, checksum and source game.

## Overview
### Getting objects
1. First query the server with the `list` route, as seen below. This will return some metadata about each object in the repository, including information about how to query for an entire object.
2. Pick an object you would like more information about and send a request for that object with one of the other 4 GET routes.
That's it. It's real basic right now but it should suffice for most purposes.

### Uploading objects
You can technically manually call the `uploaddat` route but this is intended primarily for the Object Editor to use in an automated fashion. It isn't for individual use.

`PUT /v2/objects/{id}` replaces the object: it is the caller's description of what the object should be. Every column of the `Objects` header row (`Name`, `ObjectType`, `VehicleType`, `Description`, dates, `Availability`, licence, authors, tags, object packs) and the object's sub-object table are applied exactly as sent, and the string table becomes exactly the rows sent (an empty table clears it). An omitted sub-object removes the stored row, and changing `ObjectType` moves the object to the new type's table, dropping the previous type's row — so clients send the whole object, which `POST /v2/objects` does (including an empty string table).

A sub-object that does not belong to the declared `ObjectType` (`DtoObjectVehicle` for `ObjectType.Airport`, say) is a `400`, a name already used by another object is a `409`, and a vanilla Locomotion object is a `403` - all are rejected before anything is written. Deletion is `DELETE` and partial modification would be `PATCH`, which is not implemented.

Two things are **not** the client's to set, because they describe the file rather than the object:

- `ObjectSource` is server-owned. Uploading through `POST /v2/objects` always stores `Custom` (vanilla uploads are refused outright), and `LocomotionSteam`/`LocomotionGoG`/`OpenLoco` objects are placed in the server folders by hand, so no web request can move an object between sources - a request asking for a different source is ignored (and logged).
- `DatObjects` is the DAT file(s) on disk that the object is built from, so nothing reassigns them.

`DisplayName`, `DatChecksum` and `UploadedDate` are projections: the first two are derived from the object's files and the last is set by the database when the row is created.

## Server Admin
The live server runs the API and Web frontend in Docker containers managed by Docker Compose (project name `objectservice`, deployment directory `/opt/objectservice` by default), deployed with `aspire deploy` through [`.github/skills/deploy-object-service/SKILL.md`](../../../.github/skills/deploy-object-service/SKILL.md). The existing host `cloudflared` tunnel forwards to the Web container's loopback port. Use `scripts/discover.ps1` to inspect the original systemd unit, paths and tunnel configuration before migrating.

- Check container status and logs (on the server; prefix with `sudo` when the user is not in the `docker` group):
  - `docker compose -p objectservice -f /opt/objectservice/docker-compose.yaml --env-file /opt/objectservice/.env ps`
  - `docker compose -p objectservice -f /opt/objectservice/docker-compose.yaml --env-file /opt/objectservice/.env logs --tail=100`
- The pre-container legacy systemd service (`objectservice.service`) is stopped/disabled at cutover; its unit file is kept for rollback:
  - `sudo systemctl start objectservice.service`
  - `sudo systemctl restart objectservice.service`
  - `sudo systemctl stop objectservice.service`
  - `sudo journalctl --disk-usage`
  - `sudo journalctl --vacuum-time=5days`
  - `sudo journalctl -u objectservice.service`

## API
- See https://openloco.leftofzen.dev/api/
- To check status of the service, query https://openloco.leftofzen.dev/health (anonymous in all environments; the web frontend also maps `/health` and `/alive`)

### Game-data file routes
Every entity stored from a `GameData` folder has its own route group, following the same shape as the scenario implementation:
- `GET /v2/<entity>` - list, `GET /v2/<entity>/{id}` - descriptor, `PUT /v2/<entity>/{id}` - update metadata, `DELETE /v2/<entity>/{id}` - delete, `GET /v2/<entity>/{id}/file` - download the file. `POST` is not implemented (these rows are created by the file watcher).
- `DELETE` never destroys data: the file is moved into the category's `Removed` subfolder (see [Runtime file watching](#runtime-file-watching)) and the row is **kept** and marked `Unavailable` (never deleted), so curated metadata and any references survive.
- Route groups: `/v2/scenarios` (scenario and landscape metadata, backed by the `Scenarios` table), `/v2/music`, `/v2/soundeffects`, `/v2/tutorials`, `/v2/graphics`.
- Packs: `/v2/objectpacks` and `/v2/scenariopacks`, where `GET /v2/scenariopacks/{id}/file` returns a zip of the pack's scenario files.
- Only metadata is stored in the database - the files themselves always live on disk under the `GameData` folders, so a database row may or may not have a corresponding file (the file routes return `404` in that case).
- Every file-entity list and descriptor DTO exposes `availability` (`Available` / `Unavailable` / `Missing`). It is **server-owned** - `PUT` ignores any client-supplied value (like a game object's `ObjectSource`). Only `Custom` content can ever be `Available` (and therefore downloadable): vanilla Locomotion (Steam/GoG) and OpenLoco content is placed on the server by hand and is never served, and for `Custom` content the availability reflects whether the file is present on disk.

## Technical Details

### Database
- The server is backed by a simple SQLite database.
- You can view the current schema for it [here](https://github.com/OpenLoco/ObjectEditor/tree/master/src/Core/Definitions/Database).
- Whilst the schema is in heavy development and subject to frequent change, instead of the database being the source of truth, for now all the data is stored in JSON files locally. The [DatabaseSeeder](https://github.com/OpenLoco/ObjectEditor/blob/master/DatabaseSeeder/Program.cs) project is what reads these files and populates the database with the existing data. This enables quick iteration or schema and web server without fear of losing data. In future, the database will become the source of truth.

### Runtime file watching
- A **single hosted service**, `GameDataWatcherService` (`ObjectService:EnableFileWatcher`, default `true`), watches everything under `GameData`. It owns **one `FileSystemWatcher` per category folder** - `Graphics`, `Landscapes`, `Music`, `Objects`, `Scenarios`, `SoundEffects` and `Tutorials` - so a busy folder can never overflow a shared OS buffer and starve the others, and so events arrive already scoped to the correct folder.
- Every folder has **its own entity-specific service**, because a game object is a different entity from a scenario, landscape, tutorial, sound effect, music file or graphics file. Each service implements `IGameDataFileService` (`ImportAsync` / `RemoveAsync` / `ReconcileAsync`) and is registered separately:
  - `ObjectsFolderService` - maintains `objectIndex.json` and the object tables (including sub-object and string-table data).
  - `ScenariosFolderService`, `LandscapesFolderService` - maintain the `Scenarios` table (they share an implementation because scenarios and landscapes are the same S5 entity type).
  - `TutorialsFolderService`, `SoundEffectsFolderService`, `MusicFolderService`, `GraphicsFolderService` - distinct services for the remaining entity types, each persisting files into its own table (`Tutorials`, `SoundEffects`, `Music`, `Graphics`).
- `GameDataFolderWatcher` is the abstract base class holding all the common watcher machinery (watcher setup, event queueing, waiting for a copy-in to finish, rename/delete handling, temp/index-file filtering, the shared write lock and reconciliation dispatch). The seven concrete watchers (`ObjectsFolderWatcher`, `ScenariosFolderWatcher`, `LandscapesFolderWatcher`, `TutorialsFolderWatcher`, `SoundEffectsFolderWatcher`, `MusicFolderWatcher`, `GraphicsFolderWatcher`) only supply their folder and resolve their own service.
- Deleting/moving a file removes it from the object index (game objects only) and marks the corresponding database row `Unavailable` rather than deleting it, so metadata such as authors/tags/packs is preserved and the row is restored if the file is re-added.
- Every category folder contains a `Removed` subfolder. Files deleted through the API are **moved** there (never deleted) so a removal is recoverable, and `Removed` is ignored by the watchers and by reconciliation so a parked file is never re-imported. Parked files keep their relative path (`Custom/x.dat` -> `Removed/Custom/x.dat`).
- On startup every folder is reconciled by its own service (files added/removed while the server was offline are picked up). The database is the source of truth: a row whose file has gone is **kept** and marked `Unavailable` (never deleted) so curated metadata and any pack/scenario references survive, and re-adding the file marks it `Available` again. Scenarios and landscapes share the `Scenarios` table, so each service only ever touches the rows that belong to its own folder.
- A single shared `GameDataWatcherLock` serialises file operations across all seven folders so the object index and SQLite database are never written concurrently.
- Schema changes are delivered as EF migrations (`src/Core/Definitions/Migrations`). `DatabaseInitializer` calls `Migrate()` on startup; databases created before migrations were adopted have the baseline recorded in `__EFMigrationsHistory` first (see `MigrationInitializer`), so they are never re-created. The file-entity tables (`Music`, `SoundEffects`, `Tutorials`, `Graphics`) are part of the baseline.

### Configuration and secrets
No secrets are committed to `appsettings*.json`. Supply them through **user-secrets** locally and **environment variables** when deployed:

```
dotnet user-secrets set "AdminUser:Password" "<password>" --project src/Service/ObjectService.Api
dotnet user-secrets set "JwtSettings:Key" "<at-least-32-characters>" --project src/Service/ObjectService.Api
```

- **`AdminUser:Password`** bootstraps the system admin account. It is never defaulted in code: outside Development a missing password means the admin is simply not created (an **error** is logged), so deployments must supply it. `AdminUser:Email` / `AdminUser:Username` fall back to a non-secret display identity.
- In **Development only**, when no `AdminUser:Password` is set, `AdminUserProvider` generates a random throwaway password at startup so the admin still exists and the **Dev Login** button works with no setup. The generated value is never logged, persisted or sent to a client. The same fallback applies to `JwtSettings:Key` so the app still starts without configuration.
- The **Dev Login** button (Development only) signs the system admin in through the standard Identity login endpoint, obtaining the same cookie and bearer token as a normal login. There is no separate `DevAuth` account or endpoint.
- `ObjectService:DisableAuthentication` enables `DevAuthenticationHandler`, which impersonates the admin user for `/v2` requests. It is **only honoured in the Development environment** and is deliberately excluded for `/v2/users`, `/v2/roles` and `/v2/identity` so identity flows are exercised for real.

### Web Server
- The API is rate-limited by a global token bucket (configured under `ObjectService:RateLimiter` in `appsettings.json`): a burst of [100 tokens](https://github.com/OpenLoco/ObjectEditor/blob/master/src/Service/ObjectService.Api/RateLimitOptions.cs) with 50 tokens replenished every second and a queue limit of 500. This is a global limit, regardless of client; requests over both the burst and the queue are rejected with `429`. This will be [changed in the future](https://github.com/OpenLoco/ObjectEditor/issues/76).
- The server runs on a spare PC I have converted into a Linux (Ubuntu) server. It runs the Object Service as a daemon under systemctl and has an auto-restart configured in case it crashes.
- The domain is registered with Cloudflare. I have a `cloudflared` daemon running on the server that connects Cloudflare's servers and DNS lookup/routing to the server. This tunnel/daemon/Cloudflare hosting setup also acts as a reverse-proxy meaning I don't need to worry about load-balancing or exposing my public IP address to anyone.
