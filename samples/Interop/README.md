# Interop

A world written in C#, published with Native AOT as a C shared library, and driven by a program in C, Rust, Node or Go.
The game is a wave of monsters walking at a tower that burns those in range: the host spawns the wave, steps the world,
reads it, and adds a system of its own. Read [HelloWorld](../HelloWorld) first.

What each file teaches, with its code, is on the docs site: [Interop](https://ecs.xgamedev.net/en/docs/samples/interop)
([中文](https://ecs.xgamedev.net/zh/docs/samples/interop)). The reference is the guide page
[Native interop and host systems](https://ecs.xgamedev.net/en/docs/guide/production/interop).

## Files, in reading order

| File | What it holds |
|---|---|
| [Components.cs](Components.cs) | `Position`, `Velocity`, `Health` and the `Tower` and `Score` singletons |
| [Systems.cs](Systems.cs) | `MoveSystem`, `BurnSystem`, `DeathSystem`, `LeakSystem`: one job each, all vector loops |
| [World.cs](World.cs) | what the host can see (`ExportQuery`, `ExportComponent`) and `[ExportWorld]`, which makes a world |
| [Interop.csproj](Interop.csproj) | `PublishAot` and `NativeLib=Shared` make it a native library |
| [hosts/c/game.c](hosts/c/game.c) | the C host, over the header `easyecs.g.h` |
| [hosts/rust/src/main.rs](hosts/rust/src/main.rs) | the Rust host, over the crate `easyecs-world` |
| [hosts/node/game.mjs](hosts/node/game.mjs) | the Node host, over the npm package `easyecs-world` |
| [hosts/go/main.go](hosts/go/main.go) | the Go host, over the module `easyecs-world` |
| [run.sh](run.sh) | plumbing that is not the lesson: publishes the library, then builds and runs the hosts |

The four hosts do the same thing and print the same lines. Each moves data in batches: it spawns the wave from arrays,
reads it as runs of the world's own rows, copies by ids, and never calls into the library once per monster.

## Run it

On Linux, with the .NET SDK and the platform's C toolchain (Native AOT needs it):

```bash
samples/Interop/run.sh c          # or rust, node, go; several at once; none: all four
```

`run.sh` needs what the chosen host needs: a C compiler; cargo; Node with npm (it installs [koffi](https://koffi.dev/)
from the npm registry); Go 1.22 or later. By hand, from the repository root, the C host is:

```bash
dotnet publish samples/Interop -c Release -r linux-x64 -o samples/Interop/publish
cd samples/Interop
cc -Ipublish/easyecs/c hosts/c/game.c -Lpublish -l:Interop.so -Wl,-rpath,"$PWD/publish" -o publish/game-c
publish/game-c
```

The publish writes `Interop.so` and, in `publish/easyecs/`, the header and the Rust, Node and Go bindings. On another
platform publish with its runtime identifier (`RID=linux-arm64 samples/Interop/run.sh c`); the commands above are
written for Linux.

## Where the bindings come from

The generated bindings depend on parts every world shares: the crates `easyecs` and `easyecs-sys`, the npm package
`easyecs-native` and the Go module `bindings/go/easyecs`. The sample takes them from this repository: `run.sh` stages
[`bindings/`](../../bindings) into `publish/packages` with `tools/native/bindings.sh`, and each host points at it.

With the published packages at your `EasyEcs.Native` version, a host of your own needs none of that:

| Host | What goes away |
|---|---|
| Rust | the `[patch.crates-io]` section of `Cargo.toml` |
| Node | the `easyecs-native` dependency and the `overrides` entry of `package.json` |
| Go | the `replace` of the published module (`go mod tidy` fetches it) |

And the C# project needs one line, `<PackageReference Include="EasyEcs.Native" Version="..."/>`, instead of the project
references and the import in `Interop.csproj`.

## Expected output

The same from every host, on every run.

```text
tower: range 16, damage 3
wave: 1000 monsters
after 20 ticks: 641 alive, 192 killed, 167 leaked
the living: 15488 health left, the nearest at x = 1
of monsters 8 to 11, 2 alive, health 16 0 12 0
after 80 ticks: 0 alive, 783 killed, 217 leaked
the mud slowed 3074 steps
```

The first twenty ticks run without the mud. It is the host's system, run inside each update between `MoveSystem` and
`BurnSystem`, so a monster it holds back stays longer in the tower's range.
