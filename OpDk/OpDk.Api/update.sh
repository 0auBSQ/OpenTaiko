#!/bin/bash
# writes the C functions and the files for C, Python and Rust again; run after a change of the engine's public classes
set -e
export MSBUILDDISABLENODEREUSE=1
cd "$(dirname "$0")"
props="-nologo -v q -p:GenerateDocumentationFile=true -p:NoWarn=CS1591"
dotnet build OpDk.Api.csproj $props -p:BaseOutputPath=bin/bind/
dotnet bin/bind/Debug/net10.0/OpDk.Api.dll bind ../OpDk.Native/Bindings.g.cs
dotnet build OpDk.Api.csproj $props -p:ApiStep=list -p:BaseOutputPath=bin/list/
dotnet bin/list/Debug/net10.0/OpDk.Api.dll list ../bindings
