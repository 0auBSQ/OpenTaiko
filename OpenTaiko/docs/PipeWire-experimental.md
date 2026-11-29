# Experimental PipeWire Output

This branch contains an incomplete Linux PipeWire output prototype. It is not ready for normal gameplay or distribution: audible playback, device changes, and rhythm-game synchronization have not been verified. The optional look-ahead limiter has not been implemented.

The normal BASS output remains the default. To build the prototype on Linux, install a C compiler, `pkg-config`, and PipeWire development headers, then build with:

```sh
dotnet build OpenTaiko/OpenTaiko.csproj --configuration Release -p:EnablePipeWireNative=true -m:32
```

The Linux settings menu offers an experimental PipeWire toggle. The device falls back to BASS if the native bridge or a running PipeWire stream is unavailable. The title reports PipeWire's measured stream delay when available, rather than the requested quantum. This measurement is an estimate based on PipeWire timing information and is not a physical loopback measurement.

## ALSA Output

The Linux audio device type also offers ALSA. Its output device list comes from ALSA, and the sample-rate and buffer choices are tested against the selected device for stereo S16 playback. The `default` device uses the system ALSA configuration, which may be PipeWire, PulseAudio, or another plugin. Plugins can resample and buffer audio after the ALSA stream; direct hardware devices may be busy or block other applications.

The window title shows the negotiated ALSA stream rate, total buffer frames, period frames, ALSA-reported delay, and the number of underrun or suspend recoveries. The delay is reported by the selected ALSA device or plugin and may not include the full physical output latency. A successful capability probe only means the parameters are accepted; it does not guarantee glitch-free playback. Increase the buffer if recoveries occur.

ALSA output is experimental. Muted BASS-to-ALSA tests passed using the default PipeWire-backed device at 48000 Hz / 256 frames and 192000 Hz / 128 frames, but underrun recovery was observed. Audible gameplay, disconnects, and timing against a physical loopback have not been verified. This is separate from the unfinished look-ahead limiter.

The prototype requests 48000 Hz and 32 stream frames by default, matching the lowest graph quantum observed in the target setup. When `pw-dump` identifies an ALSA USB sink with an explicit kernel playback-rate list, the audio menu offers those PCM rates, up to 768000 Hz. Other sink types, continuous ranges, missing `pw-dump`, or inaccessible device information do not produce guessed rate choices. Reopen the settings after changing the default output to refresh discovery.

When PipeWire exposes graph quantum limits, the menu offers latency requests in stream frames, derived from the current graph rate and allowed graph-quantum range. These are requests, not a list of supported ALSA hardware buffer sizes. PipeWire may use a different quantum, resample, or keep the graph and hardware at a different rate. For example, 128 frames at 192000 Hz requests the same duration as 32 graph frames at 48000 Hz. Device-change handling and audible gameplay validation are still required.

The optional **Force shared PipeWire graph rate** setting is off by default. When enabled for PipeWire output, the stream asks PipeWire to force the shared graph to the selected stream rate while that stream is active. This can interrupt or resample other applications. PipeWire manages competing force-rate requests and chooses the last activated request; OpenTaiko does not reset or overwrite global metadata. The title shows the graph rate observed by the stream, which may differ from the requested rate or the physical DAC rate.

On the isolated dummy graph, 32/48 kHz reported about 0.66 ms, compared with about 5.32 ms for 256/48 kHz. A forced 192 kHz graph at 128 stream frames reported about 0.65 ms. These are PipeWire stream estimates, not physical loopback measurements; the 32-frame default may underrun on a real device, so gameplay stability still needs checking and the menu allows larger requests.

The hardware-free graph-rate and request-latency test can be run with `bash OpenTaiko.Tests/Native/test-pipewire-force-rate.sh`. After building the Release tests, set `OPENTAIKO_TEST_MANAGED=1` to also exercise the managed device in that private server on Linux x64. The test needs PipeWire, WirePlumber, D-Bus, the PipeWire development headers, and a C compiler.

The integration tests are opt-in because they connect to the user's running audio server. They use a muted generated source:

```sh
OPENTAIKO_TEST_PIPEWIRE=1 dotnet test OpenTaiko.Tests/OpenTaiko.Tests.csproj --configuration Release --filter 'FullyQualifiedName~PipeWireDeviceTests|FullyQualifiedName~SoundDeviceFallbackTests' -p:EnablePipeWireNative=true -m:32
```