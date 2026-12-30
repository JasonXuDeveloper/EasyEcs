using System;
using System.Numerics;
using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;
using BenchmarkDotNet.Attributes;
using EasyEcs;
using Rng = EasyEcs.Benchmark.Scenario.Rng;
using A = Arch.Core;
using D = DefaultEcs;
using F = Friflo.Engine.ECS;
using static Friflo.Engine.ECS.EntityStoreExtensions;

namespace EcsComparison.Features;

// What the storage behind the entities costs: reaching one entity after another through handles, and walking entities
// spread over many archetypes, each library the way its docs recommend. Each setup checks the library's result before
// anything is measured.

/// <summary>EasyEcs: the damage a unit has taken, and what it shrugs off of each hit.</summary>
public record struct Wounds(int Taken, int Resistance) : EasyEcs.IComponent;

public struct FWounds : F.IComponent { public int Taken, Resistance; }
public struct AWounds { public int Taken, Resistance; }
public struct DWounds { public int Taken, Resistance; }

/// <summary>
/// Random access through handles: 100,000 units (a position and their wounds) in one archetype; per operation a volley
/// hits 10,000 of them, through handles kept in a fixed shuffled order (the next 10,000 of the order each time), and
/// each hit reads and writes the target's wounds.
/// <list type="bullet">
/// <item>EasyEcs: the generated accessor (<c>target.Wounds</c>, a <c>ref</c>: the same as <c>Get&lt;Wounds&gt;()</c>),
/// which its docs give for access through a handle. A handle of a destroyed entity throws.</item>
/// <item>Friflo: <c>entity.GetComponent&lt;T&gt;()</c>, a <c>ref</c> (<c>entity.Data</c> saves work from the second
/// component of an entity on, and <c>TryGetComponent</c> copies). A handle of a deleted entity throws.</item>
/// <item>Arch: <c>world.Get&lt;T&gt;(entity)</c>, a <c>ref</c>. It does not check that the entity is alive.</item>
/// <item>DefaultEcs: <c>world.GetComponents&lt;T&gt;()</c>, which its docs give as the fast access, fetched once and
/// indexed by entity (<c>entity.Get&lt;T&gt;()</c> finds the pool on every call). It does not check that the entity is
/// alive.</item>
/// </list>
/// </summary>
[MemoryDiagnoser]
public class RandomAccessComparison
{
    private const int Units = 100_000, Hits = 10_000, Power = 20;

    private EasyEcs.World _world;
    private EasyEcs.Entity[] _targets;
    private EntityList[] _volleys; // the same targets, a list per volley
    private F.EntityStore _store;
    private F.Entity[] _fTargets;
    private A.World _arch;
    private A.Entity[] _aTargets;
    private D.World _default;
    private D.Entity[] _dTargets;
    private int _next;

    /// <summary>The order the units are hit in: every unit once, shuffled, the same in every library.</summary>
    private static readonly int[] Order = Shuffled();

    private static int[] Shuffled()
    {
        var order = new int[Units];
        for (int i = 0; i < Units; i++) order[i] = i;
        for (int i = Units - 1; i > 0; i--)
        {
            int other = (int)(Rng.Hash(7, i) % (uint)(i + 1));
            (order[i], order[other]) = (order[other], order[i]);
        }

        return order;
    }

    private static int Resistance(int unit) => unit % 8;

    [GlobalSetup(Targets = [nameof(EasyEcs_Accessor), nameof(EasyEcs_Prefetch), nameof(EasyEcs_ListWalkedAgain), nameof(EasyEcs_ListPassedAgain)])]
    public void SetupEasyEcs()
    {
        _world = new EasyEcs.World(new WorldOptions { InitialEntityCapacity = Units });
        _world.Reserve<Spot, Wounds>(Units);
        var units = new EasyEcs.Entity[Units];
        for (int i = 0; i < Units; i++) units[i] = _world.CreateEntity(new Spot(i, -i), new Wounds(0, Resistance(i)));
        _targets = Array.ConvertAll(Order, i => units[i]);
        _volleys = new EntityList[Units / Hits];
        for (int v = 0; v < _volleys.Length; v++)
        {
            _volleys[v] = new EntityList(_world, Hits);
            _volleys[v].Assign(_targets.AsSpan(v * Hits, Hits));
        }

        Check(EasyEcs_Accessor, i => units[i].Read<Wounds>().Taken);
        foreach (var unit in units) unit.Wounds.Taken = 0;
        Check(EasyEcs_ListWalkedAgain, i => units[i].Read<Wounds>().Taken); // and every list was walked
        foreach (var unit in units) unit.Wounds.Taken = 0;
        Check(EasyEcs_ListPassedAgain, i => units[i].Read<Wounds>().Taken);
    }

