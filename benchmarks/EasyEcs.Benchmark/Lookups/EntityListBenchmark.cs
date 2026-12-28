using System;
using System.Runtime.CompilerServices;
using BenchmarkDotNet.Attributes;
using D = DefaultEcs;

namespace EasyEcs.Benchmark;

/// <summary>
/// The worlds of the <see cref="EntityList"/> benchmarks: units with wounds to take, listed in random order, in EasyEcs and
/// in DefaultEcs (<c>pool[entity]</c>, its fastest access: two array reads that do not check that the entity lives).
/// </summary>
public abstract class ListedUnits
{
    public record struct Wounds(int Taken, int Resistance) : IComponent;
    public record struct Armor(int Value) : IComponent;
    public record struct Morale(int Value) : IComponent;
    public record struct Stunned(int Ticks) : IComponent;
    public record struct Squad(int Id) : IComponent, IGroup
    {
        public readonly int Group => Id;
    }

    protected const int Power = 20;

    protected World World;
    protected Entity[] Targets;
    protected D.World Default;
    protected D.Entity[] DefaultTargets;
    private protected EntityList Listed;
    private int[] _moves; // the targets a tick moves, a new window of them each tick
    private int _nextMove;

    private static int[] Order(int count)
    {
        var order = new int[count];
        for (int i = 0; i < count; i++) order[i] = i;
        new Random(42).Shuffle(order);
        return order;
    }

    /// <summary><paramref name="count"/> units, all of them listed, in <paramref name="tables"/> tables (a group's key).</summary>
    protected void Create(int count, int tables = 1)
    {
        var order = Order(count);
        _moves = Order(count);
        new Random(7).Shuffle(_moves);
        World = new World(new WorldOptions { InitialEntityCapacity = count });
        Default = new D.World(count + 1);
        var units = new Entity[count];
        var defaults = new D.Entity[count];
        if (tables == 1) World.Reserve<Wounds, Armor, Morale>(count);
        for (int i = 0; i < count; i++)
        {
            units[i] = World.CreateEntity(new Wounds(0, i % 8), new Armor(i % 5), new Morale(i % 3));
            if (tables > 1) units[i].Set(new Squad(i % tables));
            defaults[i] = Default.CreateEntity();
            defaults[i].Set(new Wounds(0, i % 8));
            defaults[i].Set(new Armor(i % 5));
            defaults[i].Set(new Morale(i % 3));
        }

        Targets = Array.ConvertAll(order, i => units[i]);
        DefaultTargets = Array.ConvertAll(order, i => defaults[i]);
        Listed = new EntityList(World, count);
        Listed.Assign(Targets);
    }

    [GlobalCleanup]
    public void Cleanup()
    {
        World.Dispose();
        Default.Dispose();
    }

    /// <summary>Move the rows of <paramref name="count"/> targets to another table and back at their next turn (a stun that starts or ends).</summary>
    [MethodImpl(MethodImplOptions.NoInlining)] // the walk is compiled as its own loop
    protected void Move(int count)
    {
        for (int i = 0; i < count; i++)
        {
            var target = Targets[_moves[Next()]];
            if (target.Has<Stunned>()) target.Remove<Stunned>();
            else target.Set(new Stunned(3));
        }
    }

    /// <summary>As <see cref="Move"/>, in DefaultEcs.</summary>
    [MethodImpl(MethodImplOptions.NoInlining)] // the walk is compiled as its own loop
    protected void MoveDefault(int count)
    {
        for (int i = 0; i < count; i++)
        {
            var target = DefaultTargets[_moves[Next()]];
            if (target.Has<Stunned>()) target.Remove<Stunned>();
            else target.Set(new Stunned(3));
        }
    }

    protected int Next()
    {
        int at = _nextMove++;
        if (_nextMove == _moves.Length) _nextMove = 0;
        return _moves[at];
    }
}

