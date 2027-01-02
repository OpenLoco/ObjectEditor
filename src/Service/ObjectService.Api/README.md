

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
- Account: `/account/login` (unified sign-in and registration screen with `Login with Discord` as the primary option and local email/username + password sign-in plus an integrated registration mode as secondary options), `/account/register` (redirects to `/account/login?mode=register`), `/account/manage` (connected sign-in methods, linked author pseudonyms, liked objects, owned object/scenario packs, display name, email/password, data export and account deletion), `/account/forgot-password`, `/account/reset-password`, `/account/confirm-email`, `/account/resend-confirmation`, `/account/access-denied`
- Privacy: `/privacy` (linked from the footer) explains what data is stored and why, cookies, retention, export and deletion
- Object packs: `/objectpacks` (any signed-in user can create a pack) and `/objectpacks/{id}` (owners, or curators/admins, can edit or delete a pack and attach author pseudonyms - non-curators may only attach authors linked to their own account). Scenario packs work the same way on `/scenariopacks` and `/scenariopacks/{id}`. Object detail pages show `likeCount` and a Like/Unlike control for signed-in users (anonymous users see the count and a sign-in prompt)
- Admin: `/manage` (admin dashboard with service health, runtime read-only toggles, maintenance message, counts and quick links), `/manage/users` and `/manage/users/{id}` (user accounts, role assignment, direct permission claims, lockout/email/password actions and author linking), `/manage/roles` and `/manage/roles/{id}` (create/rename/delete roles and manage role-level permission claims; the built-in Admin role is protected), and `/manage/objects` (catalog availability overrides with filtering and bulk actions). Object detail pages show an administrator availability panel (set available/unavailable or clear the override) to admins, and `/objects/missing` links back to the admin dashboard for admins.
- Development only: the developer login section of `/account/login` (backed by `/bff/dev-login`), `/dev/quick-login` (redirects to `/account/login`) and the developer diagnostics panel (backed by `/bff/diagnostics`, admin only)

### Authentication (BFF)
Identity lives in the API: it owns ASP.NET Core Identity, the SQLite/EF Core user store and the OAuth handlers (Discord via `AspNet.Security.OAuth.Discord` is the default sign-in, with local username/email + password kept as a secondary/admin fallback). The Web host is a separate process, so it acts as a backend-for-frontend and never exposes API tokens to the browser:
- Login, registration, password reset, email confirmation and profile management call the API's `/v2/identity/*` endpoints server-side.
- API bearer tokens stay server-side in an in-memory session store; the browser only receives the opaque `objectservice.session` cookie (`HttpOnly`, `SameSite=Lax`, `Secure` over HTTPS, 7-day lifetime). Restarting the Web host signs everyone out.
- The session authentication scheme forwards the bearer token on API calls and refreshes it once through `/v2/identity/refresh` when a call returns `401`.
- Mutating forms and `/bff/*` POST endpoints validate antiforgery tokens. Protected pages redirect anonymous users to `/account/login?returnUrl=...`; authenticated users lacking a role are redirected to `/account/access-denied`.
- `/bff/health` and `/bff/status` expose API health and `DtoServerStatus` (`FrontendReadOnly`/`BackendReadOnly`, plus an optional `MaintenanceMessage` banner) to the shell. `/bff/logout` clears the session and cookie.
- **Read-only mode:** the configured `ObjectService:FrontendReadOnly` / `ObjectService:BackendReadOnly` values are deployment defaults; administrators can override either at runtime from `/manage` (persisted in the `ServerSettings` table) or restore the configured defaults. Backend read-only is enforced at request time on game-data/pack write endpoints (they return `503` with a ProblemDetails read-only message), while admin maintenance endpoints (server settings, users/roles, availability overrides, and admin-only object routes) remain available so an administrator can always turn read-only mode back off. Frontend read-only disables registration and OAuth account provisioning, and allows only administrators to sign in (normal sign-in attempts and OAuth sessions for non-admins are rejected), so the intended public read-only behaviour is preserved without locking administrators out.
- Anonymous GET passthroughs proxy API Scalar (`/api`, `/openapi/*`), `/v2/*` JSON links and `/files/*` downloads (including object images) so links work directly in the browser. They never accept mutations. Read-only catalogue routes stay anonymous; anything that touches a user's own data, likes or mutations requires authentication.

