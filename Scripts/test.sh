#!/usr/bin/env bash
#
# Builds everything and runs every test, all test projects at once. No window opens.
# On a Mac or Linux it runs only the tests of Core and of the scripts' own program; the rest is for Windows.
#
# Usage:    ./Scripts/test.sh [--release]
#
#   --release   test what ships. Without it: the everyday debug build.
#
set -euo pipefail

configuration=Debug
for argument in "$@"; do
    case "$argument" in
        --release) configuration=Release ;;
        *) echo "error: unknown option '$argument'. Usage: $0 [--release]" >&2; exit 1 ;;
    esac
done
cd "$(dirname "${BASH_SOURCE[0]}")/.."
command -v dotnet >/dev/null 2>&1 || { echo "error: dotnet was not found. Install the .NET 10 SDK." >&2; exit 1; }

solution="$(ls ./*.slnx)"
case "$(uname -s)" in
    MINGW*|MSYS*|CYGWIN*) dotnet test --solution "$solution" --configuration "$configuration" ;;
    *) echo "Only Core and the scripts' program are tested here: the rest is for Windows."
       name="$(basename "$solution" .slnx)"
       dotnet test --project "Tests/$name.Core.Tests/$name.Core.Tests.csproj" --configuration "$configuration"
       dotnet test --project Tests/RepoTools.Tests/RepoTools.Tests.csproj --configuration "$configuration" ;;
esac
