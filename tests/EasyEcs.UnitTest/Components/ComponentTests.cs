using System;
using NUnit.Framework;

namespace EasyEcs.UnitTest;

public class ComponentTests
{
    private World _world;

    [SetUp]
    public void SetUp() => _world = new World();

    [TearDown]
    public void TearDown() => _world.Dispose();

    [Test]
    public void GeneratedMembersReachComponents()
    {
        var e = _world.CreateEntity(new Position(1, 2), new Armor(5));
        e.Position.X += 10;                                    // a ref: written in place
        Assert.That(e.Get<Position>(), Is.EqualTo(new Position(11, 2)));
        Assert.That(e.HasPosition && !e.HasVelocity, Is.True);
        Assert.That(e.TryGetVelocity(out _), Is.False);
        Assert.Throws<InvalidOperationException>(() => _ = e.Velocity.X);   // like Get: missing throws
        e.SetVelocity(3, 4).SetFrozen();                       // constructor arguments; a tag; chainable
        Assert.That(e.TryGetVelocity(out var v) && v == new Velocity(3, 4) && e.IsFrozen, Is.True);
        e.RemoveFrozen().RemoveVelocity();
        Assert.That(e.IsFrozen || e.HasVelocity, Is.False);

        ulong before = _world.ChangeTick;
        _world.Update();
        Assert.That(e.Armor.Value, Is.EqualTo(5));             // tracked: read-only, never a write
        Assert.That(_world.Count<Armor>(QueryFilter.Create().Changed<Armor>(before + 1)), Is.Zero);
        e.SetArmor(6);
        Assert.That(e.Armor.Value, Is.EqualTo(6));
        Assert.That(_world.Count<Armor>(QueryFilter.Create().Changed<Armor>(before + 1)), Is.EqualTo(1));

        e.SetCallsign("alpha");                                // indexed: the index follows the generated setter
        Assert.That(_world.CallsignIndex.TryFind("alpha", out var found) && found == e, Is.True);
        e.SetCallsign("bravo");
        Assert.That(_world.CallsignIndex.Count("alpha"), Is.Zero);

        Assert.That(_world.HasScore, Is.False);
        _world.SetScore(1, 10);                                // a singleton: added on first set
        _world.Score.Points += 5;
        Assert.That(_world.GetSingleton<Score>(), Is.EqualTo(new Score(1, 15)));
        Assert.That(_world.RemoveScore() && !_world.HasScore, Is.True);
    }

    [Test]
    public void GetOrAddGetAndRefsWriteThrough()
    {
        var e = _world.CreateEntity();
        e.GetOrAdd<Health>().Value = 10;
        e.GetOrAdd<Health>().Value += 5;                               // present: the value is kept

        Assert.That(e.Has<Health>(), Is.True);
        Assert.That(e.Get<Health>().Value, Is.EqualTo(15));
        Assert.Throws<InvalidOperationException>(() => e.Get<Position>());
    }

    [Test]
    public void TryGetAndGetOrAdd()
    {
        var e = _world.CreateEntity();
        Assert.That(e.TryGet<Health>(out _), Is.False);

        e.GetOrAdd<Health>().Value = 3;
        e.GetOrAdd<Health>().Value++;
        Assert.That(e.TryGet<Health>(out var health), Is.True);
        Assert.That(health.Value, Is.EqualTo(4));
    }

