# Future Admin Abilities Plan

Candidate follow-up features for administering the Object Service from the web frontend. Each item is independent and can be scheduled separately.

## 1. Admin audit log

**Goal:** Give administrators a searchable record of privileged and destructive actions.

- Persist an append-only `AdminAuditLog` table (timestamp UTC, actor user id/name, action, target type/id, summary, request source IP) written from one shared service/helper.
- Record at minimum: read-only/settings changes, role/user/claim changes, missing-object create/edit/delete, object availability overrides/bulk actions, object delete/upload, author linking, and admin sign-in/sign-out.
- Admin-only API: `GET /v2/admin/audit` with paging and filters (actor, action, date range, target); optional CSV/JSON export.
- Web UI: `/manage/audit` list page with filters and detail expansion, linked from the dashboard.
- Keep entries immutable for admins (no edit/delete endpoint); retention/pruning configurable.

## 2. Force logout and session revocation

**Goal:** Let an administrator immediately invalidate a user's active sessions.

- Admin action on `/manage/users/{id}` (and list bulk action) to "Sign out everywhere": rotate the user's Identity security stamp, revoke refresh tokens, and invalidate matching BFF sessions.
- New API endpoint(s) under `/v2/users/{id}` (AdminOnly), e.g. `POST /v2/users/{id}/revoke-sessions`; return revoked BFF session count when the web host can correlate by user id.
- Web BFF support to drop sessions for a user id from `BffSessionStore`, plus UI confirmation and success/failure feedback.
- Self-protection guard so an admin cannot revoke their own current session accidentally without an explicit confirmation path.

## 3. Disk rescan / rebuild index trigger

**Goal:** Reconcile game-data folders and rebuild the object index on demand without restarting.

- Admin-only API: `POST /v2/admin/rescan` (optionally scoped by category: objects/scenarios/music/etc.) that runs the existing per-folder reconcile services under the shared `GameDataWatcherLock`.
- Rebuild-object-index mode that re-scans `GameData/Objects` and rewrites `objectIndex.json` while preserving curated DB metadata and availability overrides.
- Return a per-category result summary (added/updated/unavailable/duplicates/errors) and expose progress/state for long runs; avoid overlapping scans.
- Web UI: dashboard "Rescan game data" controls with category selector and result summary; clearly warn that large folders may take time and block concurrent writes.

## 4. Storage and disk usage visibility with orphan cleanup

**Goal:** Show administrators how storage is consumed and let them safely reclaim unused data.

- Admin-only API reporting folder sizes and file counts per GameData category (Original/Custom/OpenLoco/Removed), cache size, SQLite DB size, and orphan detection (files with no DB row, index entries without files, DB rows with no file and no override).
- Optional safe cleanup: move orphaned Custom files into `Removed`, delete regenerable image cache, prune empty directories; never touch Original/OpenLoco files automatically.
- Web UI: `/manage/storage` or a dashboard panel with breakdown and explicit confirmation for each cleanup action.
- Safety: cleanup must be a separate explicit action with a dry-run/preview result before applying.

## 5. Backup, restore and export/import

**Goal:** Allow an administrator to take and restore safe snapshots of service state.

- Create a downloadable archive containing the SQLite database (consistent snapshot using SQLite backup API) and optionally GameData metadata/index; exclude image cache and secrets.
- Admin-only API endpoints for snapshot create/download and restore/upload with strict validation, size limits and path-safety checks; restore requires a confirmed maintenance window or read-only mode and should create a pre-restore backup.
- Config/UI controls on `/manage` to trigger a backup and see backup history/retention if stored server-side.
- Document restore procedure and ensure restore is atomic or recoverable if interrupted.

## 6. Runtime-adjustable service limits and feature flags

**Goal:** Let administrators tune safe operational limits without redeploying.

- Extend the existing `ServerSettings` key/value store with typed, validated settings: upload size limit, rate-limit token/queue/replenishment values, file-watcher on/off, image-cache memory budget, and feature flags such as likes/packs enabled.
- Admin-only API `GET/PUT /v2/server/settings` additions (or a dedicated limits section) with validation, defaults, and clear-override support.
- Apply values dynamically where practical (e.g. rate-limit options via custom partition/configuration provider or documented restart requirement for startup-bound settings); state explicitly which take effect immediately.
- Web UI sections on `/manage` with current effective values, configured defaults, validation hints, and a restart-required indicator where applicable.

## 7. Failed-login and lockout monitoring

**Goal:** Surface authentication abuse and account lockouts to administrators.

- Admin-only API listing locked-out accounts, recent failed sign-in counts (from Identity's access-failed tracking where available), and last sign-in timestamps; add lightweight failure-event persistence only if needed for history.
- Dashboard card on `/manage` showing locked accounts and recent failures with links to user detail.
- Quick actions: unlock account, confirm email, force password reset (reuse existing user admin actions).
- Ensure privacy: show only necessary identity metadata and never expose password/hash/token data.

## 8. Scheduled maintenance windows

**Goal:** Automate read-only/maintenance periods without manual toggling.

- Extend `ServerSettings` with optional scheduled maintenance window (start/end UTC, recurring rule if desired, message, whether frontend/backend read-only is enforced).
- Background scheduler service toggles effective read-only state at window boundaries while keeping manual admin overrides authoritative and always allowing admins to exit early.
- Public `/v2/server/status` continues to report effective flags and maintenance message so editor/web clients react automatically.
- Web UI: schedule editor on `/manage` with upcoming-window preview, cancel/end-now action, and validation against past/overlapping windows.

## 9. Email outbox and delivery diagnostics

**Goal:** Let administrators verify account emails are being sent and debug failures.

- Replace the no-op sender with a persisted outbox/queue (or record attempted sends) capturing recipient, template/type, timestamp, status and error without storing sensitive tokens in plain text.
- Admin-only API to list recent delivery attempts, retry failed sends, and show whether email sending is configured (no-op vs SMTP).
- Web UI: `/manage/email` or dashboard panel showing configuration status and recent attempts; retry action with rate limiting.
- Keep reset/confirmation links/tokens out of logs and list views.

## 10. Ownership transfer and bulk metadata tools

**Goal:** Help administrators clean up catalogue ownership and metadata at scale.

- Admin-only API/UI to transfer object ownership (single or bulk) between users, with validation and audit logging; allow clearing ownership where the model permits.
- Bulk metadata operations on selected objects: set/clear author, tag, licence, or description prefix/suffix, with preview and clear confirmation.
- Web UI integrated into `/manage/objects` (or an actions panel on object lists) with search/filter selection, dry-run preview and result summary.
- Respect existing invariants: never bulk-edit vanilla/OpenLoco objects, never change DAT file mapping or client-supplied availability, and preserve pack/scenario references.
