# Rendering benchmark

## Start here: gameplay or kernel testing

Run these commands from the repository root. For a whole-game performance test
or a Linux kernel comparison, this is the only script you need:

1. On the first kernel, run both `kernel-a` commands. Wait for them to finish;
	they create the baseline reports in `/tmp`.
2. Reboot into the other kernel, then run the matching `kernel-b` commands. Do
	not start these until both baseline reports exist.

```sh
# First time only (or after dependency changes):
dotnet restore OpenTaiko/OpenTaiko.csproj

# FIRST kernel: create 1P and 2P baselines. No --compare on these commands.
python3 benchmarks/gameplay_benchmark.py --backend vulkan --cpu-load 2 --output /tmp/kernel-a-1p.json
python3 benchmarks/gameplay_benchmark.py --backend vulkan --difficulties 3,3 --cpu-load 2 --output /tmp/kernel-a-2p.json

# Reboot into the other kernel FIRST. Then compare with the saved baselines.
python3 benchmarks/gameplay_benchmark.py --backend vulkan --cpu-load 2 --compare /tmp/kernel-a-1p.json --output /tmp/kernel-b-1p.json
python3 benchmarks/gameplay_benchmark.py --backend vulkan --difficulties 3,3 --cpu-load 2 --compare /tmp/kernel-a-2p.json --output /tmp/kernel-b-2p.json
```

It builds the Release game automatically, runs the bundled Katharsis chart for
one player, and prints a readable result table. Keep the chart, settings, and
system load the same between runs. The JSON files preserve full samples for
later analysis. If a baseline file is missing, the script stops before building
and tells you to create it with the FIRST-kernel command, without `--compare`.

**Which script?** `gameplay_benchmark.py` tests whole-game autoplay and kernels.
`run_matrix.py` tests batches of synthetic sprite-rendering scenes.
`render_benchmark.py` is the lower-level runner for one sprite profile; you
usually do not need it directly.
`__pycache__/` contains generated Python bytecode; ignore it.

## Gameplay benchmark options

`gameplay_benchmark.py` loads a chart through the normal song list and runs
autoplay using the game's fixed-step virtual clock. It measures the game loop,
including update, gameplay drawing, and swap, without video readback or encoding.
By default it also waits for GPU completion at the end of each frame. It starts
hidden, mutes audio, disables VSync, and does not save benchmark configuration.

```sh
python3 benchmarks/gameplay_benchmark.py --backend vulkan --cpu-load 2 --output /tmp/gameplay-before.json
# For a code comparison, change the code, then repeat with identical options:
python3 benchmarks/gameplay_benchmark.py --backend vulkan --cpu-load 2 --repeats 5 --compare /tmp/gameplay-before.json --output /tmp/gameplay-after.json --fail-on-regression
python3 benchmarks/gameplay_benchmark.py --backend vulkan --difficulties 3,3 --cpu-load 2 --output /tmp/gameplay-two-player.json
python3 benchmarks/gameplay_benchmark.py --backend opengl --pipelined --output /tmp/gameplay-pipelined.json
```

`--fail-on-regression` requires `--compare` and exits nonzero if any median metric
in either submission or result regresses, including frame-budget overruns or
managed allocations. Use repeated runs and identical conditions; this strict
gate intentionally rejects a mixed result instead of trading a worse tail for a
better mean.

The command prints a compact table with mean and p99 frame times, maximum frame
time, average benchmark throughput, and 1% low throughput. `--output` saves the
full JSON report, including per-frame samples and the OS/kernel version. Use
`--json-stdout` to print the full JSON instead of the table.

Add `--html-report /tmp/kernel-a.html` to export a standalone HTML report with
an interactive per-frame graph and a color-coded frame-time timeline. Hover for
exact values, click legend entries to toggle runs, drag to zoom, and reset with
the button or a double-click. On an after-run, it overlays the baseline and
current traces. The report bundles uPlot 1.6.32 under the MIT license and includes
the full license notice, so it works offline. This is not a call-stack
flamegraph; the benchmark does not collect stack samples. For frame-time metrics
lower is better; for FPS metrics higher is better.

