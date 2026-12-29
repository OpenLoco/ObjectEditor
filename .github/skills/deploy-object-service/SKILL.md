---
name: deploy-object-service
description: Deploy a new Object Service version to the live Ubuntu server using Aspire deploy (builds Linux containers locally, transfers them over SSH, runs Docker Compose, reuses the existing cloudflared tunnel, and safely cuts over from the legacy systemd-hosted executable). Use when asked to deploy/release Object Service, set up or verify the deployment, or roll back a deployment.
---

# Deploy Object Service with Aspire

Deploys the Object Service (`objectservice-api` and `objectservice-web`) to the live Ubuntu server (default `192.168.1.155`) using **Aspire's deployment pipeline** (`aspire deploy`). No container registry, external CI, or ad-hoc deployment script is needed:

1. Aspire's Docker Compose environment (`Aspire.Hosting.Docker`) generates `docker-compose.yaml` and the environment file.
2. `WithContainerBuildOptions` builds Linux amd64 Docker image archives locally (`dotnet publish /t:PublishContainer`), with no local Docker daemon required.
3. The AppHost registers a custom Aspire `IContainerRuntime` named `ssh`. During `aspire deploy` it streams the image archives over SSH, runs `docker load` remotely, installs the Compose files under `RemoteDirectory`, and runs `docker compose up -d`.
4. On the server, the existing host-level `cloudflared` process is **reused unchanged** (not recreated or replaced). The web container binds `127.0.0.1:WebHostPort:8080`, which matches the tunnel's current local ingress.
5. The legacy systemd-hosted executable (default `objectservice.service`) is stopped/disabled at cutover, with health checks and automatic rollback.

All server-specific values live in a gitignored local config file (`.deploy/objectservice.deployment.json`) and the Aspire Production secret store. Never commit them.

## Files

- `SKILL.md` — this workflow.
- `deployment.example.json` — template copied to `.deploy/objectservice.deployment.json` (gitignored; `_`-prefixed keys are comments).
- `scripts/discover.ps1` — read-only SSH discovery (runs `scripts/discover-remote.sh` remotely). Changes nothing.
- `scripts/set-secrets.ps1` — validates and stores `Parameters:jwt-key` and `Parameters:admin-password` in the Aspire Production secret store.
- `scripts/deploy.ps1` — loads the local config, sets `Deployment__*`/`ASPIRE_CONTAINER_RUNTIME=ssh`, and runs `aspire deploy` (or `publish`/`--list-steps`).
- `scripts/common.ps1` — shared helpers.
- `src/Service/ObjectService.AppHost/Deployment/*` — Aspire deployment code (`DeploymentOptions`, `DeploymentSecrets`, `DeploymentComposeExtensions`, `SshContainerRuntime`).

## Quick commands (PowerShell from the repository root)

```powershell
# 1. Read-only server discovery (needs an SSH user first)
.\.github\skills\deploy-object-service\scripts\discover.ps1 -SshUser <user>

# 2. Configure (copy template, edit values)
Copy-Item .github\skills\deploy-object-service\deployment.example.json .deploy\objectservice.deployment.json
# edit .deploy\objectservice.deployment.json

# 3. Store secrets in the Aspire Production secret store (hidden input, or generate JWT key)
.\.github\skills\deploy-object-service\scripts\set-secrets.ps1 -GenerateJwtKey

# 4. Validate pipeline without contacting the server
.\.github\skills\deploy-object-service\scripts\deploy.ps1 -ListSteps
.\.github\skills\deploy-object-service\scripts\deploy.ps1 -PublishOnly

# 5. Deploy (after the user explicitly approves cutover from the legacy service)
.\.github\skills\deploy-object-service\scripts\deploy.ps1 -ConfirmCutover

# Rollback / diagnostics without cutover confirmation
.\.github\skills\deploy-object-service\scripts\deploy.ps1 -NoClearCache
```

## Agent procedure

### 1. Check the workspace and configuration state

