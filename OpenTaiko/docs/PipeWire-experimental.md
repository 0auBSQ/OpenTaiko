# Experimental PipeWire Output

Linux users can select the experimental PipeWire backend in audio settings. BASS continues to decode and mix audio while PipeWire pulls directly from the mixer for output. BASS remains the default when PipeWire is disabled and the fallback if PipeWire cannot open.

The Linux x64 release archive includes the native bridge, so players do not need a compiler or PipeWire development headers. The backend requires a compatible system PipeWire library and a running server.

To build the native bridge locally on Linux, install a C compiler, `pkg-config`, and PipeWire development headers, then run:

```sh
dotnet build OpenTaiko/OpenTaiko.csproj --configuration Release -p:EnablePipeWireNative=true -m:32
```

The audio settings let you select an output sink, stream rate, and requested latency in frames. If an established stream disconnects or stops completing audio callbacks for more than two seconds (longer for very large buffers), OpenTaiko tries PipeWire again. If it cannot reopen, the game continues on BASS's silent device instead of opening another system audio output. Startup uses the same silent fallback when PipeWire is unavailable. While silent, OpenTaiko probes the configured output in the background after five seconds, backing off to ten, twenty, and at most thirty seconds after failed probes. Only one probe runs at a time; it uses silence without touching the BASS mixer or forcing the shared graph rate. A successful probe triggers restoration through the normal device-rebuild path, preserving the playback timer and restoring active sound positions. Failed probes do not rebuild the mixer or block the game thread. The final successful rebuild can still briefly pause the game, and if the device fails again between the probe and rebuild, silent fallback resumes. Opening a native stream requires an actual completed audio callback, not just a connected state. Isolated tests cover managed playback, disconnect recovery, and a frozen server. The title reports PipeWire's stream-delay estimate when available; this is not total gameplay latency or a physical loopback measurement.

PipeWire backend, output, stream rate, force-rate, and quantum changes are applied in Settings after a short debounce; leaving the menu is not required. The audio device is rebuilt in place and the menu reports whether the requested backend was activated.

Outputs with identical descriptions have short, distinct labels; the settings preview shows the full device description, USB connection path when available, and PipeWire node name. When a sink has a unique USB path and audio profile, OpenTaiko saves that combination and resolves the current node name at startup. This distinguishes identical devices that do not report unique serial numbers, but changing USB ports or hub topology may require selecting the output again. Existing node-name selections remain supported; virtual outputs without USB metadata use their node names.

An explicitly selected output is fixed for the OpenTaiko PipeWire stream and cannot be moved with external audio controls; select **System default** if you prefer the session manager or an external tool to route it. PipeWire will not move that stream to another sink. If the selected output cannot be opened, OpenTaiko continues silently rather than routing audio to an unrelated device.

The default request is 48 kHz and 32 frames. Rate choices are shown only when `pw-dump` identifies an ALSA USB sink and its explicit PCM playback rates can be read from `/proc/asound`. Graph-rate and quantum choices are shown only when PipeWire exposes those limits. These are stream requests, not hardware buffer settings; PipeWire may resample or use a different graph rate and quantum.

The optional **Force shared PipeWire graph rate** setting is off by default. When enabled for PipeWire output, the stream asks PipeWire to force the shared graph to the selected stream rate while that stream is active. This can interrupt or resample other applications. PipeWire manages competing force-rate requests and chooses the last activated request; OpenTaiko does not reset or overwrite global metadata. The title shows the graph rate observed by the stream, which may differ from the requested rate or the physical DAC rate.

The force-rate bridge uses a versioned native entry point while retaining the legacy no-force entry point. The managed backend also requires the native disconnect-status entry point. If an older bridge is installed beside a newer executable, symbol lookup fails and silent BASS fallback is used. Publish the executable and native bridge from the same build.

In one SMSL USB device comparison, PipeWire reported 3.33 ms downstream graph latency at 192 kHz / 256 frames, while BASS reported 8.00 ms at 48 kHz / 256 frames. The rates differ, so this is indicative rather than a like-for-like latency test. Treat the backend as experimental and test it with your own device before relying on it for gameplay.

The hardware-free graph-rate and request-latency test can be run with `bash OpenTaiko.Tests/Native/test-pipewire-force-rate.sh`. After building the Release tests, set `OPENTAIKO_TEST_MANAGED=1` to also exercise the managed device in that private server on Linux x64. The test needs PipeWire, WirePlumber, D-Bus, the PipeWire development headers, and a C compiler.

After building the Debug tests with `-p:EnablePipeWireNative=true`, run `bash OpenTaiko.Tests/Native/test-pipewire-stall.sh` to verify startup and recovery while a private PipeWire server is frozen, responsive polling through a failed background probe, and automatic audio restoration after the server resumes. It does not stop or change the user's audio server.

The integration tests are opt-in because they connect to the user's running audio server. They use a muted generated source:

```sh
OPENTAIKO_TEST_PIPEWIRE=1 dotnet test OpenTaiko.Tests/OpenTaiko.Tests.csproj --configuration Release --filter 'FullyQualifiedName~PipeWireDeviceTests|FullyQualifiedName~SoundDeviceFallbackTests' -p:EnablePipeWireNative=true -m:32
```