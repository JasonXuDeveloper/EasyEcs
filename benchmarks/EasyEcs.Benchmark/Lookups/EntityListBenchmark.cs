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
    public record struct Shot(int Ticks) : IComponent;
    public record struct Squad(int Id) : IComponent, IGroup
    {
        public readonly int Group => Id;
    }

    protected const int Power = 20;

    protected World World;
    protected Entity[] Targets;
    protected D.World Default;
    protected D.Entity[] DefaultTargets;
    protected EntityList Listed;
    private int[] _moves; // the targets a tick moves, a new window of them each tick
    private int _nextMove;
    private readonly Entity[] _shots = new Entity[1_024];
    private int _nextShot;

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
        World.GroupBy<Squad>(); // a table per squad
        Default = new D.World(count + 1);
        var units = new Entity[count];
        var defaults = new D.Entity[count];
        if (tables == 1) World.Reserve<Wounds, Armor, Morale, Squad>(count);
        for (int i = 0; i < count; i++)
        {
            units[i] = World.CreateEntity(new Wounds(0, i % 8), new Armor(i % 5), new Morale(i % 3), new Squad(0));
            if (tables > 1) units[i].Set(new Squad(i % tables));
            defaults[i] = Default.CreateEntity();
            defaults[i].Set(new Wounds(0, i % 8));
            defaults[i].Set(new Armor(i % 5));
            defaults[i].Set(new Morale(i % 3));
            defaults[i].Set(new Squad(i % tables));
        }

        for (int i = 0; i < _shots.Length; i++) _shots[i] = World.CreateEntity(new Shot(3));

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

    /// <summary>
    /// Move the rows of <paramref name="count"/> targets to the next group's table (a unit that changes squads); the last row
    /// of the old one fills each place.
    /// </summary>
    [MethodImpl(MethodImplOptions.NoInlining)] // the walk is compiled as its own loop
    protected void Move(int count)
    {
        for (int i = 0; i < count; i++)
        {
            var target = Targets[_moves[Next()]];
            target.Set(new Squad(target.Read<Squad>().Id ^ 1));
        }
    }

    /// <summary>As <see cref="Move"/>, in DefaultEcs, where a value changes and nothing moves.</summary>
    [MethodImpl(MethodImplOptions.NoInlining)]
    protected void MoveDefault(int count)
    {
        for (int i = 0; i < count; i++)
        {
            var target = DefaultTargets[_moves[Next()]];
            target.Set(new Squad(target.Get<Squad>().Id ^ 1));
        }
    }

    /// <summary>Stun <paramref name="count"/> targets, or end it: a component that comes and goes, whose rows stay where they are.</summary>
    [MethodImpl(MethodImplOptions.NoInlining)]
    protected void Stun(int count)
    {
        for (int i = 0; i < count; i++)
        {
            var target = Targets[_moves[Next()]];
            if (target.Has<Stunned>()) target.Remove<Stunned>();
            else target.Set(new Stunned(3));
        }
    }

    /// <summary>As <see cref="Stun"/>, in DefaultEcs.</summary>
    [MethodImpl(MethodImplOptions.NoInlining)]
    protected void StunDefault(int count)
    {
        for (int i = 0; i < count; i++)
        {
            var target = DefaultTargets[_moves[Next()]];
            if (target.Has<Stunned>()) target.Remove<Stunned>();
            else target.Set(new Stunned(3));
        }
    }

    /// <summary>A shot is fired and the oldest one ends: rows of a table no list holds come and go.</summary>
    [MethodImpl(MethodImplOptions.NoInlining)]
    protected void Shoot(int count)
    {
#pragma warning disable EECS031 // shots end and start one at a time in a game, which this case measures
        for (int i = 0; i < count; i++)
        {
            ref var shot = ref _shots[_nextShot++ & (_shots.Length - 1)];
            shot.Destroy();
            shot = World.CreateEntity(new Shot(3));
        }
#pragma warning restore EECS031
    }

    protected int Next()
    {
        int at = _nextMove++;
        if (_nextMove == _moves.Length) _nextMove = 0;
        return _moves[at];
    }
}

/// <summary>
/// A tick that changes some units, then walks the list once: through the handles, through <c>world.Prefetch</c>, through
/// DefaultEcs, and through an <see cref="EntityList"/>: its loop, without and with its prefetches, and its pass (<c>ForEach</c> of a
/// lambda). <c>Changes*</c> is the tick without
/// the walk, to subtract. No change is also the second and each later walk of a tick.
/// </summary>
[MemoryDiagnoser]
public class EntityListBenchmark : ListedUnits
{
    [Params(1_000, 10_000, 100_000, 262_144)] public int Units;

    /// <summary>
    /// What the tick changes: nothing; 1 % of the units stunned (no row moves); 100 shots of a table no list holds; one, 1
    /// and 10 % of the units moved to another table.
    /// </summary>
    [Params("none", "stun 1%", "shots", "move one", "move 1%", "move 10%")] public string Change;

    private int _moved;
    private int _stunned;
    private int _shot;

