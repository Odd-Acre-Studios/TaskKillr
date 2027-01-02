#!/usr/bin/env bash
#
# Builds what a release contains, without releasing anything: the installer, its update files and, if the app offers it, the portable
# zip. Use it to check a packaging change before it ships. What the app offers is in Directory.Build.props; see Docs/options.md.
#
# Usage:    ./Scripts/pack.sh [--publish-only] [--output folder]
# Example:  ./Scripts/pack.sh --output artifacts/check
#
#   --publish-only   stop before packing: builds only the program's folder, and doesn't need vpk.
#   --output         where to put it. The default is artifacts/pack. Its folders "publish" and "Releases" are made anew each time.
#
# Needs Windows, and vpk, which setup.sh --packaging gets.
#
set -euo pipefail

HERE="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
fail() { echo "error: $1" >&2; exit 1; }

publish_only=false
out="$HERE/artifacts/pack"
while [ $# -gt 0 ]; do
    case "$1" in
        --publish-only) publish_only=true; shift ;;
        --output)
            if [ $# -lt 2 ] || [ -z "$2" ]; then fail "--output needs a folder"; fi
            case "$2" in /*|[A-Za-z]:*) out="$2" ;; *) out="$PWD/$2" ;; esac
            shift 2 ;;
        *) fail "unknown option '$1'. Usage: $0 [--publish-only] [--output folder]" ;;
    esac
done

case "$(uname -s)" in
    MINGW*|MSYS*|CYGWIN*) ;;
    *) fail "the app is for Windows, so this only works there" ;;
esac
command -v dotnet >/dev/null 2>&1 || fail "dotnet was not found. Install the .NET 10 SDK."

cd "$HERE"
# The value of a property in Directory.Build.props.
property() { tr -d '\r' < Directory.Build.props | sed -n "s|.*<$1>\(.*\)</$1>.*|\1|p"; }

app="$(property Product)"
version="$(property VersionPrefix)"
portable="$(property AppPortable)"
# What the program is called, which an app that is older than this template may not have named after itself.
program="$(dotnet msbuild "Src/$app.App" -getProperty:AssemblyName | tr -d '\r').exe"
case "$portable" in true|false) ;; *) fail "AppPortable in Directory.Build.props is '$portable'. It must be true or false." ;; esac
# 0.0.0 means nothing is released yet. Velopack doesn't take it, and this name can't be mistaken for a release.
if [ "$version" = 0.0.0 ]; then version=0.0.1-local; fi

vpk=""
if ! $publish_only; then
    if [ -x .tools/vpk.exe ]; then vpk=.tools/vpk.exe
    elif command -v vpk >/dev/null 2>&1; then vpk=vpk
    else fail "vpk was not found. Run: ./Scripts/setup.sh --packaging"
    fi
fi

rm -rf "$out/publish" "$out/Releases"
# The command line goes first, into the same folder: they share .NET, and the app needs more of it.
if [ -d "Src/$app.Cli" ]; then
    echo "==> The command line"
    dotnet publish "Src/$app.Cli" --configuration Release --runtime win-x64 --self-contained true --output "$out/publish" --nologo --verbosity quiet
fi
echo "==> The app"
dotnet publish "Src/$app.App" --configuration Release --runtime win-x64 --self-contained true --output "$out/publish" --nologo --verbosity quiet
[ -f "$out/publish/$program" ] || fail "the build made no $program"
# What the notices say about .NET itself can only be checked here: it isn't in an ordinary build.
ls "$out/publish/licenses/Microsoft.NETCore.App.Runtime.win-x64/"* >/dev/null 2>&1 || fail "the license of .NET isn't in the build; see Notices.targets"

if $publish_only; then echo "Done: $out/publish"; exit 0; fi

echo "==> Packing $version"
arguments=(pack --packId "$app" --packVersion "$version" --packDir "$out/publish" --mainExe "$program" --runtime win-x64
    --packTitle "$app" --packAuthors "$(property Company)" --icon "Src/$app.App/Assets/icon.ico" --outputDir "$out/Releases")
if ! $portable; then arguments+=(--noPortable); fi
"$vpk" "${arguments[@]}"
ls "$out/Releases"/*-Setup.exe >/dev/null 2>&1 || fail "vpk made no installer"
echo "Done: $out/Releases"
ls -l "$out/Releases"
