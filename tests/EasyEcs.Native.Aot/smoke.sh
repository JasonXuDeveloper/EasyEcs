#!/usr/bin/env bash
# The smoke tests of EasyEcs.Native's bindings (docs/plans/designs/interop.md WP3): the world of SmokeWorld.cs, published
# as a C shared library, driven from C (smoke.c over easyecs.g.h), Rust (smoke.rs over the easyecs crate), Node (smoke.mjs
# over the koffi module) and Go (smoke.go over the cgo package), each through the files the bindings writer generated,
# which depend on the published packages of bindings/ (the crates easyecs and easyecs-sys, the npm package
# easyecs-native, the Go module): those come from tools/native/bindings.sh's staging, never from a registry.
#
#   tests/EasyEcs.Native.Aot/smoke.sh [--no-publish] [--out DIR] [--library NAME] [c] [rust] [node] [go]   (no language: all four)
#
# Publishes into artifacts/native-abi (the bindings land in artifacts/native-abi/easyecs) unless --no-publish, then
# builds each host program under <out>/smoke-<language> and runs it. --out and --library name another publish directory
# and library (tests/EasyEcs.Native.Package/package.sh: the world of a project consuming the packed package; implies
# --no-publish). Needs cc, cargo, node + npm, go.
set -euo pipefail
here="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
root="$(cd "$here/../.." && pwd)"
out="$root/artifacts/native-abi"
library=EasyEcs.Native.Aot
publish=1
languages=()
while [ $# -gt 0 ]; do
  case "$1" in
    --no-publish) publish=0 ;;
    --out) out="$(cd "$2" && pwd)"; publish=0; shift ;;
    --library) library="$2"; shift ;;
    c|rust|node|go) languages+=("$1") ;;
    *) echo "unknown argument: $1" >&2; exit 2 ;;
  esac
  shift
done
[ ${#languages[@]} -eq 0 ] && languages=(c rust node go)

if [ "$publish" = 1 ]; then
  dotnet publish "$here" -c Release -r linux-x64 -o "$out"
fi
bindings="$out/easyecs"
test -f "$bindings/c/easyecs.g.h" || { echo "no bindings in $bindings: publish first" >&2; exit 1; }
# The published packages the generated files depend on, at the version they name
packages="$out/packages"
"$root/tools/native/bindings.sh" "$packages"

for language in "${languages[@]}"; do
  echo "== $language"
  work="$out/smoke-$language"
  mkdir -p "$work"
  case "$language" in
    c)
      cc -std=c11 -Wall -Wextra -Werror -I"$bindings/c" "$here/smoke.c" -L"$out" -l:"$library.so" -Wl,-rpath,"$out" -o "$work/smoke"
      # C++ reads the header too (static_assert, extern "C")
      echo '#include "easyecs.g.h"' | c++ -std=c++11 -Wall -Werror -I"$bindings/c" -x c++ -fsyntax-only -
      "$work/smoke"
      ;;
    rust)
      mkdir -p "$work/src"
      cp "$here/smoke.rs" "$work/src/main.rs"
      cat > "$work/Cargo.toml" <<TOML
[package]
name = "easyecs-smoke"
version = "0.0.0"
edition = "2021"
publish = false

[dependencies]
easyecs-world = { path = "../easyecs/rust/easyecs-world" }

# the published crates the generated one depends on, from the staging instead of crates.io
[patch.crates-io]
easyecs = { path = "../packages/rust/easyecs" }
easyecs-sys = { path = "../packages/rust/easyecs-sys" }

[workspace]
TOML
      (cd "$work" && cargo build --quiet --release && cargo clippy --quiet --release -- -D warnings && cargo clippy --quiet --release -p easyecs-world -- -D warnings)
      LD_LIBRARY_PATH="$out" cargo run --quiet --release --manifest-path "$work/Cargo.toml"
      ;;
    node)
      cp "$here/smoke.mjs" "$work/smoke.mjs"
      cat > "$work/package.json" <<JSON
{
  "name": "easyecs-smoke", "private": true, "type": "module",
  "dependencies": { "easyecs-world": "file:../easyecs/node", "easyecs-native": "file:../packages/node" },
  "overrides": { "easyecs-native": "\$easyecs-native" },
  "devDependencies": { "typescript": "5.9.3", "@types/node": "22.19.1" }
}
JSON
      # the module's types (index.d.ts) checked against the program that uses them
      # the module is copied in (--install-links), and copied again each run: npm keeps a copy of the same version
      rm -rf "$work/node_modules/easyecs-world" "$work/node_modules/easyecs-native"
      (cd "$work" && npm install --silent --no-audit --no-fund --install-links \
        && npx tsc --noEmit --allowJs --checkJs --strict --module nodenext --moduleResolution nodenext --target es2022 --types node smoke.mjs)
      node "$work/smoke.mjs"
      ;;
    go)
      cp "$here/smoke.go" "$work/main.go"
      core=$(sed -n 's/^module //p' "$packages/go/easyecs/go.mod")
      cat > "$work/go.mod" <<GOMOD
module easyecs-smoke

go 1.21

require (
	easyecs-world v0.0.0
	$core v$(sed -n 's|.*<Version>\([^<]*\)</Version>.*|\1|p' "$root/Directory.Build.props") // indirect
)

replace easyecs-world => ../easyecs/go

// the published module the generated one depends on, from the staging instead of the Go proxy
replace $core => ../packages/go/easyecs
GOMOD
      (cd "$work" && gofmt -l ../easyecs/go | (! grep .) && go vet ./... easyecs-world && go build -o smoke .)
      "$work/smoke"
      ;;
  esac
done
