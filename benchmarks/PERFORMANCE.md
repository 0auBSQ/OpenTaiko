# Performance findings

The renderer and gameplay changes aim to reduce work without lowering visual
quality, changing notes, or altering gameplay timing.

## What changed

- Unrotated sprites can bypass an identity rotation matrix when the existing
  floating-point transform is exactly equivalent. Rotated or unusual values
  retain the original path.
- Ordinary sprites no longer send a noise-time shader uniform when the noise
  effect is disabled.
- The Open World Memories mod-icon activity no longer creates 16 temporary Lua
  lookup tables per player on each draw. Icon ordering and fallback selection
  are preserved. Two unused drum-UI arrays were removed as well.

These changes reduce CPU/driver work and Lua allocation pressure. That creates
more time for the rest of each frame and may reduce garbage-collection pressure;
it does not guarantee a higher minimum FPS under every system load.

## Measured example

On an AMD Radeon RX 9070 XT, Mesa RADV through ANGLE/Vulkan, the real autoplay
benchmark used the bundled Katharsis Oni chart at a 1280x720 viewport, with two
CPU load workers, a fixed 60 FPS virtual clock, hidden window, VSync off, and
GPU completion synchronization. Each result below is the median of three runs,
each with 900 warmup and 1,800 measured frames. The baseline already included
the sprite changes; these numbers compare the mod-icon/unused-array change only.

| Workload | Mean frame time before | Mean after | p99 before | p99 after | 1% low before | 1% low after |
| --- | ---: | ---: | ---: | ---: | ---: | ---: |
| One player | 0.409 ms | 0.395 ms | 0.696 ms | 0.652 ms | 768 | 793 |
| Two players | 0.636 ms | 0.616 ms | 0.941 ms | 0.908 ms | 682 | 683 |

These FPS figures are **uncapped benchmark throughput**, not what a monitor
displays. They are specific to this machine, chart, skin, settings, and run
conditions. The two-player 1% low was essentially unchanged, and the maximum
frame time was slightly worse in that run. Repeated runs are necessary before
attributing small tail changes to an optimization.

Separately, 1080p synthetic sprite scenes with 2,000 draws and two CPU workers
showed roughly 12–18% lower median submission time in many unrotated scenes for
the identity-rotation fast path. All tested final framebuffer hashes matched
across original and optimized runs on ANGLE/OpenGL and ANGLE/Vulkan. Those
microbenchmark gains are not whole-game FPS gains.

## Validation and next measurement

### First-roll compilation experiment

Optimized diagnostic profiling on the RX 9070 XT traced a recurring roughly
5 ms CPU-bound frame to the first drumroll at 49.41 seconds in Katharsis.
Preparing the roll-processing methods during game-stage activation, without
executing them, reduced that first-use stall. Preparation runs once per process
and is skipped on runtimes without dynamic code support. It moves compilation
work into loading; it does not remove that work or change note execution.

Normal Release Vulkan runs used 1280x720, two CPU-load workers, 900 warmup and
1,800 measured frames. The input-allocation experiment was not included.
These are medians of per-run metrics, not pooled samples:

| Workload | Mean before / after | p99 before / after | Maximum before / after | 1% low before / after |
| --- | ---: | ---: | ---: | ---: |
| 1P, final three-run comparison | 0.391 / 0.384 ms | 0.635 / 0.607 ms | 5.402 / 2.654 ms | 883 / 971 |
| 2P, three runs per side | 0.602 / 0.592 ms | 0.873 / 0.849 ms | 5.748 / 2.788 ms | 767 / 906 |

An earlier five-run 1P comparison also reduced the maximum from 5.467 to
2.671 ms, while p99 was essentially unchanged. The worst-frame improvement held
when measurement order was reversed. These measurements disable tiered JIT;
visible gameplay with normal runtime tiering, other charts, and other hardware
still need validation. This addresses a particular first-use compilation stall,
not all rendering spikes or input latency.

The mod-icon selection test exercises original ordering and fallback behavior
over thousands of combinations, including duplicate and missing optional enum
values. Matrix tests cover random and extreme scales; sprite benchmarks check
rendered hashes across multiple scenes and aspect ratios. The benchmark reports
make future before/after iterations reproducible; see [README.md](README.md).

The hidden OpenGL/XWayland run on the test machine was limited to about 56 FPS,
unlike Vulkan, so its FPS figures must not be compared directly with Vulkan.
Visible, VSync-on play with MangoHud frame-time logging under the user's actual
background workload is still needed to verify real minimum-FPS improvements.