    [GlobalSetup(Target = nameof(Friflo_GetComponent))]
    public void SetupFriflo()
    {
        _store = new F.EntityStore();
        var units = new F.Entity[Units];
        for (int i = 0; i < Units; i++)
            units[i] = _store.CreateEntity(new FSpot { X = i, Y = -i }, new FWounds { Resistance = Resistance(i) });
        _fTargets = Array.ConvertAll(Order, i => units[i]);
        Check(Friflo_GetComponent, i => units[i].GetComponent<FWounds>().Taken);
    }

    [GlobalSetup(Target = nameof(Arch_Get))]
    public void SetupArch()
    {
        _arch = A.World.Create();
        var units = new A.Entity[Units];
        for (int i = 0; i < Units; i++)
            units[i] = _arch.Create(new ASpot { X = i, Y = -i }, new AWounds { Resistance = Resistance(i) });
        _aTargets = Array.ConvertAll(Order, i => units[i]);
        Check(Arch_Get, i => _arch.Get<AWounds>(units[i]).Taken);
    }

    [GlobalSetup(Target = nameof(DefaultEcs_Components))]
    public void SetupDefaultEcs()
    {
        _default = new D.World(Units);
        var units = new D.Entity[Units];
        for (int i = 0; i < Units; i++)
        {
            units[i] = _default.CreateEntity();
            units[i].Set(new DSpot(i, -i));
            units[i].Set(new DWounds { Resistance = Resistance(i) });
        }

        _dTargets = Array.ConvertAll(Order, i => units[i]);
        Check(DefaultEcs_Components, i => units[i].Get<DWounds>().Taken);
    }

    [GlobalCleanup]
    public void Cleanup()
    {
        _world?.Dispose();
        if (_arch != null) A.World.Destroy(_arch);
        _default?.Dispose();
        (_world, _store, _arch, _default) = (null, null, null, null);
    }

    /// <summary>Where the next volley starts in the order.</summary>
    private int NextVolley()
    {
        int volley = _next;
        _next = (volley + Hits) % Units;
        return volley;
    }

    [Benchmark(Baseline = true)]
    public void EasyEcs_Accessor()
    {
        foreach (var target in _targets.AsSpan(NextVolley(), Hits))
        {
            ref var wounds = ref target.Wounds;
            wounds.Taken += Power - wounds.Resistance;
        }
    }

    /// <summary>The same loop over <c>world.Prefetch&lt;Wounds&gt;</c>, for a world past one core's L2.</summary>
    [Benchmark]
    public void EasyEcs_Prefetch()
    {
        foreach (var target in _world.Prefetch<Wounds>(_targets.AsSpan(NextVolley(), Hits)))
        {
            ref var wounds = ref target.Wounds;
            wounds.Taken += Power - wounds.Resistance;
        }
    }

    /// <summary>
    /// Not a single access through a handle: the volley's targets are an <c>EntityList</c> that was walked before, and no row
    /// moved since, so it goes to the rows it kept. A list walked once, or after rows moved, costs more.
    /// </summary>
    [Benchmark]
    public void EasyEcs_ListWalkedAgain()
    {
        foreach (var target in _volleys[NextVolley() / Hits])
        {
            ref var wounds = ref target.Wounds;
            wounds.Taken += Power - wounds.Resistance;
        }
    }

    /// <summary>The loop over the walked list as a lambda pass, which finds the table's column once for many targets.</summary>
    [Benchmark]
    public void EasyEcs_ListPassedAgain() =>
        _volleys[NextVolley() / Hits].ForEach(static (ref Wounds wounds) => wounds.Taken += Power - wounds.Resistance);

    [Benchmark]
    public void Friflo_GetComponent()
    {
        foreach (var target in _fTargets.AsSpan(NextVolley(), Hits))
        {
            ref var wounds = ref target.GetComponent<FWounds>();
            wounds.Taken += Power - wounds.Resistance;
        }
    }

    [Benchmark]
    public void Arch_Get()
    {
        var world = _arch;
        foreach (var target in _aTargets.AsSpan(NextVolley(), Hits))
        {
            ref var wounds = ref world.Get<AWounds>(target);
            wounds.Taken += Power - wounds.Resistance;
        }
    }

