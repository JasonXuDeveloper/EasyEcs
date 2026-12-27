using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using NUnit.Framework;

namespace EasyEcs.UnitTest;

[InlineArray(4)]
public struct FourSteps
{
    private int _s;
}

/// <summary>A limit read through an object: a call that writes it changes what the loop reads.</summary>
public sealed class Ceiling
{
    public float Limit;
}

/// <summary>What the cold branches of <see cref="ColdUses"/> read and write.</summary>
public struct Tolls : ISingletonComponent
{
    public long Sum, Moves;
    public int Order;
    public float Limit;
    public FourSteps Steps;
#pragma warning disable EECS069 // never saved
    public Ceiling Ceiling;
#pragma warning restore EECS069
}

/// <summary>
/// Methods whose statements under a condition use what a vector loop does not translate: the entity, a singleton the
/// condition reads, the rest after an early return. A vector with a lane that takes them runs the method, and the loop
/// reads again what the method wrote (Kernel.Branch, Code.Reread).
/// </summary>
public static class ColdUses
{
    /// <summary>What the calls saw, in order (a test's record: not a pattern for systems, which keep state in data).</summary>
    internal static readonly List<(int, float)> Calls = [];

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static void Saw(int id, float value) => Calls.Add((id, value));

    // OperationBenchmark's EntityIds: the singleton only sums, in the cold branch alone.
    [ForEach(SimdMode = SimdMode.Require)]
    internal static void Fallen(Entity entity, in Heat health, ref Tolls toll)
    {
        if (health.Value <= 0) toll.Sum += entity.Id.Index;
    }

    // The order of the rows decides the result; the loop writes the column the entity is asked for.
    [ForEach(SimdMode = SimdMode.Require)]
    internal static void Struck(Entity entity, ref Heat health, in Level damage, ref Tolls toll)
    {
        health.Value -= damage.Value;
        if (health.Value <= 0)
        {
            toll.Order = toll.Order * 31 + entity.Id.Index;
            Saw(entity.Id.Index, entity.Read<Heat>().Value);
        }
    }

    // The condition reads what the branch writes: the next row sees it, in the same vector or the next.
    [ForEach(SimdMode = SimdMode.Require)]
    internal static void Raise(ref Heat health, ref Tolls toll)
    {
        if (health.Value > toll.Limit)
        {
            toll.Limit += 1;
            health.Value = toll.Limit;
        }
        else health.Value -= toll.Limit * 0.5f;
    }

    // OperationBenchmark's Cells: the rest after an early return, a counter the condition reads.
    [ForEach(SimdMode = SimdMode.Require)]
    internal static void Enter(in Level place, ref Rank cell, ref Tolls toll)
    {
        int at = (int)(place.Value * 4) + (int)(toll.Moves & 1);
        if (at == cell.Value) return;
        cell.Value = at;
        toll.Moves++;
    }

    // A table read at each lane's index, loaded once per run: an element the branch writes.
    [ForEach(SimdMode = SimdMode.Require)]
    internal static void Step(ref Rank rank, ref Tolls toll)
    {
        int k = rank.Value & 3;
        if (toll.Steps[k] > rank.Value) toll.Steps[k] -= 3;
        else rank.Value -= toll.Steps[k];
    }

