# easyecs-sys

**The C functions of a C# ECS world, declared for Rust.**

[EasyEcs](https://ecs.xgamedev.net) is a high-performance archetype Entity Component System (ECS) for C# on .NET 10 and
later. Its `EasyEcs.Native` package publishes a world as a C shared library with Native AOT, so a Rust program
can create the world, update it and read and write its components. The host needs no .NET installed.

This crate declares the functions every such library exports, and does not link them. Use the safe
[`easyecs`](https://crates.io/crates/easyecs) crate, or the `easyecs-world` crate your C# build writes, instead.

| | |
|---|---|
| [Native interop](https://ecs.xgamedev.net/en/docs/guide/production/interop) | Export a world, build it, call it: the full guide |
| [What is EasyEcs?](https://ecs.xgamedev.net) | The C# ECS: plain methods at SIMD speed, no garbage while running |
| [Interop sample](https://github.com/JasonXuDeveloper/EasyEcs/tree/master/samples/Interop) | One world, driven from C, Rust, Node and Go |
| [Benchmarks](https://ecs.xgamedev.net/en/docs/comparison) | Against Friflo.Engine.ECS, Arch and DefaultEcs |

MIT licensed.
