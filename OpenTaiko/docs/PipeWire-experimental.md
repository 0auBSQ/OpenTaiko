# Experimental PipeWire output

On Linux the game can play through PipeWire directly. BASS still decodes and mixes the sound, but PipeWire pulls the mix itself instead of going through BASS's own output buffer, which can lower the delay. BASS output stays the default.

## Using it

Set **Audio Output (Linux)** to PipeWire in the System settings. The entry is only shown when the game comes with the native bridge, `libopentaiko-pipewire.so`, and PipeWire's client library is installed.

The other options appear below it. Changes can be heard right away. In `Config.ini` they are:

| Key | Meaning |
|---|---|
| `PipeWireTarget` | Node name of the output, as `pw-cli ls Node` shows it. Empty means the system's default output. A named output is not moved or replaced by another one |
| `PipeWireTargetPort` | Set by the game: where that output is plugged in. Two devices of the same model can swap their names, and this tells them apart. Empty it when you change `PipeWireTarget` by hand |
| `PipeWireSampleRate` | Stream rate in Hz, 48000 by default |
| `PipeWireQuantum` | Buffer to ask for in frames, 256 by default. Smaller is faster but may crackle, and the whole PipeWire graph follows it |
| `PipeWireForceGraphRate` | 1 makes PipeWire run at the stream rate while the game plays. This can interrupt or resample other programs |

The list of outputs comes from `pw-dump`. Without it, only the default output and the one in `Config.ini` can be chosen.

These are requests: PipeWire may resample, or use another rate or buffer. The delay in the window title is PipeWire's own estimate, not a measurement of the whole chain.

## How the sound reaches PipeWire

PipeWire asks for sound on its own thread, one buffer at a time. The bridge takes each buffer from BASS's mixer itself and counts what was played; the game reads that count once per frame for the play position. No .NET code runs on PipeWire's thread.

That matters because a .NET garbage collection stops every thread that runs .NET code for as long as it takes. When the bridge called into the game for each buffer, every collection (in the menus about 10 ms, roughly every 50 seconds) stopped the sound: with a 32-frame buffer, `pw-top` showed 15 to 35 errors in its ERR column for each one. Now collections no longer show up there.

The stream is 32-bit float, so loud moments are not cut off before the master volume. With **Output Limiter** on, BASS runs the same limiter as for the other outputs while the bridge reads the mix, on the bridge's thread.

## Status

The output is still experimental and off by default, because it has been played on few Linux systems so far. On those, `pw-top` counts no errors while the game runs, also with a 32-frame buffer. Errors can appear while a song loads, or while other programs keep the machine busy, such as a compiler. If you hear crackles, a larger `PipeWireQuantum` is the first thing to try.

## When PipeWire does not work

- It cannot be opened, or it disconnects: the game plays through BASS and shows a notification.
- It is there but does not answer, or stops asking for sound for 2 seconds: the game goes on without sound and shows a notification. BASS usually ends up in PipeWire too and would wait for it forever.

Meanwhile the game tries a silent PipeWire stream in the background, after 5 seconds and then at longer intervals up to 30 seconds. When that works, it goes back to PipeWire, after the song if one is playing and can be heard.

## Building the bridge

The Linux release has it: after each release build, `.github/workflows/autobuild.yaml` adds it with `special/add-pipewire-bridge.sh`. For your own build, install a C compiler, `pkg-config` and the PipeWire development headers, then:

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

Among them, `GarbageCollectionDoesNotHoldUpPipeWire` forces a 40 ms garbage collection while PipeWire plays, with and without the limiter, and fails if PipeWire has to wait for it.
