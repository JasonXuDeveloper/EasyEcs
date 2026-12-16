#!/usr/bin/env bash
# The smoke tests of EasyEcs.Native's bindings (docs/plans/designs/interop.md WP3): the world of SmokeWorld.cs, published
# as a C shared library, driven from C (smoke.c over easyecs.g.h), Rust (smoke.rs over the easyecs crate), Node (smoke.mjs
# over the koffi module) and Go (smoke.go over the cgo package), each through the files the bindings writer generated.
#
#   tests/EasyEcs.Native.Aot/smoke.sh [--no-publish] [c] [rust] [node] [go]    (no language: all four)
#
# Publishes into artifacts/native-abi (the bindings land in artifacts/native-abi/easyecs) unless --no-publish, then
# builds each host program under artifacts/native-abi/smoke-<language> and runs it. Needs cc, cargo, node + npm, go.
set -euo pipefail
here="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
root="$(cd "$here/../.." && pwd)"
out="$root/artifacts/native-abi"
publish=1
languages=()
for arg in "$@"; do
  case "$arg" in
    --no-publish) publish=0 ;;
    c|rust|node|go) languages+=("$arg") ;;
    *) echo "unknown argument: $arg" >&2; exit 2 ;;
  esac
done
[ ${#languages[@]} -eq 0 ] && languages=(c rust node go)

if [ "$publish" = 1 ]; then
  dotnet publish "$here" -c Release -r linux-x64 -o "$out"
fi
bindings="$out/easyecs"
test -f "$bindings/c/easyecs.g.h" || { echo "no bindings in $bindings: publish first" >&2; exit 1; }

for language in "${languages[@]}"; do
  echo "== $language"
  work="$out/smoke-$language"
  mkdir -p "$work"
  case "$language" in
    c)
      cc -std=c11 -Wall -Wextra -Werror -I"$bindings/c" "$here/smoke.c" -L"$out" -l:EasyEcs.Native.Aot.so -Wl,-rpath,"$out" -o "$work/smoke"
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
easyecs = { path = "../easyecs/rust/easyecs" }

[workspace]
TOML
      (cd "$work" && cargo build --quiet --release && cargo clippy --quiet --release -- -D warnings)
      LD_LIBRARY_PATH="$out" "$work/target/release/easyecs-smoke"
      ;;
    node)
      cp "$here/smoke.mjs" "$work/smoke.mjs"
      cat > "$work/package.json" <<JSON
{
  "name": "easyecs-smoke", "private": true, "type": "module",
  "dependencies": { "easyecs": "file:../easyecs/node" },
  "devDependencies": { "typescript": "5.9.3", "@types/node": "22.19.1" }
}
JSON
      # the module's types (index.d.ts) checked against the program that uses them
      # the module is copied in (--install-links), and copied again each run: npm keeps a copy of the same version
      rm -rf "$work/node_modules/easyecs"
      (cd "$work" && npm install --silent --no-audit --no-fund --install-links \
        && npx tsc --noEmit --allowJs --checkJs --strict --module nodenext --moduleResolution nodenext --target es2022 --types node smoke.mjs)
      node "$work/smoke.mjs"
      ;;
    go)
      cp "$here/smoke.go" "$work/main.go"
      cat > "$work/go.mod" <<GOMOD
module easyecs-smoke

go 1.21

require easyecs v0.0.0

replace easyecs => ../easyecs/go
GOMOD
      (cd "$work" && gofmt -l ../easyecs/go | (! grep .) && go vet ./... && go build -o smoke .)
      "$work/smoke"
      ;;
  esac
done