Example:

```sh
python3 benchmarks/gameplay_benchmark.py --backend vulkan --cpu-load 2 --compare /tmp/kernel-a-1p.json --output /tmp/kernel-b-1p.json --html-report /tmp/kernel-b-1p.html
```

Open the resulting `.html` file in a browser to inspect the graph and hover a
timeline bar to see that frame's time.

To compare saved scheduler sweeps side by side without rerunning benchmarks,
pass their output directories to `compare_scx_sweeps.py` (the first directory is
the percentage-change reference):

```sh
python3 benchmarks/compare_scx_sweeps.py \
	"$HOME/opentaiko-scx-before" \
	"$HOME/opentaiko-scx-after" \
	"$HOME/opentaiko-scx-gamemode" \
	--output "$HOME/opentaiko-scx-comparison.html"
```

The standalone HTML compares matching schedulers' GPU-synced mean/p99 frame
times, average throughput, and 1% lows. It refuses to combine folders with
different workload settings, charts, renderers, or actual viewports. It also
checks consistency between scheduler reports within each folder.

## Linux sched_ext scheduler sweeps

`run_scx_sweep.sh` benchmarks installed sched_ext schedulers against the same
one-player baseline. It requires Linux sched_ext, `scxctl`, systemd, and sudo
access because it switches the host scheduler. It stops an active
`scx.service` or switches a loader-managed scheduler while running, then attempts
to restore the original service/scheduler state on exit. It builds the Release
benchmark binary before making scheduler changes. Do not run it while another
tool is managing the scheduler.

```sh
benchmarks/run_scx_sweep.sh /tmp/kernel-a-1p.json "$HOME/opentaiko-scx-after"
# To test GameMode as a separate variable:
benchmarks/run_scx_sweep.sh --gamemoderun /tmp/kernel-a-1p.json "$HOME/opentaiko-scx-gamemode"
```

The runner stores per-scheduler JSON, HTML, and log files in the output
directory, then writes aggregate CSV and Markdown summaries. `--gamemoderun`
records whether GameMode was requested; keep it consistent unless it is the
variable being tested. Comparisons across kernel boots intentionally allow a
different `Config.ini` file hash only when `--ignore-config-hash` is used; chart
and workload settings must still match.

The kernel is not part of the workload fingerprint, so comparisons across
kernel boots are allowed; chart, settings, viewport, and renderer must still
match. FPS values are uncapped benchmark throughput, not displayed FPS.

The default chart is the bundled Katharsis chart in the Release output. Use
`--chart /absolute/path/song.tja` for a chart in the configured song list.
`--difficulties` selects one to five players; each value is a difficulty index
from 0 to 4. Set `--frames`, `--warmup`, `--virtual-fps`, `--width`, `--height`,
`--repeats`, and `--cpu-load` to control the workload. Warmup advances the chart:
the defaults measure 30 seconds after 15 seconds of virtual playback at 60 FPS.
The run fails if the chart ends before all requested frames are measured.

JSON reports retain every sampled frame, mean/p50/p95/p99/max frame time,
throughput in FPS, 1% low (FPS derived from the mean of the slowest 1% of frames),
and a max-frame FPS equivalent computed as `1000 / MaxMs`. That reciprocal is not
measured throughput. Reports also include frame-budget overruns and game-thread
managed allocations.
The `submission` section stops timing after swap; `result` includes the optional
GPU-completion wait. Reports include requested size, actual viewport, chart and
configuration hashes, and graphics renderer. Comparisons reject incompatible
settings, chart/configuration fingerprints, renderers, or viewports. Keep skin
assets, song assets, and system conditions unchanged when comparing: these are
not all fingerprinted. Song enumeration can update caches, metadata, or generated
song IDs in the configured song folders, so use a separate test installation for
libraries you do not want touched.