#### External login (Discord OAuth2)
Discord sign-in is a standard authorization-code flow with state, correlation and PKCE handled by the API's OAuth handler:
1. "Login with Discord" is an antiforgery-protected `POST /bff/auth/{provider}/start`. The BFF sets a short-lived (10 minute), one-time, browser-bound `objectservice.oauth.state` cookie (random nonce, provider, timestamp, local-only return URL) and redirects the browser to the API's `GET /v2/identity/external/{provider}/challenge`.
2. The API challenges the configured OAuth scheme. Discord is asked for the `identify` scope only, with redirect URI `https://<api-host>/v2/identity/external/discord/callback` (HTTP is accepted only in Development/Testing).
3. On callback the API maps the provider claims to a provider-neutral `ExternalIdentity` (provider key + display name) via the registered `IExternalIdentityProvider`, then `ExternalLoginService` finds or provisions the Identity user: an existing login link signs in the existing account, otherwise a new user is created with a generated unique username and **no email**, and the external login is added (a failed link compensates by deleting the new user). No email/username matching is performed - only the provider's stable key is trusted - and Discord email, avatar, guilds and access/refresh tokens are never requested or stored. The API then issues a single-use, short-lived handoff code (only its SHA-256 hash is stored) and redirects to the fixed BFF callback `GET /bff/auth/callback?code=...`.
4. The BFF validates the state cookie (format, provider, age, one-time nonce), exchanges the code at `POST /v2/identity/external/exchange` using the confidential `BffClient` credentials (HTTP Basic auth), clears any existing session first (preventing session fixation), creates a fresh server-side session, clears the temporary cookie and redirects to the validated local-only `returnUrl`. Provider `error=access_denied` becomes `access_denied`; any other failure becomes a generic `oauth_failed` message - a session is never created on failure.
5. Account linking is explicit and requires an authenticated session: `POST /bff/auth/{provider}/link/start` calls `POST /v2/identity/external/{provider}/link`, which returns a short-lived, user-bound link challenge/ticket; the provider callback posts to `/v2/identity/external/{provider}/link-callback` which verifies the ticket and adds the login, rejecting an identity already linked to another user (and one provider login per user). Unlinking is `POST /bff/account/providers/{provider}/unlink`; the API refuses to remove the only remaining sign-in method (no local password and no other login).
6. The provider list (`GET /v2/identity/external/providers`, `GET /v2/identity/manage/providers`) drives which sign-in buttons the UI shows, so a provider without usable configuration simply does not appear. Providers are pluggable through `ExternalAuthProviderDescriptor`, `ExternalIdentity`, `IExternalIdentityProvider` and the provider-agnostic `ExternalLoginService`/`HandoffCodeService`.
7. The BFF also proxies account export (`GET /bff/account/export` → API `GET /v2/identity/manage/export`) and account deletion (API `DELETE /v2/identity/manage/account`). Deletion removes the Identity user (external logins, tokens, likes, author links, handoff codes), deletes owned packs, clears `OwnerUserId` on uploaded catalogue objects (objects and author pseudonyms are retained) and invalidates the session/security stamp.
8. **Desktop/native PKCE sign-in (no BFF secret):** the desktop editor uses the same provider list and challenge endpoint, passing a loopback redirect (`http://127.0.0.1:port/callback` or `http://[::1]:port/callback`, no query/fragment), `code_challenge`, `code_challenge_method=S256` and `state`. The API carries those values in the protected OAuth state and, on success, redirects the browser to the loopback callback with a single-use `code` + `state`. The desktop then calls `POST /v2/identity/external/exchange` with `{ "code": "...", "codeVerifier": "..." }` (no HTTP Basic credentials) and receives the same `DtoIdentityTokenResponse` + `DtoCurrentUser` as the BFF. The single-use code is stored hashed with its PKCE challenge, expires with `ExternalAuth:HandoffCodeTtlSeconds`, and the verifier is checked in constant time before tokens are minted. The confidential BFF flow, exchange credentials and all authorization policies are unchanged; the native flow is public-client only.

