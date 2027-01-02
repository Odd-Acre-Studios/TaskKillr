#!/usr/bin/env bash
#
# Checks what the tests can't: secrets and personal details in every commit ever made, mistakes in the scripts, and mistakes in the CI file.
# CI runs it first. It only reads.
#
# Usage:    ./Scripts/check-repo.sh
#
# Needs what setup.sh gets.
#
set -euo pipefail

if [ $# -gt 0 ]; then echo "error: unknown option '$1'. Usage: $0" >&2; exit 1; fi
cd "$(dirname "${BASH_SOURCE[0]}")/.."
PATH="$PWD/.tools:$PATH"
for tool in gitleaks shellcheck actionlint; do
    command -v "$tool" >/dev/null 2>&1 || { echo "error: $tool was not found. Run ./Scripts/setup.sh first." >&2; exit 1; }
done
if [ "$(git rev-parse --is-shallow-repository)" = true ]; then echo "error: this clone has only part of the history, so older secrets would be missed" >&2; exit 1; fi

wrong=0
echo "==> Secrets and personal details, in every commit"
gitleaks git . --config .gitleaks.toml --redact --no-banner --verbose || wrong=1
echo "==> Scripts"
shellcheck -x -P SCRIPTDIR Scripts/*.sh .githooks/* || wrong=1
echo "==> The CI file"
actionlint || wrong=1

if [ $wrong -ne 0 ]; then echo "Something is wrong; see above." >&2; exit 1; fi
echo "All good."
