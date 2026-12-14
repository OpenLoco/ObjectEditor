#!/bin/bash

# example usage:
# ./tag.sh 1.2.3

# 1. Get the version from the first command-line argument
if [ -z "$1" ]; then
    echo "Error: Please provide the version as the first argument."
    exit 1
fi
version="$1"

# The release workflow (and the in-app updater) require a bare MAJOR.MINOR.PATCH
# version, so reject anything else before creating a commit or tag.
if ! [[ "$version" =~ ^[0-9]+\.[0-9]+\.[0-9]+$ ]]; then
    echo "Error: '$version' is not a valid version. Use MAJOR.MINOR.PATCH, e.g. 5.14.0."
    exit 1
fi

echo "Building version $version"

# 2. Write the version to version.txt. This is purely to generate a commit on master for new version
echo "$version" > Definitions/version.txt

# 3. Make a release commit
git add Definitions/version.txt
git commit -m "prepare $version"
git push

## 4. Make a tag
git tag -a "$version" -m "tag $version"
git push --tags

echo "Tagging complete!"