    [Benchmark]
    public void DefaultEcs_Components()
    {
        var pool = _default.GetComponents<DWounds>();
        foreach (var target in _dTargets.AsSpan(NextVolley(), Hits))
        {
            ref var wounds = ref pool[target];
            wounds.Taken += Power - wounds.Resistance;
        }
    }

    /// <summary>Warm up for two and a half rounds of the order, then check the wounds of every unit.</summary>
    private void Check(Action volley, Func<int, int> taken)
    {
        const int Volleys = 25;
        _next = 0;
        for (int v = 0; v < Volleys; v++) volley();
        for (int i = 0; i < Units; i++)
        {
            int hits = i < Volleys * Hits % Units ? 3 : 2, unit = Order[i];
            int expected = hits * (Power - Resistance(unit));
            if (taken(unit) != expected) throw new InvalidOperationException($"unit {unit} took {taken(unit)}, expected {expected}");
        }
    }
}

/// <summary>EasyEcs: the stamina every unit has, whatever its traits.</summary>
public record struct Stamina(int Value) : EasyEcs.IComponent;

public struct FStamina : F.IComponent { public int Value; }
public struct AStamina { public int Value; }
public struct DStamina { public int Value; }

// The traits: tags in every library (an empty struct is one in EasyEcs, Arch and DefaultEcs; Friflo asks for ITag).
public struct Flying : EasyEcs.IComponent, F.ITag;
public struct Armored : EasyEcs.IComponent, F.ITag;
public struct Burrowing : EasyEcs.IComponent, F.ITag;
public struct Elite : EasyEcs.IComponent, F.ITag;
public struct Ranged : EasyEcs.IComponent, F.ITag;
public struct Undead : EasyEcs.IComponent, F.ITag;
public struct Venomous : EasyEcs.IComponent, F.ITag;
public struct Aquatic : EasyEcs.IComponent, F.ITag;

[EcsSystem]
public ref struct Resting
{
    [ForEach]
    private static void Recover(ref Stamina stamina) => stamina.Value += TraitRules.Recovery;
}

/// <summary>What the libraries of the fragmentation comparison share.</summary>
public static class TraitRules
{
    public const int Recovery = 2;

    /// <summary>Adds a trait to one entity of a library.</summary>
    public interface ITarget
    {
        void Add<T>() where T : struct, EasyEcs.IComponent, F.ITag;
    }

    /// <summary>Gives a unit the traits whose bits are set in <paramref name="kind"/>: a combination per kind.</summary>
    public static void Apply<TTarget>(TTarget unit, int kind) where TTarget : ITarget
    {
        if ((kind & 1) != 0) unit.Add<Flying>();
        if ((kind & 2) != 0) unit.Add<Armored>();
        if ((kind & 4) != 0) unit.Add<Burrowing>();
        if ((kind & 8) != 0) unit.Add<Elite>();
        if ((kind & 16) != 0) unit.Add<Ranged>();
        if ((kind & 32) != 0) unit.Add<Undead>();
        if ((kind & 64) != 0) unit.Add<Venomous>();
        if ((kind & 128) != 0) unit.Add<Aquatic>();
    }

    /// <summary>
    /// The pass written by hand as a vector loop, for the libraries that hand out spans: over the span cast to vectors
    /// (faster than slicing a vector out at every step), 512 bits wide where the hardware has them, as EasyEcs' is.
    /// </summary>
    public static void RecoverSimd(Span<int> stamina)
    {
        int done;
        if (Vector512.IsHardwareAccelerated)
        {
            var vectors = MemoryMarshal.Cast<int, Vector512<int>>(stamina);
            var recovery = Vector512.Create(Recovery);
            for (int i = 0; i < vectors.Length; i++) vectors[i] += recovery;
            done = vectors.Length * Vector512<int>.Count;
        }
        else
        {
            var vectors = MemoryMarshal.Cast<int, Vector<int>>(stamina);
            var recovery = new Vector<int>(Recovery);
            for (int i = 0; i < vectors.Length; i++) vectors[i] += recovery;
            done = vectors.Length * Vector<int>.Count;
        }

        for (int i = done; i < stamina.Length; i++) stamina[i] += Recovery;
    }
}

