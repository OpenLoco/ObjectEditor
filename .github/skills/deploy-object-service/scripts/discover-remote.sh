#!/usr/bin/env bash
# Read-only discovery for deploying the Object Service to an Ubuntu server.
# Prints server facts only; it never modifies services, files, Docker, or cloudflared.
set -uo pipefail

LEGACY_UNIT="${1:-objectservice.service}"
REMOTE_DIR="${2:-/opt/objectservice}"
CLOUDFLARED_PROCESS="${3:-cloudflared}"
CLOUDFLARED_CONFIG_HINT="${4:-}"

section() { printf '\n=== %s ===\n' "$1"; }
kv() { printf '%s=%s\n' "$1" "$2"; }

SUDO_AVAILABLE=0
if command -v sudo >/dev/null 2>&1 && sudo -n true >/dev/null 2>&1; then
	SUDO_AVAILABLE=1
fi

as_root() {
	if [ "$SUDO_AVAILABLE" = "1" ]; then
		sudo -n "$@"
	else
		"$@"
	fi
}

redact() {
	sed -E \
		-e 's#(https?://)[^/@[:space:]]+@#\1[REDACTED]@#g' \
		-e 's/([Tt][Oo][Kk][Ee][Nn]=)[^&[:space:]]+/\1[REDACTED]/g' \
		-e 's/([Pp][Aa][Ss][Ss][Ww][Oo][Rr][Dd]=)[^&[:space:]]+/\1[REDACTED]/g' \
		-e 's/([Ss][Ee][Cc][Rr][Ee][Tt]=)[^&[:space:]]+/\1[REDACTED]/g'
}

section "Host"
kv SSH_USER "$(id -un)"
kv SSH_GROUPS "$(id -Gn)"
kv HOSTNAME "$(hostname 2>/dev/null || true)"
OS_PRETTY=""
if [ -r /etc/os-release ]; then
	OS_PRETTY="$(. /etc/os-release 2>/dev/null; printf '%s' "${PRETTY_NAME:-}")"
fi
kv OS_PRETTY_NAME "$OS_PRETTY"
kv KERNEL "$(uname -sr 2>/dev/null || true)"
kv PASSWORDLESS_SUDO "$SUDO_AVAILABLE"

section "Tools"
for tool in docker systemctl curl base64 mktemp install pgrep stat df awk dirname id grep sleep ss ufw sudo; do
	if command -v "$tool" >/dev/null 2>&1; then
		kv "TOOL_${tool}" 1
	else
		kv "TOOL_${tool}" 0
	fi
done

section "Docker"
DOCKER_MODE="none"
DOCKER_CMD=()
if command -v docker >/dev/null 2>&1; then
	kv DOCKER_BIN "$(command -v docker)"
	kv DOCKER_VERSION "$(docker --version 2>/dev/null || true)"
	if docker info >/dev/null 2>&1; then
		DOCKER_MODE="user"
		DOCKER_CMD=(docker)
	elif [ "$SUDO_AVAILABLE" = "1" ] && sudo -n docker info >/dev/null 2>&1; then
		DOCKER_MODE="sudo"
		DOCKER_CMD=(sudo -n docker)
	fi
	kv DOCKER_MODE "$DOCKER_MODE"
	if [ "$DOCKER_MODE" = "none" ]; then
		kv DOCKER_DAEMON_REACHABLE 0
	else
		kv DOCKER_DAEMON_REACHABLE 1
		kv DOCKER_COMPOSE_VERSION "$("${DOCKER_CMD[@]}" compose version 2>/dev/null || true)"
		echo "--- docker containers ---"
		"${DOCKER_CMD[@]}" ps -a --format '{{.Names}}\t{{.Image}}\t{{.Status}}\t{{.Ports}}' 2>&1 | redact | head -n 30 || true
		echo "--- docker compose projects ---"
		"${DOCKER_CMD[@]}" compose ls 2>&1 | redact | head -n 20 || true
	fi
else
	kv DOCKER_MODE none
fi

section "Legacy systemd service candidates"
LEGACY_EXISTS=0
DERIVED_DATA_DIR=""
DERIVED_PALETTE=""
DERIVED_DB=""

