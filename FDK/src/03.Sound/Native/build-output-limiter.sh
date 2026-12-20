#!/bin/sh
# Builds the C output limiter (output_limiter.c) for every platform the game ships into OpenTaiko/Libs/<platform>/,
# where the game takes it from. Needs zig (ziglang.org, tested with 0.17), which builds all of them from any machine.
# The limiter needs no C library, so the files run wherever the platform does.
set -e
here=$(cd "$(dirname "$0")" && pwd)
libs=$(cd "$here/../../../../OpenTaiko/Libs" && pwd)
src="$here/output_limiter.c"
tmp=$(mktemp -d)
trap 'rm -rf "$tmp"' EXIT
cd "$tmp"   # zig leaves import libraries and debug files in the working folder
flags="-std=c11 -O2 -Wall -Wextra -Werror -fvisibility=hidden"

linux() {   # zig target, Libs folder, more flags
	target=$1 folder=$2
	shift 2
	zig cc -target "$target" $flags "$@" -fPIC -shared -nostdlib -Wl,--no-undefined -Wl,-soname,libopentaiko-limiter.so \
		"$src" -o "$libs/$folder/libopentaiko-limiter.so"
}
linux x86_64-linux-gnu linux-x64
linux x86-linux-gnu linux-x86 -msse2 -mfpmath=sse   # SSE floats, so that it rounds like the 64-bit builds
linux aarch64-linux-gnu linux-arm64
linux arm-linux-gnueabihf linux-arm -mcpu=arm1176jzf_s   # ARMv6 with hard floats, like the bundled BASS

# Windows: no C runtime and no entry point. 32-bit BASS calls the DSP as __stdcall, whose exported name the linker
# decorates (otl_dsp@20): the .def file also exports it under the plain name, which the game looks up.
zig cc -target x86_64-windows-gnu $flags -shared -nostdlib -Wl,--no-entry "$src" -o x64.dll
printf 'EXPORTS\n otl_state_size\n otl_dsp=otl_dsp@20\n' > x86.def
zig cc -target x86-windows-gnu $flags -msse2 -mfpmath=sse -shared -nostdlib -Wl,--no-entry "$src" x86.def -o x86.dll
cp x64.dll "$libs/win-x64/opentaiko-limiter.dll"
cp x86.dll "$libs/win-x86/opentaiko-limiter.dll"

# macOS: the game is built for osx-x64 only (on Apple silicon it runs through Rosetta)
zig cc -target x86_64-macos.11.0 $flags -fPIC -dynamiclib -Wl,-install_name,@rpath/libopentaiko-limiter.dylib \
	"$src" -o "$libs/osx-x64/libopentaiko-limiter.dylib"

ls -l "$libs"/*/*opentaiko-limiter*
