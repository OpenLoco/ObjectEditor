#!/bin/bash

# example usage:
# ./build_object_service.sh 1.2.3

# 1. Get the version from the first command-line argument
if [ -z "$1" ]; then
    echo "Error: Please provide the version as the first argument."
    exit 1
fi
version="$1"

echo "Building version $version"

# Publishes the API for the Linux systemd deployment. Aspire orchestrates local
# development; deployment publishing (e.g. `aspire publish`) is not yet wired up.
dotnet publish src/Service/ObjectService.Api/ObjectService.Api.csproj -c Release -p:PublishSingleFile=true -p:Version=$version --self-contained --runtime linux-x64

echo "Build and packaging complete!"