    // A limit behind an object, written by a call the loop does not see into.
    [ForEach(SimdMode = SimdMode.Require)]
    internal static void Lower(ref Heat health, in Tolls toll)
    {
        if (health.Value > toll.Ceiling.Limit) Bring(toll.Ceiling);
        else health.Value += 1;
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static void Bring(Ceiling ceiling) => ceiling.Limit *= 1.5f;

    // A sum of every row beside the rest after a return: its lanes go back to before the vector the method runs.
    [ForEach(SimdMode = SimdMode.Require)]
    internal static void Count(Entity entity, in Rank rank, ref Reduce<Headcount> count, ref Tolls toll)
    {
        count.Value.Sum += rank.Value;
        if (rank.Value < 100) return;
        count.Value.Count++;
        toll.Order = toll.Order * 31 + entity.Id.Index;
    }

    // Two references to one singleton: what the one writes the other reads.
    [ForEach(SimdMode = SimdMode.Require)]
    internal static void Both(ref Heat health, in Tolls read, ref Tolls written)
    {
        if (health.Value > read.Limit) written.Limit = health.Value;
        else health.Value = read.Limit;
    }

    // In parallel: only the entity.
    [ForEach(Parallel = true, SimdMode = SimdMode.Require)]
    internal static void Mark(Entity entity, ref Rank rank, ref Reduce<Headcount> count)
    {
        rank.Value++;
        if (rank.Value > 100) count.Value.Sum += entity.Id.Index;
    }

    // Batch methods: loops over elements, which hand such a vector to the loop as written and go on after it.

    // OperationBenchmark's EntityIdsBatch: the entity of an element, the singleton written alone.
    [ForEach]
    internal static void FallenBatch(EntitySpan entities, ReadOnlySpan<Heat> health, ref Tolls toll)
    {
        for (int i = 0; i < health.Length; i++)
            if (health[i].Value <= 0) toll.Order = toll.Order * 31 + entities[i].Id.Index;
    }

    // Not from the span's first element: the loop asks for its rest where it stands, not before the method.
    [ForEach]
    internal static void FallenAfterFirst(EntitySpan entities, ReadOnlySpan<Heat> health, ref Tolls toll)
    {
        for (int i = 1; i < health.Length; i++)
            if (health[i].Value <= 0) toll.Order = toll.Order * 31 + entities[i].Id.Index;
    }

    // The condition reads what the branch writes, a variable of the method and a singleton; a sum beside them.
    [ForEach]
    internal static void RaiseBatch(EntitySpan entities, Span<Heat> health, ReadOnlySpan<Level> level, ref Tolls toll)
    {
        float low = 3;
        int above = 0;
        for (int i = 0; i < health.Length; i++)
        {
            if (level[i].Value > low) above++;
            if (health[i].Value > toll.Limit)
            {
                toll.Limit += 1;
                low = level[i].Value;
                health[i].Value = low;
                Saw(entities[i].Id.Index, low);
            }
            else health[i].Value -= toll.Limit * 0.5f;
        }
        toll.Sum += above;
    }

    // A foreach, and a span read elsewhere in the branch alone.
    [ForEach]
    internal static void Walk(Span<Heat> health, ReadOnlySpan<Level> level, ref Tolls toll)
    {
        int k = 0;
        foreach (ref var h in health)
        {
            if (h.Value < 0)
            {
                toll.Order = toll.Order * 31 + (int)level[k % level.Length].Value;
                h.Value = ++k;
            }
            else h.Value += k;
        }
    }

    [ForEach]
    internal static void Set(ref Heat health, in float value) => health.Value = value;

    // The rows in order, an early return before them.
    [ForEach(SimdMode = SimdMode.Require)]
    internal static void Order(Entity entity, in Heat health, ref Tolls toll)
    {
        if (health.Value > 0) return;
        toll.Order = toll.Order * 31 + entity.Id.Index;
    }

    [ForEach(SimdMode = SimdMode.Off)]
    internal static void OrderAsWritten(Entity entity, in Heat health, ref Tolls toll) => Order(entity, in health, ref toll);

    // The methods as written, over the same runs of rows.
    [ForEach(SimdMode = SimdMode.Off)]
    internal static void FallenAsWritten(EntitySpan entities, ReadOnlySpan<Heat> health, ref Tolls toll) => FallenBatch(entities, health, ref toll);

    [ForEach(SimdMode = SimdMode.Off)]
    internal static void AfterFirstAsWritten(EntitySpan entities, ReadOnlySpan<Heat> health, ref Tolls toll) => FallenAfterFirst(entities, health, ref toll);

    [ForEach(SimdMode = SimdMode.Off)]
    internal static void RaiseAsWritten(EntitySpan entities, Span<Heat> health, ReadOnlySpan<Level> level, ref Tolls toll) => RaiseBatch(entities, health, level, ref toll);

    [ForEach(SimdMode = SimdMode.Off)]
    internal static void WalkAsWritten(Span<Heat> health, ReadOnlySpan<Level> level, ref Tolls toll) => Walk(health, level, ref toll);
}

[TestFixture]
public class ColdBranchTests
{
    /// <summary>One row in how many takes the branch: none, few, some, runs of them, all.</summary>
    private static readonly int[] Rates = [0, 1000, 97, 7, 2, -40, 1];

    private static bool Takes(int every, int i) => every < 0 ? i / -every % 2 == 1 : every > 0 && i % every == every / 2;

    private static IEnumerable<TestCaseData> Cases() =>
        from count in KernelTests.Lengths from holes in new[] { false, true } select new TestCaseData(count, holes);

