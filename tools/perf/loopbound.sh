#!/usr/bin/env bash
# Where each vector loop of a benchmark class is bound (ports, front end or a loop-carried chain), from llvm-mca over
# the Tier1 machine code. Runs tools/perf/LoopBound (each [Benchmark] method of the class called past Tier1, the class's
# integer [Params] set to <rows>, every case of its other [Params] / [ParamsSource]) with DOTNET_JitDisasm on EasyEcs code, then tools/perf/loopbound.py over the listing: a markdown
# row per job and loop (whole vectors, masked words). Needs llvm-mca (LLVM 18 or later) on the PATH.
#
#   tools/perf/loopbound.sh <benchmark class> [rows=1000] [methods, comma separated]
#   LISTING=out.asm tools/perf/loopbound.sh KernelBenchmark 1000 EnergyGenerated     # keep the listing
#   CPUS=icelake-server,znver4,skylake REG=ymm tools/perf/loopbound.sh KernelBenchmark  # other models, the 256-bit loops
#   FRAME=1 tools/perf/loopbound.sh InlineArrayBenchmark                       # only: loops that spill to the frame or make a constant
#                                                                             (no llvm-mca; REG=neon on ARM64; exit code 1 for a frame store)
set -euo pipefail
if [ $# -lt 1 ]; then
  echo "usage: $0 <benchmark class> [rows] [methods]" >&2
  exit 2
fi
cd "$(dirname "$0")/../.."
if [ -n "${LISTING:-}" ]; then
  listing=$LISTING
else
  listing=$(mktemp --suffix=.asm)
  trap 'rm -f "$listing"' EXIT
fi
dll=$(tools/build.sh tools/perf/LoopBound)
rm -f "$listing"
DOTNET_JitDisasm='EasyEcs.*:*' DOTNET_TC_CallCountingDelayMs=0 DOTNET_JitStdOutFile="$listing" \
  dotnet "$dll" "$1" "${2:-1000}" 300 ${3:+"$3"} >/dev/null
if [ -n "${FRAME:-}" ]; then
  python3 -I tools/perf/loopbound.py "$listing" --frame --reg "${REG:-zmm}"
  exit
fi
python3 -I tools/perf/loopbound.py "$listing" --reg "${REG:-zmm}" --cpus "${CPUS:-icelake-server,znver4}"
