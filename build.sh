#!/usr/bin/env bash

# example usage:
# ./build.sh 1.2.3
#
# Produces all release archives in ./artifacts:
#   object-editor-<version>-win-x64.zip
#   object-editor-<version>-linux-x64.tar
#   object-editor-<version>-osx-x64.zip     (ObjectEditor.app)
#   object-editor-<version>-osx-arm64.zip   (ObjectEditor.app)

# immediately abort script on error
set -euo pipefail

# Define color variables for readability; tput fails when there is no terminal (eg CI), so fall back to no color.
if command -v tput > /dev/null 2>&1 && [ -n "${TERM:-}" ]; then
    FG_BLUE=$(tput setaf 39 2> /dev/null || true)
    FG_GREEN=$(tput setaf 46 2> /dev/null || true)
    RESET=$(tput sgr0 2> /dev/null || true)
else
    FG_BLUE=""
    FG_GREEN=""
    RESET=""
fi

# Always operate from the repository root, regardless of where the script is invoked from
cd "$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"

# 1. Get the version from the first command-line argument
if [ -z "${1:-}" ]; then
    echo "Error: Please provide the version as the first argument, eg ./build.sh 1.2.3"
    exit 1
fi

version="$1"

if [[ ! "$version" =~ ^[0-9]+\.[0-9]+\.[0-9]+(-[0-9A-Za-z.-]+)?(\+[0-9A-Za-z.-]+)?$ ]]; then
    echo "Error: \"$version\" is not a valid semantic version (expected eg 1.2.3)."
    exit 1
fi

# read .net version from csproj file
framework=$(grep -m1 '<TargetFramework>' src/Editor/Desktop.Gui/Desktop.Gui.csproj | sed 's/.*<TargetFramework>\(.*\)<\/TargetFramework>.*/\1/')

if [ -z "$framework" ]; then
    echo "Error: Unable to determine the target framework from src/Editor/Desktop.Gui/Desktop.Gui.csproj."
    exit 1
fi

echo "=== Building Object Editor v${FG_BLUE}$version${RESET} for ${FG_BLUE}$framework${RESET} ==="

# 2. Write the version to version.txt. This is read by the UI to know the current version.
echo "$version" > src/Core/Definitions/version.txt

artifacts_dir="artifacts"
artifacts_root="$(pwd)/$artifacts_dir"
mkdir -p "$artifacts_root"

publish_rid() {
    local rid="$1"
    local editor_out="src/Editor/Desktop.Gui/bin/Release/$framework/$rid/publish"
    local updater_out="src/Editor/Desktop.GuiUpdater/bin/Release/$framework/$rid/publish"

    echo "Building the ${FG_BLUE}Editor${RESET} ($rid)"
    dotnet publish src/Editor/Desktop.Gui/Desktop.Gui.csproj -c Release -p:WarningLevel=0 -p:PublishSingleFile=true -p:PublishTrimmed=true -p:Version="$version" --self-contained --runtime "$rid"

    echo "Building the ${FG_BLUE}Updater${RESET} ($rid)"
    dotnet publish src/Editor/Desktop.GuiUpdater/Desktop.GuiUpdater.csproj -c Release -p:PublishSingleFile=true -p:Version="$version" --self-contained --runtime "$rid"

    # Copy updater into the editor publish folder
    cp -R "$updater_out"/. "$editor_out"/

    # Debug symbols are not needed by end users but inflate the archives by ~100MB.
    find "$editor_out" -name '*.pdb' -delete
}

build_windows() {
    local rid="win-x64"
    local publish="src/Editor/Desktop.Gui/bin/Release/$framework/$rid/publish"
    local archive="$artifacts_root/object-editor-$version-$rid.zip"

    publish_rid "$rid"

    echo "Zipping ${FG_BLUE}$rid${RESET}"
    rm -f "$archive"
    (cd "$publish" && zip -r -q "$archive" .)
}

build_linux() {
    local rid="linux-x64"
    local publish="src/Editor/Desktop.Gui/bin/Release/$framework/$rid/publish"
    local archive="$artifacts_root/object-editor-$version-$rid.tar"

    publish_rid "$rid"

    echo "Packaging ${FG_BLUE}$rid${RESET}"
    chmod +x "$publish/ObjectEditor" "$publish/ObjectEditorUpdater"
    rm -f "$archive"
    tar -jcf "$archive" -C "$publish" .
}

build_macos() {
    local rid="$1"
    local publish="src/Editor/Desktop.Gui/bin/Release/$framework/$rid/publish"
    local archive="$artifacts_root/object-editor-$version-$rid.zip"

    publish_rid "$rid"

    echo "Creating ${FG_BLUE}macOS .app bundle ($rid)${RESET}"
    ./scripts/package-macos.sh --version "$version" --rid "$rid" --publish-dir "$publish" --output "$archive"
}

build_windows
build_linux
build_macos "osx-x64"
build_macos "osx-arm64"

echo "=== Build and packaging ${FG_GREEN}complete${RESET}! Artifacts are in ${FG_BLUE}$artifacts_dir${RESET} ==="
ls -1 "$artifacts_root"/object-editor-* 2> /dev/null || true
