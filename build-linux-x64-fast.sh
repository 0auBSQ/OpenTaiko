#!/usr/bin/env bash
set -euo pipefail

# Incremental framework-dependent build; the first build may copy content assets.
# Use build-linux-x64.sh for the self-contained release package.
repo_dir="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd -P)"
exec dotnet build "$repo_dir/OpenTaiko/OpenTaiko.csproj" --configuration Release -p:EnablePipeWireNative=true "$@"
