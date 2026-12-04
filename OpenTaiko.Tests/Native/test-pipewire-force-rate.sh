#!/usr/bin/env bash
set -eu

if [[ ${1:-} != --private-session ]]; then
	exec timeout 15s dbus-run-session -- bash "$0" --private-session
fi

directory=$(cd "$(dirname "$0")" && pwd)
runtime=$(mktemp -d)
server_pid=
manager_pid=
cleanup() {
	if [[ -n "$manager_pid" ]]; then kill "$manager_pid" 2>/dev/null || true; wait "$manager_pid" 2>/dev/null || true; fi
	if [[ -n "$server_pid" ]]; then kill "$server_pid" 2>/dev/null || true; wait "$server_pid" 2>/dev/null || true; fi
	rm -rf -- "$runtime"
}
trap cleanup EXIT
export XDG_RUNTIME_DIR="$runtime" PIPEWIRE_RUNTIME_DIR="$runtime" XDG_CONFIG_HOME="$runtime/config" XDG_STATE_HOME="$runtime/state"
unset PIPEWIRE_REMOTE PIPEWIRE_CORE
cc -Wall -Wextra -Werror "$directory/PipeWireForceRateTest.c" "$directory/../../FDK/src/03.Sound/PipeWire/pipewire_output.c" $(pkg-config --cflags --libs libpipewire-0.3) -o "$runtime/test"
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
"$runtime/test" || { cat "$runtime/pipewire.log" "$runtime/wireplumber.log" >&2; exit 1; }
if [[ ${OPENTAIKO_TEST_MANAGED:-0} == 1 ]]; then
	test_output="$directory/../bin/Release/net10.0"
	OPENTAIKO_TEST_PIPEWIRE_FORCE_RATE=1 LD_LIBRARY_PATH="$test_output:$test_output/Libs/linux-x64${LD_LIBRARY_PATH:+:$LD_LIBRARY_PATH}" \
		dotnet test "$directory/../OpenTaiko.Tests.csproj" --configuration Release --no-build --no-restore --filter FullyQualifiedName~PipeWireCanRequestLowLatencyGraphRate -m:32 --nologo
fi
if [[ -n ${OPENTAIKO_TEST_LEGACY_BRIDGE:-} ]]; then
	test_output="$directory/../bin/Release/net10.0"
	legacy_output="$runtime/legacy-tests"
	mkdir -p "$legacy_output"
	cp -a "$test_output/." "$legacy_output/"
	cp "$OPENTAIKO_TEST_LEGACY_BRIDGE" "$legacy_output/libopentaiko-pipewire.so"
	OPENTAIKO_TEST_PIPEWIRE_LEGACY_BRIDGE=1 LD_LIBRARY_PATH="$legacy_output:$legacy_output/Libs/linux-x64${LD_LIBRARY_PATH:+:$LD_LIBRARY_PATH}" \
		dotnet vstest "$legacy_output/OpenTaiko.Tests.dll" --TestCaseFilter:FullyQualifiedName~LegacyBridgeMissingVersionedEntryPointFailsBeforeCallback
fi
if [[ -n ${OPENTAIKO_TEST_OLD_STATUS_BRIDGE:-} ]]; then
	test_output="$directory/../bin/Release/net10.0"
	legacy_output="$runtime/old-status-tests"
	mkdir -p "$legacy_output"
	cp -a "$test_output/." "$legacy_output/"
	cp "$OPENTAIKO_TEST_OLD_STATUS_BRIDGE" "$legacy_output/libopentaiko-pipewire.so"
	OPENTAIKO_TEST_PIPEWIRE_OLD_STATUS_BRIDGE=1 LD_LIBRARY_PATH="$legacy_output:$legacy_output/Libs/linux-x64${LD_LIBRARY_PATH:+:$LD_LIBRARY_PATH}" \
		dotnet vstest "$legacy_output/OpenTaiko.Tests.dll" --TestCaseFilter:FullyQualifiedName~OlderBridgeWithoutDisconnectStatusIsRejected
fi
if [[ ${OPENTAIKO_TEST_MANAGED:-0} == 1 ]]; then
	OPENTAIKO_TEST_PRIVATE_PIPEWIRE_PID="$server_pid" LD_LIBRARY_PATH="$test_output:$test_output/Libs/linux-x64${LD_LIBRARY_PATH:+:$LD_LIBRARY_PATH}" \
		dotnet test "$directory/../OpenTaiko.Tests.csproj" --configuration Release --no-build --no-restore --filter FullyQualifiedName~PipeWireDisconnectTriggersDeviceRecovery -m:32 --nologo
else
	cc -Wall -Wextra -Werror "$directory/PipeWireDisconnectTest.c" "$directory/../../FDK/src/03.Sound/PipeWire/pipewire_output.c" $(pkg-config --cflags --libs libpipewire-0.3) -o "$runtime/disconnect-test"
	"$runtime/disconnect-test" "$server_pid"
fi