if command -v systemctl >/dev/null 2>&1; then
	RELATED_UNITS="$({
		systemctl list-unit-files --type=service --no-legend 2>/dev/null | awk '{print $1}'
		systemctl list-units --type=service --all --no-legend 2>/dev/null | awk '{print $1}'
	} | grep -Ei 'object.?service|loco' | sort -u | tr '\n' ' ' || true)"
	kv RELATED_SYSTEMD_UNITS "$RELATED_UNITS"

	units=()
	if [ -n "$LEGACY_UNIT" ]; then
		units+=("$LEGACY_UNIT")
	fi
	for unit in $RELATED_UNITS; do
		if [ "$unit" != "$LEGACY_UNIT" ]; then
			units+=("$unit")
		fi
	done

	for unit in "${units[@]}"; do
		load_state="$(as_root systemctl show -p LoadState --value "$unit" 2>/dev/null || echo unknown)"
		if [ "$load_state" = "not-found" ] || [ "$load_state" = "unknown" ] || [ -z "$load_state" ]; then
			echo "UNIT $unit EXISTS=0"
			continue
		fi

		if [ "$unit" = "$LEGACY_UNIT" ]; then
			LEGACY_EXISTS=1
		fi
		echo "UNIT $unit EXISTS=1 LOAD_STATE=$load_state"
		systemctl show -p ActiveState -p SubState -p UnitFileState -p FragmentPath -p WorkingDirectory -p MainPID -p EnvironmentFiles -p ExecStart "$unit" 2>/dev/null | redact | sed 's/^/  /'

		env_files="$(as_root systemctl show -p EnvironmentFiles --value "$unit" 2>/dev/null || true)"
		for env_file in $(printf '%s\n' "$env_files" | grep -oE '/[^ ;}]+' | sort -u); do
			echo "  ENV_FILE unit=$unit path=$env_file"
			if as_root test -r "$env_file"; then
				echo "  ENV_FILE_KEYS=$(as_root awk -F= '/^[[:space:]]*[A-Za-z_][A-Za-z0-9_]*[[:space:]]*=/{gsub(/^[[:space:]]+/, "", $1); print $1}' "$env_file" 2>/dev/null | sort -u | tr '\n' ' ')"
				for key in ASPNETCORE_URLS ASPNETCORE_HTTP_PORTS HTTP_PORTS URLS DOTNET_URLS ObjectService__RootFolder ObjectService__PaletteMapFile ObjectService__ShowScalar ObjectService__EnableFileWatcher ConnectionStrings__SQLiteConnection AdminUser__Email AdminUser__Username; do
					value="$(as_root grep -E "^[[:space:]]*${key}=" "$env_file" 2>/dev/null | tail -n 1 | sed -E 's/^[^=]*=//; s/^"//; s/"$//; s/^'"'"'//; s/'"'"'$//')"
					if [ -n "$value" ]; then
						case "$key" in
							ConnectionStrings__SQLiteConnection)
								value="$(printf '%s' "$value" | sed -E 's/([Pp][Aa][Ss][Ss][Ww][Oo][Rr][Dd]=)[^;]+/\1[REDACTED]/g')"
								db_path="$(printf '%s' "$value" | sed -nE 's/.*[Dd]ata[[:space:]]+[Ss]ource=([^;]+).*/\1/p' | head -n 1)"
								if [ -n "$db_path" ]; then
									DERIVED_DB="$db_path"
								fi
								;;
							ObjectService__RootFolder)
								DERIVED_DATA_DIR="$value"
								;;
							ObjectService__PaletteMapFile)
								DERIVED_PALETTE="$value"
								;;
						esac
						echo "  ENV_${key}=${value}"
					fi
				done
				for key in JwtSettings__Key AdminUser__Password; do
					if as_root grep -Eq "^[[:space:]]*${key}=" "$env_file" 2>/dev/null; then
						echo "  ENV_${key}_PRESENT=1"
					else
						echo "  ENV_${key}_PRESENT=0"
					fi
				done
			else
				echo "  ENV_FILE_READABLE=0"
			fi
		done
	done