    /// <summary>A pass over <paramref name="count"/> rows, three times: the generated loop on a world, the method row by row on copies.</summary>
    private static void Check<T1, T2>(int count, bool holes, int every, Func<Random, int, bool, T1> first, Func<Random, int, bool, T2> second,
        Action<World> generated, Row<T1, T2> method)
        where T1 : struct, IComponent where T2 : struct, IComponent
    {
        using var world = new World();
        var random = new Random(count * 31 + every);
        world.GetOrAddSingleton<Tolls>() = Start();
        var toll = Start();
        var headcount = new Reduce<Headcount> { Value = Headcount.Identity };
        var (a, b, entities) = (new T1[count], new T2[count], new Entity[count]);
        world.Reserve<T1, T2>(count);
        for (int i = 0; i < count; i++)
        {
            a[i] = first(random, i, Takes(every, i));
            b[i] = second(random, i, Takes(every, i));
            entities[i] = world.CreateEntity(a[i], b[i]);
        }
        bool Hole(int i) => holes && (i * 2654435761u) >> 30 == 1;
        for (int i = 0; i < count; i++) if (Hole(i)) entities[i].Remove<T1>(); // its row a hole of the table's words
        for (int round = 0; round < 3; round++)
        {
            string at = $"one row in {every}, round {round}";
            ColdUses.Calls.Clear();
            generated(world);
            var calls = ColdUses.Calls.ToArray();
            ColdUses.Calls.Clear();
            for (int i = 0; i < count; i++) if (!Hole(i)) method(entities[i], ref a[i], ref b[i], ref toll, ref headcount);
            for (int i = 0; i < count; i++)
            {
                if (Hole(i)) continue;
                Assert.That(KernelTests.Same(entities[i].Read<T1>(), a[i]), $"{typeof(T1).Name} of row {i}, {at}: {entities[i].Read<T1>()} instead of {a[i]}");
                Assert.That(KernelTests.Same(entities[i].Read<T2>(), b[i]), $"{typeof(T2).Name} of row {i}, {at}: {entities[i].Read<T2>()} instead of {b[i]}");
            }
            // (a call that reads the row through its entity sees the world's, which is the vector loop's: compared by id alone)
            Assert.That(calls.Select(c => c.Item1), Is.EqualTo(ColdUses.Calls.Select(c => c.Item1)), $"the calls, {at}");
            ref var end = ref world.GetSingleton<Tolls>();
            Assert.That((end.Sum, end.Moves, end.Order, end.Limit, end.Ceiling.Limit), Is.EqualTo((toll.Sum, toll.Moves, toll.Order, toll.Limit, toll.Ceiling.Limit)), at);
            Assert.That(((ReadOnlySpan<int>)end.Steps).ToArray(), Is.EqualTo(((ReadOnlySpan<int>)toll.Steps).ToArray()), at);
            if (world.HasSingleton<Headcount>()) Assert.That(world.GetSingleton<Headcount>(), Is.EqualTo(headcount.Value), at);
            headcount = new Reduce<Headcount> { Value = Headcount.Identity };
        }
    }

    /// <summary>A batch pass, three times: the generated copy on a world, the method as written on one alike.</summary>
    private static void CheckBatch(int count, bool holes, int every, Func<Random, int, bool, Heat> first, Action<World> generated, Action<World> written)
    {
        (World World, Entity[] Rows) Make()
        {
            var world = new World();
            var random = new Random(count * 31 + every);
            world.GetOrAddSingleton<Tolls>() = Start();
            var rows = new Entity[count];
            world.Reserve<Heat, Level>(count);
            for (int i = 0; i < count; i++) rows[i] = world.CreateEntity(first(random, i, Takes(every, i)), Some(random, i, false));
            for (int i = 0; i < count; i++) if (holes && i % 61 == 30) rows[i].Remove<Heat>();
            return (world, rows);
        }
        var ((vector, a), (scalar, b)) = (Make(), Make());
        using (vector) using (scalar)
            for (int round = 0; round < 3; round++)
            {
                string at = $"one row in {every}, round {round}";
                ColdUses.Calls.Clear();
                generated(vector);
                var calls = ColdUses.Calls.ToArray();
                ColdUses.Calls.Clear();
                written(scalar);
                Assert.That(calls, Is.EqualTo(ColdUses.Calls.ToArray()), at);
                for (int i = 0; i < count; i++)
                    if (a[i].Has<Heat>()) Assert.That(KernelTests.Same(a[i].Read<Heat>(), b[i].Read<Heat>()), $"row {i}, {at}: {a[i].Read<Heat>()} instead of {b[i].Read<Heat>()}");
                var (x, y) = (vector.GetSingleton<Tolls>(), scalar.GetSingleton<Tolls>());
                Assert.That((x.Sum, x.Order, x.Limit), Is.EqualTo((y.Sum, y.Order, y.Limit)), at);
            }
    }

