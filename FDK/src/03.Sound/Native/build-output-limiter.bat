@echo off
rem Builds the C output limiter (output_limiter.c) into OpenTaiko\Libs\win-x64 and win-x86, where the game takes it
rem from. Needs clang and lld-link: Visual Studio's "C++ Clang tools for Windows", or LLVM from llvm.org.
rem It needs no C runtime, so the DLLs run on any Windows without a redistributable.
setlocal
set "here=%~dp0"
set "libs=%here%..\..\..\..\OpenTaiko\Libs"
set "flags=-std=c11 -O2 -Wall -Wextra -Werror -shared -nostdlib -fuse-ld=lld -Wl,/noentry"
clang --target=x86_64-pc-windows-msvc %flags% "%here%output_limiter.c" -o "%libs%\win-x64\opentaiko-limiter.dll" || exit /b 1
rem x86: SSE floats, so that it rounds like the x64 build and the .NET limiter
clang --target=i686-pc-windows-msvc -msse2 -mfpmath=sse %flags% "%here%output_limiter.c" -o "%libs%\win-x86\opentaiko-limiter.dll" || exit /b 1
rem the linker also writes an import library, which nothing uses
del /q "%libs%\win-x64\opentaiko-limiter.lib" "%libs%\win-x64\opentaiko-limiter.exp" "%libs%\win-x86\opentaiko-limiter.lib" "%libs%\win-x86\opentaiko-limiter.exp" 2>nul
echo Built "%libs%\win-x64\opentaiko-limiter.dll" and "%libs%\win-x86\opentaiko-limiter.dll"