- Confirm the intended version is checked out in the current worktree (do not commit/push or change branches as part of deployment unless asked).
- Check whether `.deploy\objectservice.deployment.json` exists.
- **If it does not exist, or discovery has not been run**, run `discover.ps1` (read-only):
  ```powershell
  .\.github\skills\deploy-object-service\scripts\discover.ps1 -SshUser <user>
  ```
  It prints SSH user/groups, OS, installed tools, Docker/Compose status and running containers, matching systemd unit candidates with states and environment file keys/values (secrets redacted), the `cloudflared` process config path and ingress targets, listening ports, firewall status, and server paths/ownership. It ends with `SUGGESTED_*` hints for the config.
- **If SSH access fails** (the current local user may not have access to `192.168.1.155`), do **not** guess. Ask the user for the missing details below and stop.

### 2. Missing server details checklist

Request only what discovery could not establish:

1. **SSH access**: SSH user name, port (default 22), private key path (or agent/ssh config), host key checking preference (`accept-new` or `yes`), and whether passwordless `sudo` is available (needed unless the SSH user is in the `docker` group and owns/can write the deployment directory).
2. **Legacy service**: exact systemd unit name (default guess `objectservice.service`), its state, working directory, environment file, and where its `loco.db`/data directory and `palette.png` currently live.
3. **Persistent paths and ownership**: directory to hold `loco.db` and other data (`HostDataDirectory`, mounted at `/data`), palette file path (`HostPaletteFile`, mounted read-only at `/config/palette.png`), remote Compose directory (`RemoteDirectory`, default `/opt/objectservice`), and the UID/GID the container must run as (`ContainerUser`, default `1654:1654`). If legacy data is owned by a different user (for example `objectservice`), either set `ContainerUser` to that `uid:gid` or `chown` the data directory to `1654:1654`.
4. **cloudflared tunnel**: existing process name (default `cloudflared`), config path, local ingress target port **and scheme**. `WebHostPort` must be set to the tunnel's local ingress port; the web container serves **HTTP only**, so an ingress `service:` must be `http://127.0.0.1:<WebHostPort>`, not `https://`. Do not replace the tunnel; only update the existing ingress and restart/reload the existing `cloudflared` service if the port or scheme changes.
5. **Public health URL** (optional): e.g. `https://openloco.leftofzen.dev/health` once ingress is verified; leave empty to skip public probing. `/health` is anonymous and mapped in all environments.
6. **Secrets**: production JWT signing key (at least 32 chars; can be generated), admin bootstrap password (minimum 12 chars with upper, lower, digit, and non-alphanumeric; no single quotes or backslashes), optional admin email/username overrides. Prefer storing them in the Aspire Production secret store. Never ask for or write secrets into repository files.
7. **Cutover authorization**: explicit confirmation before stopping the legacy systemd service and switching to the container. Deployment requires `-ConfirmCutover` if the legacy unit is active.
8. **Server prerequisites** (verify via discovery): Docker Engine, Docker Compose v2 (`docker compose version`), Docker daemon accessible either as the SSH user (`UseSudo=false`) or via passwordless sudo (`UseSudo=true`), sufficient free disk (default check >= 1024 MB), and firewall/network access to the SSH port and tunnel (cloudflared connects locally; no new public firewall port needed when binding to `127.0.0.1`).

### 3. Create/edit the local config

Copy `deployment.example.json` to `.deploy\objectservice.deployment.json` (already gitignored). Replace every `REPLACE_WITH_*` placeholder and set `WebHostPort` to a real port. Do not add unknown keys; `deploy.ps1` rejects them.

Key settings (`Deployment` config section, mapped to `Deployment__<Key>` environment variables):

