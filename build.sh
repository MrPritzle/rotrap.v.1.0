#!/bin/sh
# Builds RoTrap.exe (.NET Framework 4.x). Needs Mono's mcs.
set -e
cd "$(dirname "$0")"
mkdir -p dist
# Compile against the .NET Framework API definitions, not Mono's own (which have extra methods Windows lacks).
API=/usr/lib/mono/4.5-api
mcs -nostdlib -noconfig -r:$API/mscorlib.dll -r:$API/System.dll -r:$API/System.Core.dll -langversion:5 -target:winexe -platform:anycpu -optimize+ -win32icon:rotrap.ico -out:dist/RoTrap.exe \
  -r:$API/System.Windows.Forms.dll -r:$API/System.Drawing.dll -r:$API/System.Net.Http.dll -r:$API/System.Web.Extensions.dll \
  -r:$API/System.IO.Compression.dll -r:$API/System.IO.Compression.FileSystem.dll src/*.cs
