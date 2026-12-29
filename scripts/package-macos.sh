#!/usr/bin/env bash
# Assembles a macOS .app bundle from a self-contained ObjectEditor publish directory and
# archives it for distribution. Used by both build.sh (local builds) and the release workflow.
#
# Signing: ad-hoc by default so locally-built bundles launch on the build machine. Set
# MACOS_SIGN_IDENTITY to a Developer ID identity (installed in the keychain) for distribution
# signing. When MACOS_NOTARY_APPLE_ID, MACOS_NOTARY_TEAM_ID and MACOS_NOTARY_PASSWORD are also
# set the bundle is notarized and stapled before it is archived.
set -euo pipefail

script_dir="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
repo_root="$(cd "$script_dir/.." && pwd)"

app_name="ObjectEditor"
updater_name="ObjectEditorUpdater"
bundle_name="$app_name.app"
bundle_id="com.openloco.objecteditor"
# .NET 10 supports macOS 15 and newer.
min_macos_version="15.0"
icon_path="$repo_root/src/Editor/Desktop.Gui/Assets/loco_icon.icns"

version=""
rid=""
publish_dir=""
output=""

usage() {
    cat <<EOF
Usage: $(basename "$0") --version <x.y.z> --rid <osx-x64|osx-arm64> --publish-dir <dir> [options]

Options:
  --version <version>     Version stamped into Info.plist and the archive name (required)
  --rid <rid>             Runtime identifier, osx-x64 or osx-arm64 (required)
  --publish-dir <dir>     Self-contained publish folder containing $app_name and $updater_name (required)
  --output <file.zip>     Destination archive (default: artifacts/object-editor-<version>-<rid>.zip)
  --icon <file.icns>      Apple icon file (default: $icon_path)
  --bundle-id <id>        CFBundleIdentifier (default: $bundle_id)
  --min-os <version>      LSMinimumSystemVersion (default: $min_macos_version)
  -h, --help              Show this help

Environment:
  MACOS_SIGN_IDENTITY     Developer ID signing identity; defaults to ad-hoc signing ("-")
  MACOS_NOTARY_APPLE_ID   Apple ID for optional notarization
  MACOS_NOTARY_TEAM_ID    Team ID for optional notarization
  MACOS_NOTARY_PASSWORD   App-specific password for optional notarization
EOF
}

die() {
    echo "Error: $*" >&2
    exit 1
}

while [[ $# -gt 0 ]]; do
    case "$1" in
        --version) version="${2:-}"; shift 2 ;;
        --rid) rid="${2:-}"; shift 2 ;;
        --publish-dir) publish_dir="${2:-}"; shift 2 ;;
        --output) output="${2:-}"; shift 2 ;;
        --icon) icon_path="${2:-}"; shift 2 ;;
        --bundle-id) bundle_id="${2:-}"; shift 2 ;;
        --min-os) min_macos_version="${2:-}"; shift 2 ;;
        -h|--help) usage; exit 0 ;;
        *) die "Unknown argument \"$1\". Run with --help for usage." ;;
    esac
done

[[ -n "$version" ]] || die "--version is required."
[[ -n "$rid" ]] || die "--rid is required."
[[ -n "$publish_dir" ]] || die "--publish-dir is required."

if [[ ! "$version" =~ ^[0-9]+\.[0-9]+\.[0-9]+(-[0-9A-Za-z.-]+)?(\+[0-9A-Za-z.-]+)?$ ]]; then
    die "\"$version\" is not a valid semantic version (expected eg 5.14.0)."
fi

# Apple's CFBundleShortVersionString/CFBundleVersion only accept digits and dots.
base_version="${version%%-*}"
base_version="${base_version%%+*}"

case "$rid" in
    osx-x64) expected_arch="x86_64" ;;
    osx-arm64) expected_arch="arm64" ;;
    *) die "--rid must be osx-x64 or osx-arm64 (got \"$rid\")." ;;