    [Test]
    public void MultiComponentTransitionsAreCachedPerSourceArchetype()
    {
        // The same Set / Remove signature from different archetypes reaches different targets.
        var a = _world.CreateEntity(new Position(1, 1));
        var b = _world.CreateEntity(new Velocity(2, 2));
        var c = _world.CreateEntity(new Health(3), new Frozen()); // already has both: no transition
        for (int round = 0; round < 2; round++)
        {
            a.Set(new Health(10), new Frozen());
            b.Set(new Health(20), new Frozen());
            c.Set(new Health(30), new Frozen());
            Assert.That((a.Has<Position>(), a.Has<Velocity>(), a.Get<Health>().Value), Is.EqualTo((true, false, 10)));
            Assert.That((b.Has<Position>(), b.Has<Velocity>(), b.Get<Health>().Value), Is.EqualTo((false, true, 20)));
            Assert.That((c.Has<Frozen>(), c.Get<Health>().Value), Is.EqualTo((true, 30)));

            a.Remove<Health, Frozen>();
            b.Remove<Health, Frozen>();
            b.Remove<Health, Frozen>(); // nothing left to remove
            Assert.That(a.Has<Health>() || a.Has<Frozen>() || b.Has<Health>() || b.Has<Frozen>(), Is.False);
            Assert.That((a.Get<Position>().X, b.Get<Velocity>().X), Is.EqualTo((1, 2)));
        }

        Assert.That(_world.Count<Health, Frozen>(), Is.EqualTo(1));
        Assert.That(_world.CreateEntity(new Health(4), new Frozen()).Get<Health>().Value, Is.EqualTo(4));
        Assert.That(_world.Count<Health, Frozen>(), Is.EqualTo(2));
    }

    [Test]
    public void SetAndRemoveUpToNineComponentsAtOnce()
    {
        var e = _world.CreateEntity(new C1(1), new C2(2), new C3(3), new C4(4), new C5(5), new C6(6), new C7(7), new C8(8), new C9(9));
        Assert.That(e.Get<C1>().V + e.Get<C5>().V + e.Get<C9>().V, Is.EqualTo(15));

        e.Remove<C1, C2, C3, C4, C5, C6, C7, C8>();
        Assert.That(e.Has<C1>() || e.Has<C8>(), Is.False);
        Assert.That(e.Get<C9>().V, Is.EqualTo(9));

        e.Set(new C1(10), new C9(90));
        Assert.That((e.Get<C1>().V, e.Get<C9>().V), Is.EqualTo((10, 90)), "Set overwrites existing components");
        e.Remove<Position>(); // missing components are ignored
    }

    [Test]
    public void DataSurvivesArchetypeMovesOfOtherEntities()
    {
        var entities = new Entity[100];
        for (int i = 0; i < entities.Length; i++)
            entities[i] = _world.CreateEntity(new Position(i, -i));

        for (int i = 0; i < entities.Length; i += 2) entities[i].Set(new Velocity(1, 1));
        for (int i = 0; i < entities.Length; i += 3) entities[i].Remove<Velocity>();

        for (int i = 0; i < entities.Length; i++)
            Assert.That(entities[i].Get<Position>(), Is.EqualTo(new Position(i, -i)));
    }

    [Test]
    public void RemovedAndDestroyedComponentsReleaseManagedReferences()
    {
        var weak = Spawn(_world, out var removed, out var destroyed);
        removed.Remove<Name>();
        destroyed.Destroy();
        GC.Collect();
        GC.WaitForPendingFinalizers();
        Assert.That(weak.removed.IsAlive || weak.destroyed.IsAlive, Is.False);

        static (WeakReference removed, WeakReference destroyed) Spawn(World world, out Entity a, out Entity b)
        {
            string x = new('x', 10), y = new('y', 10);
            a = world.CreateEntity(new Name(x));
            b = world.CreateEntity(new Name(y));
            return (new WeakReference(x), new WeakReference(y));
        }
    }

    [Test]
    public void StructuralChangesOnStaleHandlesThrow()
    {
        var e = _world.CreateEntity();
        e.Destroy();
        Assert.Throws<InvalidOperationException>(() => e.GetOrAdd<Health>());
        Assert.Throws<InvalidOperationException>(() => e.Set(new Health(1)));
        Assert.Throws<InvalidOperationException>(() => e.Remove<Health>());
    }

