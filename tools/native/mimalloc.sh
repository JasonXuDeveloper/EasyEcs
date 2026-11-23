#!/usr/bin/env bash
# Builds mimalloc from source for EasyEcs's native memory (docs/plans/designs/native-columns.md): one pinned release,
# never a downloaded binary. The library lands in artifacts/native/<rid>/, where EasyEcs.Core.csproj copies the host's
# beside the assembly (tests, benchmarks, samples) and packs every runtime's as runtimes/<rid>/native/, with the static
# library Native AOT links into the executable as build/native/<rid>/.
#   tools/native/mimalloc.sh                 the host's runtime
#   tools/native/mimalloc.sh --rid osx-x64   another runtime the host's toolchain builds (macOS builds both of its own)
#   tools/native/mimalloc.sh --force         rebuild even when the library is there
#   tools/native/mimalloc.sh --source        only the sources, in artifacts/native/src/ (packed for WebAssembly apps)
# Runtimes: linux-x64, linux-arm64, osx-x64, osx-arm64 (bash, cmake, a C compiler), win-x64, win-arm64 (Git Bash on
# Windows, cmake, Visual Studio). Needs git. Without the library EasyEcs keeps its memory on the pinned heap.
set -euo pipefail

VERSION=v2.1.7
COMMIT=8c532c32c3c96e5ba1f2283e032f69ead8add00f

root=$(cd "$(dirname "$0")/../.." && pwd)
force=0 rid= source=0
while [[ $# -gt 0 ]]; do
  case "$1" in
    --force) force=1 ;;
    --source) source=1 ;;
    --rid) rid=$2; shift ;;
    *) echo "mimalloc.sh: unknown argument $1" >&2; exit 2 ;;
  esac
  shift
done

if [[ -z "$rid" ]]; then
  case "$(uname -s)-$(uname -m)" in
    Linux-x86_64) rid=linux-x64 ;;
    Linux-aarch64) rid=linux-arm64 ;;
    Darwin-x86_64) rid=osx-x64 ;;
    Darwin-arm64) rid=osx-arm64 ;;
    MINGW*-x86_64|MSYS*-x86_64|CYGWIN*-x86_64) rid=win-x64 ;;
    MINGW*-aarch64|MSYS*-aarch64|MINGW*-arm64|MSYS*-arm64) rid=win-arm64 ;;
    *) echo "mimalloc.sh: no runtime for $(uname -s)-$(uname -m)" >&2; exit 1 ;;
  esac
fi

# Flags common to every runtime: no override of malloc (only EasyEcs calls it), no secure mode (guard pages cost every
# block), no tests.
flags=(-DCMAKE_BUILD_TYPE=Release -DMI_OVERRIDE=OFF -DMI_SECURE=OFF -DMI_BUILD_SHARED=ON -DMI_BUILD_OBJECT=OFF
  -DMI_BUILD_TESTS=OFF -DMI_BUILD_STATIC=ON)
case "$rid" in
  linux-x64|linux-arm64) file=libmimalloc.so; lib=libmimalloc.a ;;
  osx-x64) file=libmimalloc.dylib; lib=libmimalloc.a; flags+=(-DCMAKE_OSX_ARCHITECTURES=x86_64 -DCMAKE_OSX_DEPLOYMENT_TARGET=12.0) ;;
  osx-arm64) file=libmimalloc.dylib; lib=libmimalloc.a; flags+=(-DCMAKE_OSX_ARCHITECTURES=arm64 -DCMAKE_OSX_DEPLOYMENT_TARGET=12.0) ;;
  # No redirection DLL: it links a prebuilt mimalloc-redirect.lib from the source tree, and only overriding malloc needs it.
  win-x64) file=mimalloc.dll; lib=mimalloc-static.lib; flags+=(-A x64 -DMI_WIN_REDIRECT=OFF) ;;
  win-arm64) file=mimalloc.dll; lib=mimalloc-static.lib; flags+=(-A ARM64 -DMI_WIN_REDIRECT=OFF) ;;
  *) echo "mimalloc.sh: unknown runtime $rid" >&2; exit 2 ;;
esac

out="$root/artifacts/native/$rid"
if [[ $source == 0 && $force == 0 && -f "$out/$file" && -f "$out/$lib" ]]; then echo "$out/$file"; exit 0; fi

work="$root/artifacts/native/src"
src="$work/mimalloc-$VERSION"
if [[ ! -d "$src/.git" ]]; then
  rm -rf "$src"
  mkdir -p "$work"
  git -c advice.detachedHead=false clone -q --depth 1 --branch "$VERSION" https://github.com/microsoft/mimalloc.git "$src"
fi
actual=$(git -C "$src" rev-parse HEAD)
if [[ "$actual" != "$COMMIT" ]]; then
  echo "mimalloc.sh: $VERSION is $actual, expected $COMMIT" >&2
  exit 1
fi
if [[ $source == 1 ]]; then echo "$src"; exit 0; fi

build="$work/build-$rid"
cmake -S "$src" -B "$build" "${flags[@]}" > /dev/null
cmake --build "$build" --config Release -j "$(getconf _NPROCESSORS_ONLN 2>/dev/null || echo 2)" > /dev/null

mkdir -p "$out"
# A multi-config generator (Visual Studio) puts the files under Release/; the versioned file (libmimalloc.so.2.1,
# libmimalloc.2.1.dylib) is copied under the name the runtime probes for "mimalloc".
from="$build"; [[ -f "$build/Release/$file" ]] && from="$build/Release"
cp -L "$from/$file" "$out/$file"
cp "$from/$lib" "$out/$lib" # Native AOT links it into the executable (src/EasyEcs.Core/build/EasyEcs.targets)
echo "$out/$file"
