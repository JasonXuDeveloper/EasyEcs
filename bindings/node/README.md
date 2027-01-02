# easyecs-native

**Drive a C# ECS world from Node.js.**

[EasyEcs](https://ecs.xgamedev.net) is a high-performance archetype Entity Component System (ECS) for C# on .NET 10 and
later. Its `EasyEcs.Native` package publishes a world as a C shared library with Native AOT, so a Node program
can create the world, update it and read and write its components. The host needs no .NET installed.

This package is the part every project shares: loading the library (over [koffi](https://koffi.dev)), errors, entities and
the world's core. You rarely install it by hand.

## How to use it

1. In the C# project, add `EasyEcs.Native`, mark the method that makes the world with `[ExportWorld]` and export the
   components the host uses.
2. Publish it with Native AOT. Beside the library, the build writes a module, `easyecs-world`, typed for your components.
3. Depend on `easyecs-world`. It brings this package with it and re-exports what is here.

| | |
|---|---|
| [Native interop](https://ecs.xgamedev.net/en/docs/guide/production/interop) | Export a world, build it, call it: the full guide |
| [What is EasyEcs?](https://ecs.xgamedev.net) | The C# ECS: plain methods at SIMD speed, no garbage while running |
| [Interop sample](https://github.com/JasonXuDeveloper/EasyEcs/tree/master/samples/Interop) | One world, driven from C, Rust, Node and Go |
| [Benchmarks](https://ecs.xgamedev.net/en/docs/comparison) | Against Friflo.Engine.ECS, Arch and DefaultEcs |

MIT licensed.
