#!/usr/bin/env bash
# Stages the published packages of EasyEcs.Native's bindings (bindings/: the crates easyecs-sys and easyecs, the npm
# package easyecs-native, the Go module) into <out> with the version of Directory.Build.props, the one the bindings
# writer's generated files depend on exactly. The sources carry 0.0.0 (the version lives only in Directory.Build.props);
# Go's module path carries the major (/vN from 2 on), which this checks against the version.
#
#   tools/native/bindings.sh [--check] [out]      (out: artifacts/bindings)
#
# --check also runs each registry's own checks over the staged packages, as a publish would: rustfmt, clippy, crates.io's
# limits on keywords and `cargo publish --workspace --dry-run`; `npm pack --dry-run`; gofmt, go vet and go build. CI runs it on every push; the
# Release workflow stages with it and publishes from <out> (crates.io, npm; the Go module is its tag).
set -euo pipefail
root="$(cd "$(dirname "${BASH_SOURCE[0]}")/../.." && pwd)"
check=0
out="$root/artifacts/bindings"
for arg in "$@"; do
  case "$arg" in
    --check) check=1 ;;
    -*) echo "unknown argument: $arg" >&2; exit 2 ;;
    *) out="$(mkdir -p "$arg" && cd "$arg" && pwd)" ;;
  esac
done

version=$(sed -n 's|.*<Version>\([^<]*\)</Version>.*|\1|p' "$root/Directory.Build.props")
major=${version%%.*}
[ -n "$version" ] || { echo "no <Version> in Directory.Build.props" >&2; exit 1; }

module=$(sed -n 's/^module //p' "$root/bindings/go/easyecs/go.mod")
want="github.com/JasonXuDeveloper/EasyEcs/bindings/go/easyecs"
[ "$major" -ge 2 ] && want="$want/v$major"
if [ "$module" != "$want" ]; then
  echo "::error::bindings/go/easyecs/go.mod is module $module; version $version needs $want (the Release workflow bumps it)" >&2
  exit 1
fi

rm -rf "$out"
mkdir -p "$out"
(cd "$root/bindings" && tar --exclude=target --exclude=node_modules --exclude=Cargo.lock -cf - .) | (cd "$out" && tar -xf -)
# (sed into a copy: GNU's and macOS's sed take -i differently)
edit() { sed "${@:2}" "$1" > "$1.new" && mv "$1.new" "$1"; }
for manifest in "$out"/rust/easyecs-sys/Cargo.toml "$out"/rust/easyecs/Cargo.toml; do
  edit "$manifest" -e "s|^version = \"0\.0\.0\"|version = \"$version\"|" -e "s|version = \"=0\.0\.0\"|version = \"=$version\"|"
done
edit "$out/node/package.json" "s|\"version\": \"0\.0\.0\"|\"version\": \"$version\"|"
if grep -rq '0\.0\.0' "$out/rust" "$out/node/package.json"; then
  echo "::error::a 0.0.0 left in the staged manifests" >&2
  exit 1
fi
echo "bindings $version staged in $out"

if [ "$check" = 1 ]; then
  echo "== rust"
  # crates.io checks these on upload only, past any dry run: at most 5 keywords of 20 characters
  (cd "$out/rust" && cargo metadata --no-deps --format-version 1) | node -e '
    const crates = JSON.parse(require("fs").readFileSync(0, "utf8")).packages, problems = [];
    for (const { name, keywords, categories, description, license } of crates) {
      if (keywords.length > 5) problems.push(`${name}: ${keywords.length} keywords, crates.io takes 5`);
      for (const k of keywords) if (!/^[A-Za-z0-9][A-Za-z0-9_+-]{0,19}$/.test(k)) problems.push(`${name}: keyword "${k}" (at most 20 letters, digits, _ + -)`);
      if (categories.length > 5) problems.push(`${name}: ${categories.length} categories, crates.io takes 5`);
      if (!description || !license) problems.push(`${name}: no description or license`);
    }
    for (const p of problems) console.error(`::error::${p}`);
    process.exit(problems.length ? 1 : 0);'
  (cd "$out/rust" && cargo fmt --check && cargo clippy --quiet -- -D warnings && cargo publish --workspace --dry-run --allow-dirty --quiet)
  echo "== node"
  (cd "$out/node" && npm pack --dry-run --silent >/dev/null && node --check index.mjs)
  echo "== go"
  (cd "$out/go/easyecs" && test -z "$(gofmt -l .)" && go vet ./... && go build ./...)
  echo "bindings $version: every check passed"
fi
