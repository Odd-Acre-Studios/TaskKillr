#!/usr/bin/env bash
#
# Raises the app's version, <VersionPrefix> in Directory.Build.props. Once that is committed and on main, CI releases it, so only raise it
# when a release is wanted.
#
# Usage:    ./Scripts/bump-version.sh [Major|Minor|Patch]
# Example:  ./Scripts/bump-version.sh Minor      1.0.5 becomes 1.1.0
#
#   Without a word it raises the last number: 1.0.5 becomes 1.0.6.
#
set -euo pipefail

cd "$(dirname "${BASH_SOURCE[0]}")/.."
command -v dotnet >/dev/null 2>&1 || { echo "error: dotnet was not found. Install the .NET 10 SDK." >&2; exit 1; }
dotnet run --project tools/RepoTools -- bump-version "$@"
