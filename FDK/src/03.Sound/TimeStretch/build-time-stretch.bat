@echo off
rem Builds the time-stretch (time_stretch.cpp, Signalsmith Stretch) into OpenTaiko\Libs\, where the game takes it
rem from: linux-x64 (any glibc from 2.17 on), win-x64 and win-x86 (Windows 10 or newer). Needs zig (https://ziglang.org).
setlocal
set "here=%~dp0"
set "libs=%here%..\..\..\..\OpenTaiko\Libs"
set "flags=-std=c++17 -O2 -Wall -Wextra -shared -s -fvisibility=hidden -fno-math-errno -fno-exceptions -fno-rtti"
zig c++ -target x86_64-linux-gnu.2.17 %flags% "-Wl,--version-script=%here%exports.map" -Wl,-soname,libopentaiko-stretch.so "%here%time_stretch.cpp" -o "%libs%\linux-x64\libopentaiko-stretch.so" || exit /b 1
zig c++ -target x86_64-windows-gnu %flags% "%here%time_stretch.cpp" -o "%libs%\win-x64\opentaiko-stretch.dll" || exit /b 1
rem x86: the stream procedure is exported as ots_proc@16 (stdcall), which the game looks for there
zig c++ -target x86-windows-gnu %flags% "%here%time_stretch.cpp" -o "%libs%\win-x86\opentaiko-stretch.dll" || exit /b 1
rem zig also writes import libraries and debug files, which nothing uses
del /q "%libs%\win-x64\time_stretch.lib" "%libs%\win-x86\time_stretch.lib" "%libs%\win-x64\opentaiko-stretch.pdb" "%libs%\win-x86\opentaiko-stretch.pdb" 2>nul
echo Built the time-stretch for linux-x64, win-x64 and win-x86