/// <summary>
/// A tick that moves the rows of some of the listed units, then walks the list once: through the handles, through
/// <c>world.Prefetch</c>, through DefaultEcs, and through an <see cref="EntityList"/>, without and with its prefetches.
/// <c>Moves*</c> is the tick without the walk, to subtract. <c>Moved = 0</c> is also the second and each later walk of a tick.
/// </summary>
[MemoryDiagnoser]
public class EntityListBenchmark : ListedUnits
{
    [Params(10_000, 100_000, 262_144)] public int Units;

    /// <summary>The units whose rows a tick moves: none, one, then 0.1, 1 and 10 % of the list.</summary>
    [Params("0", "one", "0.1%", "1%", "10%")] public string Moved;

    private int _moved;

    [GlobalSetup]
    public void Setup()
    {
        _moved = Moved switch { "0" => 0, "one" => 1, "0.1%" => Units / 1000, "1%" => Units / 100, _ => Units / 10 };
        Create(Units);
    }

    [Benchmark(Baseline = true)]
    public void Handles()
    {
        Move(_moved);
        foreach (var target in Targets)
        {
            ref var wounds = ref target.Get<Wounds>();
            wounds.Taken += Power - wounds.Resistance;
        }
    }

    [Benchmark]
    public void Prefetch()
    {
        Move(_moved);
        foreach (var target in World.Prefetch<Wounds>(Targets))
        {
            ref var wounds = ref target.Get<Wounds>();
            wounds.Taken += Power - wounds.Resistance;
        }
    }

    [Benchmark]
    public void DefaultEcs()
    {
        MoveDefault(_moved);
        var pool = Default.GetComponents<Wounds>();
        foreach (var target in DefaultTargets)
        {
            ref var wounds = ref pool[target];
            wounds.Taken += Power - wounds.Resistance;
        }
    }

    [Benchmark]
    public void List()
    {
        Move(_moved);
        foreach (var target in Listed)
        {
            ref var wounds = ref target.Get<Wounds>();
            wounds.Taken += Power - wounds.Resistance;
        }
    }

    [Benchmark]
    public void ListPrefetch()
    {
        Move(_moved);
        foreach (var target in Listed.Prefetch<Wounds>())
        {
            ref var wounds = ref target.Get<Wounds>();
            wounds.Taken += Power - wounds.Resistance;
        }
    }

    /// <summary>The caller keeps its own array of handles: compared with the kept ones at every walk.</summary>
    [Benchmark]
    public void OwnHandlesCompared()
    {
        Move(_moved);
        Listed.Assign(Targets);
        foreach (var target in Listed.Prefetch<Wounds>())
        {
            ref var wounds = ref target.Get<Wounds>();
            wounds.Taken += Power - wounds.Resistance;
        }
    }

    /// <summary>The loop hands out plain handles: the kept rows are only prefetched, each access looks its entity up.</summary>
    [Benchmark]
    public void PlainHandlesFromKeptRows()
    {
        Move(_moved);
        foreach (var target in Listed.Prefetch<Wounds>())
        {
            ref var wounds = ref target.Entity.Get<Wounds>();
            wounds.Taken += Power - wounds.Resistance;
        }
    }

    [Benchmark] public void Moves() => Move(_moved);
    [Benchmark] public void MovesDefaultEcs() => MoveDefault(_moved);
}

/// <summary>A tick that moves 1 % of the units and walks the list 2 to 4 times.</summary>
[MemoryDiagnoser]
public class EntityListWalksBenchmark : ListedUnits
{
    [Params(10_000, 100_000, 262_144)] public int Units;
    [Params(2, 3, 4)] public int Walks;

    [GlobalSetup] public void Setup() => Create(Units);

    [Benchmark(Baseline = true)]
    public void Handles()
    {
        Move(Units / 100);
        for (int walk = 0; walk < Walks; walk++)
            foreach (var target in Targets)
            {
                ref var wounds = ref target.Get<Wounds>();
                wounds.Taken += Power - wounds.Resistance;
            }
    }

    [Benchmark]
    public void Prefetch()
    {
        Move(Units / 100);
        for (int walk = 0; walk < Walks; walk++)
            foreach (var target in World.Prefetch<Wounds>(Targets))
            {
                ref var wounds = ref target.Get<Wounds>();
                wounds.Taken += Power - wounds.Resistance;
            }
    }

