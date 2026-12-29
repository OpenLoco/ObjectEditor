#!/bin/bash

# example usage:
# ./tag.sh 1.2.3

set -euo pipefail

# 1. Get the version from the first command-line argument
if [ -z "${1:-}" ]; then
    echo "Error: Please provide the version as the first argument." >&2
    exit 1
fi
version="$1"

# The release workflow (and the in-app updater) require a bare MAJOR.MINOR.PATCH
# version, so reject anything else before creating a commit or tag.
if ! [[ "$version" =~ ^[0-9]+\.[0-9]+\.[0-9]+$ ]]; then
    echo "Error: '$version' is not a valid version. Use MAJOR.MINOR.PATCH, e.g. 5.14.0." >&2
    exit 1
fi

# 2. Refuse to continue if the tag already exists, locally or on the remote.
#    Pushing a tag that already exists is a no-op, so without this check the
#    script would report success while no release workflow ever ran.
if git rev-parse -q --verify "refs/tags/$version" >/dev/null; then
    echo "Error: tag '$version' already exists locally. Delete it first with:" >&2
    echo "    git tag -d $version && git push origin :refs/tags/$version" >&2
    exit 1
fi

if [ -n "$(git ls-remote --tags origin "refs/tags/$version")" ]; then
    echo "Error: tag '$version' already exists on origin. Delete it first with:" >&2
    echo "    git push origin :refs/tags/$version" >&2
    exit 1
fi

echo "Building version $version"

# 3. Write the version to version.txt. This is purely to generate a commit on master for new version
echo "$version" > src/Core/Definitions/version.txt

# 4. Make a release commit
git add src/Core/Definitions/version.txt
git commit -m "prepare $version"
git push

# 5. Make a tag
git tag -a "$version" -m "tag $version"
git push origin "refs/tags/$version"

echo "Tagging complete! The release workflow will build the archives and open a draft release."