    [Test]
    public void MoreThan256ComponentTypes()
    {
        // 300 distinct component types: bits past 255 live in the mask's overflow vectors.
        var e = _world.CreateEntity();
        var other = _world.CreateEntity();
        Wide.AddAll(e);
        other.GetOrAdd<Wide.Bit<Wide.D2, Wide.D9, Wide.D9>>().Value = 7;

        Assert.That(e.Has<Wide.Bit<Wide.D0, Wide.D0, Wide.D0>>(), Is.True);
        Assert.That(e.Has<Wide.Bit<Wide.D2, Wide.D9, Wide.D9>>(), Is.True);
        Assert.That(_world.Count<Wide.Bit<Wide.D2, Wide.D9, Wide.D9>>(), Is.EqualTo(2));
        Assert.That(_world.Count<Wide.Bit<Wide.D0, Wide.D0, Wide.D0>, Wide.Bit<Wide.D2, Wide.D9, Wide.D9>>(), Is.EqualTo(1));

        e.Remove<Wide.Bit<Wide.D2, Wide.D9, Wide.D9>>();
        Assert.That(e.Has<Wide.Bit<Wide.D2, Wide.D9, Wide.D9>>(), Is.False);
        Assert.That(e.Has<Wide.Bit<Wide.D2, Wide.D9, Wide.D8>>(), Is.True);
        Assert.That(other.Get<Wide.Bit<Wide.D2, Wide.D9, Wide.D9>>().Value, Is.EqualTo(7));
        Assert.That(_world.Count<Wide.Bit<Wide.D2, Wide.D9, Wide.D9>>(), Is.EqualTo(1));

        // Filters naming bits past 255: built at the call, they still meet one cache entry; extending one leaves it as it was.
        var without = QueryFilter.Create().Without<Wide.Bit<Wide.D2, Wide.D9, Wide.D9>>();
        var both = without.Without<Wide.Bit<Wide.D2, Wide.D9, Wide.D8>>();
        Assert.That(_world.Count<Wide.Bit<Wide.D0, Wide.D0, Wide.D0>>(without), Is.EqualTo(1));
        Assert.That(_world.Count<Wide.Bit<Wide.D0, Wide.D0, Wide.D0>>(both), Is.Zero);
        Assert.That(_world.Count<Wide.Bit<Wide.D0, Wide.D0, Wide.D0>>(QueryFilter.Create().Without<Wide.Bit<Wide.D2, Wide.D9, Wide.D9>>()), Is.EqualTo(1));
        Assert.That(_world.Count<Wide.Bit<Wide.D2, Wide.D9, Wide.D8>>(QueryFilter.Create().With<Wide.Bit<Wide.D0, Wide.D0, Wide.D0>>()), Is.EqualTo(1));
        Assert.That(_world.Count<Wide.Bit<Wide.D0, Wide.D0, Wide.D0>>(QueryFilter.Create().WithAny<Wide.Bit<Wide.D2, Wide.D9, Wide.D9>, Wide.Bit<Wide.D2, Wide.D9, Wide.D9>>()), Is.Zero);

        // Queries on bits past 255 look the cache up without allocating their key.
        long before = Allocations.Baseline();
        for (int i = 0; i < 100; i++) _ = _world.Count<Wide.Bit<Wide.D2, Wide.D9, Wide.D9>>();
        Assert.That(GC.GetAllocatedBytesForCurrentThread() - before, Is.Zero);
    }

