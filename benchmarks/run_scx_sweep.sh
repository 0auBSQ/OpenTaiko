#!/usr/bin/env bash
set -uo pipefail

repo_root=$(cd -- "$(dirname -- "${BASH_SOURCE[0]}")/.." && pwd)
cd "$repo_root"

use_gamemoderun=0
positionals=()
while (($#)); do
  case "$1" in
    --gamemoderun)
      use_gamemoderun=1
      ;;
    -h|--help)
      printf 'Usage: %s [--gamemoderun] [baseline.json] [output-directory]\n' "$0"
      exit 0
      ;;
    *)
      positionals+=("$1")
      ;;
  esac
  shift
done
if ((${#positionals[@]} > 2)); then
  echo "Too many positional arguments. Use --help for usage." >&2
  exit 2
fi

baseline=${positionals[0]:-"$HOME/opentaiko-benchmark-1p.json"}
output_dir=${positionals[1]:-"$HOME/opentaiko-scx-$(date +%Y%m%d-%H%M%S)"}

if (( use_gamemoderun )) && ! command -v gamemoderun >/dev/null 2>&1; then
  echo "--gamemoderun was requested, but gamemoderun is not installed or not in PATH." >&2
  exit 1
fi

if [[ ! -s "$baseline" ]]; then
  printf 'Missing baseline: %s\n' "$baseline" >&2
  exit 1
fi

if ! dotnet build OpenTaiko/OpenTaiko.csproj --configuration Release; then
  echo "Could not build the Release benchmark binary; no scheduler changes were made." >&2
  exit 1
fi

if [[ ! -r /etc/default/scx ]]; then
  echo "Cannot read /etc/default/scx to verify the configured scheduler." >&2
  exit 1
fi
# shellcheck disable=SC1091
source /etc/default/scx

configured_scheduler=${SCX_SCHEDULER##*/}
configured_scheduler=${configured_scheduler#scx_}
service_state=$(systemctl is-active scx.service 2>/dev/null || true)
loader_status=$(scxctl get 2>&1 || true)
loader_status_lower=$(printf '%s' "$loader_status" | tr '[:upper:]' '[:lower:]')
initial_ops=$(cat /sys/kernel/sched_ext/root/ops 2>/dev/null || true)
initial_scheduler=${initial_ops%%_*}
loader_scheduler_started=0
service_was_active=0

if [[ "$service_state" == "active" ]]; then
  if [[ -z "$configured_scheduler" || ( "$initial_ops" != "$configured_scheduler" && "$initial_ops" != "${configured_scheduler}_"* ) ]]; then
    printf 'Active scheduler (%s) does not match /etc/default/scx (%s); refusing to continue.\n' \
      "${initial_ops:-none}" "${configured_scheduler:-unset}" >&2
    exit 1
  fi
  if [[ "$loader_status_lower" != *"no scx scheduler running"* ]]; then
    echo "Both scx.service and scx_loader report a running scheduler; refusing to switch ownership." >&2
    exit 1
  fi
  service_was_active=1
elif [[ "$service_state" == "inactive" || "$service_state" == "failed" ]]; then
  if [[ -n "$initial_ops" ]]; then
    if [[ "$loader_status_lower" == *"no scx scheduler running"* || "$loader_status_lower" != *"$initial_scheduler"* ]]; then
      printf 'Kernel scheduler (%s) is not confirmed as loader-managed; refusing to switch it.\n' \
        "$initial_ops" >&2
      exit 1
    fi
    loader_scheduler_started=1
  elif [[ "$loader_status_lower" != *"no scx scheduler running"* ]]; then
    echo "scx_loader reports a running scheduler, but the kernel has no active ops; refusing to continue." >&2
    exit 1
  fi
else
  printf 'Unexpected scx.service state: %s\n' "${service_state:-unknown}" >&2
  exit 1
fi

if ! supported_schedulers=$(scxctl list | python3 -c \
  'import json,sys; print("\n".join(name for name in json.loads(sys.stdin.read().split(": ", 1)[1]) if name != "eevdf"))') \
  || [[ -z "$supported_schedulers" ]]; then
  echo "Could not read the supported sched-ext scheduler list." >&2
  exit 1
fi

schedulers=""
while IFS= read -r scheduler; do
  [[ -n "$scheduler" ]] || continue
  if command -v "scx_$scheduler" >/dev/null 2>&1; then
    schedulers+="${scheduler}"$'\n'
  else
    printf 'Skipping %s: executable scx_%s is not installed.\n' \
      "$scheduler" "$scheduler" >&2
  fi
done <<< "$supported_schedulers"
schedulers=${schedulers%$'\n'}
if [[ -z "$schedulers" ]]; then
  echo "No installed sched-ext scheduler executables were found." >&2
  exit 1
fi

wait_for_scheduler() {
  local expected=$1
  local active_ops
  for ((attempt = 0; attempt < 100; attempt++)); do
    active_ops=$(cat /sys/kernel/sched_ext/root/ops 2>/dev/null || true)
    if [[ "$active_ops" == "$expected" || "$active_ops" == "${expected}_"* ]]; then
      return 0
    fi
    sleep 0.1
  done
  return 1
}

if ! sudo -v; then
  echo "Could not authenticate for scx.service management." >&2
  exit 1
fi

mkdir -p "$output_dir"

cleanup() {
  local exit_code=$?
  trap - EXIT INT TERM
  sudo scxctl stop >/dev/null 2>&1 || true
  if (( service_was_active )); then
    if sudo systemctl start scx.service; then
      printf '\nRestored configured scheduler: %s\n' "$configured_scheduler"
    else
      printf '\nFailed to restore configured scheduler: %s\n' "$configured_scheduler" >&2
      exit_code=1
    fi
  elif [[ -n "$initial_ops" ]]; then
    if sudo scxctl start --sched "$initial_scheduler" && wait_for_scheduler "$initial_scheduler"; then
      printf '\nRestored loader-managed scheduler: %s\n' "$initial_scheduler"
    else
      printf '\nFailed to restore loader-managed scheduler: %s\n' "$initial_scheduler" >&2
      exit_code=1
    fi
  else
    printf '\nRestored inactive scx.service state.\n'
  fi
  exit "$exit_code"
}
trap cleanup EXIT INT TERM

if (( service_was_active )); then
  if ! sudo systemctl stop scx.service; then
    echo "Could not stop scx.service; no benchmarks were started." >&2
    exit 1
  fi
fi

while IFS= read -r scheduler; do
  [[ -n "$scheduler" ]] || continue
  printf '\n=== %s ===\n' "$scheduler"

  if (( loader_scheduler_started )); then
    action=switch
  else
    action=start
  fi
  if ! sudo scxctl "$action" --sched "$scheduler" 2>&1 | tee "$output_dir/$scheduler-$action.log"; then
    active_ops=$(cat /sys/kernel/sched_ext/root/ops 2>/dev/null || true)
    if [[ -n "$active_ops" ]]; then
      loader_scheduler_started=1
    else
      loader_scheduler_started=0
    fi
    printf '%s failed; skipping %s\n' "$action" "$scheduler" >&2
    continue
  fi
  loader_scheduler_started=1

  if ! wait_for_scheduler "$scheduler"; then
    active_ops=$(cat /sys/kernel/sched_ext/root/ops 2>/dev/null || true)
    printf 'Expected %s, kernel reports %s; skipping benchmark.\n' \
      "$scheduler" "${active_ops:-none}" >&2
    continue
  fi

  benchmark_args=(
    --backend vulkan
    --cpu-load 2
    --no-build
    --compare "$baseline"
    --ignore-config-hash
    --output "$output_dir/$scheduler.json"
    --html-report "$output_dir/$scheduler.html"
  )
  if (( use_gamemoderun )); then
    benchmark_args+=(--gamemoderun)
  fi
  if ! python3 benchmarks/gameplay_benchmark.py "${benchmark_args[@]}" \
    2>&1 | tee "$output_dir/$scheduler.log"; then
    printf 'Benchmark failed for %s; see %s\n' \
      "$scheduler" "$output_dir/$scheduler.log" >&2
  fi
done <<< "$schedulers"

if ! python3 benchmarks/summarize_scx_sweep.py "$output_dir"; then
  echo "Could not create the aggregate scheduler comparison." >&2
fi

printf '\nReports: %s\n' "$output_dir"