#### Development and testing without Discord credentials
No real Discord credentials are needed for local development or tests:
- In `Development`/`Testing` only, a stub OAuth provider (`test`) is registered when `ExternalAuth:TestProvider:Enabled` is true. It hosts real authorize/decision/token/userinfo endpoints under `/v2/identity/external/test/*` (excluded from the OpenAPI document), renders an approval page listing fake identities from `ExternalAuth:TestProvider:Identities`, and drives the full OAuth handler, challenge, callback, link, handoff-code and BFF exchange pipeline exactly like Discord. In the Web UI it appears as a "Continue with Test Provider (Development)" button.
- Startup validation rejects `ExternalAuth:TestProvider:Enabled` or test-provider endpoint overrides outside `Development`/`Testing`, and refuses to enable Discord without usable client credentials outside Development.
- In Development, the unified `/account/login` screen includes a development login section that posts to `/bff/dev-login`, which signs in as the system admin through the standard Identity login flow; `/dev/quick-login` redirects to the same screen. The developer diagnostics panel (admin-only) calls `/bff/diagnostics`, which is only mapped in Development and returns the safe `DtoServerDiagnostics` DTO.

### Frontend tests
`dotnet test tests/ObjectService.Web.Tests/ObjectService.Web.Tests.csproj --filter "TestCategory!=RequiresGameData"` covers object filtering/sorting/paging, detail display-name and string-table language ordering, BFF session/token handling, BFF OAuth start/callback/link/unlink/export endpoints and state-cookie validation, authentication policies, client error handling and catalog edit models.