    private delegate void Row<T1, T2>(Entity entity, ref T1 a, ref T2 b, ref Tolls toll, ref Reduce<Headcount> count);

    private static Tolls Start()
    {
        var toll = new Tolls { Limit = 50, Order = 17, Moves = 4, Ceiling = new Ceiling { Limit = 50 } };
        for (int k = 0; k < 4; k++) toll.Steps[k] = k - 2;
        return toll;
    }

    private static Heat Health(Random r, int i, bool takes) => new() { Value = takes ? -1 - r.Next(5) : 500 + r.Next(50) };
    private static Heat Warm(Random r, int i, bool takes) => new() { Value = takes ? 60 + r.Next(200) : r.Next(50) };
    private static Level Some(Random r, int i, bool takes) => new() { Value = r.Next(1, 40) * 0.25f };
    private static Rank High(Random r, int i, bool takes) => new() { Value = takes ? 100 + r.Next(9) : r.Next(90) };

    [TestCaseSource(nameof(Cases))]
    public void AUseOfTheEntityRunsTheMethod(int count, bool holes)
    {
        foreach (int every in Rates)
        {
            Check(count, holes, every, Health, Some, w => ColdUses.Fallen(w), (Entity e, ref Heat h, ref Level _, ref Tolls t, ref Reduce<Headcount> _) => ColdUses.Fallen(e, in h, ref t));
            Check(count, holes, every, Health, Some, w => ColdUses.Struck(w), (Entity e, ref Heat h, ref Level d, ref Tolls t, ref Reduce<Headcount> _) => ColdUses.Struck(e, ref h, in d, ref t));
            Check(count, holes, every, High, Some, w => ColdUses.Count(w), (Entity e, ref Rank k, ref Level _, ref Tolls t, ref Reduce<Headcount> n) => ColdUses.Count(e, in k, ref n, ref t));
            Check(count, holes, every, High, Some, w => ColdUses.Mark(w), (Entity e, ref Rank k, ref Level _, ref Tolls _, ref Reduce<Headcount> n) => ColdUses.Mark(e, ref k, ref n));
        }
    }

    // A call through the entity reads the value of its row in the table: the rows before it as the loop stored them, its
    // own as the method got it, not yet written back.
    [Test]
    public void AReadThroughTheEntitySeesTheRowAsTheMethodDoes()
    {
        using var vector = new World();
        using var scalar = new World();
        var rows = new Entity[200];
        foreach (var world in new[] { vector, scalar })
        {
            world.GetOrAddSingleton<Tolls>() = Start();
            for (int i = 0; i < 200; i++) rows[i] = world.CreateEntity(new Heat { Value = i % 23 == 0 ? 1 : 100 + i }, new Level { Value = 2 });
        }
        ColdUses.Calls.Clear();
        ColdUses.Struck(vector);
        var calls = ColdUses.Calls.ToArray();
        ColdUses.Calls.Clear();
        foreach (var e in rows)
            ColdUses.Struck(e, ref e.Get<Heat>(), in e.Read<Level>(), ref scalar.GetSingleton<Tolls>());
        Assert.That(calls, Is.Not.Empty.And.EqualTo(ColdUses.Calls.ToArray()));
    }

    [TestCaseSource(nameof(Cases))]
    public void AValueTheBranchWritesIsReadAgain(int count, bool holes)
    {
        foreach (int every in Rates)
        {
            Check(count, holes, every, Warm, Some, w => ColdUses.Raise(w), (Entity _, ref Heat h, ref Level _, ref Tolls t, ref Reduce<Headcount> _) => ColdUses.Raise(ref h, ref t));
            Check(count, holes, every, Warm, Some, w => ColdUses.Both(w), (Entity _, ref Heat h, ref Level _, ref Tolls t, ref Reduce<Headcount> _) => ColdUses.Both(ref h, in t, ref t));
            Check(count, holes, every, Warm, Some, w => ColdUses.Lower(w), (Entity _, ref Heat h, ref Level _, ref Tolls t, ref Reduce<Headcount> _) => ColdUses.Lower(ref h, in t));
            Check(count, holes, every, (r, i, takes) => new Rank { Value = takes ? -5 - r.Next(9) : r.Next(60) }, Some, w => ColdUses.Step(w),
                (Entity _, ref Rank k, ref Level _, ref Tolls t, ref Reduce<Headcount> _) => ColdUses.Step(ref k, ref t));
        }
    }

