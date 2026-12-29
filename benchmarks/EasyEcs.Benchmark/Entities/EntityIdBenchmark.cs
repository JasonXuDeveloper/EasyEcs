using System;
using System.Runtime.CompilerServices;
using BenchmarkDotNet.Attributes;

namespace EasyEcs.Benchmark;

/// <summary>
/// Comparing identities, 1,000 a call: "not itself" of a loop over neighbors (ids or handles from a list against the
/// row's own, held in registers), two lists of ids element by element, and the ids of handles against ids a component keeps.
/// </summary>
[MemoryDiagnoser]
public class EntityIdBenchmark
{
    private const int Count = 1000;
    private readonly EntityId[] _ids = new EntityId[Count], _others = new EntityId[Count];
    private readonly Entity[] _handles = new Entity[Count];
    private World _world;

    [GlobalSetup]
    public void Setup()
    {
        _world = new World();
        for (int i = 0; i < Count; i++) _handles[i] = _world.CreateEntity();
        var random = new Random(1);
        for (int i = 0; i < Count; i++)
        {
            _ids[i] = _handles[i].Id;
            _others[i] = _handles[random.Next(2) == 0 ? i : random.Next(Count)].Id;
        }
    }

    [GlobalCleanup]
    public void Cleanup() => _world.Dispose();

    [Benchmark]
    public int NotItselfById() => OthersThan(_ids, _handles[Count / 2]);

    [Benchmark]
    public int NotItselfByHandle() => OthersThan(_handles, _handles[Count / 2]);

    [Benchmark]
    public int TwoLists()
    {
        var ids = _ids;
        var others = _others;
        int same = 0;
        for (int i = 0; i < ids.Length && i < others.Length; i++)
            if (ids[i] == others[i])
                same++;
        return same;
    }

    [Benchmark]
    public int HandlesAndIds()
    {
        var handles = _handles;
        var ids = _others;
        int same = 0;
        for (int i = 0; i < handles.Length && i < ids.Length; i++)
            if (handles[i].Id == ids[i])
                same++;
        return same;
    }

    // Not inlined, as a [ForEach] method's handle parameter reaches its loop: by value.
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static int OthersThan(ReadOnlySpan<EntityId> neighbors, Entity self)
    {
        int sum = 0;
        foreach (var id in neighbors)
        {
            if (id == self.Id) continue;
            sum += id.Index;
        }
        return sum;
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static int OthersThan(ReadOnlySpan<Entity> neighbors, Entity self)
    {
        int sum = 0;
        foreach (var other in neighbors)
        {
            if (other == self) continue;
            sum += other.Id.Index;
        }
        return sum;
    }
}