esac

[[ -d "$publish_dir" ]] || die "Publish directory \"$publish_dir\" does not exist."
publish_dir="$(cd "$publish_dir" && pwd)"
[[ -f "$publish_dir/$app_name" ]] || die "Publish directory is missing $app_name."
[[ -f "$publish_dir/$updater_name" ]] || die "Publish directory is missing $updater_name."

[[ -f "$icon_path" ]] || die "macOS icon \"$icon_path\" is missing."
if [[ "$(head -c 4 "$icon_path")" != "icns" ]]; then
    die "\"$icon_path\" is not a valid Apple icon (missing 'icns' header)."
fi

if [[ -z "$output" ]]; then
    output="$repo_root/artifacts/object-editor-$version-$rid.zip"
fi
mkdir -p "$(dirname "$output")"
output="$(cd "$(dirname "$output")" && pwd)/$(basename "$output")"

is_macos=false
if [[ "$(uname -s)" == "Darwin" ]]; then
    is_macos=true
fi

stage_dir="$(mktemp -d)"
cleanup() {
    rm -rf "$stage_dir"
}
trap cleanup EXIT

write_info_plist() {
    local destination="$1"

    cat > "$destination" <<EOF
<?xml version="1.0" encoding="UTF-8"?>
<!DOCTYPE plist PUBLIC "-//Apple//DTD PLIST 1.0//EN" "http://www.apple.com/DTDs/PropertyList-1.0.dtd">
<plist version="1.0">
<dict>
	<key>CFBundleDevelopmentRegion</key>
	<string>en</string>
	<key>CFBundleDisplayName</key>
	<string>Object Editor</string>
	<key>CFBundleExecutable</key>
	<string>$app_name</string>
	<key>CFBundleIconFile</key>
	<string>loco_icon</string>
	<key>CFBundleIdentifier</key>
	<string>$bundle_id</string>
	<key>CFBundleInfoDictionaryVersion</key>
	<string>6.0</string>
	<key>CFBundleName</key>
	<string>$app_name</string>
	<key>CFBundlePackageType</key>
	<string>APPL</string>
	<key>CFBundleShortVersionString</key>
	<string>$base_version</string>
	<key>CFBundleVersion</key>
	<string>$base_version</string>
	<key>LSApplicationCategoryType</key>
	<string>public.app-category.developer-tools</string>
	<key>LSMinimumSystemVersion</key>
	<string>$min_macos_version</string>
	<key>NSHighResolutionCapable</key>
	<true/>
	<key>NSPrincipalClass</key>
	<string>NSApplication</string>
</dict>
</plist>
EOF
}

bundle_root="$stage_dir/bundle"
bundle_dir="$bundle_root/$bundle_name"

echo "Assembling $bundle_name ($rid, version $version)"
mkdir -p "$bundle_dir/Contents/MacOS" "$bundle_dir/Contents/Resources"

# The publish folder already contains the self-contained .NET runtime and native dependencies;
# copying all of it keeps the bundle launchable without any files installed elsewhere.
cp -R "$publish_dir"/. "$bundle_dir/Contents/MacOS/"
chmod +x "$bundle_dir/Contents/MacOS/$app_name" "$bundle_dir/Contents/MacOS/$updater_name"

printf 'APPL????' > "$bundle_dir/Contents/PkgInfo"
cp "$icon_path" "$bundle_dir/Contents/Resources/loco_icon.icns"
write_info_plist "$bundle_dir/Contents/Info.plist"

if command -v plutil >/dev/null 2>&1; then
    plutil -lint "$bundle_dir/Contents/Info.plist"
else
    echo "Note: plutil is unavailable; skipping Info.plist lint."
fi

# Verify the main binary is a 64-bit Mach-O executable for the requested architecture.
binary="$bundle_dir/Contents/MacOS/$app_name"
magic="$(od -An -tx1 -N4 "$binary" | tr -d ' \n')"
case "$magic" in
    cffaedfe|feedfacf) ;;
    *) die "$binary is not a 64-bit Mach-O executable (magic: $magic)." ;;
