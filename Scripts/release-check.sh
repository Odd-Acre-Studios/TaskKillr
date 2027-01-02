#!/usr/bin/env bash
#
# Says whether the version in Directory.Build.props still has to be released. CI asks before it packs. It only reads.
#
# Usage:    ./Scripts/release-check.sh
#
# Prints the answer, and in GitHub Actions also writes "version" and "release" (true or false) for the steps after it.
# "Already released" is the usual answer. Anything that leaves the answer unknown, such as GitHub not answering, is an error: it must never
# look like "not released yet".
#
# Needs the .NET 10 SDK, and gh, signed in. In GitHub Actions, only a push to main or a run started by hand on main releases.
#
set -euo pipefail

cd "$(dirname "${BASH_SOURCE[0]}")/.."
command -v dotnet >/dev/null 2>&1 || { echo "error: dotnet was not found. Install the .NET 10 SDK." >&2; exit 1; }
dotnet run --project tools/RepoTools -- release-check "$@"
