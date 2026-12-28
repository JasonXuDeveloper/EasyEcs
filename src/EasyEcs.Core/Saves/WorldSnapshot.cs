namespace EasyEcs;

/// <summary>
/// A copy of a world's entities, components and singletons, taken by <see cref="World.Capture()"/> and put back by
/// <see cref="World.Restore(WorldSnapshot)"/> (systems and options are not part of it). Holds the copies only; it can be restored any
/// number of times, into the world it was taken from. <see cref="World.Capture(WorldSnapshot)"/> overwrites it,
/// reusing its arrays (no allocation once they are large enough).
/// </summary>
public sealed class WorldSnapshot
{
    internal WorldSnapshot(World world) => World = world;

    internal readonly World World;

    /// <summary>
    /// The native blocks of the copies (entity rows, unmanaged columns, free ids): freed by the finalizer once the snapshot
    /// is dropped, or with its world (<see cref="World.Dispose"/> cannot reach it: a snapshot outlives it as plain data).
    /// </summary>
    internal readonly NativeColumns Native = new();
    internal NativeArray<EntityMeta> Meta;
    internal int NextId;           // the entity records in use: Meta[..NextId]
    internal NativeArray<int> FreeIds;
    internal int FreeCount;        // FreeIds[..FreeCount]
    internal Archetype.TableCopy[] Tables = [];
    internal int TableCount;       // Tables[..TableCount], by the world's table order
    internal SingletonBox[] Singletons = [];
    internal int TypesRemoved;     // the world's World.TypesRemoved at the capture: its tables still exist while equal

    // Whether the world held exactly these rows at its StorageVersion and Rewrites below (the last capture into it or
    // restore from it): while both still match, no entity record or table row changed but values written since, so a
    // capture or restore copies those alone (World.InSync).
    internal bool Synced;
    internal long StorageVersion;
    internal int Rewrites;

    /// <summary>Alive entities in the snapshot.</summary>
    public int EntityCount { get; internal set; }
}