    [Benchmark]
    public void DefaultEcs()
    {
        MoveDefault(Units / 100);
        for (int walk = 0; walk < Walks; walk++)
        {
            var pool = Default.GetComponents<Wounds>();
            foreach (var target in DefaultTargets)
            {
                ref var wounds = ref pool[target];
                wounds.Taken += Power - wounds.Resistance;
            }
        }
    }

    [Benchmark]
    public void ListPrefetch()
    {
        Move(Units / 100);
        for (int walk = 0; walk < Walks; walk++)
            foreach (var target in Listed.Prefetch<Wounds>())
            {
                ref var wounds = ref target.Get<Wounds>();
                wounds.Taken += Power - wounds.Resistance;
            }
    }

    [Benchmark] public void Moves() => Move(Units / 100);
    [Benchmark] public void MovesDefaultEcs() => MoveDefault(Units / 100);
}

/// <summary>The first walk: a list filled with handles it did not hold, then walked once, against the loop over the handles.</summary>
[MemoryDiagnoser]
public class EntityListFirstWalkBenchmark : ListedUnits
{
    [Params(10_000, 100_000, 262_144)] public int Units;

    private Entity[] _others; // the same units in another order: no index keeps its entity
    private bool _swap;

    [GlobalSetup]
    public void Setup()
    {
        Create(Units);
        _others = (Entity[])Targets.Clone();
        new Random(3).Shuffle(_others);
    }

    private Entity[] Fresh() => (_swap = !_swap) ? _others : Targets;

    [Benchmark(Baseline = true)]
    public void Handles()
    {
        foreach (var target in Fresh())
        {
            ref var wounds = ref target.Get<Wounds>();
            wounds.Taken += Power - wounds.Resistance;
        }
    }

    [Benchmark]
    public void Prefetch()
    {
        foreach (var target in World.Prefetch<Wounds>(Fresh()))
        {
            ref var wounds = ref target.Get<Wounds>();
            wounds.Taken += Power - wounds.Resistance;
        }
    }

    [Benchmark]
    public void AssignAndWalk()
    {
        Listed.Assign(Fresh());
        foreach (var target in Listed.Prefetch<Wounds>())
        {
            ref var wounds = ref target.Get<Wounds>();
            wounds.Taken += Power - wounds.Resistance;
        }
    }

    [Benchmark]
    public void AddAndWalk()
    {
        Listed.Clear();
        foreach (var target in Fresh()) Listed.Add(target);
        foreach (var target in Listed.Prefetch<Wounds>())
        {
            ref var wounds = ref target.Get<Wounds>();
            wounds.Taken += Power - wounds.Resistance;
        }
    }
}

/// <summary>
/// A list that changes: each tick 1 % of the listed units die and leave it (the last takes the place) and as many new
/// ones join, then it is walked twice.
/// </summary>
[MemoryDiagnoser]
public class EntityListChurnBenchmark : ListedUnits
{
    [Params(10_000, 100_000, 262_144)] public int Units;

    private int _count;

    [GlobalSetup]
    public void Setup()
    {
        Create(Units);
        _count = Units;
    }

    private void Churn(bool listed)
    {
        for (int i = 0; i < Units / 100; i++)
        {
            int at = Next() % _count;
            Targets[at].Destroy();
            Targets[at] = Targets[--_count];
            if (listed) Listed.RemoveAtSwapBack(at);
        }

        while (_count < Units)
        {
            var joined = World.CreateEntity(new Wounds(0, 3), new Armor(1), new Morale(1));
            Targets[_count++] = joined;
            if (listed) Listed.Add(joined);
        }
    }

    private void ChurnDefault()
    {
        for (int i = 0; i < Units / 100; i++)
        {
            int at = Next() % _count;
            DefaultTargets[at].Dispose();
            DefaultTargets[at] = DefaultTargets[--_count];
        }

        while (_count < Units)
        {
            var joined = Default.CreateEntity();
            joined.Set(new Wounds(0, 3));
            joined.Set(new Armor(1));
            joined.Set(new Morale(1));
            DefaultTargets[_count++] = joined;
        }
    }