    [TestCaseSource(nameof(Cases))]
    public void TheRestAfterAnEarlyReturnIsABranch(int count, bool holes)
    {
        foreach (int every in Rates)
            Check(count, holes, every, (_, i, _) => new Level { Value = (i % 40 + 1) * 0.25f }, (_, i, takes) => new Rank { Value = takes ? -1 : i % 40 + 1 }, w => ColdUses.Enter(w),
                (Entity _, ref Level p, ref Rank c, ref Tolls t, ref Reduce<Headcount> _) => ColdUses.Enter(in p, ref c, ref t));
    }

    [TestCaseSource(nameof(Cases))]
    public void ALoopOverElementsGoesOnAfterAVectorRunAsWritten(int count, bool holes)
    {
        foreach (int every in Rates)
        {
            CheckBatch(count, holes, every, Health, w => ColdUses.FallenBatch(w), w => ColdUses.FallenAsWritten(w));
            CheckBatch(count, holes, every, Health, w => ColdUses.FallenAfterFirst(w), w => ColdUses.AfterFirstAsWritten(w));
            CheckBatch(count, holes, every, Warm, w => ColdUses.RaiseBatch(w), w => ColdUses.RaiseAsWritten(w));
            CheckBatch(count, holes, every, Health, w => ColdUses.Walk(w), w => ColdUses.WalkAsWritten(w));
        }
    }

    // A vector alone, also twice more; from the third bail in a row on 4, 16, up to 1,024 at once; a step back at each bail
    // after vectors the loop ran itself.
    [Test]
    public void BailsInARowGiveTheMethodMoreRows()
    {
        var cold = new ColdRows();
        int first = 0; // a run is told by its first row's address
        nint at = 0;
        foreach (int vectors in new[] { 1, 1, 1, 4, 16, 64, 256, 1024, 1024 })
        {
            nint end = cold.End(ref first, at, 8, 100_000);
            Assert.That((int)(end - at), Is.EqualTo(vectors * 8), $"from row {at}");
            at = end;
        }

        foreach (int vectors in new[] { 256, 64, 16, 4, 1, 1, 1 })
        {
            at += 8; // the loop ran a vector
            nint end = cold.End(ref first, at, 8, 100_000);
            Assert.That((int)(end - at), Is.EqualTo(vectors * 8), $"from row {at}");
            at = end;
        }
    }

    // Rows the method has still to run when a run ends are the next one's first; no rows of a run elsewhere.
    [Test]
    public void TheRowsLeftAreTheNextRunsFirst()
    {
        var cold = new ColdRows();
        var rows = GC.AllocateUninitializedArray<int>(1 << 20, pinned: true); // 4 MB: runs of different regions
        ref int first = ref rows[0], elsewhere = ref rows[1 << 19];
        nint at = 0;
        for (int bail = 0; bail < 4; bail++) at = cold.End(ref first, at, 8, 40);
        Assert.That((int)at, Is.EqualTo(40), "never past the run's end");
        Assert.That(cold.Rests(ref first, 40), Is.False, "4 vectors at the fourth bail end with the run");
        at = 0;
        foreach (int end in new[] { 128, 640, 1_000 }) Assert.That((int)(at = cold.End(ref first, at, 8, 1_000)), Is.EqualTo(end));
        Assert.That((int)cold.End(ref first, 0, 8, 1_000), Is.EqualTo(1_000));
        // 1,024 vectors at the eighth: 7,192 rows after that run
        Assert.That(cold.Rests(ref elsewhere, 1_000), Is.False);
        Assert.That(cold.Rests(ref first, 7_193), Is.False, "a run of more rows than rest");
        for (int run = 1; run < 8; run++) Assert.That(cold.Rests(ref first, 1_000), $"run {run}");
        Assert.That(cold.Rests(ref first, 1_000), Is.False, "192 rows left");
        Assert.That((int)cold.End(ref first, 0, 8, 1_000), Is.EqualTo(1024 * 8 - 8_000));
        Assert.That(cold.Rests(ref first, 1), Is.False);
        int few = ColdRows.Least * System.Numerics.Vector<int>.Count - 1;
        Assert.That(cold.Stop<int, int>(ref elsewhere, 9_000, 9_000 + few), Is.EqualTo(9_000 + few), "too few elements for the vector form: all of them");
    }

