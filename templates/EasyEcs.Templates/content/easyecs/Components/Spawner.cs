using EasyEcs;

namespace EasyEcsApp;

// How many bullets SpawnSystem creates in a wave. Set up at startup (Program.cs).
public record struct Spawner(int Wave) : ISingletonComponent;