    [Test]
    public void FiltersAndSetsNameComponentsPast256()
    {
        var all = _world.CreateEntity();
        Wide.AddAll(all);
        all.Set(new Armor(1));
        var late = _world.CreateEntity(new Armor(1));
        late.GetOrAdd<Wide.Bit<Wide.D2, Wide.D9, Wide.D7>>();
        var bare = _world.CreateEntity(new Armor(1));
        var any = QueryFilter.Create().WithAny<Wide.Bit<Wide.D2, Wide.D9, Wide.D7>, Wide.Bit<Wide.D2, Wide.D9, Wide.D8>>();
        Assert.That(_world.Count<Armor>(any), Is.EqualTo(2));
        Assert.That(_world.Count<Armor>(any.Without<Wide.Bit<Wide.D2, Wide.D9, Wide.D8>>()), Is.EqualTo(1));
        late.Remove<Wide.Bit<Wide.D2, Wide.D9, Wide.D7>>();
        Assert.That(_world.Count<Armor>(any), Is.EqualTo(1));

        _world.Update();
        ulong tick = _world.ChangeTick;
        all.Get<Armor>().Value++;
        bare.Get<Armor>().Value++;
        Assert.That(_world.Count<Armor>(any.Changed<Armor>(tick)), Is.EqualTo(1));

        // The set that names them all, whose bits grow as they come.
        var set = ComponentSet.Create();
        for (int bit = 0; bit < ComponentInfo.Count; bit++)
            if (ComponentInfo.Of(bit) is { Owner: < 0 } info && World.Source(all).Table.ColumnIndex(bit) >= 0)
                set = set.With(info.Type);
        Assert.That((set.Contains<Wide.Bit<Wide.D0, Wide.D0, Wide.D0>>(), set.Contains<Wide.Bit<Wide.D2, Wide.D9, Wide.D9>>(), set.Contains<Stun>()),
            Is.EqualTo((true, true, false)));
    }

    [Test]
    public void ComponentsOfEverySizeKeepEveryByteWhenRowsMove()
    {
        MovedRowsKeepEveryByte<Bytes1>(1);
        MovedRowsKeepEveryByte<Bytes2>(2);
        MovedRowsKeepEveryByte<Bytes3>(3);
        MovedRowsKeepEveryByte<Bytes5>(5);
        MovedRowsKeepEveryByte<Bytes7>(7);
        MovedRowsKeepEveryByte<Bytes9>(9);
        MovedRowsKeepEveryByte<Bytes13>(13);
        MovedRowsKeepEveryByte<Bytes16>(16);
        MovedRowsKeepEveryByte<Bytes17>(17);
        MovedRowsKeepEveryByte<Bytes31>(31);
        MovedRowsKeepEveryByte<Bytes33>(33);
        MovedRowsKeepEveryByte<Bytes100>(100);
    }

    // Rows move between tables (add / remove another component) and within one (a destroyed row is filled by the last).
    private void MovedRowsKeepEveryByte<T>(int size) where T : unmanaged, IComponent
    {
        var entities = new Entity[8];
        for (int i = 0; i < entities.Length; i++)
        {
            entities[i] = _world.CreateEntity();
            Fill(ref entities[i].GetOrAdd<T>(), size, i);
        }

        foreach (var e in entities) e.Set(new Health());
        entities[0].Destroy();
        foreach (var e in entities[1..]) e.Remove<Health>();
        entities[1].Destroy();
        for (int i = 2; i < entities.Length; i++)
        {
            var bytes = System.Runtime.InteropServices.MemoryMarshal.AsBytes(new ReadOnlySpan<T>(in entities[i].Get<T>()));
            for (int b = 0; b < size; b++) Assert.That(bytes[b], Is.EqualTo((byte)(i * 31 + b + 1)), $"size {size}, byte {b}");
        }

        foreach (var e in entities[2..]) e.Destroy();
    }

    private static void Fill<T>(ref T value, int size, int seed) where T : unmanaged
    {
        var bytes = System.Runtime.InteropServices.MemoryMarshal.AsBytes(new Span<T>(ref value));
        for (int b = 0; b < size; b++) bytes[b] = (byte)(seed * 31 + b + 1);
    }
}

/// <summary>300 component types built from three decimal digits (Bit&lt;D0,D0,D0&gt; .. Bit&lt;D2,D9,D9&gt;).</summary>
internal static class Wide
{
    public struct Bit<TA, TB, TC> : IComponent { public int Value; }

