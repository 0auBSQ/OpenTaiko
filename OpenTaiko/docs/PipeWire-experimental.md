# Experimental PipeWire output

On Linux the game can play through PipeWire directly. BASS still decodes and mixes the sound, but PipeWire pulls the mix itself instead of going through BASS's own output buffer, which can lower the delay. BASS output stays the default.

## Using it

Set **Audio Output (Linux)** to PipeWire in the System settings and leave the settings. The entry is only shown when the game comes with the native bridge, `libopentaiko-pipewire.so`, and PipeWire's client library is installed.

The other options are in `Config.ini`:

| Key | Meaning |
|---|---|
| `PipeWireSampleRate` | Stream rate in Hz, 48000 by default |
| `PipeWireQuantum` | Buffer to ask for in frames, 256 by default. Smaller is faster but may crackle, and the whole PipeWire graph follows it: try 128, 64 or 32 |
| `PipeWireTarget` | Node name of the output, as `pw-cli ls Node` shows it. Empty means the system's default output. A named output is not moved or replaced by another one |
| `PipeWireForceGraphRate` | 1 makes PipeWire run at the stream rate while the game plays. This can interrupt or resample other programs |

These are requests: PipeWire may resample, or use another rate or buffer. The delay in the window title is PipeWire's own estimate, not a measurement of the whole chain.

## When PipeWire does not work

- It cannot be opened, or it disconnects: the game plays through BASS and shows a notification.
- It is there but does not answer: the game goes on without sound and shows a notification. BASS usually ends up in PipeWire too and would wait for it forever.

## Building the bridge

Install a C compiler, `pkg-config` and the PipeWire development headers, then:

```sh
dotnet build OpenTaiko/OpenTaiko.csproj -c Release -p:EnablePipeWireNative=true
```

## Tests

These run on a private PipeWire server with a dummy output and leave the user's sound alone. They need PipeWire, WirePlumber and D-Bus. Build the tests first with `dotnet build OpenTaiko.Tests/OpenTaiko.Tests.csproj -c Release -p:EnablePipeWireNative=true`.

```sh
bash OpenTaiko.Tests/Native/test-pipewire-force-rate.sh                          # the bridge
OPENTAIKO_TEST_MANAGED=1 bash OpenTaiko.Tests/Native/test-pipewire-force-rate.sh # the sound device, and a disconnect
bash OpenTaiko.Tests/Native/test-pipewire-frozen.sh                              # a server that does not answer
```

`OPENTAIKO_TEST_PIPEWIRE=1 dotnet test ... --filter FullyQualifiedName~PipeWireDeviceTests` uses the real server instead, with a muted sound.
