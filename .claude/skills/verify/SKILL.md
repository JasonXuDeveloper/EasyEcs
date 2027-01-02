---
name: verify
description: "The full EasyEcs gate before merging to master - build, tests, doc fences, API reference, docs site, samples, templates, AOT, live demo - then landing on master and how the owner cuts a release. Use before any merge or push to master, after merging audit branches, and before a release. Triggers: merge, land, push to master, release, \"is it ready\", 合并, 合到 master, 发版, 发布, 检查能不能合."
metadata:
  internal: true
---

# Verify

```bash
export PATH=$PATH:/root/.dotnet:/root/.dotnet/tools:/root/.bun/bin DOTNET_ROOT=/root/.dotnet   # cloud sessions
dotnet build -c Release                          # 0 warnings (warnings are treated as real problems)
dotnet test                                      # all NUnit tests on .NET 10 and .NET 11 (L27), generator caching and allocation tests included
dotnet run -c Release --project tools/docs/DocCheck   # every C# fence of the docs compiles: "0 problems"
dotnet run --project tools/docs/ApiDocs               # reference pages + Chinese entries: "0 problem(s)"
(cd docs && bun run check && bun run build)      # links, anchors, icons, zh terms; SEO and search expectations
.github/scripts/check-sample.sh samples/HelloWorld   # and SaveLoad, MultiWorld, HotReload, Actors, VoxelServer (output == README + docs page)
dotnet run --no-build -c Release --project samples/GameLoop -- --ticks 30
bash templates/smoke.sh                          # dotnet new templates pack, build, run, test
tools/agents.sh --check                          # AGENTS.md indexes current, CLAUDE.md = @AGENTS.md, every source file in its map
npx -y skills add . --list                       # lists only `easyecs`: every development skill has metadata.internal: true
dotnet publish tests/EasyEcs.Aot -c Release -r linux-x64 -o <scratch>/aot && <scratch>/aot/EasyEcs.Aot   # no AOT warning, checks pass
tests/EasyEcs.Native.Aot/smoke.sh                # a world as a C library, driven from C, Rust, Node, Go (cc, cargo, node, go)
tools/native/bindings.sh --check                 # the bindings' published packages as crates.io, npm and Go check them
tests/EasyEcs.Native.Package/package.sh          # the EasyEcs.Native package packed, consumed, published, smoke-tested
```

- `samples/Godot` runs only where a Godot .NET editor is installed (CI: `check-sample.sh samples/Godot --ticks 120`
  with `GODOT` set); locally, build it with `dotnet build samples/Godot`.

- Changed `src/EasyEcs.Core`, the generator or `demo/`? Rebuild the live demo: `bash docs/scripts/build-demo.sh`
  and commit `docs/public/demo` (Cloudflare has no .NET).
- Changed a public XML doc comment? ApiDocs reports the stale Chinese entry in `tools/docs/ApiDocs/zh/`; fix its text and hash.
  Never commit the reference while ApiDocs reports problems: a stale entry once turned 23 Chinese pages English
  (`audit-docs`, zh). Before a merge, read `git diff <base> -- docs/content`: no Chinese line replaced by English, no
  English page losing content or gaining Chinese or `/zh/` links, en and zh still saying the same.
- Renamed a heading anchor? `bun run build` runs `lint:search`: update `docs/scripts/search-expectations.json`.
- Changed a hot path? Measure it with `tools/perf/bench.sh <classes>` (its classes and WorldSimulation, BattleServer,
  the neighbors; the decision numbers come from one quiet machine, `audit-perf`), and refresh the site's rows from CI
  (owner, L17): the `Benchmarks` workflow with those classes, then `tools/perf/sync-ci.sh <run id> --merge`, which lists
  the rows that moved 15 % or allocate differently. Each slower row or new allocation is
  run against `origin/master` (two rounds, the copy outside the repo) and fixed or explained before the numbers ship. Every BenchmarkDotNet run goes through `flock /tmp/bench.lock`;
  numbers taken while builds, tests or samples run outside the lock are noise (parallel rows swing by 2x): rerun them
  on a quiet machine.
- Long commands (`bun run build`, the demo, BenchmarkDotNet) run in the background.
- A failure that comes and goes: reproduce it first (a steady-state check 10 or more times) before bisecting, or the
  bisect blames an innocent commit; a generator merge is proven innocent by diffing its generated code against the
  parent's (VoxelServer's allocation, 2026-10-27, blamed feat-views; the cause was copy-on-write lists after a restore).
