#!/usr/bin/env bash
# Fails unless the EasyEcs package <nupkg> carries mimalloc for every runtime it supports (runtimes/<rid>/native/) and
# its sources for WebAssembly apps (build/native/mimalloc/, build/mimalloc.c).
#   tools/native/check-package.sh artifacts/EasyEcs.4.3.0.nupkg
set -euo pipefail
listing=$(unzip -l "$1")
missing=0
for entry in linux-x64/native/libmimalloc.so linux-arm64/native/libmimalloc.so osx-x64/native/libmimalloc.dylib \
  osx-arm64/native/libmimalloc.dylib win-x64/native/mimalloc.dll win-arm64/native/mimalloc.dll; do
  if ! grep -q "runtimes/$entry" <<< "$listing"; then
    echo "::error::$1 lacks runtimes/$entry (tools/native/mimalloc.sh --rid ${entry%%/*})"
    missing=1
  fi
done
for entry in build/mimalloc.c build/native/mimalloc/src/static.c build/native/mimalloc/include/mimalloc.h; do
  if ! grep -q "$entry" <<< "$listing"; then
    echo "::error::$1 lacks $entry (tools/native/mimalloc.sh --source)"
    missing=1
  fi
done
exit $missing
