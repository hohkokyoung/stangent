#!/usr/bin/env bash
# Phase 7 (D576, D587): builds Stangent from a checkout of its source, as the shared CI recipes do on every run, and puts the
# `stangent` command on the PATH. The same on a laptop: `plugin/scripts/ci-setup.sh <stangent checkout>` prints the folder
# that holds the built command.
#   1. the TypeScript extractor (frontends on the map, D30): npm ci, its bundle built;
#   2. the CLI, Release: the Python and TypeScript extractors copied beside it;
#   3. with GITHUB_PATH (in Actions), that folder added to the PATH of the job's later steps.
# Needs: the .NET SDK Stangent's global.json names, Node 24, python3 (Python analysis; without it the rest still builds).
#
# usage: ci-setup.sh [STANGENT_SOURCE]     (default: the checkout this script is in)
# Exit: 0 built (stdout: the folder), 1 the build failed.
set -euo pipefail

SRC="${1:-$(cd "$(dirname "$0")/../.." && pwd)}"
SRC="$(cd "$SRC" && pwd)"
[ -f "$SRC/src/Stangent.Cli/Stangent.Cli.csproj" ] || { printf 'ci-setup: no Stangent source at %s\n' "$SRC" >&2; exit 1; }

start=$(date +%s)
(cd "$SRC/tools/ts-extractor" && npm ci --no-audit --no-fund >&2 && npm run build >&2)
(cd "$SRC" && dotnet build src/Stangent.Cli --configuration Release --nologo -v quiet >&2)

BIN="$SRC/src/Stangent.Cli/bin/Release/net10.0"
[ -x "$BIN/stangent" ] || { printf 'ci-setup: the build made no stangent command in %s\n' "$BIN" >&2; exit 1; }
"$BIN/stangent" --version >/dev/null 2>&1 || { printf 'ci-setup: the built stangent does not start\n' >&2; exit 1; }

[ -z "${GITHUB_PATH:-}" ] || printf '%s\n' "$BIN" >>"$GITHUB_PATH"
printf 'ci-setup: Stangent %s built in %ss\n' "$(git -C "$SRC" rev-parse --short=10 HEAD 2>/dev/null || echo '?')" "$(( $(date +%s) - start ))" >&2
printf '%s\n' "$BIN"