If the workload settings and chart match but the `Config.ini` file hash differs,
`--ignore-config-hash` allows the comparison while retaining the other compatibility
checks. Use it only when you understand the config difference; this option cannot
verify that changed config values have no effect on rendering.

**These are not displayed FPS measurements.** The virtual clock does not pace
playback in real time; `--gpu-sync` serializes GPU work, and even `--pipelined`
uses a hidden VSync-off window. Results may be throttled by a compositor or vary
with system load. Use these numbers to compare identical controlled workloads,
then verify actual frame pacing, VSync and 1% lows during normal visible play.
The benchmark does not capture gameplay pixels or verify full gameplay behavior.

## Sprite microbenchmark

`render_benchmark.py` runs deterministic, offscreen sprite workloads through the real
OpenTaiko GLES renderer. On Linux it tests ANGLE over Vulkan and ANGLE over OpenGL
(the latter through X11/XWayland). A working graphical session, the .NET SDK, the
native ANGLE libraries, and restored NuGet dependencies are required.

From the repository root:

```sh
python3 benchmarks/run_matrix.py --output-dir /tmp/render-matrix-before
# Make the change being evaluated, then:
python3 benchmarks/run_matrix.py --baseline-dir /tmp/render-matrix-before --output-dir /tmp/render-matrix-after
```

The matrix runs 640x360 idle, 1080p idle, and 1080p with two CPU load workers,
on both backends. It refuses to overwrite an existing report. Use `--backend`,
`--repeats`, `--frames`, `--warmup`, and `--jit` to adjust the matrix.

To run or compare one profile:

```sh
python3 benchmarks/render_benchmark.py --output /tmp/render-before.json
# Make the change being evaluated, then:
python3 benchmarks/render_benchmark.py --compare /tmp/render-before.json --output /tmp/render-after.json
python3 -m unittest discover -s benchmarks/tests -p 'test_render_benchmark.py'
```

The runner builds a Release binary by default, uses a hidden graphics self-test
process, and saves raw chronological frame samples and summaries as JSON. It does
not update the user's installed OpenTaiko. `--no-build` uses the existing Release
binary. Each run verifies that all scenes produced nonblank frames and that
repeated image hashes agree. Comparison rejects changed framebuffer hashes,
graphics contexts, or workload settings.

Useful options:

```sh
python3 benchmarks/render_benchmark.py --backend vulkan --repeats 5 --output /tmp/vulkan.json
python3 benchmarks/render_benchmark.py --width 1920 --height 1080 --draws 2000 --frames 300 --cpu-load 2 --output /tmp/loaded.json
python3 benchmarks/render_benchmark.py --jit default --warmup 500 --output /tmp/tiered-jit.json
python3 benchmarks/render_benchmark.py --compare /tmp/render-before.json --max-p99-regression 20 --output /tmp/gated.json
```

The default disables tiered compilation for consistent fully optimized JIT
comparisons. `--jit default` uses normal runtime tiering and can include JIT
transitions; it must only be compared with the same setting. `--cpu-load` starts
the requested number of CPU-intensive worker processes for the duration of the
run. Run one benchmark at a time and minimize other load when comparing results.

Scenes cover ordinary, mixed-blend, rotated, noise, song-object, camera-changing,
gradient, cropped/flipped, and negative/zero-scale sprites. They record p50/p95/p99
CPU submission and CPU-to-GPU-completion times, maximum completion time, counts
over 120/60/30 FPS budgets, allocations, collections, and individual frame times.
Summary statistics are medians of the per-run percentiles, not pooled samples.

The GPU is synchronized with `glFinish` once per measured frame. This makes the
workloads comparable but changes GPU queueing and excludes presentation, audio,
chart logic, asset loading, and the rest of gameplay. These results are not actual
gameplay FPS or proof of a minimum-FPS improvement. Pixel hashes cover the final
frame of each deterministic scene, not all possible content. The optional p99 gate
can be sensitive to machine load; use repeated runs and a suitable tolerance.