else
	kv RELATED_SYSTEMD_UNITS ""
fi

section "cloudflared tunnel"
pids="$(pgrep -x "$CLOUDFLARED_PROCESS" 2>/dev/null || true)"
kv CLOUDFLARED_PROCESS "$CLOUDFLARED_PROCESS"
kv CLOUDFLARED_PIDS "$(printf '%s' "$pids" | tr '\n' ' ')"
config_candidates=()
if [ -n "$CLOUDFLARED_CONFIG_HINT" ]; then
	config_candidates+=("$CLOUDFLARED_CONFIG_HINT")
fi
for pid in $pids; do
	user="$(ps -o user= -p "$pid" 2>/dev/null | tr -d ' ' || true)"
	echo "CLOUDFLARED_PROCESS pid=$pid user=${user:-unknown}"
	cmdline="$(as_root cat "/proc/$pid/cmdline" 2>/dev/null | tr '\0' '\n' || true)"
	prev=""
	while IFS= read -r arg; do
		[ -z "$arg" ] && continue
		if [ "$prev" = "--config" ] || [ "$prev" = "-c" ]; then
			config_candidates+=("$arg")
		fi
		case "$arg" in
			--config=*) config_candidates+=("${arg#--config=}") ;;
		esac
		prev="$arg"
	done <<< "$cmdline"
done
config_candidates+=("/etc/cloudflared/config.yml" "/etc/cloudflared/config.yaml")
for glob_cfg in /root/.cloudflared/config.yml /root/.cloudflared/config.yaml /home/*/.cloudflared/config.yml /home/*/.cloudflared/config.yaml; do
	if [ -f "$glob_cfg" ] || [ -L "$glob_cfg" ]; then
		config_candidates+=("$glob_cfg")
	fi
done

