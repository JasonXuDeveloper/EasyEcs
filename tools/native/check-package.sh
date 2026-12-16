#!/usr/bin/env bash
# Fails unless a package carries every part it ships:
#   EasyEcs:        mimalloc for every runtime it supports (runtimes/<rid>/native/) and its sources for WebAssembly apps
#                   (build/native/mimalloc/, build/mimalloc.c);
#   EasyEcs.Native: its assembly, its build target, the bindings writer under tools/net10.0/ (where the target looks: the
#                   assembly, its deps.json and runtimeconfig.json, the assemblies it loads) and a dependency on the EasyEcs
#                   package of its own version with every asset (the generator writes the exports).
#   tools/native/check-package.sh artifacts/EasyEcs.4.3.0.nupkg
#   tools/native/check-package.sh artifacts/EasyEcs.Native.4.3.0.nupkg
set -euo pipefail
listing=$(unzip -l "$1")
missing=0
lacks() {
  echo "::error::$1 lacks $2"
  missing=1
}
name=$(basename "$1")
if [[ "$name" == EasyEcs.Native.* ]]; then
  version=${name#EasyEcs.Native.}
  version=${version%.nupkg}
  for entry in lib/net10.0/EasyEcs.Native.dll lib/net10.0/EasyEcs.Native.xml build/EasyEcs.Native.targets \
    tools/net10.0/EasyEcs.Native.Bindings.dll tools/net10.0/EasyEcs.Native.Bindings.deps.json \
    tools/net10.0/EasyEcs.Native.Bindings.runtimeconfig.json tools/net10.0/EasyEcs.Native.dll tools/net10.0/EasyEcs.Core.dll; do
    grep -q " $entry\$" <<< "$listing" || lacks "$1" "$entry"
  done
  grep -q 'EasyEcsBindingsTool.*\\tools\\net10.0\\EasyEcs.Native.Bindings.dll' <(unzip -p "$1" build/EasyEcs.Native.targets) \
    || lacks "$1" "a build target looking for the writer in tools/net10.0/"
  grep -q "<dependency id=\"EasyEcs\" version=\"$version\" include=\"All\"" <(unzip -p "$1" EasyEcs.Native.nuspec) \
    || lacks "$1" "a dependency on EasyEcs $version with every asset"
  exit $missing
fi
for entry in linux-x64/native/libmimalloc.so linux-arm64/native/libmimalloc.so osx-x64/native/libmimalloc.dylib \
  osx-arm64/native/libmimalloc.dylib win-x64/native/mimalloc.dll win-arm64/native/mimalloc.dll; do
  grep -q "runtimes/$entry" <<< "$listing" || lacks "$1" "runtimes/$entry (tools/native/mimalloc.sh --rid ${entry%%/*})"
done
for entry in build/mimalloc.c build/native/mimalloc/src/static.c build/native/mimalloc/include/mimalloc.h; do
  grep -q "$entry" <<< "$listing" || lacks "$1" "$entry (tools/native/mimalloc.sh --source)"
done
exit $missing
