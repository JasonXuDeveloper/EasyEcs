using NUnit.Framework;

#pragma warning disable EECS031 // the tables grow entity by entity on purpose: each step moves the columns

namespace EasyEcs.UnitTest;

public partial record struct DirectHealth(int Value) : IComponent;
public partial record struct DirectShield(long Value) : IComponent;
public partial record struct DirectName(string Value) : IComponent;
public partial record struct DirectMarker<T>(int Value) : IComponent;
public partial record struct DirectRank([OrderBy(Interval = 1)] int Value) : IComponent;

/// <summary>
/// The row addresses a handle's access takes (<see cref="DirectRows"/>) name what the tables' column entries name,
/// after everything that moves a column or decides which rows have it: growth, trims, presence bits, sorts, table ids
/// used again, restores, a disposed world.
/// </summary>
public unsafe class DirectRowsTests
{
    private World _world;

    [SetUp]
    public void SetUp() => _world = new World();

    [TearDown]
    public void TearDown() => _world.Dispose();

    /// <summary>Every address of every table is its entry's, 0 where there is no column, or says that the entry decides; ids without a table have none.</summary>
    private static void AssertCurrent(World world)
    {
        for (int id = world.Direct.Tables; id < world.Tables.Length; id++) Assert.That(world.Tables[id], Is.Null, $"table {id} has room");
        for (int id = 0; id < world.Direct.Tables; id++)
        {
            var entries = world.Tables[id]?.ByBit ?? [];
            for (int bit = 0; bit < DirectRows.Bits; bit++)
            {
                var entry = bit < entries.Length ? entries[bit] : default;
                nint expected = entry.Column == null ? 0 : entry.Bits != 0 || entry.Rows == 0 ? DirectRows.Entry : entry.Rows;
                Assert.That(DirectRows.At(world.Hot.Direct, id, (uint)bit), Is.EqualTo(expected), $"table {id}, bit {bit}");
            }
        }
    }

    [Test]
    public void GrowthAndTrim_MoveTheAddresses()
    {
        var entities = new Entity[5_000];
        for (int i = 0; i < entities.Length; i++)
        {
            entities[i] = _world.CreateEntity(new DirectHealth(i), new DirectName("n" + i));
            if ((i & (i + 1)) == 0) AssertCurrent(_world);
        }

        for (int i = 0; i < entities.Length; i++)
        {
            Assert.That(entities[i].Get<DirectHealth>().Value, Is.EqualTo(i));
            Assert.That(entities[i].Get<DirectName>().Value, Is.EqualTo("n" + i));
        }

        for (int i = 100; i < entities.Length; i++) entities[i].Destroy();
        _world.TrimExcess();
        AssertCurrent(_world);
        for (int i = 0; i < 100; i++) Assert.That(entities[i].Get<DirectHealth>().Value, Is.EqualTo(i));
    }

    [Test]
    public void PresenceBits_LeaveTheEntryToDecide()
    {
        var with = _world.CreateEntity(new DirectHealth(1), new DirectShield(2));
        var without = _world.CreateEntity(new DirectHealth(3), new DirectShield(4));
        without.Remove<DirectShield>();
        AssertCurrent(_world);

        Assert.That(with.Get<DirectShield>().Value, Is.EqualTo(2));
        Assert.That(without.TryGet<DirectShield>(out _), Is.False);
        Assert.That(without.Has<DirectShield>(), Is.False);
        Assert.That(with.Has<DirectShield>(), Is.True);
        Assert.Throws(Is.InstanceOf<System.Exception>(), () => without.Get<DirectShield>());
        Assert.That(without.Get<DirectHealth>().Value, Is.EqualTo(3));

        without.Set(new DirectShield(5));
        Assert.That(without.Get<DirectShield>().Value, Is.EqualTo(5));
        for (int i = 0; i < 200; i++) _world.CreateEntity(new DirectHealth(i), new DirectShield(i));
        AssertCurrent(_world);
        Assert.That(with.Get<DirectShield>().Value, Is.EqualTo(2));
    }

