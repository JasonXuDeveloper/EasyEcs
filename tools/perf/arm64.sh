#!/usr/bin/env bash
# What only an ARM64 machine can answer (the owner's M4; docs/plans/owner/owner-m4.md says what each result decides):
# the vector loops and their gates measured there, and the checks that run nowhere else. macOS or Linux.
#
#   tools/perf/arm64.sh                 every step, about an hour and a half on a quiet machine
#   tools/perf/arm64.sh checks aot      the given steps: checks loops aot arrays pairs
#   tools/perf/arm64.sh --quick         every step with one short run a benchmark: does everything work here?
#
# A step that finished is marked in BenchmarkDotNet.Artifacts/arm64/done/ and skipped by the next run (--fresh clears
# the marks); a step that failed does not stop the others. The reports end up in one file, BenchmarkDotNet.Artifacts/arm64-results.tar.gz.
# (Bash 3.2, which macOS has: no mapfile, no empty arrays under set -u.)
set -uo pipefail
cd "$(dirname "$0")/../.." || exit 1
root=$PWD; art=$root/BenchmarkDotNet.Artifacts/arm64
steps="" dev="" fresh=0
for arg in "$@"; do
  case $arg in
    --quick) dev=--dev ;;
    --fresh) fresh=1 ;;
    checks|loops|aot|arrays|pairs) steps="$steps $arg" ;;
    *) sed -n '5,7p' "$0"; exit 2 ;;
  esac
done
[ -n "$steps" ] || steps="checks loops aot arrays pairs"
[ -n "$dev" ] && art=$art-quick
[ $fresh = 1 ] && rm -rf "$art/done"
mkdir -p "$art/done" "$art/log"
case "$(uname -s)-$(uname -m)" in
  Darwin-arm64) rid=osx-arm64 ;;
  Darwin-x86_64) rid=osx-x64 ;;
  Linux-aarch64) rid=linux-arm64 ;;
  *) rid=linux-x64 ;;
esac
missing=""
for tool in dotnet git cmake cc cargo; do command -v $tool >/dev/null || missing="$missing $tool"; done
[ -z "$missing" ] || { echo "not installed:$missing"; exit 1; }
[ "$(uname -s)" = Darwin ] && { caffeinate -i -w $$ & }   # the machine stays awake while this runs

# A command, its output in a log; its last lines shown when it fails.
run() {
  local log=$art/log/$1.log; shift
  "$@" > "$log" 2>&1 && return
  local status=$?
  echo "  failed with exit code $status: $* (log: $log)"; grep -iE "error|fail" "$log" | sort -u | head -8 | cut -c1-240
  echo "  the log's last lines:"; tail -12 "$log" | cut -c1-240
  return 1
}
# Benchmarks of a checkout: bench <name> <checkout> <arguments>; the reports in $art/<name>/results. A benchmark that
# failed to build or run is an error, which BenchmarkDotNet reports in its output alone.
bench() {
  local name=$1 dir=$2; shift 2
  echo "  $name"
  rm -rf "${art:?}/$name"
  (cd "$dir" && run "$name" dotnet run -c Release --project benchmarks/EasyEcs.Benchmark -- $dev --artifacts "$art/$name" "$@") || return 1
  ! grep -A20 -E "Benchmarks with issues|returned 0 benchmarks" "$art/log/$name.log" | head -20
}

# Generated against Scalar: a generated loop that is slower closes its gate on ARM64. Brake, Aim: the form the gate refuses, forced.
kernels=()
for m in Move2 Move3 Move4 Step Holes Integrate Wave Share Seek Glide Optional Brighten Grade SteerTable Brake Aim; do
  kernels+=("*.KernelBenchmark.${m}Scalar*" "*.KernelBenchmark.${m}Generated*")
done

checks() {
  run tests dotnet test tests/EasyEcs.UnitTest -c Release -f net10.0 --filter "FullyQualifiedName~KernelTests|FullyQualifiedName~ArrayTests|FullyQualifiedName~ParityTests|FullyQualifiedName~ForeignBodyTests" &&
    run aot-publish dotnet publish tests/EasyEcs.Aot -c Release -r $rid -o "$art/aot-app" &&
    run aot-run "$art/aot-app/EasyEcs.Aot" && RID=$rid run rust samples/Interop/run.sh rust
  local ok=$?
  rm -rf "$art/aot-app"
  return $ok
}
loops() { bench loops "$root" --filter "${kernels[@]}" '*.KernelBenchmark.*Forced*'; }
aot() {
  # BenchmarkDotNet names an instruction set .NET 10's compiler no longer knows: "native" in its place
  echo '<Project><PropertyGroup><IlcInstructionSet>native</IlcInstructionSet></PropertyGroup></Project>' > "$art/ilc-native.targets"
  CustomAfterMicrosoftCommonTargets=$art/ilc-native.targets bench aot "$root" --runtimes nativeaot10.0 --filter "${kernels[@]}"
}
arrays() { bench arrays "$root" --filter '*.AxisLoopBenchmark.*' '*.StaticArrayBenchmark.*' '*.InlineArrayBenchmark.*' '*.EntityRandomBenchmark.*'; }
# The step below compares in rounds, one side after the other each time: a process macOS puts on an efficiency core takes 1.5
# to 1.7 times as long, for minutes at a time, so one run of each side can say anything. Read the fastest round of each.
# A '?' in a filter stands for the space in a benchmark's name.

# The method row by row against its loop where the two were close: Brake (no vector form pays), arrays read at a row's index.
pairs() {
  local round ok=0 f="*.KernelBenchmark.BrakeScalar* *.KernelBenchmark.BrakeGenerated* *.StaticArrayBenchmark.Pick*Entities:?1000,* *.StaticArrayBenchmark.Pick*Entities:?100000,*"
  set -f   # the filters are patterns of benchmark names, not of files
  for round in 1 2 3; do bench pairs-$round "$root" --filter $f || { ok=1; break; }; done
  set +f
  return $ok
}

echo "mimalloc for $rid"; run mimalloc bash tools/native/mimalloc.sh || exit 1
failed=""
for step in $steps; do
  if [ -e "$art/done/$step" ]; then echo "$step: done before"; continue; fi
  echo "$step ($(date +%H:%M))"
  if $step; then touch "$art/done/$step"; else failed="$failed $step"; fi
done
tar -czf "$root/BenchmarkDotNet.Artifacts/arm64-results.tar.gz" -C "$(dirname "$art")" --exclude=aot-app "$(basename "$art")"
echo "results: $root/BenchmarkDotNet.Artifacts/arm64-results.tar.gz"
[ -z "$failed" ] || { echo "failed:$failed"; exit 1; }
