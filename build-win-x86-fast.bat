@echo off
setlocal
rem Incremental framework-dependent build; the first build may copy content assets.
rem Use build-win-x86.bat for the self-contained release package.
pushd "%~dp0"
dotnet build "%~dp0OpenTaiko\OpenTaiko.csproj" --configuration Release --runtime win-x86 %*
exit /b %errorlevel%