| Key | Default | Notes |
| --- | --- | --- |
| `SshHost` | `192.168.1.155` | Live Ubuntu server. |
| `SshUser` | *(required)* | SSH login user. |
| `SshPort` | `22` | |
| `SshKeyPath` | `""` | Optional private key; uses ssh-agent/default identities if empty. |
| `SshHostKeyChecking` | `accept-new` | Or `yes` once host key is in `known_hosts`. |
| `UseSudo` | `true` | Use `sudo -n` for Docker and root path operations; requires passwordless sudo. Set false if the user can run Docker and write paths directly. |
| `RemoteDirectory` | `/opt/objectservice` | Compose files (`docker-compose.yaml`, `.env`) live here; runtime dirs `.next`/`.previous` are temporary/backup. |
| `RemoteComposeProjectName` | `objectservice` | Docker Compose project name. |
| `WebHostPort` | `0` *(must set)* | `127.0.0.1:<WebHostPort>:8080`; must match the cloudflared ingress target. |
| `ApiHostPort` | `8081` | `127.0.0.1:<ApiHostPort>:8080`; loopback only by default. |
| `WebContainerPort` / `ApiContainerPort` | `8080` | Container listen ports (`ASPNETCORE_HTTP_PORTS`). |
| `LocalOutputPath` | `artifacts/aspire-deploy` | Gitignored local directory for generated Compose/env and image archives. |
| `ImageTag` | `""` *(UTC timestamp)* | Optional explicit tag for local image names. |
| `HostDataDirectory` | *(required)* | Bind-mounted read-write to `/data` (must contain `loco.db`). |
| `HostPaletteFile` | *(required)* | Bind-mounted read-only to `/config/palette.png`. |
| `ContainerUser` | `1654:1654` | Container UID:GID; must be able to write `HostDataDirectory` and read `HostPaletteFile`. |
| `LegacySystemdUnit` | `objectservice.service` | Stopped/disabled at cutover; empty disables legacy handling. |
| `CutoverConfirmed` | `false` | Keep false in the file; `deploy.ps1 -ConfirmCutover` sets it for one run. |
| `CloudflaredRequired` | `true` | Fail preflight/cutover if the existing `cloudflared` process is missing. |
| `CloudflaredProcessName` | `cloudflared` | `pgrep -x` process name (max 15 chars on Linux). |
| `CloudflaredConfigPath` | `""` | Optional explicit config path; preflight validates local port and HTTP ingress and warns on mismatch. |
| `PublicHealthUrl` | `""` | Optional public `https://.../health` probed after cutover. |
| `HealthTimeoutSeconds` | `120` | Local health poll timeout after `compose up`. |
| `ConnectTimeoutSeconds` | `15` | SSH connect timeout. |
| `MinimumFreeDiskMegabytes` | `1024` | Preflight disk-space check. |
| `WebHealthPath` / `ApiHealthPath` | `/health` | Local probe paths. |
| `EnableFileWatcher` | `true` | `ObjectService:EnableFileWatcher` in API. |
| `ShowScalar` | `true` | `ObjectService:ShowScalar` in API. |
| `AdminEmail` / `AdminUsername` | `""` | Optional admin bootstrap overrides; password comes from the secret store and is applied/reset each startup. |
| `RestartPolicy` | `unless-stopped` | Docker restart policy for both services. |

### 4. Configure secrets

Use the Aspire Production secret store (stored under the local user profile, never in the repo):

```powershell
# Generate a strong JWT key and enter the admin password twice (hidden input)
.\.github\skills\deploy-object-service\scripts\set-secrets.ps1 -GenerateJwtKey

# Or update only one secret / read from environment variables (useful for AI automation)
$env:OBJECTSERVICE_ADMIN_PASSWORD = '<paste>'
.\.github\skills\deploy-object-service\scripts\set-secrets.ps1 -SkipJwtKey -NonInteractive

# Remove both secrets
.\.github\skills\deploy-object-service\scripts\set-secrets.ps1 -Delete
```

- The script validates the same policy as the AppHost and sends values to `aspire secret set` through a temporary environment variable (`--envvar`), so values are not passed on the command line or stored in the repo.
- `deploy.ps1` also accepts `Parameters__jwt-key` / `Parameters__admin-password` environment variables for the current process (Aspire resolves them ahead of the secret store). Do not save them to files.
- At deploy time, Aspire resolves the parameter values and writes remote `.env`; the runtime quotes values for Compose and uploads the file with mode 600. Local `.env.Production` (which contains secret values) is deleted by the runtime and by `deploy.ps1` in `finally`; pass `-KeepLocalEnv` only for local debugging and delete it afterward.
- Do not use `aspire secret list` output in chat/logs: it shows values. `deploy.ps1` queries it only to test whether a key exists.

### 5. Validate without deploying

```powershell
.\.github\skills\deploy-object-service\scripts\deploy.ps1 -ListSteps
.\.github\skills\deploy-object-service\scripts\deploy.ps1 -PublishOnly
```

