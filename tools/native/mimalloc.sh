#!/usr/bin/env bash
# Builds mimalloc from source for the unmanaged columns (docs/plans/designs/native-columns.md): one pinned release,
# never a downloaded binary. The shared library lands in artifacts/native/<rid>/, where EasyEcs.Core.csproj copies it
# beside the assembly (tests, benchmarks, samples) and packs it as runtimes/<rid>/native/.
#   tools/native/mimalloc.sh            the host's runtime (linux-x64 only for now)
#   tools/native/mimalloc.sh --force    rebuild even when the library is there
# Needs git, cmake and a C compiler. Without the library EasyEcs keeps its columns on the pinned heap.
set -euo pipefail

VERSION=v2.1.7
COMMIT=8c532c32c3c96e5ba1f2283e032f69ead8add00f

root=$(cd "$(dirname "$0")/../.." && pwd)
force=0
[[ "${1:-}" == "--force" ]] && force=1

case "$(uname -s)-$(uname -m)" in
  Linux-x86_64) rid=linux-x64; file=libmimalloc.so ;;
  *) echo "mimalloc.sh: no build for $(uname -s)-$(uname -m) yet: EasyEcs uses the pinned heap there" >&2; exit 0 ;;
esac

out="$root/artifacts/native/$rid"
if [[ $force == 0 && -f "$out/$file" ]]; then echo "$out/$file"; exit 0; fi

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

build="$work/build-$rid"
# No override of malloc (only EasyEcs calls it), no secure mode (guard pages cost every block), a shared library only.
cmake -S "$src" -B "$build" -DCMAKE_BUILD_TYPE=Release -DMI_OVERRIDE=OFF -DMI_SECURE=OFF -DMI_BUILD_SHARED=ON \
  -DMI_BUILD_STATIC=OFF -DMI_BUILD_OBJECT=OFF -DMI_BUILD_TESTS=OFF > /dev/null
cmake --build "$build" --config Release -j "$(getconf _NPROCESSORS_ONLN 2>/dev/null || echo 2)" > /dev/null

mkdir -p "$out"
# The versioned file (libmimalloc.so.2.1) under the name the runtime probes for "mimalloc".
cp -L "$build/$file" "$out/$file"
cp "$src/LICENSE" "$out/mimalloc-LICENSE.txt"
echo "$out/$file"
