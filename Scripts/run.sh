#!/usr/bin/env bash
#
# Builds the app and starts it as a dev copy, with its own settings. What comes after -- goes to the app.
#
# Usage:    ./Scripts/run.sh [--release] [-- app options]
# Example:  ./Scripts/run.sh -- --demo
#
#   --release   run the build that ships. Without it: the everyday debug build.
#
set -euo pipefail

configuration=Debug
while [ $# -gt 0 ]; do
    case "$1" in
        --release) configuration=Release; shift ;;
        --) shift; break ;;
        *) echo "error: unknown option '$1'. Usage: $0 [--release] [-- app options]" >&2; exit 1 ;;
    esac
done
case "$(uname -s)" in
    MINGW*|MSYS*|CYGWIN*) ;;
    *) echo "error: the app is for Windows. Here, ./Scripts/test.sh tests its Core." >&2; exit 1 ;;
esac
command -v dotnet >/dev/null 2>&1 || { echo "error: dotnet was not found. Install the .NET 10 SDK." >&2; exit 1; }

# The app runs in the folder this was started from, so a path given to it means what it says.
here="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
solution="$(ls "$here"/*.slnx)"
name="$(basename "$solution" .slnx)"
dotnet run --project "$here/Src/$name.App/$name.App.csproj" --configuration "$configuration" -- "$@"
