#!/usr/bin/env bash
set -euo pipefail

if [[ ${1:-} != --private-session ]]; then
	exec timeout 60s dbus-run-session -- bash "$0" --private-session
fi

directory=$(cd "$(dirname "$0")" && pwd)
runtime=$(mktemp -d)
server_pid=
manager_pid=
cleanup() {
	if [[ -n "$server_pid" ]]; then kill -CONT "$server_pid" 2>/dev/null || true; fi
	if [[ -n "$manager_pid" ]]; then kill "$manager_pid" 2>/dev/null || true; wait "$manager_pid" 2>/dev/null || true; fi
	if [[ -n "$server_pid" ]]; then kill "$server_pid" 2>/dev/null || true; wait "$server_pid" 2>/dev/null || true; fi
	rm -rf -- "$runtime"
}
trap cleanup EXIT
export XDG_RUNTIME_DIR="$runtime" PIPEWIRE_RUNTIME_DIR="$runtime" XDG_CONFIG_HOME="$runtime/config" XDG_STATE_HOME="$runtime/state"
unset PIPEWIRE_REMOTE PIPEWIRE_CORE
pipewire -c "$directory/pipewire-isolated.conf" >"$runtime/pipewire.log" 2>&1 &
server_pid=$!
deadline=$((SECONDS + 3))
until [[ -S "$runtime/pipewire-0" ]]; do
	if (( SECONDS >= deadline )) || ! kill -0 "$server_pid" 2>/dev/null; then
		cat "$runtime/pipewire.log" >&2
		exit 1
	fi
done
wireplumber -p policy >"$runtime/wireplumber.log" 2>&1 &
manager_pid=$!
deadline=$((SECONDS + 3))
until pw-metadata -n default 0 2>/dev/null | grep -q isolated-sink; do
	if (( SECONDS >= deadline )) || ! kill -0 "$manager_pid" 2>/dev/null; then
		cat "$runtime/pipewire.log" "$runtime/wireplumber.log" >&2
		exit 1
	fi
done
test_output="$directory/../bin/Debug/net10.0"
OPENTAIKO_TEST_STALLED_PIPEWIRE_PID="$server_pid" LD_LIBRARY_PATH="$test_output:$test_output/Libs/linux-x64${LD_LIBRARY_PATH:+:$LD_LIBRARY_PATH}" \
	dotnet test "$directory/../OpenTaiko.Tests.csproj" --no-build --no-restore --filter 'FullyQualifiedName~PipeWireCallbackStallTriggersSilentRecovery|FullyQualifiedName~PipeWireUnavailableAtStartupUsesSilentDevice' --nologo --verbosity normal