    [GlobalSetup]
    public void Setup()
    {
        _moved = Change switch { "move one" => 1, "move 1%" => Units / 100, "move 10%" => Units / 10, _ => 0 };
        _stunned = Change == "stun 1%" ? Units / 100 : 0;
        _shot = Change == "shots" ? 100 : 0;
        Create(Units);
        if (_stunned != 0) // every unit was stunned once: its row has the component's place
            foreach (var target in Targets) { target.Set(new Stunned(3)); target.Remove<Stunned>(); }
        if (_moved != 0) Move(Units / 2); // both squads hold units
    }

    private void Tick()
    {
        Move(_moved);
        Stun(_stunned);
        Shoot(_shot);
    }

    private void TickDefault()
    {
        MoveDefault(_moved);
        StunDefault(_stunned);
    }

    [Benchmark(Baseline = true)]
    public void Handles()
    {
        Tick();
        foreach (var target in Targets)
        {
            ref var wounds = ref target.Get<Wounds>();
            wounds.Taken += Power - wounds.Resistance;
        }
    }

    [Benchmark]
    public void Prefetch()
    {
        Tick();
        foreach (var target in World.Prefetch<Wounds>(Targets))
        {
            ref var wounds = ref target.Get<Wounds>();
            wounds.Taken += Power - wounds.Resistance;
        }
    }

    [Benchmark]
    public void DefaultEcs()
    {
        TickDefault();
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
        Tick();
        foreach (var target in Listed)
        {
            ref var wounds = ref target.Get<Wounds>();
            wounds.Taken += Power - wounds.Resistance;
        }
    }

    [Benchmark]
    public void ListPrefetch()
    {
        Tick();
        foreach (var target in Listed.Prefetch<Wounds>())
        {
            ref var wounds = ref target.Get<Wounds>();
            wounds.Taken += Power - wounds.Resistance;
        }
    }

    /// <summary>The body as a lambda pass over the list.</summary>
    [Benchmark]
    public void Pass()
    {
        Tick();
        Listed.ForEach(static (ref Wounds wounds) => wounds.Taken += Power - wounds.Resistance);
    }

    [Benchmark] public void Changes() => Tick();
    [Benchmark] public void ChangesDefaultEcs() => TickDefault();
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
            var joined = World.CreateEntity(new Wounds(0, 3), new Armor(1), new Morale(1), new Squad(0));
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
            joined.Set(new Squad(0));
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

/// <summary>
/// A list whose dead were not removed: every tenth target is destroyed, and each loop asks <c>IsAlive</c> before it reads (the pass
/// skips them itself). With
/// <see cref="Shots"/> rows of a table no list holds go each tick, with <see cref="Moves"/> a listed unit changes tables.
/// </summary>
[MemoryDiagnoser]
public class EntityListDeadBenchmark : ListedUnits
{
    [Params(10_000, 100_000, 262_144)] public int Units;
    [Params(0, 100)] public int Shots;
    [Params(0, 1)] public int Moves;

    private Entity _runner;

    [GlobalSetup]
    public void Setup()
    {
        Create(Units);
        for (int i = 0; i < Units; i += 10) Targets[i].Destroy();
        _runner = Targets[1];
    }

    private void Tick()
    {
        Shoot(Shots);
        for (int i = 0; i < Moves; i++) _runner.Set(new Squad(_runner.Read<Squad>().Id ^ 1));
    }

    [Benchmark(Baseline = true)]
    public void Handles()
    {
        Tick();
        foreach (var target in Targets)
            if (target.IsAlive) target.Get<Wounds>().Taken += Power;
    }

    [Benchmark]
    public void Prefetch()
    {
        Tick();
        foreach (var target in World.Prefetch<Wounds>(Targets))
            if (target.IsAlive) target.Get<Wounds>().Taken += Power;
    }

    [Benchmark]
    public void List()
    {
        Tick();
        foreach (var target in Listed)
            if (target.IsAlive) target.Get<Wounds>().Taken += Power;
    }

    [Benchmark]
    public void ListPrefetch()
    {
        Tick();
        foreach (var target in Listed.Prefetch<Wounds>())
            if (target.IsAlive) target.Get<Wounds>().Taken += Power;
    }

    [Benchmark]
    public void Pass()
    {
        Tick();
        Listed.ForEach(static (ref Wounds wounds) => wounds.Taken += Power);
    }

    [Benchmark] public void Changes() => Tick();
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

    [Benchmark]
    public void Pass()
    {
        Move(Moved);
        Listed.ForEach(static (ref Wounds wounds, in Armor armor, in Morale morale) => wounds.Taken += Power - wounds.Resistance - armor.Value * morale.Value);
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

    [Benchmark]
    public void Pass()
    {
        Move(Moved);
        foreach (var targets in _lists) targets.ForEach(static (ref Wounds wounds) => wounds.Taken += Power - wounds.Resistance);
    }

    [Benchmark] public void Moves() => Move(Moved);
    [Benchmark] public void MovesDefaultEcs() => MoveDefault(Moved);
}
