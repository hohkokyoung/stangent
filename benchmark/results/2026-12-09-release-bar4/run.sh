#!/bin/bash
# Phase 7b bar 4: runs one stangent command in the GitLab copy, saving its JSON as <name>.json here. Usage: run.sh <name> <args...>
set -uo pipefail
HERE=$(cd "$(dirname "$0")" && pwd)
WT=$(cd "$HERE/../../.." && pwd)
NAME=$1; shift
cd ~/stangent-bench/sonarr-7b-gitlab
dotnet "$WT/src/Stangent.Cli/bin/Debug/net10.0/stangent.dll" "$@" > "$HERE/$NAME.json" 2> "$HERE/$NAME.err"
code=$?
echo "exit $code"; head -c 1500 "$HERE/$NAME.json"; echo; tail -5 "$HERE/$NAME.err"
