#!/usr/bin/env bash
# Runs benchmark classes one BenchmarkDotNet process per class, resumable, and merges them into the site's numbers.
#
#   tools/perf/bench.sh --site [--sync]          the classes the site shows (the classes of docs/src/data/bench.json)
#   tools/perf/bench.sh Class... [--sync]        the given classes (short names: BulkBenchmark, Features.RemovalComparison)
#   tools/perf/bench.sh --all [--sync]           every class of both projects
#
# A class that finished is marked in BenchmarkDotNet.Artifacts/done/ and skipped by the next run, so a run cut short
# (a container restart) goes on where it stopped; --fresh clears the marks. Each project is built and lists its
# benchmarks once; a class runs, with --no-build, in the project that declares it. One run at a time on a machine: the
# runs share a lock (BENCH_LOCK, flock -o, so a build server left behind does not keep it). --sync merges the reports into docs/src/data/bench.json (sync-benchmarks --merge):
# the classes run replace theirs, the others stay, the README's numbers (docs/scripts/sync-readme.ts) and the social
# images (og:default, og:github) are redone, and the rows that moved (15 %, or their allocation) are listed
# (tools/perf/moved.py). The site's published numbers come from the CI Benchmarks workflow (owner, ledger L17), which
# runs this script; tools/perf/sync-ci.sh <run id> syncs its reports.
set -euo pipefail
root=$(cd "$(dirname "$0")/../.." && pwd)
art=$root/BenchmarkDotNet.Artifacts
lock=${BENCH_LOCK:-/tmp/bench.lock}
# The whole run holds the lock exclusively; -o keeps its descriptor out of the commands, so nothing they leave behind
# holds it. The gate (held while waiting and running) stops new shared holders, so builds and tests of other sessions,
# which pass the gate before taking the lock shared, cannot starve the run (audit-perf).
[ -n "${EASYECS_BENCH_LOCKED:-}" ] || EASYECS_BENCH_LOCKED=1 exec flock -o "$lock.gate" flock -o "$lock" "$0" "$@"
export MSBUILDDISABLENODEREUSE=1 DOTNET_CLI_USE_MSBUILD_SERVER=0 UseSharedCompilation=false

sync=0 fresh=0 classes=() failed=()
# Adds the classes of a listing, one a line. An empty one is a listing that failed: "$(...)" as an argument hides its exit
# code, and going on would run fewer classes than asked and look complete.
add() {
  [ -n "$1" ] || { echo "no classes found for $arg" >&2; exit 1; }
  mapfile -t -O "${#classes[@]}" classes <<< "$1"
}
for arg in "$@"; do
  case $arg in
    --sync) sync=1 ;;
    --fresh) fresh=1 ;;
    --site) add "$(python3 -c '
import json, sys
for name, entry in json.load(open(sys.argv[1]))["benchmarks"].items():
    namespace = entry.get("namespace")
    print(f"{namespace}.{name}" if namespace else name)' "$root/docs/src/data/bench.json")" ;;
    --all) for p in EasyEcs.Benchmark EasyEcs.Comparison; do
             add "$(dotnet run -c Release --project "$root/benchmarks/$p" -- --list flat 2>/dev/null \
               | grep -E '^[A-Za-z_][A-Za-z0-9_.]*\.[A-Za-z_][A-Za-z0-9_]*$' | sed 's/\.[^.]*$//' | sort -u)"
           done ;;
    -*) echo "unknown option $arg" >&2; exit 2 ;;
    *) classes+=("$arg") ;;
  esac
done
[ ${#classes[@]} -gt 0 ] || { sed -n '2,12p' "$0"; exit 2; }
[ $fresh = 1 ] && rm -rf "$art/done"
mkdir -p "$art/done"

# Each project is built once, and lists its benchmarks (--list flat: Namespace.Class.Method) once.
declare -A listed=()
build() {
  [ -n "${listed[$1]+x}" ] && return
  dotnet build -c Release "benchmarks/$1" -v q -nologo > "$art/done/build-$1.log" 2>&1 || { cat "$art/done/build-$1.log"; exit 1; }
  listed[$1]=" $(dotnet run -c Release --no-build --project "benchmarks/$1" -- --list flat 2>/dev/null | tr '\n' ' ')"
}
# The project declaring a class (the one whose list has it): a name is never routed by its pattern, so a class of
# either project runs where it lives, and a name neither declares fails here instead of running nothing.
# A short name matches after a dot and before the method: BufferChurnBenchmark is not ParallelBufferChurnBenchmark.
project() {
  for p in EasyEcs.Benchmark EasyEcs.Comparison; do
    if [[ ${listed[$p]} == *" $1."* || ${listed[$p]} == *".$1."* ]]; then echo "$p"; return; fi
  done
  return 1
}

cd "$root"
for cls in "${classes[@]}"; do
  [ -f "$art/done/$cls" ] && continue
  build EasyEcs.Benchmark; build EasyEcs.Comparison # here, not in project's subshell, so each is built and listed once
  p=$(project "$cls") || { echo "  failed: no benchmark class $cls in either project"; failed+=("$cls"); continue; }
  echo "$(date +%T) $cls"
  case $cls in EasyEcs.*|EcsComparison.*) filter="$cls.*" ;; *) filter="*.$cls.*" ;; esac
  log=$art/done/$cls.log
  # BenchmarkDotNet exits with 0 when the filter matches nothing: that run is a failure, not a class done.
  if dotnet run -c Release --no-build --project "benchmarks/$p" -- --filter "$filter" --buildTimeout 900 > "$log" 2>&1 \
    && ! grep -q 'No benchmarks to choose from' "$log"; then
    touch "$art/done/$cls"
  else
    echo "  failed: $log"
    failed+=("$cls")
  fi
done
echo "$(date +%T) done"
if [ $sync = 1 ]; then
  before=$(mktemp)
  cp docs/src/data/bench.json "$before"
  (cd docs && BENCH_RESULTS="$art/results" bun scripts/sync-benchmarks.ts --merge && bun scripts/sync-readme.ts && bun run og:default && bun run og:github)
  # What moved: a row 15 % slower or faster, or allocating differently, is checked before it is published.
  python3 -I tools/perf/moved.py "$before" docs/src/data/bench.json
  rm -f "$before"
fi
# The other classes ran and are kept; the exit code says that the set is not complete.
[ ${#failed[@]} -eq 0 ] || { echo "failed: ${failed[*]}" >&2; exit 1; }