### Backend tests
`dotnet test tests/ObjectService.Tests/ObjectService.Tests.csproj --filter "TestCategory!=RequiresGameData"` covers the external-auth provider abstractions (provider-agnostic `ExternalLoginService`, handoff codes, BFF client authentication, the Development/Testing stub provider), route authorization (anonymous reads vs authenticated personal/mutation routes), likes, user packs, author linking/ownership, GDPR export and account deletion, and the data-preserving migration.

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
- Every file-entity list and descriptor DTO exposes `availability` (`Available` / `Unavailable` / `Missing`). It is **server-owned** - `PUT` and uploads ignore any client-supplied value (like a game object's `ObjectSource`). Only `Custom` content can ever be `Available` (and therefore downloadable): vanilla Locomotion (Steam/GoG) and OpenLoco content is placed on the server by hand and is never served, and for `Custom` content the availability reflects whether the file is present on disk. Administrators can persist an explicit availability override for a Custom object via the admin-only `/v2/objects/availability` routes (`GET` list, `GET/PUT /v2/objects/availability/{id}`, `POST /v2/objects/availability/bulk`); the override is stored separately from disk existence, survives folder reconciliation, and can be cleared to restore the disk-derived value. Unavailable objects remain listed with their status but downloads/images and object-pack zips skip them.

### Identity, account and user-data routes
- **Public (anonymous)**: catalogue GETs (`/v2/objects`, `/v2/objects/missing`, `/v2/scenarios`, `/v2/objectpacks`, `/v2/scenariopacks`, `/v2/music`, `/v2/soundeffects`, `/v2/tutorials`, `/v2/graphics`, `/v2/authors`, `/v2/tags`, `/v2/licences`), file/image downloads, `/v2/server/status` and the provider list `GET /v2/identity/external/providers`. Object DTOs include a public `likeCount`; `likedByMe` is populated only for an authenticated caller and is never cached across users.
- **External providers** (`/v2/identity/external`): `GET /providers`, `GET /{provider}/challenge` (login challenge), `POST /{provider}/link` (authenticated link challenge), `POST /exchange` (BFF-only handoff-code exchange using the confidential `BffClient` credentials), plus provider callbacks at `/v2/identity/external/{provider}/callback` and `/v2/identity/external/{provider}/link-callback`. Works for any registered provider (`discord`, `test`).
- **Account management** (`/v2/identity/manage`, authenticated): profile/info, `GET /providers`, `POST /providers/{provider}/link`, `DELETE /providers/{provider}` (connected sign-in methods; unlink is refused when it is the only sign-in method), `GET /export` (GDPR JSON export), `DELETE /account` (erasure).
- **Likes**: `PUT /v2/objects/{id}/like` and `DELETE /v2/objects/{id}/like` (authenticated, idempotent, `404` for a missing object), `GET /v2/me/likes` (authenticated list of the caller's liked objects, newest first).
- **My packs**: `GET /v2/me/objectpacks` and `GET /v2/me/scenariopacks` (authenticated, the caller's own packs). Any authenticated user can create an object pack or scenario pack; editing/deleting requires ownership or an existing modify permission (Admin/Curator). The server sets `OwnerUserId` from the caller; owners may attach only author pseudonyms linked to their account, while Admin/Curator may attach any author. Public pack GETs remain anonymous.
- **Object versions**: object identity is the whole-file DAT hash, so editing an object's DAT content results in a new object row when uploaded via `POST /v2/objects`. Uploads always require an authenticated account (owner is assigned from the caller; an unresolvable principal is rejected) and identical content returns `202 Accepted` instead of creating a duplicate. The desktop editor uploads the edited DAT as a new version and then copies the edited metadata onto it; the previous version remains available.
- **Login users vs authors**: ASP.NET Core Identity users (`TblUser`) are separate from catalogue `author` pseudonyms (`TblAuthor`); the many-to-many link lives in `TblUserAuthor`. Users cannot claim authors themselves - Admin/Curator manage links via `/v2/users/{id}` (and the `/manage/users/{id}` page). A user linked to an author may edit that author's non-vanilla objects; objects without an owner remain editable by Admin/Curator only, and vanilla `LocomotionSteam`/`LocomotionGoG` objects stay protected.
- **Admin server settings**: admin-only `GET/PUT /v2/server/settings` reads/updates the persisted read-only overrides and maintenance message; a null read-only value clears that override back to the configured default. For the maintenance message, `null` removes the persisted override so the configured fallback applies, while an empty value explicitly clears the message (including any configured default). The public `GET /v2/server/status` reflects the effective values (and maintenance message) dynamically.
- **Admin roles**: authenticated users can list/read roles (`GET /v2/roles`, `GET /v2/roles/{id}`); admin-only `POST /v2/roles`, `PUT/DELETE /v2/roles/{id}`, `GET /v2/roles/{id}/detail` and `POST /v2/roles/{id}/claims` manage role names and role-level permission claims. The built-in `Admin` role cannot be renamed, deleted or have claims changed; roles still assigned to users cannot be deleted; duplicate names conflict (`409`). Removing the `Admin` role from yourself or the last administrator, deleting/locking yourself, and deleting the last administrator are rejected.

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
- `ObjectService:DisableAuthentication` enables `DevAuthenticationHandler`, which impersonates the admin user for `/v2` requests. It is **only honoured in the Development environment** and is deliberately excluded for `/v2/users`, `/v2/roles` and `/v2/identity` (and any `AdminOnly` endpoint, whose policy authenticates only real credentials) so identity and admin flows are exercised for real.
- **`Discord:Enabled`, `Discord:ClientId`, `Discord:ClientSecret`** configure the Discord OAuth2 provider (`AspNet.Security.OAuth.Discord`). Set them with user-secrets or environment variables; never commit real credentials. When Discord is enabled outside Development a missing client id/secret fails startup fast. `Discord:AuthorizationEndpoint`, `Discord:TokenEndpoint` and `Discord:UserInformationEndpoint` are optional endpoint overrides permitted only in Development/Testing.
- **`BffClient:Id`, `BffClient:Secret`** are the confidential BFF client credentials for the handoff-code exchange. **`BffClient:CallbackUri`** is the fixed browser-facing BFF callback the API redirects to after login (`https://localhost:7173/bff/auth/callback` in Development); **`BffClient:ManageUri`** is the account page the API redirects to after linking (defaults to `/account/manage` on the callback origin).
- **`ExternalAuth:HandoffCodeTtlSeconds`** (default 60) and **`ExternalAuth:LinkTicketTtlSeconds`** (default 120) bound the lifetime of one-time handoff codes and link tickets. **`ExternalAuth:TestProvider`** (`Enabled`, `Identities`) configures the Development/Testing-only stub provider (see [Authentication (BFF)](#authentication-bff)).
- **`DataProtection:KeysPath`** optionally persists ASP.NET Core Data Protection keys on disk so OAuth correlation cookies survive restarts (required when running multiple instances).
- **`Operator:Contact`** (Web app) is shown as the contact on `/privacy` when set; leave empty and no legal entity or contact is invented.
- The Web app's `BffClient:Id`/`BffClient:Secret` and `Bff:ApiPublicBaseUrl` must match the API's `BffClient` settings and public API URL; `AppHost.cs` wires `Bff__ApiPublicBaseUrl` for the Aspire run.

#### Discord developer setup
1. Create an application at the [Discord Developer Portal](https://discord.com/developers/applications) and open its OAuth2 settings.
2. Add the redirect URI `https://<api-host>/v2/identity/external/discord/callback` (the path is fixed by the provider descriptor; for local testing register `https://localhost:7230/v2/identity/external/discord/callback`, and for an Aspire run use the API's HTTPS launch profile port from `src/Service/ObjectService.Api/Properties/launchSettings.json`).
3. No privileged or email scopes are needed: the API requests the minimal `identify` scope only. No bot, guild or webhook is required.
4. Copy the client id and client secret into configuration (never into `appsettings*.json`):
   ```
   dotnet user-secrets set "Discord:Enabled" "true" --project src/Service/ObjectService.Api
   dotnet user-secrets set "Discord:ClientId" "<client-id>" --project src/Service/ObjectService.Api
   dotnet user-secrets set "Discord:ClientSecret" "<client-secret>" --project src/Service/ObjectService.Api
   ```
5. Rotate the secret in the developer portal and update the user-secret/environment variable; Discord's registered redirect URI and the `BffClient`/Data Protection settings are the only other pieces needed to bring sign-in up.

#### Privacy and GDPR
- **Data minimisation:** for Discord sign-in only the provider key, provider name and a user-editable display name are stored - Discord email, avatar, phone, guilds and access/refresh tokens are never requested (`identify` scope only) or persisted. Local accounts store an email only for local login/recovery. There is no analytics or tracking.
- **Cookies:** only essential cookies are used - the BFF session cookie (`objectservice.session`), the short-lived one-time OAuth state cookie (`objectservice.oauth.state`, 10 minutes), the post-redirect status flash cookie, and ASP.NET Core antiforgery/OAuth correlation cookies. The full list, purposes and lifetimes are on the `/privacy` page.
- **Retention:** account data is kept until the user deletes the account; one-time handoff codes and link tickets live for seconds to minutes and are cleaned up; uploaded catalogue objects and author pseudonyms are retained as community content. Host application logs follow the server's journal retention and never log OAuth tokens or provider profile payloads (`AspNet.Security.OAuth.*` handler logging is disabled).
- **Access and erasure:** signed-in users can download their data as JSON (`GET /v2/identity/manage/export`, proxied at `/bff/account/export`) and delete their account from `/account/manage` (`DELETE /v2/identity/manage/account`). Deletion removes the Identity user and all personal rows (external logins, refresh tokens, likes, author links, handoff codes, owned packs), clears `OwnerUserId` on uploaded objects while retaining the objects and authors, and invalidates existing bearer tokens and sessions. Admin-initiated user deletion runs the same cleanup.
- **Transparency:** the `/privacy` page explains what is stored and why, where it lives (this service's own SQLite database; Discord as the identity provider), cookies, retention, export/deletion and the configured operator contact (`Operator:Contact`).

### Web Server
- The API is rate-limited by a global token bucket (configured under `ObjectService:RateLimiter` in `appsettings.json`): a burst of [100 tokens](https://github.com/OpenLoco/ObjectEditor/blob/master/src/Service/ObjectService.Api/RateLimitOptions.cs) with 50 tokens replenished every second and a queue limit of 500. This is a global limit, regardless of client; requests over both the burst and the queue are rejected with `429`. This will be [changed in the future](https://github.com/OpenLoco/ObjectEditor/issues/76).
- The server runs on a spare PC I have converted into a Linux (Ubuntu) server. It runs the Object Service as a daemon under systemctl and has an auto-restart configured in case it crashes.
- The domain is registered with Cloudflare. I have a `cloudflared` daemon running on the server that connects Cloudflare's servers and DNS lookup/routing to the server. This tunnel/daemon/Cloudflare hosting setup also acts as a reverse-proxy meaning I don't need to worry about load-balancing or exposing my public IP address to anyone.