- `-ListSteps` runs the Aspire publish/deploy pipeline up to the step list without contacting the server.
- `-PublishOnly` writes `artifacts\aspire-publish\docker-compose.yaml` and `artifacts\aspire-publish\.env` (keys only). It validates configuration and image build/publish; it does **not** touch the server. Images built for the deploy destination are written to `artifacts\aspire-deploy\images\` as uncompressed Docker archives.
- Inspect the generated Compose file if needed: both services should use `image: ${OBJECTSERVICE_API_IMAGE}` / `${OBJECTSERVICE_WEB_IMAGE}`, `pull_policy: "never"`, loopback published ports, `restart: "unless-stopped"`, `JwtSettings__Key: "${JWT_KEY}"`, `AdminUser__Password: "${ADMIN_PASSWORD}"`, `ASPNETCORE_FORWARDEDHEADERS_ENABLED: "false"`, and bind mounts for `/data` and `/config/palette.png`.
- A clean local validation can use `docker-compose.yaml` without secrets; never commit `artifacts/`.

### 6. Cut over and deploy (requires explicit user approval)

**Do not run `-ConfirmCutover` until the user has explicitly approved stopping the legacy systemd service and switching live traffic to the containers.** If they have not, stop after validation and report readiness and required confirmation.

When approved:

```powershell
.\.github\skills\deploy-object-service\scripts\deploy.ps1 -ConfirmCutover
```

What happens during `aspire deploy` (custom SSH runtime in `src/Service/ObjectService.AppHost/Deployment/SshContainerRuntime.cs`):

1. Aspire builds both Linux amd64 archives locally and resolves secrets from the Production secret store.
2. Runtime validates the generated `.env.Production`, Compose YAML (no raw secrets, expected placeholders), required images, and `DeploymentOptions`.
3. SSH preflight (read-only): passwordless sudo if `UseSudo`, Docker daemon access and Compose v2, required commands, `HostDataDirectory`/`loco.db`, palette file, container UID/GID ownership/permissions, remote directory/ancestor write access, disk free space, `cloudflared` process (and ingress config warnings), legacy systemd unit state.
4. It uploads Compose/env as `.next` files (mode 600) and streams image archives over SSH to `docker load` (or `sudo -n docker load`), then verifies images exist.
5. It backs up current remote files to `.previous` and installs the new files.
6. If the legacy unit is active and `CutoverConfirmed` is not true, it refuses with exit code 40 before stopping anything. Otherwise it stops the legacy unit, runs `docker compose -p ... -f ... --env-file ... up -d --remove-orphans --force-recreate`, polls localhost API and Web health endpoints, verifies `cloudflared` is still running, optionally probes `PublicHealthUrl`, disables the legacy unit, and prints `DEPLOY_OK=1` plus `docker compose ps`.
7. On failure it prints container logs and rolls back: `compose down --remove-orphans`; restarts the legacy unit if it was active; or if no legacy unit was active, restores the `.previous` Compose/env files and retries `compose up`, marking `ROLLBACK=...`. The legacy unit is not re-enabled automatically on rollback after it was disabled; verify and re-enable manually if needed.

`deploy.ps1` defaults to `aspire deploy --clear-cache` so Aspire does not persist deployment state after the operation; use `-NoClearCache` if you need state saved for diagnostics. `-SkipBuild` skips rebuilding images if archives are already present.

### 7. Verify

- Confirm `deploy.ps1` exits 0 and output contains `DEPLOY_OK=1`.
- Check remote status and logs:
  ```powershell
  ssh <user>@192.168.1.155 "sudo docker compose -p objectservice -f /opt/objectservice/docker-compose.yaml --env-file /opt/objectservice/.env ps && sudo docker compose -p objectservice -f /opt/objectservice/docker-compose.yaml --env-file /opt/objectservice/.env logs --tail=100"
  ```
  Adjust `RemoteDirectory`/project name and omit `sudo` if `UseSudo=false`.
- Check local health endpoints over SSH: `curl -fsS http://127.0.0.1:<WebHostPort>/health` and `http://127.0.0.1:<ApiHostPort>/health`.
- Check the public URL (`https://openloco.leftofzen.dev/`) if ingress is configured, and verify the tunnel process was not replaced (`pgrep -a cloudflared` / `systemctl status cloudflared` if it is a service).
- Verify the legacy unit is stopped/disabled (`systemctl is-active <LegacySystemdUnit>`), and the host files were preserved (`/data/loco.db` via `HostDataDirectory`).

