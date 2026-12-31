# OpDk

OpenTaiko Development Kit: the engine of OpenTaiko, usable without the game. A library for 2D and 3D games with a window, pictures, text, sound, input, physics and saves. There is no editor.

MIT licence. Runs on Windows and Linux (x64). OpenTaiko also builds it from source for macOS, Android and iOS.

## Ways to use it

| Language | What to use |
|---|---|
| C# | the projects in this folder |
| C, C++ | `opdk.dll` / `libopdk.so` and `bindings/c/opdk.h` |
| Rust | `bindings/rust` |
| Python | `bindings/python/opdk.py` |
| LuaJIT | `bindings/luajit/opdk.lua` |
| Lua 5.4 | the `opdk` tool, with the names OpenTaiko stages use |

C# talks to the engine directly and has the lowest cost per call. Rust, C and LuaJIT go through the C functions. The Lua 5.4 layer is the slowest of them, and the closest to a stage of OpenTaiko.

## Parts

| Project | Content |
|---|---|
| `OpDk` | window, drawing, 3D, text, input, physics, files. Needed by all others |
| `OpDk.Bass` | sound with BASS |
| `OpDk.Video` | videos with FFmpeg |
| `OpDk.Data` | key-value stores and SQLite |
| `OpDk.Net` | online rooms between players, optional |
| `OpDk.UI` | buttons, sliders, lists and other elements for menus |
| `OpDk.AviUtl2` | player for AviUtl2 projects |
| `OpDk.Lua` | Lua 5.4 layer, without functions of its own |
| `OpDk.Tool` | the `opdk` command: new, run, pack |
| `OpDk.Native` | the library with C functions |
| `OpDk.Api` | writes the C functions and the bindings from the C# code |
| `OpDk.Tests` | tests |

## Build

Needs the .NET 10 SDK. The native library also needs the C++ tools of Visual Studio (Windows) or clang (Linux).

```sh
dotnet build OpDk/OpDk.Tool                                  # the tool
dotnet test OpDk/OpDk.Tests                                  # tests, need a graphics card
dotnet publish OpDk/OpDk.Native -c Release -r win-x64        # opdk.dll, or linux-x64
dotnet publish OpDk/OpDk.Native -c Release -r win-x64 -p:OpDkVideo=true   # the same with videos
bash OpDk/OpDk.Api/update.sh                                 # after a change to public C# names
```

`dotnet publish` puts the other native files beside `opdk.dll`. ANGLE and BASS come from `OpenTaiko/Libs`, see `OpDk.Natives.props`, the rest from NuGet.

## Licences

OpDk is MIT, see `LICENSE`. The texts for the libraries it uses are in `licenses`.

BASS is free only for programs that earn no money. A game that is sold, has ads or takes payment needs a licence from [un4seen.com](https://www.un4seen.com). Without `OpDk.Bass` there is no sound and nothing to pay.