    public struct D0; public struct D1; public struct D2; public struct D3; public struct D4;
    public struct D5; public struct D6; public struct D7; public struct D8; public struct D9;

    public static void AddAll(Entity e)
    {
        Tens<D0>(e); Tens<D1>(e); Tens<D2>(e);
    }

    private static void Tens<TA>(Entity e)
    {
        Ones<TA, D0>(e); Ones<TA, D1>(e); Ones<TA, D2>(e); Ones<TA, D3>(e); Ones<TA, D4>(e);
        Ones<TA, D5>(e); Ones<TA, D6>(e); Ones<TA, D7>(e); Ones<TA, D8>(e); Ones<TA, D9>(e);
    }

    private static void Ones<TA, TB>(Entity e)
    {
        e.GetOrAdd<Bit<TA, TB, D0>>(); e.GetOrAdd<Bit<TA, TB, D1>>(); e.GetOrAdd<Bit<TA, TB, D2>>(); e.GetOrAdd<Bit<TA, TB, D3>>();
        e.GetOrAdd<Bit<TA, TB, D4>>(); e.GetOrAdd<Bit<TA, TB, D5>>(); e.GetOrAdd<Bit<TA, TB, D6>>(); e.GetOrAdd<Bit<TA, TB, D7>>();
        e.GetOrAdd<Bit<TA, TB, D8>>(); e.GetOrAdd<Bit<TA, TB, D9>>();
    }

}

// Components of odd and block-crossing sizes (the byte copy of moved rows handles each size class).
[System.Runtime.CompilerServices.InlineArray(1)] public struct Bytes1 : IComponent { private byte _first; }
[System.Runtime.CompilerServices.InlineArray(2)] public struct Bytes2 : IComponent { private byte _first; }
[System.Runtime.CompilerServices.InlineArray(3)] public struct Bytes3 : IComponent { private byte _first; }
[System.Runtime.CompilerServices.InlineArray(5)] public struct Bytes5 : IComponent { private byte _first; }
[System.Runtime.CompilerServices.InlineArray(7)] public struct Bytes7 : IComponent { private byte _first; }
[System.Runtime.CompilerServices.InlineArray(9)] public struct Bytes9 : IComponent { private byte _first; }
[System.Runtime.CompilerServices.InlineArray(13)] public struct Bytes13 : IComponent { private byte _first; }
[System.Runtime.CompilerServices.InlineArray(16)] public struct Bytes16 : IComponent { private byte _first; }
[System.Runtime.CompilerServices.InlineArray(17)] public struct Bytes17 : IComponent { private byte _first; }
[System.Runtime.CompilerServices.InlineArray(31)] public struct Bytes31 : IComponent { private byte _first; }
[System.Runtime.CompilerServices.InlineArray(33)] public struct Bytes33 : IComponent { private byte _first; }
[System.Runtime.CompilerServices.InlineArray(100)] public struct Bytes100 : IComponent { private byte _first; }

/// <summary>GetOrAdd with a value: the value only when the component is missing.</summary>
public class GetOrAddValueTests
{
    [Test]
    public void GetOrAddWithAValueAddsItOnlyWhenMissing()
    {
        using var world = new World();
        var e = world.CreateEntity(new Position(1, 1));
        Assert.That(e.GetOrAddHealth(7).Value, Is.EqualTo(7));            // missing: added with the value
        e.GetOrAdd(new Health(9)).Value++;                                 // present: its own value, by ref
        Assert.That(e.Health.Value, Is.EqualTo(8));
        Assert.That(world.GetOrAddScore(1, 2), Is.EqualTo(new Score(1, 2)));
        Assert.That(world.GetOrAddSingleton(new Score(5, 5)), Is.EqualTo(new Score(1, 2)));

        long before = Allocations.Baseline();
        for (int i = 0; i < 100; i++) e.GetOrAdd(new Health(i)).Value++;
        Assert.That(GC.GetAllocatedBytesForCurrentThread() - before, Is.Zero);
    }
}
