# Experimental PipeWire Output

This branch contains an incomplete Linux PipeWire output prototype. It is not ready for normal gameplay or distribution: audible playback, device changes, and rhythm-game synchronization have not been verified. The optional look-ahead limiter has not been implemented.

The normal BASS output remains the default. The Linux x64 release archive includes the native PipeWire bridge; using it requires a compatible system PipeWire library and running server. If they are unavailable, OpenTaiko falls back to BASS. The release bridge is built against Debian 12's PipeWire 0.3.65 and glibc 2.36.

For a local build with the prototype on Linux, install a C compiler, `pkg-config`, and PipeWire development headers, then build with:

```sh
dotnet build OpenTaiko/OpenTaiko.csproj --configuration Release -p:EnablePipeWireNative=true -m:32
```

The Linux settings menu offers an experimental PipeWire toggle. The device falls back to BASS if the native bridge or a running PipeWire stream is unavailable. If an established stream reports a terminal disconnect, the game attempts to reopen PipeWire, then BASS, and finally a silent device if neither can open. Automatic recovery after a silent fallback and physical device hotplug handling have not been verified. The title reports PipeWire's measured stream delay when available, rather than the requested quantum. This measurement is an estimate based on PipeWire timing information and is not a physical loopback measurement.

The prototype requests 48000 Hz and 32 stream frames by default, matching the lowest graph quantum observed in the target setup. When `pw-dump` identifies a USB sink with an explicit kernel playback-rate list, the audio menu offers those PCM rates, up to 768000 Hz. Other sink types, continuous ranges, missing `pw-dump`, or inaccessible device information do not produce guessed rate choices. Reopen the settings after changing the default output to refresh discovery.

When PipeWire exposes graph quantum limits, the menu offers latency requests in stream frames, derived from the current graph rate and allowed graph-quantum range. These are requests, not hardware buffer sizes. PipeWire may use a different quantum, resample, or keep the graph and hardware at a different rate. For example, 128 frames at 192000 Hz requests the same duration as 32 graph frames at 48000 Hz. Device-change handling and audible gameplay validation are still required.

The optional **Force shared PipeWire graph rate** setting is off by default. When enabled for PipeWire output, the stream asks PipeWire to force the shared graph to the selected stream rate while that stream is active. This can interrupt or resample other applications. PipeWire manages competing force-rate requests and chooses the last activated request; OpenTaiko does not reset or overwrite global metadata. The title shows the graph rate observed by the stream, which may differ from the requested rate or the physical DAC rate.

The force-rate bridge uses a versioned native entry point while retaining the legacy no-force entry point. The managed backend also requires the native disconnect-status entry point. If an older bridge is installed beside a newer executable, symbol lookup fails and normal BASS fallback is used. Publish the executable and native bridge from the same build.

On the isolated dummy graph, 32/48 kHz reported about 0.66 ms, compared with about 5.32 ms for 256/48 kHz. A forced 192 kHz graph at 128 stream frames reported about 0.65 ms. These are PipeWire stream estimates, not physical loopback measurements; the 32-frame default may underrun on a real device, so gameplay stability still needs checking and the menu allows larger requests.

The window title keeps the native format, for example `OpenTaiko Ver.0.7.0.20 - (Vulkan) - (PipeWire(1ms))`; the latency is PipeWire's stream estimate, not physical loopback latency.

The hardware-free graph-rate and request-latency test can be run with `bash OpenTaiko.Tests/Native/test-pipewire-force-rate.sh`. After building the Release tests, set `OPENTAIKO_TEST_MANAGED=1` to also exercise the managed device in that private server on Linux x64. The test needs PipeWire, WirePlumber, D-Bus, the PipeWire development headers, and a C compiler.

The integration tests are opt-in because they connect to the user's running audio server. They use a muted generated source:

```sh
OPENTAIKO_TEST_PIPEWIRE=1 dotnet test OpenTaiko.Tests/OpenTaiko.Tests.csproj --configuration Release --filter 'FullyQualifiedName~PipeWireDeviceTests|FullyQualifiedName~SoundDeviceFallbackTests' -p:EnablePipeWireNative=true -m:32
```