- Before a release (owner, L17: the site's numbers come from CI): dispatch the `Benchmarks` workflow on the final code
  with `--site` (`gh workflow run benchmarks.yml -f classes=--site`, a few hours), then `tools/perf/sync-ci.sh <run id>`:
  it downloads the artifact and makes its reports the whole set (`sync-benchmarks --replace`, so a new SDK or runner
  CPU replaces the old set instead of being refused; a class that failed in the run refuses the sync, `--partial`
  drops it); read the moved rows, commit `docs/src/data/bench.json` with the README,
  whose numbers the script rewrote (`bun run lint:readme` in `docs/`), changelog / README "What's new" / migration complete, the
  roadmap updated; the GitHub description's numbers are the owner's to change (say so).

## Landing

- Commits: logic, docs and CI separate (AGENTS.md). Merge `origin/master` first if it moved (owner PRs), then
  `git checkout master && git merge --ff-only <work-branch> && git push origin master`.
- Never trigger a release.

## Releases (the owner's)

- The version lives only in `Directory.Build.props` (the packages, EasyEcs.Core and the bundled generator carry it;
  `tools/native/bindings.sh` stamps it into the staged crates and npm package, whose sources say 0.0.0). The one copy
  Go forces is the major in `bindings/go/easyecs/go.mod`'s module path (`/v4`), which the Release workflow bumps with the
  version and `bindings.sh` checks.
- The owner runs GitHub Actions -> Release -> Run workflow on `master` with a version
  (`gh workflow run release.yml -f version=X.Y.Z`). Job `tag` bumps `Directory.Build.props` (and the Go module path's
  major), builds and tests, commits `Bump to vX.Y.Z` and tags it `vX.Y.Z` and `bindings/go/easyecs/vX.Y.Z` (the Go
  module's release); job `bindings` publishes the packages EasyEcs.Native's generated bindings depend on, at the same
  version: crates.io `easyecs-sys` then `easyecs`, npm `easyecs-native`, and fetches the Go module
  `github.com/JasonXuDeveloper/EasyEcs/bindings/go/easyecs/v4` through proxy.golang.org; job `publish`, after it, packs
  EasyEcs, EasyEcs.Native and EasyEcs.Templates, checks them (`tools/native/check-package.sh`), pushes to NuGet through
  Trusted Publishing (OIDC, no API key; nuget.org policy: repository EasyEcs, workflow `release.yml`) and creates the
  GitHub release with generated notes (merged pull requests), so changes land through pull requests with meaningful
  titles. A failed job is retried with "Re-run failed jobs" (a version a registry already has is skipped). When the workflow
  itself was at fault a re-run keeps its old text: fix it on master and run Release again with the same version, which
  publishes the tag as it is (a version with a GitHub release is refused).
- What the owner sets up for the bindings (no secret is ever stored; owner, ledger L51):
  - **First release with EasyEcs.Native**: a registry trusts a workflow only for a package that exists, so the owner
    publishes the first version of the three packages by hand, from a machine already logged in (`cargo login`,
    `npm login`; `npm whoami` must print a name: without one a publish fails with E404), right before running the Release workflow with the same version:
    ```bash
    git checkout master && git pull
    sed -i 's|<Version>[^<]*</Version>|<Version>X.Y.Z</Version>|' Directory.Build.props   # local only, not committed
    tools/native/bindings.sh --check                     # stages artifacts/bindings with X.Y.Z and runs each registry's checks
    (cd artifacts/bindings/rust && cargo publish -p easyecs-sys --allow-dirty && cargo publish -p easyecs --allow-dirty)
    (cd artifacts/bindings/node && npm publish --access public)   # a pre-release: add --tag next
    git checkout Directory.Build.props
    ```
    Then set up Trusted Publishing on each: crates.io -> `easyecs-sys` and `easyecs` -> Settings -> Trusted Publishing
    -> Add GitHub: owner `JasonXuDeveloper`, repository `EasyEcs`, workflow `release.yml`; npm -> `easyecs-native` ->
    Settings -> Trusted Publisher -> GitHub Actions: the same. Then `gh workflow run release.yml -f version=X.Y.Z`: its
    `bindings` job finds X.Y.Z on both registries and skips them (its crates.io login already goes through OIDC), and
    every later release publishes through OIDC alone.
    - Go: nothing (the module is the repository's tag; pkg.go.dev lists it after the workflow's fetch).
    - NuGet: the existing Trusted Publishing policy covers EasyEcs.Native (same owner, repository and workflow).
  - **Before the next release, look at npm's Trusted Publisher** (npmjs.com/package/easyecs-native/access): a new one lapses unless a
    workflow publishes within two days, and 4.8.0 was published by hand, so it lapses on 2027-01-04. Delete it and add it again
    with the same values and `npm publish` among its permissions; the first publish from CI makes it stay. A first publish by hand may wait as a staged
    version (`npm stage list`, `npm stage approve <id>`, npm 11.15 or later); until approved the registry shows `0.0.0-stage`.
  - The npm name is `easyecs-native` because `easyecs` on npm belongs to another project (2026-12-16); the crate names
    `easyecs` and `easyecs-sys` were free.
