#!/bin/sh
# Builds the C output limiter (output_limiter.c) for this machine into OpenTaiko/Libs/<platform>/,
# where the game takes it from. It needs no C library, so it runs wherever the platform does.
set -e
here=$(cd "$(dirname "$0")" && pwd)
libs="$here/../../../../OpenTaiko/Libs"
case "$(uname -s)-$(uname -m)" in
	Linux-x86_64) out="$libs/linux-x64/libopentaiko-limiter.so" ;;
	Linux-i?86) out="$libs/linux-x86/libopentaiko-limiter.so" ;;
	Linux-aarch64) out="$libs/linux-arm64/libopentaiko-limiter.so" ;;
	Linux-armv7l) out="$libs/linux-arm/libopentaiko-limiter.so" ;;
	Darwin-x86_64) out="$libs/osx-x64/libopentaiko-limiter.dylib" ;;
	*) echo "No Libs folder for $(uname -s)-$(uname -m)" >&2; exit 1 ;;
esac
case "$out" in
	*.dylib) link="-dynamiclib" ;;
	*) link="-shared -nostdlib -Wl,--no-undefined -Wl,-soname,libopentaiko-limiter.so" ;;
esac
${CC:-cc} -std=c11 -O2 -Wall -Wextra -Werror -fPIC -fvisibility=hidden $link "$here/output_limiter.c" -o "$out"
echo "$out"