/// <summary>
/// Many small archetypes (fragmentation): 100,000 units, each with one of <see cref="Archetypes"/> combinations of
/// traits (every combination of 4 or 8 tags, spread evenly: 6,250 or about 390 units each); one pass adds to the
/// stamina they all have. Setup counts the archetypes that hold units.
/// <list type="bullet">
/// <item>EasyEcs: a plain <c>[ForEach]</c> method for one unit, which the generator writes as a vector loop.</item>
/// <item>Friflo: a loop over the query's chunk spans, and the same by hand with vectors
/// (<c>Friflo_Simd</c>; its docs recommend vectorizing over the spans).</item>
/// <item>Arch: a loop over the query's chunk spans (<c>GetChunkIterator</c>, <c>GetSpan</c>), and the same by hand with
/// vectors (<c>Arch_Simd</c>).</item>
/// <item>DefaultEcs has no archetypes: a component type is one pool whatever else its entities have, so its pass does
/// not depend on the traits. <c>world.GetAll&lt;T&gt;()</c>, the span of the pool (no entity set is needed: every unit
/// has stamina), and the same by hand with vectors (<c>DefaultEcs_Simd</c>).</item>
/// </list>
/// </summary>
[MemoryDiagnoser]
public class FragmentationComparison
{
    private const int Units = 100_000, WarmUpPasses = 30;

    [Params(16, 256)] public int Archetypes;

    private EasyEcs.World _world;
    private F.EntityStore _store;
    private F.ArchetypeQuery<FStamina> _fUnits;
    private A.World _arch;
    private A.Query _aUnits;
    private D.World _default;

    private static readonly A.QueryDescription ArchUnits = new A.QueryDescription().WithAll<AStamina>();

    private readonly struct EasyEcsTarget(EasyEcs.Entity unit) : TraitRules.ITarget
    {
        public void Add<T>() where T : struct, EasyEcs.IComponent, F.ITag => unit.Set(new T());
    }

    private readonly struct FrifloTarget(F.Entity unit) : TraitRules.ITarget
    {
        public void Add<T>() where T : struct, EasyEcs.IComponent, F.ITag => unit.AddTag<T>();
    }

    private readonly struct ArchTarget(A.World world, A.Entity unit) : TraitRules.ITarget
    {
        public void Add<T>() where T : struct, EasyEcs.IComponent, F.ITag => world.Add<T>(unit);
    }

    private readonly struct DefaultEcsTarget(D.Entity unit) : TraitRules.ITarget
    {
        public void Add<T>() where T : struct, EasyEcs.IComponent, F.ITag => unit.Set<T>();
    }

    [GlobalSetup(Target = nameof(EasyEcs_ForEach))]
    public void SetupEasyEcs()
    {
        _world = new EasyEcs.World(new WorldOptions { InitialEntityCapacity = Units });
        _world.Reserve<Stamina>(Units / Archetypes); // the units without traits; the rest move on to their own tables
        var units = new EasyEcs.Entity[Units];
        for (int i = 0; i < Units; i++)
        {
            units[i] = _world.CreateEntity(new Stamina(i % 100));
            TraitRules.Apply(new EasyEcsTarget(units[i]), i % Archetypes);
        }

        _world.AddSystem<Resting>();
        int tables = 0;
        foreach (var table in _world.DescribeTables()) if (table.Entities > 0) tables++;
        CheckArchetypes(tables);
        Check(EasyEcs_ForEach, i => units[i].Read<Stamina>().Value);
    }

    [GlobalSetup(Targets = [nameof(Friflo_Chunks), nameof(Friflo_Simd)])]
    public void SetupFriflo()
    {
        _store = new F.EntityStore();
        var units = new F.Entity[Units];
        for (int i = 0; i < Units; i++)
        {
            units[i] = _store.CreateEntity(new FStamina { Value = i % 100 });
            TraitRules.Apply(new FrifloTarget(units[i]), i % Archetypes);
        }

        _fUnits = _store.Query<FStamina>();
        int archetypes = 0;
        foreach (var archetype in _fUnits.Archetypes) if (archetype.Count > 0) archetypes++;
        CheckArchetypes(archetypes);
        Check(Friflo_Chunks, i => units[i].GetComponent<FStamina>().Value);
        for (int i = 0; i < Units; i++) units[i].GetComponent<FStamina>().Value = i % 100;
        Check(Friflo_Simd, i => units[i].GetComponent<FStamina>().Value);
    }