### 8. Cutover data notes

- The container hardcodes `ConnectionStrings:SQLiteConnection=Data Source=/data/loco.db`, and `HostDataDirectory` is bind-mounted to `/data`. Before first cutover, ensure `HostDataDirectory` contains the existing `loco.db` (and any other runtime data files the API expects) and that `HostPaletteFile` is the existing palette PNG.
- If reusing the legacy data directory directly, stop the legacy service or otherwise avoid concurrent writers; if copying data, copy while the API is stopped and preserve ownership (`sudo cp -a`, then `chown -R`/set `ContainerUser`). Discovery prints `CANDIDATE_PATH` ownership and `DISCOVERED_LEGACY_DATABASE_PATH` to help.
- `ContainerUser` (default `1654:1654`) must be able to write `HostDataDirectory` and read `HostPaletteFile`. Preflight reports exact UID/GID and fails on insufficient permissions.
- The container serves HTTP on port 8080; TLS is terminated by the existing cloudflared tunnel. Forwarded headers are configured with loopback/private-network known proxies, and `ASPNETCORE_FORWARDEDHEADERS_ENABLED=false` avoids trusting arbitrary proxies.
- Only one web process may bind `WebHostPort`; if the legacy unit is active, cutover stops it first. If the port is already used by another process, preflight/cutover fails and rolls back.

### 9. Rollback

- **Automatic**: if cutover health checks or Compose startup fail, the runtime automatically stops the new containers and restarts the legacy unit (or restores `.previous` Compose/env files and re-runs Compose).
- **Manual rollback after a successful deploy**:
  1. SSH to the server and stop the Compose project:
     `sudo docker compose -p objectservice -f /opt/objectservice/docker-compose.yaml --env-file /opt/objectservice/.env down --remove-orphans`
  2. To return to the previous container version (if `.previous` files and old images are still present), restore `/opt/objectservice/.previous/docker-compose.yaml` and `.previous/.env` over the live files and run `up -d --remove-orphans`; otherwise redeploy the previous commit through `deploy.ps1` (which builds a new image tag).
  3. To restore the legacy service: `sudo systemctl enable --now <LegacySystemdUnit>` after stopping the containers (the legacy unit file is not deleted by deployment).

### 10. Troubleshooting

- **SSH auth denied / host unreachable**: run `discover.ps1` manually and check `ssh -v <user>@192.168.1.155`; verify `SshUser`, `SshPort`, `SshKeyPath`, `authorized_keys`, and that `ssh-agent` / `known_hosts` work in the same shell running `deploy.ps1`. `BatchMode=yes` is used, so interactive password prompts are not supported.
- **Sudo or Docker permission failure**: preflight reports `DOCKER_MODE` and passwordless sudo errors. Use `UseSudo=true` with passwordless sudo, or add the SSH user to the `docker` group and set `UseSudo=false` (and ensure paths are writable).
- **Legacy unit active and no confirmation (exit 40)**: pass `-ConfirmCutover` only after user approval.
- **Web port mismatch / cloudflared ingress**: update `WebHostPort` to match `CLOUDFLARED_CONFIG` `service: http://127.0.0.1:<port>` and `CloudflaredConfigPath`; if changing the ingress from HTTPS to HTTP or moving ports, update the existing config and restart/reload the existing tunnel service—never replace the tunnel.
- **Missing data or palette**: preflight fails if `HostDataDirectory` is missing, `loco.db` is absent, palette is missing, or permissions are wrong. Migrate/chown before retrying.
- **Health check timeout**: runtime prints container logs and rolls back. Check API logs for missing secrets/config or database migration errors; confirm `/health` is reachable locally on the server.
- **Aspire build warnings**: `NU1903` advisories from existing packages (e.g. YamlDotNet/SixLabors/Identity) are pre-existing; don't treat them as deployment failures.
- **`aspire` not found**: install the Aspire CLI and ensure it is on `PATH`; the repo uses Aspire 17.0.2 (`Aspire.Hosting.Docker` 17.0.2).
- **Cleanup of local secret files**: if a deploy was interrupted before runtime cleanup, delete `artifacts\aspire-deploy\.env.Production` (and `.env` in `artifacts\aspire-publish` if present); never commit `artifacts/`.