esac

if command -v lipo >/dev/null 2>&1; then
    arches="$(lipo -archs "$binary")"
    if [[ " $arches " != *" $expected_arch "* ]]; then
        die "$binary contains architectures \"$arches\", expected $expected_arch for $rid."
    fi
    echo "Verified architecture via lipo: $arches"
elif command -v file >/dev/null 2>&1; then
    description="$(file -b "$binary")"
    if [[ "$description" != *"$expected_arch"* ]]; then
        die "$binary describes as \"$description\", expected $expected_arch for $rid."
    fi
    echo "Verified architecture via file: $description"
else
    echo "Warning: lipo/file are unavailable; unable to verify the $expected_arch architecture."
fi

if [[ "$is_macos" == true ]] && command -v codesign >/dev/null 2>&1; then
    sign_identity="${MACOS_SIGN_IDENTITY:--}"
    if [[ -z "$sign_identity" ]]; then
        sign_identity="-"
    fi

    if [[ "$sign_identity" == "-" ]]; then
        echo "Ad-hoc signing $bundle_name"
        codesign --force --deep --sign - "$bundle_dir"
    else
        echo "Signing $bundle_name with identity \"$sign_identity\""
        codesign --force --deep --options runtime --timestamp --sign "$sign_identity" "$bundle_dir"
    fi

    codesign --verify --deep --strict --verbose=2 "$bundle_dir"
    echo "Verified code signature"
else
    echo "Note: codesign is unavailable (non-macOS host); skipping signing."
fi

if [[ "$is_macos" == true ]] && [[ -n "${MACOS_NOTARY_APPLE_ID:-}" && -n "${MACOS_NOTARY_TEAM_ID:-}" && -n "${MACOS_NOTARY_PASSWORD:-}" ]]; then
    notarize_zip="$stage_dir/$bundle_name-notarize.zip"
    echo "Submitting $bundle_name for notarization"
    ditto -c -k --sequesterRsrc --keepParent "$bundle_dir" "$notarize_zip"
    xcrun notarytool submit "$notarize_zip" \
        --apple-id "$MACOS_NOTARY_APPLE_ID" \
        --team-id "$MACOS_NOTARY_TEAM_ID" \
        --password "$MACOS_NOTARY_PASSWORD" \
        --wait
    xcrun stapler staple "$bundle_dir"
    xcrun stapler validate "$bundle_dir"
    rm -f "$notarize_zip"
fi

rm -f "$output"
if command -v ditto >/dev/null 2>&1; then
    ditto -c -k --sequesterRsrc --keepParent "$bundle_dir" "$output"
else
    echo "Note: ditto is unavailable; falling back to zip (executable modes may not be recorded)."
    zip_symlink_flag=""
    probe_dir="$stage_dir/zip-probe"
    mkdir -p "$probe_dir"
    echo probe > "$probe_dir/file.txt"
    if (cd "$probe_dir" && zip -q -y probe.zip file.txt >/dev/null 2>&1); then
        zip_symlink_flag="-y"
    fi
    (cd "$bundle_root" && zip -r -q $zip_symlink_flag "$output" "$bundle_name")
fi

if command -v unzip >/dev/null 2>&1; then
    entries="$(unzip -Z1 "$output")"
    for entry in \
        "$bundle_name/Contents/Info.plist" \
        "$bundle_name/Contents/PkgInfo" \
        "$bundle_name/Contents/MacOS/$app_name" \
        "$bundle_name/Contents/MacOS/$updater_name" \
        "$bundle_name/Contents/Resources/loco_icon.icns"; do
        if ! grep -Fxq "$entry" <<< "$entries"; then
            die "Archive \"$output\" is missing required entry \"$entry\"."
        fi
    done
    echo "Verified archive layout"
fi

echo "Created $output"