    [GlobalSetup(Targets = [nameof(Arch_Chunks), nameof(Arch_Simd)])]
    public void SetupArch()
    {
        _arch = A.World.Create();
        var units = new A.Entity[Units];
        for (int i = 0; i < Units; i++)
        {
            units[i] = _arch.Create(new AStamina { Value = i % 100 });
            TraitRules.Apply(new ArchTarget(_arch, units[i]), i % Archetypes);
        }

        _aUnits = _arch.Query(in ArchUnits);
        int archetypes = 0;
        foreach (var archetype in _arch.Archetypes.Items) if (archetype.EntityCount > 0) archetypes++;
        CheckArchetypes(archetypes);
        Check(Arch_Chunks, i => _arch.Get<AStamina>(units[i]).Value);
        for (int i = 0; i < Units; i++) _arch.Get<AStamina>(units[i]).Value = i % 100;
        Check(Arch_Simd, i => _arch.Get<AStamina>(units[i]).Value);
    }

    [GlobalSetup(Targets = [nameof(DefaultEcs_GetAll), nameof(DefaultEcs_Simd)])]
    public void SetupDefaultEcs()
    {
        _default = new D.World(Units);
        var units = new D.Entity[Units];
        for (int i = 0; i < Units; i++)
        {
            units[i] = _default.CreateEntity();
            units[i].Set(new DStamina { Value = i % 100 });
            TraitRules.Apply(new DefaultEcsTarget(units[i]), i % Archetypes);
        }

        Check(DefaultEcs_GetAll, i => units[i].Get<DStamina>().Value);
        for (int i = 0; i < Units; i++) units[i].Get<DStamina>().Value = i % 100;
        Check(DefaultEcs_Simd, i => units[i].Get<DStamina>().Value);
    }

    [GlobalCleanup]
    public void Cleanup()
    {
        _world?.Dispose();
        if (_arch != null) A.World.Destroy(_arch);
        _default?.Dispose();
        (_world, _store, _arch, _default) = (null, null, null, null);
    }

    [Benchmark(Baseline = true)]
    public void EasyEcs_ForEach() => _world.Update();

    [Benchmark]
    public void Friflo_Chunks()
    {
        foreach (var (stamina, _) in _fUnits.Chunks)
        {
            var s = stamina.Span;
            for (int i = 0; i < s.Length; i++) s[i].Value += TraitRules.Recovery;
        }
    }

    [Benchmark]
    public void Friflo_Simd()
    {
        foreach (var (stamina, _) in _fUnits.Chunks) TraitRules.RecoverSimd(MemoryMarshal.Cast<FStamina, int>(stamina.Span));
    }

    [Benchmark]
    public void Arch_Chunks()
    {
        foreach (ref var chunk in _aUnits.GetChunkIterator())
        {
            var s = chunk.GetSpan<AStamina>()[..chunk.Count];
            for (int i = 0; i < s.Length; i++) s[i].Value += TraitRules.Recovery;
        }
    }

    [Benchmark]
    public void Arch_Simd()
    {
        foreach (ref var chunk in _aUnits.GetChunkIterator())
            TraitRules.RecoverSimd(MemoryMarshal.Cast<AStamina, int>(chunk.GetSpan<AStamina>()[..chunk.Count]));
    }

    [Benchmark]
    public void DefaultEcs_GetAll()
    {
        var s = _default.GetAll<DStamina>();
        for (int i = 0; i < s.Length; i++) s[i].Value += TraitRules.Recovery;
    }

    [Benchmark]
    public void DefaultEcs_Simd() => TraitRules.RecoverSimd(MemoryMarshal.Cast<DStamina, int>(_default.GetAll<DStamina>()));

    /// <summary>Every combination of traits is an archetype of its own, and no other archetype holds a unit.</summary>
    private void CheckArchetypes(int archetypes)
    {
        if (archetypes != Archetypes) throw new InvalidOperationException($"units in {archetypes} archetypes, expected {Archetypes}");
    }

    /// <summary>Warm up, then check that every unit recovered once per pass.</summary>
    private static void Check(Action pass, Func<int, int> stamina)
    {
        for (int p = 0; p < WarmUpPasses; p++) pass();
        for (int i = 0; i < Units; i++)
        {
            int expected = i % 100 + WarmUpPasses * TraitRules.Recovery;
            if (stamina(i) != expected) throw new InvalidOperationException($"unit {i} has {stamina(i)} stamina, expected {expected}");
        }
    }
}
