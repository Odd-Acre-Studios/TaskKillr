#!/usr/bin/env bash
#
# Makes a fresh clone ready: gets the small programs that check this repo (secrets, scripts, the CI file) into .tools/, which git ignores,
# and turns on the hook that looks for secrets before each commit. Their addresses and checksums are in tools/tools.json.
#
# Usage:    ./Scripts/setup.sh [--check] [--packaging]
# Example:  ./Scripts/setup.sh
#
#   --check       only say what is missing; change nothing. Ends with an error if something is.
#   --packaging   also get vpk, which makes the installer (see pack.sh). A 147 MB download that takes 650 MB. Windows only.
#
# Needs the .NET 10 SDK. Running it again is safe. To undo it: delete .tools/ and run  git config --unset core.hooksPath
#
set -euo pipefail

cd "$(dirname "${BASH_SOURCE[0]}")/.."
command -v dotnet >/dev/null 2>&1 || { echo "error: dotnet was not found. Install the .NET 10 SDK." >&2; exit 1; }
dotnet run --project tools/RepoTools -- setup "$@"