SUGGEST_WEB_PORT=""
SUGGEST_INGRESS_SCHEME=""
declare -A seen_cfg=()
for cfg in "${config_candidates[@]}"; do
	[ -n "$cfg" ] || continue
	if [ -n "${seen_cfg[$cfg]+x}" ]; then
		continue
	fi
	seen_cfg[$cfg]=1
	if ! as_root test -f "$cfg"; then
		continue
	fi
	echo "CLOUDFLARED_CONFIG $cfg"
	as_root grep -nE '^[[:space:]]*(hostname|service|path):' "$cfg" 2>/dev/null | redact | head -n 40 | sed 's/^/  /'
	while IFS= read -r line; do
		url="$(printf '%s' "$line" | sed -E 's/^[[:space:]]*service:[[:space:]]*//; s/[[:space:]]+$//')"
		url="${url%\"}"
		url="${url#\"}"
		url="${url%\'}"
		url="${url#\'}"
		if [[ "$url" =~ ^(https?)://([^/:[:space:]]+):([0-9]+) ]]; then
			scheme="${BASH_REMATCH[1]}"
			host="${BASH_REMATCH[2]}"
			port="${BASH_REMATCH[3]}"
			echo "  INGRESS_SERVICE scheme=$scheme host=$host port=$port"
			if [ -z "$SUGGEST_WEB_PORT" ] && [[ "$host" =~ ^(localhost|127[.]0[.]0[.]1|\[::1\])$ ]]; then
				SUGGEST_WEB_PORT="$port"
				SUGGEST_INGRESS_SCHEME="$scheme"
			fi
		else
			echo "  INGRESS_SERVICE value=$(printf '%s' "$url" | redact)"
		fi
	done < <(as_root grep -E '^[[:space:]]*service:' "$cfg" 2>/dev/null | head -n 20 || true)
done
if [ -z "$pids" ]; then
	kv CLOUDFLARED_RUNNING 0
else
	kv CLOUDFLARED_RUNNING 1
fi

section "Listening TCP ports and firewall"
if command -v ss >/dev/null 2>&1; then
	echo "--- ss -ltn ---"
	ss -ltn 2>/dev/null | head -n 60 || true
fi
if [ "$SUDO_AVAILABLE" = "1" ] && command -v ufw >/dev/null 2>&1; then
	echo "--- ufw status ---"
	sudo -n ufw status 2>/dev/null | head -n 20 || true
fi

section "Server paths and permissions"
for path in "$REMOTE_DIR" "$REMOTE_DIR/data" "$REMOTE_DIR/config"; do
	if as_root test -e "$path"; then
		echo "PATH $path $(as_root stat -Lc 'type=%F owner=%U(%u):%G(%g) mode=%a' "$path" 2>/dev/null || true)"
	else
		echo "PATH $path MISSING"
	fi
done

candidate_paths=()
[ -n "$DERIVED_DATA_DIR" ] && candidate_paths+=("$DERIVED_DATA_DIR")
[ -n "$DERIVED_DB" ] && candidate_paths+=("$DERIVED_DB")
[ -n "$DERIVED_PALETTE" ] && candidate_paths+=("$DERIVED_PALETTE")
candidate_paths+=("$REMOTE_DIR/data/loco.db" "$REMOTE_DIR/config/palette.png")
declare -A seen_path=()
for path in "${candidate_paths[@]}"; do
	[ -n "$path" ] || continue
	if [ -n "${seen_path[$path]+x}" ]; then
		continue
	fi
	seen_path[$path]=1
	if as_root test -e "$path"; then
		echo "CANDIDATE_PATH path=$path $(as_root stat -Lc 'type=%F owner=%U(%u):%G(%g) mode=%a' "$path" 2>/dev/null || true)"
	fi
done

SUGGEST_HOST_DATA_DIR=""
SUGGEST_HOST_PALETTE_FILE=""
if [ -n "$DERIVED_DATA_DIR" ] && as_root test -f "$DERIVED_DATA_DIR/loco.db"; then
	SUGGEST_HOST_DATA_DIR="$DERIVED_DATA_DIR"
fi
if [ -z "$SUGGEST_HOST_DATA_DIR" ] && as_root test -f "$REMOTE_DIR/data/loco.db"; then
	SUGGEST_HOST_DATA_DIR="$REMOTE_DIR/data"
fi
if [ -n "$DERIVED_PALETTE" ] && as_root test -f "$DERIVED_PALETTE"; then
	SUGGEST_HOST_PALETTE_FILE="$DERIVED_PALETTE"
fi
if [ -z "$SUGGEST_HOST_PALETTE_FILE" ] && as_root test -f "$REMOTE_DIR/config/palette.png"; then
	SUGGEST_HOST_PALETTE_FILE="$REMOTE_DIR/config/palette.png"
fi

section "Discovery summary hints"
kv SUGGESTED_SSH_USER "$(id -un)"
if [ "$SUDO_AVAILABLE" = "1" ]; then
	kv SUGGESTED_USE_SUDO true
else
	kv SUGGESTED_USE_SUDO false
fi
kv SUGGESTED_CONTAINER_USER "1654:1654"
if [ -n "$SUGGEST_WEB_PORT" ]; then
	kv SUGGESTED_WEB_HOST_PORT "$SUGGEST_WEB_PORT"
	kv SUGGESTED_INGRESS_SCHEME "$SUGGEST_INGRESS_SCHEME"
fi
if [ -n "$SUGGEST_HOST_DATA_DIR" ]; then
	kv SUGGESTED_HOST_DATA_DIR "$SUGGEST_HOST_DATA_DIR"
fi
if [ -n "$SUGGEST_HOST_PALETTE_FILE" ]; then
	kv SUGGESTED_HOST_PALETTE_FILE "$SUGGEST_HOST_PALETTE_FILE"
fi
if [ -n "$DERIVED_DB" ]; then
	kv DISCOVERED_LEGACY_DATABASE_PATH "$DERIVED_DB"
fi
if [ "$LEGACY_EXISTS" = "1" ]; then
	kv SUGGESTED_LEGACY_SYSTEMD_UNIT "$LEGACY_UNIT"
fi
kv SUGGESTED_REMOTE_DIRECTORY "$REMOTE_DIR"
kv SUGGESTED_CLOUDFLARED_PROCESS_NAME "$CLOUDFLARED_PROCESS"