    // Rows of two regions rest at the same time, and the ones that rest no more leave the others their rest.
    [Test]
    public void RowsRestByWhereTheyLie()
    {
        var cold = new ColdRows();
        var rows = GC.AllocateUninitializedArray<int>(1 << 16, pinned: true); // 256 KB: at least three regions
        ref int first = ref rows[0], second = ref rows[1 << 14], third = ref rows[2 << 14];
        for (int run = 0; run < 8; run++)
        {
            Assert.That(cold.Rests(ref first, 8) || cold.Rests(ref second, 8), Is.False, $"run {run}");
            cold.End(ref first, 0, 8, 8);
            cold.End(ref second, 0, 8, 8);
        }
        for (int run = 1; run < ColdRows.Passes; run++) Assert.That(cold.Rests(ref first, 8), $"run {run}");
        Assert.That(cold.Rests(ref first, 8), Is.False, "64 passes of 8 rows");
        Assert.That(cold.Rests(ref third, 8), Is.False);
        for (int run = 1; run < ColdRows.Passes; run++) Assert.That(cold.Rests(ref second, 8), $"run {run}");
        Assert.That(cold.Rests(ref second, 8), Is.False);
    }

    // Rows that all take the branch try a vector once in ColdRows.Passes passes, and one that takes it no more ends that.
    [TestCase(1_000)]
    [TestCase(100_000)]
    public void RowsThatAllTakeTheBranchRest(int count)
    {
        var cold = new ColdRows();
        int first = 0;
        bool takes = true;
        int Tried() // the vectors a pass tries
        {
            int tried = 0;
            for (nint at = 0; at < count;)
            {
                if (at == 0 && cold.Rests(ref first, count)) return tried;
                tried++;
                if (!takes) return tried;
                at = cold.End(ref first, at, 8, count);
            }
            return tried;
        }

        for (int pass = 0; pass < 200; pass++) Tried(); // until they rest
        int all = 0;
        for (int pass = 0; pass < 10 * ColdRows.Passes; pass++) all += Tried();
        Assert.That(all, Is.InRange(8, 12), "about one pass in ColdRows.Passes");
        takes = false;
        int resting = 0;
        while (Tried() == 0) resting++;
        Assert.That(resting, Is.LessThanOrEqualTo(ColdRows.Passes));
        for (int pass = 0; pass < 3 * ColdRows.Passes; pass++) Assert.That(Tried(), Is.GreaterThan(0), "the vector form again");
    }

    // The same on worlds: the results across rows that all take the branch, stop taking it, and take it again.
    [Test]
    public void RowsThatStopTakingTheBranchGiveTheSameResult([Values(false, true)] bool holes, [Values("rows", "batch", "after first")] string form)
    {
        const int count = 5_000;
        using var vector = new World();
        using var scalar = new World();
        foreach (var world in new[] { vector, scalar })
        {
            world.GetOrAddSingleton<Tolls>() = Start();
            world.Reserve<Heat, Level>(count);
            for (int i = 0; i < count; i++)
            {
                var row = world.CreateEntity(new Heat { Value = -1 }, new Level { Value = 1 });
                if (holes && i % 61 == 30) row.Remove<Heat>();
            }
        }
        foreach (var (value, passes) in new[] { (-1f, 2 * ColdRows.Passes), (5f, ColdRows.Passes + 10), (-1f, ColdRows.Passes + 10) })
        {
            foreach (var world in new[] { vector, scalar }) ColdUses.Set(world, value);
            for (int pass = 0; pass < passes; pass++)
            {
                switch (form)
                {
                    case "rows": ColdUses.Order(vector); ColdUses.OrderAsWritten(scalar); break;
                    case "batch": ColdUses.FallenBatch(vector); ColdUses.FallenAsWritten(scalar); break;
                    default: ColdUses.FallenAfterFirst(vector); ColdUses.AfterFirstAsWritten(scalar); break;
                }
                Assert.That(vector.GetSingleton<Tolls>().Order, Is.EqualTo(scalar.GetSingleton<Tolls>().Order), $"health {value}, pass {pass}");
            }
        }
    }
}
