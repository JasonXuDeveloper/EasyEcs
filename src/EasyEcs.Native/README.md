# EasyEcs.Native

Call a C# [EasyEcs](https://ecs.xgamedev.net) simulation from C, Rust, Go or Node.js.
Native AOT builds a shared library for the host's platform. The host needs no .NET installation.

## Export a world

In a .NET 10+ class library, run:

```bash
dotnet add package EasyEcs.Native
```

This also installs EasyEcs. Set `PublishAot` to `true` and `NativeLib` to `Shared` in the project's
`PropertyGroup`. Start with a world that has one entity:

```csharp
using EasyEcs;
using EasyEcs.Native;

[assembly: ExportComponent<Simulation.Health>]

namespace Simulation;

public record struct Health(int Value) : IComponent;

internal static class Game
{
    [ExportWorld]
    static World Create()
    {
        var world = new World();
        world.CreateEntity(new Health(100));
        return world;
    }
}
```

Install the [Native AOT prerequisites](https://learn.microsoft.com/dotnet/core/deploying/native-aot/).
Publish for your host, for example on Linux x64:

```bash
dotnet publish -c Release -r linux-x64 -o publish
```

## Call it from the host

Keep the library beside the generated `publish/easyecs/` directory. For Node.js, install the local
module with `npm install --install-links ./publish/easyecs/node` and run this as `game.mjs` with `node game.mjs`:

```js
import { World } from 'easyecs-world';

const world = World.create();
try {
  world.update();
  console.log(world.entityCount()); // 1
} finally {
  world.destroy();
}
```

For C, include `c/easyecs.g.h`. For Rust and Go, depend on the generated `easyecs-world` crate or
module under `rust/` or `go/`. The generated packages pull in the shared runtime for each language.

[Build and link each host](https://ecs.xgamedev.net/en/docs/guide/production/interop) ·
[Complete example: batch spawning, queries and host systems](https://ecs.xgamedev.net/en/docs/samples/interop) ·
[Source](https://github.com/JasonXuDeveloper/EasyEcs/tree/master/samples/Interop)
