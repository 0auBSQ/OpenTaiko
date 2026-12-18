#!/usr/bin/env bash
set -euo pipefail

# Incremental framework-dependent build; the first build may copy content assets.
# Use build-linux-x64.sh for the self-contained release package.
# Add -p:EnablePipeWireNative=true to also build the experimental PipeWire output
# (needs the libpipewire-0.3 development files); see OpenTaiko/docs/PipeWire-experimental.md.
repo_dir="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd -P)"
exec dotnet build "$repo_dir/OpenTaiko/OpenTaiko.csproj" --configuration Release "$@"