    [Benchmark(Baseline = true)]
    public void Handles()
    {
        Churn(false);
        for (int walk = 0; walk < 2; walk++)
            foreach (var target in Targets)
            {
                ref var wounds = ref target.Get<Wounds>();
                wounds.Taken += Power - wounds.Resistance;
            }
    }

    [Benchmark]
    public void Prefetch()
    {
        Churn(false);
        for (int walk = 0; walk < 2; walk++)
            foreach (var target in World.Prefetch<Wounds>(Targets))
            {
                ref var wounds = ref target.Get<Wounds>();
                wounds.Taken += Power - wounds.Resistance;
            }
    }

    [Benchmark]
    public void DefaultEcs()
    {
        ChurnDefault();
        for (int walk = 0; walk < 2; walk++)
        {
            var pool = Default.GetComponents<Wounds>();
            foreach (var target in DefaultTargets)
            {
                ref var wounds = ref pool[target];
                wounds.Taken += Power - wounds.Resistance;
            }
        }
    }

    [Benchmark]
    public void ListPrefetch()
    {
        Churn(true);
        for (int walk = 0; walk < 2; walk++)
            foreach (var target in Listed.Prefetch<Wounds>())
            {
                ref var wounds = ref target.Get<Wounds>();
                wounds.Taken += Power - wounds.Resistance;
            }
    }

    [Benchmark] public void Churns() => Churn(true);
    [Benchmark] public void ChurnsDefaultEcs() => ChurnDefault();
}

/// <summary>100,000 units in many tables (a group each), with no row moved and with 1 % of them.</summary>
[MemoryDiagnoser]
public class EntityListTablesBenchmark : ListedUnits
{
    [Params(16, 256, 4_096)] public int Tables;
    [Params(0, 1_000)] public int Moved;

    [GlobalSetup] public void Setup() => Create(100_000, Tables);

    [Benchmark(Baseline = true)]
    public void Handles()
    {
        Move(Moved);
        foreach (var target in Targets)
        {
            ref var wounds = ref target.Get<Wounds>();
            wounds.Taken += Power - wounds.Resistance;
        }
    }

    [Benchmark]
    public void Prefetch()
    {
        Move(Moved);
        foreach (var target in World.Prefetch<Wounds>(Targets))
        {
            ref var wounds = ref target.Get<Wounds>();
            wounds.Taken += Power - wounds.Resistance;
        }
    }

    [Benchmark]
    public void DefaultEcs()
    {
        MoveDefault(Moved);
        var pool = Default.GetComponents<Wounds>();
        foreach (var target in DefaultTargets)
        {
            ref var wounds = ref pool[target];
            wounds.Taken += Power - wounds.Resistance;
        }
    }

    [Benchmark]
    public void ListPrefetch()
    {
        Move(Moved);
        foreach (var target in Listed.Prefetch<Wounds>())
        {
            ref var wounds = ref target.Get<Wounds>();
            wounds.Taken += Power - wounds.Resistance;
        }
    }

    [Benchmark] public void Moves() => Move(Moved);
    [Benchmark] public void MovesDefaultEcs() => MoveDefault(Moved);
}

/// <summary>Three components of each unit, one written and two read, with no row moved and with 1 % of them.</summary>
[MemoryDiagnoser]
public class EntityListOfThreeBenchmark : ListedUnits
{
    [Params(10_000, 100_000, 262_144)] public int Units;
    [Params(false, true)] public bool Moving;

    [GlobalSetup] public void Setup() => Create(Units);

    private int Moved => Moving ? Units / 100 : 0;

    [Benchmark(Baseline = true)]
    public void Handles()
    {
        Move(Moved);
        foreach (var target in Targets)
        {
            ref var wounds = ref target.Get<Wounds>();
            wounds.Taken += Power - wounds.Resistance - target.Read<Armor>().Value * target.Read<Morale>().Value;
        }
    }

    [Benchmark]
    public void Prefetch()
    {
        Move(Moved);
        foreach (var target in World.Prefetch<Wounds, Armor, Morale>(Targets))
        {
            ref var wounds = ref target.Get<Wounds>();
            wounds.Taken += Power - wounds.Resistance - target.Read<Armor>().Value * target.Read<Morale>().Value;
        }
    }

