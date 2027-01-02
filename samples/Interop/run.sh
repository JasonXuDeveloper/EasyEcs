#!/usr/bin/env bash
# Plumbing, not ECS: publishes the world (World.cs) as a shared library with its bindings, then builds and runs a host.
#
#   samples/Interop/run.sh [c] [rust] [node] [go]     (no language: all four, each printing the same lines)
#
# Only the hosts' output goes to standard output; building goes to standard error. Needs the .NET SDK, the platform's C
# toolchain (Native AOT), and each chosen host's: a C compiler, cargo, node with npm, go. Linux (RID: linux-x64 unless
# set).
set -euo pipefail
here="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
root="$(cd "$here/../.." && pwd)"
out="$here/publish"
languages=("$@")
[ ${#languages[@]} -gt 0 ] || languages=(c rust node go)

{
  dotnet publish "$here/Interop.csproj" -c Release -r "${RID:-linux-x64}" -o "$out"
  # The parts every world's bindings share (the crates easyecs and easyecs-sys, the npm package easyecs-native, the Go
  # module), staged from the repository's bindings/ with the version the generated files ask for. A project that uses
  # the published packages skips this.
  "$root/tools/native/bindings.sh" "$out/packages"
} >&2

for language in "${languages[@]}"; do
  host="$here/hosts/$language"
  case "$language" in
    c)
      cc -std=c11 -O2 -Wall -Wextra -Werror -I"$out/easyecs/c" "$host/game.c" -L"$out" -l:Interop.so \
        -Wl,-rpath,"$out" -o "$out/game-c" >&2
      "$out/game-c"
      ;;
    rust)
      # (cargo runs it: a user's cargo settings may put the program elsewhere than target/; DYLD_: macOS)
      LD_LIBRARY_PATH="$out" DYLD_LIBRARY_PATH="$out" cargo run --quiet --release --manifest-path "$host/Cargo.toml"
      ;;
    node)
      # npm keeps its copy of a package of the same version, so the generated ones are removed first
      rm -rf "$host/node_modules/easyecs-world" "$host/node_modules/easyecs-native"
      (cd "$host" && npm install --silent --no-audit --no-fund) >&2
      node "$host/game.mjs"
      ;;
    go)
      # go.mod names the published module by no version and no major: the replace pointing at the staged copy goes into
      # a modfile of the publish folder, leaving the committed go.mod as it is
      core=$(sed -n 's/^module //p' "$out/packages/go/easyecs/go.mod")
      cp "$host/go.mod" "$out/go-host.mod"
      (cd "$host" \
        && go mod edit -replace "$core=../../publish/packages/go/easyecs" "$out/go-host.mod" \
        && go mod tidy -modfile="$out/go-host.mod" \
        && go build -modfile="$out/go-host.mod" -o "$out/game-go" .) >&2
      "$out/game-go"
      ;;
    *)
      echo "unknown host: $language (c, rust, node or go)" >&2
      exit 2
      ;;
  esac
done
