#!/usr/bin/env bash
# A benchmark method's time in many processes, for a row whose BenchmarkDotNet launches fall into two groups. Each
# process prints one line per [Params] value: its time in microseconds with the stack moved by 0, 16, 32 and 48 bytes
# (tools/perf/Launches/Program.cs says how to read them). A screen, not a benchmark: what it finds is then measured with
# BenchmarkDotNet. An environment variable set for the script (DOTNET_TieredPGO=0) reaches the processes.
#
#   tools/perf/launches.sh [-n processes] <Class.Method> [Param=Value...]
set -euo pipefail
cd "$(dirname "$0")/../.."
count=8
if [ "${1:-}" = -n ]; then count=$2; shift 2; fi
dll=$(env -u DOTNET_TieredPGO -u DOTNET_TieredCompilation tools/build.sh tools/perf/Launches)
for _ in $(seq "$count"); do DOTNET_TC_CallCountingDelayMs=0 dotnet "$dll" "$@"; done