    [Benchmark]
    public void DefaultEcs()
    {
        MoveDefault(Moved);
        var wounded = Default.GetComponents<Wounds>();
        var armors = Default.GetComponents<Armor>();
        var morales = Default.GetComponents<Morale>();
        foreach (var target in DefaultTargets)
        {
            ref var wounds = ref wounded[target];
            wounds.Taken += Power - wounds.Resistance - armors[target].Value * morales[target].Value;
        }
    }

    [Benchmark]
    public void List()
    {
        Move(Moved);
        foreach (var target in Listed)
        {
            ref var wounds = ref target.Get<Wounds>();
            wounds.Taken += Power - wounds.Resistance - target.Read<Armor>().Value * target.Read<Morale>().Value;
        }
    }

    [Benchmark]
    public void ListPrefetch()
    {
        Move(Moved);
        foreach (var target in Listed.Prefetch<Wounds, Armor, Morale>())
        {
            ref var wounds = ref target.Get<Wounds>();
            wounds.Taken += Power - wounds.Resistance - target.Read<Armor>().Value * target.Read<Morale>().Value;
        }
    }

    [Benchmark] public void Moves() => Move(Moved);
    [Benchmark] public void MovesDefaultEcs() => MoveDefault(Moved);
}

/// <summary>100,000 units in many short lists (a spell's targets, a room's members), each walked once a tick.</summary>
[MemoryDiagnoser]
public class EntityListShortBenchmark : ListedUnits
{
    [Params(4, 16, 100)] public int Length;
    [Params(0, 1_000)] public int Moved;

    private Entity[][] _handles;
    private D.Entity[][] _defaults;
    private EntityList[] _lists;

    [GlobalSetup]
    public void Setup()
    {
        Create(100_000);
        int lists = 100_000 / Length;
        _handles = new Entity[lists][];
        _defaults = new D.Entity[lists][];
        _lists = new EntityList[lists];
        for (int i = 0; i < lists; i++)
        {
            _handles[i] = Targets.AsSpan(i * Length, Length).ToArray();
            _defaults[i] = DefaultTargets.AsSpan(i * Length, Length).ToArray();
            _lists[i] = new EntityList(World, Length);
            _lists[i].Assign(_handles[i]);
        }
    }

    [Benchmark(Baseline = true)]
    public void Handles()
    {
        Move(Moved);
        foreach (var targets in _handles)
            foreach (var target in targets)
            {
                ref var wounds = ref target.Get<Wounds>();
                wounds.Taken += Power - wounds.Resistance;
            }
    }

    [Benchmark]
    public void Prefetch()
    {
        Move(Moved);
        foreach (var targets in _handles)
            foreach (var target in World.Prefetch<Wounds>(targets))
            {
                ref var wounds = ref target.Get<Wounds>();
                wounds.Taken += Power - wounds.Resistance;
            }
    }

    [Benchmark]
    public void DefaultEcs()
    {
        MoveDefault(Moved);
        var pool = Default.GetComponents<Wounds>();
        foreach (var targets in _defaults)
            foreach (var target in targets)
            {
                ref var wounds = ref pool[target];
                wounds.Taken += Power - wounds.Resistance;
            }
    }

    [Benchmark]
    public void List()
    {
        Move(Moved);
        foreach (var targets in _lists)
            foreach (var target in targets)
            {
                ref var wounds = ref target.Get<Wounds>();
                wounds.Taken += Power - wounds.Resistance;
            }
    }

    [Benchmark]
    public void ListPrefetch()
    {
        Move(Moved);
        foreach (var targets in _lists)
            foreach (var target in targets.Prefetch<Wounds>())
            {
                ref var wounds = ref target.Get<Wounds>();
                wounds.Taken += Power - wounds.Resistance;
            }
    }

    [Benchmark] public void Moves() => Move(Moved);
    [Benchmark] public void MovesDefaultEcs() => MoveDefault(Moved);
}
