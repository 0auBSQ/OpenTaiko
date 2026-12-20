#!/usr/bin/env bash
# Builds the PipeWire bridge and adds it to a Linux release archive: add-pipewire-bridge.sh OpenTaiko.Linux.x64.zip
# Needs a C compiler, pkg-config, the PipeWire development headers (0.3.50 or later) and zip.
set -euo pipefail

archive="$(realpath "$1")"
source_dir="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd -P)/FDK/src/03.Sound/PipeWire"
work_dir="$(mktemp -d)"
trap 'rm -rf "$work_dir"' EXIT

mkdir "$work_dir/publish"
# shellcheck disable=SC2046
cc -std=c11 -O2 -Wall -Wextra -Werror -fPIC -shared -Wl,-z,defs "$source_dir/pipewire_output.c" \
	-o "$work_dir/publish/libopentaiko-pipewire.so" $(pkg-config --cflags --libs libpipewire-0.3)
cd "$work_dir"
zip "$archive" publish/libopentaiko-pipewire.so
