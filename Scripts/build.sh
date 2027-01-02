#!/usr/bin/env bash
#
# Builds everything.
#
# Usage:    ./Scripts/build.sh [--release]
#
#   --release   build as it ships. Without it: the everyday debug build.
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
dotnet build --configuration "$configuration" --nologo