    [Test]
    public void ManyTables_GrowTheAddresses()
    {
        var first = _world.CreateEntity(new DirectHealth(7));
        for (int mask = 1; mask < 64; mask++)
        {
            var entity = _world.CreateEntity(new DirectHealth(mask));
            if ((mask & 1) != 0) entity.Set(new DirectMarker<byte>(1));
            if ((mask & 2) != 0) entity.Set(new DirectMarker<short>(2));
            if ((mask & 4) != 0) entity.Set(new DirectMarker<int>(3));
            if ((mask & 8) != 0) entity.Set(new DirectMarker<long>(4));
            if ((mask & 16) != 0) entity.Set(new DirectMarker<float>(5));
            if ((mask & 32) != 0) entity.Set(new DirectMarker<double>(6));
            Assert.That(entity.Get<DirectHealth>().Value, Is.EqualTo(mask));
        }

        Assert.That(_world.Tables.Length, Is.GreaterThan(16), "past the first tables' room");
        AssertCurrent(_world);
        Assert.That(first.Get<DirectHealth>().Value, Is.EqualTo(7));
    }

    [Test]
    public void ATableIdUsedAgain_HasTheNewTablesAddresses()
    {
        _world.CreateEntity(new DirectHealth(1), new DirectShield(1)).Destroy();
        _world.TrimExcess(); // the table goes, its id to the next one
        AssertCurrent(_world);
        var next = _world.CreateEntity(new DirectMarker<int>(9));
        AssertCurrent(_world);
        Assert.That(next.Get<DirectMarker<int>>().Value, Is.EqualTo(9));
        Assert.That(next.TryGet<DirectShield>(out _), Is.False);
        Assert.That(next.TryGet<DirectHealth>(out _), Is.False);
    }

    [Test]
    public void ASort_MovesTheAddresses()
    {
        var entities = new Entity[500];
        for (int i = 0; i < entities.Length; i++) entities[i] = _world.CreateEntity(new DirectRank((i * 7919) % 500), new DirectShield(i));
        for (int tick = 0; tick < 4; tick++)
        {
            _world.Update();
            AssertCurrent(_world);
        }

        for (int i = 0; i < entities.Length; i++)
        {
            Assert.That(entities[i].Get<DirectRank>().Value, Is.EqualTo((i * 7919) % 500));
            Assert.That(entities[i].Get<DirectShield>().Value, Is.EqualTo(i));
        }
    }

    [Test]
    public void ARestore_KeepsTheAddressesCurrent()
    {
        var entity = _world.CreateEntity(new DirectHealth(1), new DirectShield(1));
        var snapshot = _world.Capture();
        entity.Remove<DirectShield>();
        for (int i = 0; i < 1_000; i++) _world.CreateEntity(new DirectHealth(i), new DirectShield(i));
        _world.Restore(snapshot);
        AssertCurrent(_world);
        Assert.That(entity.Get<DirectShield>().Value, Is.EqualTo(1));
        Assert.That(entity.Get<DirectHealth>().Value, Is.EqualTo(1));
    }

    [Test]
    public void RemovedTypes_LeaveNoAddress()
    {
        for (int i = 0; i < 100; i++) _world.CreateEntity(new DirectHealth(i), new DirectShield(i));
        var kept = _world.CreateEntity(new DirectMarker<int>(3));
        _world.RemoveTypes(typeof(DirectHealth).Assembly); // as a plugin's unload does
        AssertCurrent(_world);
        Assert.That(kept.IsAlive && kept.TryGet<DirectMarker<int>>(out _), Is.False);

        var entity = _world.CreateEntity(new DirectShield(8));
        AssertCurrent(_world);
        Assert.That(entity.Get<DirectShield>().Value, Is.EqualTo(8));
        Assert.That(entity.Has<DirectHealth>(), Is.False);
    }

    [Test]
    public void ADisposedWorldsHandles_AreStaleBeforeAnyAddressIsRead()
    {
        var world = new World();
        var entity = world.CreateEntity(new DirectHealth(1));
        world.Dispose();
        Assert.That(entity.TryGet<DirectHealth>(out _), Is.False);
        Assert.Throws(Is.InstanceOf<System.Exception>(), () => entity.Get<DirectHealth>());
    }
}
