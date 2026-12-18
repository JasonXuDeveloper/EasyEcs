using System;
using Nino.Core;
using NUnit.Framework;

namespace EasyEcs.UnitTest;

/// <summary>The steady-state hot paths allocate nothing (performance numbers come from EasyEcs.Benchmark).</summary>
public class AllocationTests
{
    [Test]
    public void ParallelReductionsScratchAndLookupsDoNotAllocate()
    {
        // Several tables of chunks, several threads: the job copies kept per chunk, the thread's scratch, an index built
        // before the stage. Warm-up runs every method; what one thread sets up, every helper thread has.
        using var world = new World(new WorldOptions { MaxDegreeOfParallelism = 4, ParallelSystems = true });
        world.CreateEntities(new Entity[World.MaxChunkSize * 3], new ReduceTests.Points(3));
        world.CreateEntities(new Entity[World.MaxChunkSize], new ReduceTests.Points(1), new ReduceTests.Spot(1, 2));
        world.CreateEntities(new Entity[World.MaxChunkSize * 2], new ScratchTests.Number(12345), new ScratchTests.DigitSum());
        var leader = world.CreateEntity(new LookupTests.Found());
        leader.Found = new LookupTests.Found(leader.Id, 0);
        world.CreateEntities(new Entity[World.MaxChunkSize], new Follows(leader.Id), new LookupTests.Place(1, 0));
        world.AddSystem<ReduceTests.ParallelScores>();
        world.AddSystem<ReduceTests.ParallelBounds>();
        world.AddSystem<ReduceTests.ParallelCensus>();
        world.AddSystem<ScratchTests.SumDigits>();
        world.AddSystem<LookupTests.SumFollowers>();
        // SumDigits' list is made on a thread's first row (Scratch<T>), and the stage hands chunks to whichever thread is
        // free: this thread may run its first row long after any warm-up (120 B, List<int> and its int[16], at update 218
        // of a loaded run), so it makes its own first.
        ScratchTests.MakeThisThreadsList();
        Assert.That(Allocations.Steady(world.Update, 30, 100), Is.Zero);
        Assert.That(leader.Found.Followers, Is.EqualTo(World.MaxChunkSize));
    }

    /// <summary>
    /// A world that reserved its peak takes rows up to it without a parallel pass that merges allocating: the pass keeps
    /// a copy of its job per chunk, sized from the room its tables have, so more rows (more chunks than any pass cut
    /// before) find their copies there. The voxel server's water, floats and replication grew them as the loaded chunks
    /// reached a new peak (4,088 B in WaterFlowSystem after its warm-up). Fixed chunks (ChunkSize = 64: 20 chunks, then
    /// 400) and chunks cut by count (3, then 25).
    /// </summary>
    [TestCase(64 * 20, 64 * 400, true)]
    [TestCase(8192 * 3, 8192 * 25, false)]
    public void AParallelReductionReachingAReservedPeakDoesNotAllocate(int first, int peak, bool fixedChunks)
    {
        using var world = new World(new WorldOptions { MaxDegreeOfParallelism = 4 });
        world.Reserve<ReduceTests.Points>(peak);
        world.CreateEntities(new Entity[first], new ReduceTests.Points(1));
        if (fixedChunks) world.AddSystem<ReduceTests.ParallelEnds>();
        else world.AddSystem<ReduceTests.ParallelScores>();
        // A pass that chose to run alone cuts nothing (only its probes with helpers do, one in at most 1,028 updates):
        // enough updates for a probe, run once before so the delegate and its loop are compiled outside the window.
        var updates = () =>
        {
            for (int i = 0; i < 1100; i++) world.Update();
        };
        Assert.That(Allocations.Steady(world.Update, 30, 20), Is.Zero);
        updates();

        world.CreateEntities(new Entity[peak - first], new ReduceTests.Points(1)); // the peak: rows the tables reserved
        Assert.That(Allocations.Of(updates), Is.Zero);
        if (fixedChunks) Assert.That(world.Ends2.Any, Is.True);
        else Assert.That(world.Scores.Count, Is.EqualTo(peak));
    }

    /// <summary>
    /// A reserved table takes a pass that removes every row it reserved without growing its list of tombstones (one per
    /// word of its rows, sized with them; the rest found by a scan), and so does the table its rows retire into (their
    /// cleanup components removed in a pass): the voxel server's zombies burning at dawn grew both lists from 16 to 8,192
    /// (65,712 and 65,624 B) after its warm-up; 131,248 B here before.
    /// </summary>
    [Test]
    public void APassDestroyingEveryReservedRowDoesNotGrowItsTombstones()
    {
        const int peak = 5_000;
        using var world = new World();
        var mortal = new Prefab().Set(new Lease(0)).Set(new Health(0));
        world.Reserve(mortal, peak);
        world.AddSingleton<Released>();
        world.AddSystem<Perish>();
        world.AddSystem<ReleaseLeases>();
        for (int i = 0; i < 10; i++) world.Instantiate(mortal); // warm-up: every method compiled, no table grown yet
        world.Update();
        world.Update();
        for (int i = 0; i < peak; i++) world.Instantiate(mortal);
        Assert.That(Allocations.Of(world.Update), Is.Zero); // each row retired in Perish's pass, then freed in ReleaseLeases'
        Assert.That((world.EntityCount, world.GetSingleton<Released>().Count), Is.EqualTo((0, peak + 10)));
    }

    /// <summary>
    /// A pass leaving more tombstones than the table lists (one per 64 rows) closes them all by a scan of the rows: the
    /// survivors keep their values and their handles, the table dense again.
    /// </summary>
    [Test]
    public void TombstonesPastTheListAreClosedByAScan()
    {
        using var world = new World();
        var all = new Entity[4_000];
        world.CreateEntities(all, new Health(0), new Lease(0));
        for (int i = 0; i < all.Length; i += 4) all[i].Set(new Health(i + 1)); // a quarter survives, spread over the rows
        world.AddSingleton<Released>();
        world.AddSystem<Perish>();
        world.Update();
        Assert.That(world.Count<Health>(), Is.EqualTo(all.Length / 4));
        for (int i = 0; i < all.Length; i++)
            Assert.That(all[i].IsAlive && all[i].Has<Health>(), Is.EqualTo(i % 4 == 0));
        for (int i = 0; i < all.Length; i += 4) Assert.That(all[i].Get<Health>().Value, Is.EqualTo(i + 1));
        int seen = 0;
        foreach (var item in world.Query<Health>()) seen += item.Component1.Value > 0 ? 1 : 0;
        Assert.That(seen, Is.EqualTo(all.Length / 4));
    }

    /// <summary>
    /// An ordered index built after its keys were reserved sorts into room for them: the voxel server's item expiry
    /// grew its sorted drop ticks from 16 to 512 keys (4,120 B in its last step) after its warm-up; 16,424 B here before.
    /// </summary>
    [Test]
    public void AnOrderedIndexBuiltAfterAReserveHasRoomForTheReservedKeys()
    {
        const int peak = 2_000;
        using var world = new World();
        var rated = new Prefab().Set(new Rating(0));
        world.Reserve(rated, peak);
        var scores = world.Index<Rating, int>();
        foreach (var _ in scores.Ascending()) { } // the first ordered walk sorts the keys
        int next = 0;
        var created = () =>
        {
            for (int i = 0; i < peak; i++) world.Instantiate(rated, new Rating(++next));
        };
        world.Instantiate(rated, new Rating(-1)).Destroy(); // compiled outside the window: a key inserted, one removed
        Assert.That(Allocations.Of(created), Is.Zero);
        Assert.That(scores.Ascending().GetEnumerator().MoveNext(), Is.True);
    }

    /// <summary>
    /// A pass's first parallel run makes its chunks' state (World.WorkOf), into the world's slot for its job type: a slot
    /// that is free is filled in place. A copy twice as long for every new type doubled the array at each first run
    /// (the voxel server's first night: 16, 32 and 64 KB as its zombies' passes first ran in parallel).
    /// </summary>
    [Test]
    public void ANewParallelPassTakesItsSlotWithoutCopyingTheOthers()
    {
        using var world = new World();
        // Indexes are the process's: number the types first, then make room for the last (one growth), then the rest.
        int last = Math.Max(Math.Max(TypeIndex<World.ParallelWork, Probe<byte>>.Value, TypeIndex<World.ParallelWork, Probe<short>>.Value),
            Math.Max(TypeIndex<World.ParallelWork, Probe<int>>.Value, TypeIndex<World.ParallelWork, Probe<long>>.Value));
        if (last == TypeIndex<World.ParallelWork, Probe<byte>>.Value) world.WorkOf<Probe<byte>>();
        else if (last == TypeIndex<World.ParallelWork, Probe<short>>.Value) world.WorkOf<Probe<short>>();
        else if (last == TypeIndex<World.ParallelWork, Probe<int>>.Value) world.WorkOf<Probe<int>>();
        else world.WorkOf<Probe<long>>();
        var slots = typeof(World).GetField("_parallelWork", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!;
        var room = (Array)slots.GetValue(world)!;
        world.WorkOf<Probe<byte>>();
        world.WorkOf<Probe<short>>();
        world.WorkOf<Probe<int>>();
        world.WorkOf<Probe<long>>();
        Assert.That(slots.GetValue(world), Is.SameAs(room)); // the three filled their slots: no copy
        Assert.That(room.Length, Is.EqualTo(last + 1));
    }

    private sealed class Probe<T> : World.ParallelWork
    {
        public override void Run(int index) { }
    }

    [Test]
    public void CompactionAndFilteredCollectIdsDoNotAllocate()
    {
        using var world = new World();
        var all = new Entity[1000];
        world.CreateEntities(all, new Health(1));
        for (int i = 0; i < all.Length; i += 3) all[i].Set(new Frozen());
        var awake = QueryFilter.Create().Without<Frozen>();
        var ids = new EntityId[all.Length];
        var values = new long[64];
        var picked = new long[64];
        world.CollectIds<Health>(ids, awake);
        Lanes.Compact<long>(values, 0xF0F0_F0F0_F0F0_F0F0UL, picked);
        long before = Allocations.Baseline();
        int collected = world.CollectIds<Health>(ids, awake);
        int compacted = Lanes.Compact<long>(values, 0xF0F0_F0F0_F0F0_F0F0UL, picked);
        Assert.That(GC.GetAllocatedBytesForCurrentThread() - before, Is.Zero);
        Assert.That((collected, compacted), Is.EqualTo((666, 32)));
    }

    [Test]
    public void UpdatesQueriesAndStructuralChangesDoNotAllocate()
    {
        using var world = new World();
        for (int i = 0; i < 1_000; i++)
        {
            var e = world.CreateEntity(new Position(i, i), new Velocity(1, 1), new Health(1_000_000));
            if (i % 3 == 0) e.Set(new Frozen());
        }

        world.AddSystem<Movement>();
        world.AddSingleton<Score>();
        world.AddSystem<Damage>();
        world.AddSystem<ChangedTests.Wear>();
        world.AddSystem<ChangedTests.ArmorWatch>();
        world.AddSystem<ChangedTests.CapArmor>();          // Mut<T>: stamps per write
        world.AddSystem<ChangedTests.CapArmorParallel>();
        world.AddSystem<ChangedTests.PeekAndHit>();        // Mut<T> beside a Maybe<T>: runs of rows
        world.CreateEntities(new Entity[100], new Armor(1_000_000), new Seen(), new Stun(1)); // tracked changes
        var probe = world.CreateEntity(new Health(1));
        var callsigns = world.Index<Callsign, string>();
        var named = world.CreateEntity(new Callsign("a"));
        var churned = new Entity[50];
        var churnedIds = new EntityId[50];
        var prefab = new Prefab().Set(new Churned()).Set(new Health(1)).Set(new Armor(2));

        void Frame()
        {
            world.Update();
            foreach (var item in world.Query<Position, Velocity>()) item.Position.X += item.Velocity.X;
            foreach (var item in world.Read<Armor, Seen>()) _ = item.Armor.Value + item.Seen.Count;
            _ = world.Count<Position, Velocity>(QueryFilter.Create());
            _ = world.Count<Armor>(QueryFilter.Create().Changed<Armor>(world.ChangeTick));
            named.Set(new Callsign(named.Callsign.Value == "a" ? "b" : "a")); // re-keyed every frame
            _ = callsigns.Count("a") + callsigns.Count("b");
            probe.Get<Health>().Value++;
            _ = probe.SetIfChanged(new Health(7)) | probe.SetIfChanged(new Health(7)); // a new value, then an equal one
            probe.Remove<Frozen>();
            probe.Set(new Frozen()); // archetype transitions on cached edges
            for (int i = 0; i < churned.Length; i++) churned[i] = world.CreateEntity(new Position(), new Health(1));
            foreach (var e in churned) e.Destroy(); // recycled ids and rows
            world.CreateEntities(churned, new Churned(), new Health(1));
            world.DestroyAll<Churned>();
            world.Instantiate(prefab, churned);                               // prefab copies, cached table
            for (int i = 0; i < churned.Length; i++) churnedIds[i] = churned[i].Id;
            world.DestroyEntities(churnedIds);                                // a list of ids, one gate pass
            probe.Clone().Destroy();                                          // a copy of a live entity
            probe.Set(new Armor(1));
            probe.Remove<Armor>();                                            // a tracked removal
            _ = world.Count<Health>(QueryFilter.Create().Removed<Armor>(world.ChangeTick));
            var heal = new Heal();
            _ = probe.Run<Health, Heal>(ref heal) && probe.Run<Health, Heal>(ref heal, QueryFilter.Create().With<Frozen>());
        }

        Assert.That(Allocations.Steady(Frame, 10, 100), Is.Zero); // query caches, edges
    }

    [Test]
    public void TicksAfterTrimExcessDoNotAllocate()
    {
        using var world = new World();
        world.AddSystem<Movement>();
        world.AddSystem<ChangedTests.Wear>();
        var crowd = new Entity[20_000];
        world.CreateEntities(crowd, new Position(), new Velocity(1, 1), new Armor(1_000_000), new Seen());
        for (int i = 0; i < crowd.Length; i++)
            if (i % 10 != 0) crowd[i].Destroy();
        var churned = new Entity[50];
        var probe = world.CreateEntity(new Health(1));

        void Frame()
        {
            world.Update();
            _ = world.Count<Armor>(QueryFilter.Create().Changed<Armor>(world.ChangeTick));
            world.CreateEntities(churned, new Churned(), new Health(1));
            world.DestroyAll<Churned>();
            probe.Set(new Frozen());
            probe.Remove<Frozen>();
        }

        for (int i = 0; i < 10; i++) Frame();
        world.TrimExcess();
        Assert.That(Allocations.Steady(Frame, 10, 100), Is.Zero); // the dropped tables and edges come back once
    }

    [Test]
    public void IndexLookupsChangedQueriesAndIndexedChurnDoNotAllocate()
    {
        using var world = new World();
        var children = world.Index<ChildOf, EntityId>();
        var callsigns = world.Index<Callsign, string>();
        var parents = new Entity[8];
        world.CreateEntities(parents, new Health(1));
        var kids = new Entity[64];
        for (int i = 0; i < kids.Length; i++)
            kids[i] = world.CreateEntity(new ChildOf(parents[i % parents.Length]), new Callsign(i % 2 == 0 ? "even" : "odd"));
        var armored = new Entity[10_000];
        world.CreateEntities(armored, new Armor(1));
        int next = 0;

        void Frame()
        {
            // Churn: the oldest kid dies, a new one takes its place (ids reused, lists unlinked and relinked).
            int k = next++ % kids.Length;
            kids[k].Destroy();
            kids[k] = world.CreateEntity(new ChildOf(parents[k % parents.Length]), new Callsign(k % 2 == 0 ? "even" : "odd"));
            kids[(k + 1) % kids.Length].Remove<Callsign>();
            kids[(k + 1) % kids.Length].Set(new Callsign("odd"));
            kids[(k + 2) % kids.Length].Set(new ChildOf(parents[next % parents.Length])); // re-parent

            int found = 0;
            foreach (var parent in parents)
                foreach (var _ in children.Find(parent)) found++;
            _ = callsigns.TryFind("even", out _) && found == kids.Length;
            _ = callsigns.Count("odd");

            ulong mark = world.ChangeTick;
            armored[next % armored.Length].Get<Armor>().Value++;
            var changed = QueryFilter.Create().Changed<Armor>(mark);
            foreach (var item in world.Query<Armor>(changed)) item.Component1.Value++;
            _ = world.Any<Armor>(changed);
        }

        Assert.That(Allocations.Steady(Frame, 200, 500), Is.Zero); // every kid replaced, query caches
    }

    [Test]
    public void OrderedWalksRelationsCascadesAndCleanupDoNotAllocate()
    {
        using var world = new World();
        var ratings = world.Index<Rating, int>();
        var parties = world.Relations<MemberOf>();
        world.GroupBy<Zone>();
        var walkers = new Entity[64];
        for (int i = 0; i < walkers.Length; i++) walkers[i] = world.CreateEntity(new Zone(i % 4), new Health(i));
        var players = new Entity[256];
        for (int i = 0; i < players.Length; i++) players[i] = world.CreateEntity(new Rating(i % 32));
        int next = 0;

        void Frame()
        {
            // Ratings move (keys appear and empty), a leaderboard reads the top, a bracket reads a range.
            var player = players[next++ % players.Length];
            player.Set(new Rating((player.Read<Rating>().Points + 37) % 64));
            int seen = 0;
            foreach (var _ in ratings.Descending()) if (++seen == 10) break;
            foreach (var _ in ratings.Range(10, 20)) seen++;

            // Multi-target links: a player joins a party and leaves another, a party lists its members.
            var party = players[next * 7 % players.Length];
            player.Link(new MemberOf(party));
            // The party the player 128 frames ahead joined 127 frames ago: every link leaves, so the links stay bounded (a
            // party 7 players off left them growing by one a frame, its buffers and lists doubling now and then: the
            // MBs a warm-up of another length measured; 239,331 links after 100,000 frames).
            players[(next + 128) % players.Length].Unlink<MemberOf>(players[(next + 129) * 7 % players.Length]);
            foreach (var _ in parties.Find(party)) seen++;

            // A party disbands while linked and a new one takes its id: both incarnations have links for a while.
            var guild = world.CreateEntity(new Health(3));
            var founder = players[next % players.Length];
            founder.Link(new MemberOf(guild));
            var disbanded = guild.Id;
            guild.Destroy();
            var successor = world.CreateEntity(new Health(3));            // the recycled id
            var joiner = players[(next + 1) % players.Length];
            joiner.Link(new MemberOf(successor));
            founder.Unlink<MemberOf>(disbanded);
            joiner.Unlink<MemberOf>(successor);
            successor.Destroy();

            // Groups: an entity changes zone (a row move between group tables), a zone's rows are walked.
            var walker = walkers[next % walkers.Length];
            walker.Set(new Zone((walker.Read<Zone>().Id + 1) % 4));
            foreach (var item in world.Query<Health>(QueryFilter.Create().InGroup<Zone>(next % 4))) seen += item.Component1.Value;

            // Bulk changes: a zone is stunned, the stun lifted, a status disabled and given back.
            world.SetAll(new Stun(2), QueryFilter.Create().InGroup<Zone>(next % 4));
            world.RemoveAll<Stun>();
            world.DisableAll<Health>(QueryFilter.Create().InGroup<Zone>(next % 4));
            world.EnableAll<Health>();

            // A tree with a retiring leaf: destroy cascades, the cleanup component is released.
            var root = world.CreateEntity(new Health(1));
            var child = world.CreateEntity(new ChildOf(root));
            var leaf = world.CreateEntity(new ChildOf(child), new Lease(1));
            foreach (var _ in world.Descendants(root.Id)) seen++;              // the subtree a save would collect
            root.Destroy();
            leaf.Remove<Lease>();
        }

        // Keys sorted, buffers, links, stacks and tables grown.
        Assert.That((Allocations.Steady(Frame, 3000, 500), world.EntityCount), Is.EqualTo((0L, players.Length + walkers.Length)));
        int links = 0;
        foreach (var player in players) links += player.Has<DynamicBuffer<MemberOf>>() ? player.Read<DynamicBuffer<MemberOf>>().Count : 0;
        Assert.That(links, Is.LessThanOrEqualTo(128), "a steady state: each player's link leaves 127 frames after it came");
    }

    [Test]
    public void PerClientChangedAnyFiltersDoNotAllocate()
    {
        using var world = new World();
        world.AddSystem<ChangedTests.ArmorOrShieldWatch>();
        world.AddSystem<ChangedTests.ArmorOrShieldWatchBatch>();
        world.AddSystem<RemovedTests.ArmorOrShieldLoss>();
        var entities = new Entity[5_000];
        world.CreateEntities(entities, new Armor(1), new Shield(1), new ChangedTests.Ward(1), new Seen());
        var dirty = QueryFilter.Create().ChangedAny<Armor, Shield, ChangedTests.Ward>(0).Without<Dead>();
        var lost = QueryFilter.Create().RemovedAny<Armor, Shield>(0);
        var acked = new ulong[8]; // one acknowledged tick per client
        int next = 0;

        void Frame()
        {
            int k = next++;
            entities[k * 7 % entities.Length].Get<Armor>().Value++;
            ref var shield = ref entities[k * 13 % entities.Length].TryGetRef<Shield>(out bool has);
            if (has) shield.Value++;
            var e = entities[k * 17 % entities.Length];
            if (e.Has<Shield>()) e.Remove<Shield>();
            else e.Set(new Shield(1));
            world.Update();
            for (int c = 0; c < acked.Length; c++)
            {
                if ((k + c) % 3 != 0) continue; // clients acknowledge at different ticks
                foreach (var item in world.Query<Seen>(dirty.Since(acked[c]))) item.Component1.Count++;
                _ = world.Count<Seen>(lost.Since(acked[c]));
                _ = world.Count<Seen>(QueryFilter.Create().ChangedAny<Armor, Shield>(acked[c])); // built at the call: interned
                acked[c] = world.ChangeTick;
            }
        }

        Assert.That(Allocations.Steady(Frame, 50, 300), Is.Zero); // query caches
    }

    /// <summary>A region of a map, one per key, with a list of cells: what a server unloads and loads back.</summary>
    public record struct Region(int Key) : IComponent, IUniqueIndexed<int>
    {
        readonly int IIndexed<int>.Key => Key;
    }

    public record struct Cell(byte Value); // the pool of this element type serves only the test below

    [Test]
    public void UnloadingAndLoadingBackEntitiesDoesNotAllocateOnceWarm()
    {
        DynamicBuffer<Cell>.MaxPooledLength = 1024;
        using var world = new World();
        var others = new Entity[3000];
        for (int i = 0; i < others.Length; i++) others[i] = world.CreateEntity(new Health(i));
        var output = new NinoArrayBufferWriter(64 * 1024);
        var loaded = new Entity[1];
        var ids = new EntityId[1];

        // A region is saved and destroyed (every other one without its Position), another entity of the world goes and comes back (so the next region takes
        // another id, as in a world where other entities come and go), and the region is loaded back.
        void Cycle(int round)
        {
            var region = world.CreateEntity(new Region(round % 16), new Position(round, 0));
            region.GetOrAdd<DynamicBuffer<Cell>>().SetCount(1024).Fill(new Cell((byte)round));
            if (round % 2 == 0) region.Remove<Position>(); // a row without a component of its table: presence bits saved
            ids[0] = region.Id;
            world.SaveEntities(output, ids);
            region.Destroy();
            int other = round * 37 % others.Length;
            others[other].Destroy();
            others[other] = world.CreateEntity(new Health(other));
            world.LoadEntities(output.WrittenSpan, loaded);
            loaded[0].Destroy();
            output.ResetWrittenCount();
        }

        int next = 0;
        void Step() => Cycle(next++);
        Assert.That(Allocations.Steady(Step, 2000, 500), Is.Zero);
    }

    [Test]
    public void LoadingAGrowingWorldGrowsItsArraysAFewTimes()
    {
        // Each round the source world gains an entity (and frees another id) and is loaded into the target: the load's
        // records of the ids grow with the world by doubling, not by one id per load.
        using var source = new World();
        using var target = new World();
        var output = new NinoArrayBufferWriter(256 * 1024);
        for (int i = 0; i < 4000; i++) source.CreateEntity(new Health(i));

        void Cycle(int round)
        {
            source.CreateEntity(new Health(round));
            source.CreateEntity(new Health(-round)).Destroy();
            source.Save(output);
            target.Load(output.WrittenSpan);
            output.ResetWrittenCount();
        }

        for (int round = 0; round < 100; round++) Cycle(round);
        long before = Allocations.Baseline();
        for (int round = 100; round < 2100; round++) Cycle(round);
        // 4,000 more ids: a growth or two of a few arrays of 8,000-16,000 ids (the worlds' own and the load's), where
        // growing by one id per load would copy them 2,000 times (hundreds of MB).
        Assert.That(GC.GetAllocatedBytesForCurrentThread() - before, Is.LessThan(2 << 20));
    }

    [Test]
    public void DestroyingAReservedWorldDoesNotAllocate()
    {
        // The ids of a reservation's entities, all destroyed one by one, go to the free list without growing it.
        // The first destroy of the process can allocate about 6 KB in the runtime (about 1 run in 40 of a fresh process,
        // racing the tiering thread; never with a warm-up): a destroy in another world runs the path first.
        using (var warm = new World())
        {
            warm.EnsureEntityCapacity(2);
            warm.CreateEntity(new Health(0)).Destroy();
            warm.CreateEntity(new Health(1)).Destroy();
        }

        using var world = new World();
        world.EnsureEntityCapacity(20_000);
        var entities = new Entity[20_000];
        for (int i = 0; i < entities.Length; i++) entities[i] = world.CreateEntity(new Health(i));
        long before = Allocations.Baseline();
        foreach (var entity in entities) entity.Destroy();
        Assert.That(GC.GetAllocatedBytesForCurrentThread() - before, Is.Zero);
    }

    [Test]
    public void DestroyingWithinTheInitialCapacityDoesNotAllocate()
    {
        // The free-id list is as long as the records from the start: destroying 1,000 entities of a default world
        // (1,024 records) grew it from 64 five times before (fix-core-lane1).
        using (var warm = new World()) warm.CreateEntity(new Health(0)).Destroy();

        using var world = new World();
        world.EnsureEntityCapacity(1_000);
        var entities = new Entity[1_000];
        for (int i = 0; i < entities.Length; i++) entities[i] = world.CreateEntity(new Health(i));
        long before = Allocations.Baseline();
        foreach (var entity in entities) entity.Destroy();
        Assert.That(GC.GetAllocatedBytesForCurrentThread() - before, Is.Zero);
    }

    [Test]
    public void DestroyingAfterARestoreDoesNotAllocate()
    {
        // A restore that has to grow the free-id list (TrimExcess shrank it to the ids held) sizes it to the records,
        // not to the free ids it brings back: it took exactly those 100 before, so the destroys grew it again.
        using (var warm = new World()) warm.CreateEntity(new Health(0)).Destroy();

        using var world = new World();
        var entities = new Entity[900];
        for (int i = 0; i < entities.Length; i++) entities[i] = world.CreateEntity(new Health(i));
        var snapshot = world.Capture();
        for (int i = 0; i < 100; i++) world.CreateEntity(new Health(i));
        world.TrimExcess();       // no free id held: the list shrinks to 64
        world.Restore(snapshot);  // the 100 created after the capture come back free
        long before = Allocations.Baseline();
        foreach (var entity in entities) entity.Destroy();
        Assert.That(GC.GetAllocatedBytesForCurrentThread() - before, Is.Zero);
    }

    public record struct Chaff(byte Value); // the pool of this element type serves only the test below

    [Test]
    public void ADisposedWorldsBufferListsServeTheNextWorld()
    {
        // A world per match: disposing one gives its rows' buffer lists back to the pool, as destroying the entities
        // would, so the next match's first writes take them (they were left to the collector before).
        DynamicBuffer<Chaff>.MaxPooledLength = 64;
        using (var warm = new World()) // the tables, the calls and the pool's own list, once
        {
            var e = warm.CreateEntity(new Position(0, 0), new DynamicBuffer<Chaff>());
            e.Get<DynamicBuffer<Chaff>>().SetCount(64);
        }

        const int count = 200;
        var first = new World();
        for (int i = 0; i < count; i++)
            first.CreateEntity(new Position(i, 0), new DynamicBuffer<Chaff>()).Get<DynamicBuffer<Chaff>>().SetCount(64);
        first.Dispose();

        using var next = new World();
        next.Reserve<Position, DynamicBuffer<Chaff>>(count);
        long before = Allocations.Baseline();
        for (int i = 0; i < count; i++)
            next.CreateEntity(new Position(i, 0), new DynamicBuffer<Chaff>()).Get<DynamicBuffer<Chaff>>().SetCount(64).Fill(new Chaff((byte)i));
        Assert.That(GC.GetAllocatedBytesForCurrentThread() - before, Is.Zero);
    }

    public record struct Seed(byte Value); // the pools of these element types serve only the test below
    public record struct Husk(int Value);

    [Test]
    public void ReservedBuffersOfAPrefabServeTheFirstWritesOfItsInstances()
    {
        // ReserveBuffers fills the pool of each buffer type the prefab holds with a list per instance: the instances'
        // first writes (a copy of the prefab's shared list, a first list) take them instead of allocating.
        DynamicBuffer<Seed>.MaxPooledLength = 64;
        DynamicBuffer<Husk>.MaxPooledLength = 16;
        using var world = new World();
        var prefab = new Prefab().Set(new Position(1, 2)).SetBuffer(new Seed(1), new Seed(2), new Seed(3)).SetBuffer<Husk>();
        // One instance lives its whole life first: the tables and the caches of the calls exist from then on.
        var first = world.Instantiate(prefab);
        first.Get<DynamicBuffer<Seed>>().Add(new Seed(0));
        first.Get<DynamicBuffer<Husk>>().SetCount(16); // its list goes back to the pool at full length: the pool's lists count
        first.Destroy();
        world.Reserve(prefab, 300);
        world.ReserveBuffers(prefab, 300);
        Assert.That(Allocations.Of(() => world.ReserveBuffers(prefab, 300)), Is.Zero, "the pools hold enough: nothing to add");
        var entities = new Entity[300];
        long before = Allocations.Baseline();
        for (int i = 0; i < entities.Length; i++) entities[i] = world.Instantiate(prefab);
        long a1 = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < entities.Length; i++) entities[i].Get<DynamicBuffer<Seed>>().Add(new Seed((byte)i));
        long a2 = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < entities.Length; i++) entities[i].Get<DynamicBuffer<Husk>>().SetCount(16).Fill(new Husk(i));
        long a3 = GC.GetAllocatedBytesForCurrentThread();
        Assert.That((a1 - before, a2 - a1, a3 - a2), Is.EqualTo((0L, 0L, 0L)));
        Assert.That(entities[7].Read<DynamicBuffer<Seed>>().AsReadOnlySpan().ToArray(), Is.EqualTo(new[] { new Seed(1), new Seed(2), new Seed(3), new Seed(7) }));
        Assert.That(world.Instantiate(prefab).Read<DynamicBuffer<Seed>>().Count, Is.EqualTo(3), "the prefab's list is its own");
        Assert.Throws<ArgumentOutOfRangeException>(() => world.ReserveBuffers(prefab, -1));
    }

    [Test]
    public void ReservingAPrefabCoversItsIndexedKeysAndItsRetiredTable()
    {
        // Each instance takes a key of its own in a value index and a unique index, and holds a cleanup component, so
        // its destruction moves it to the retired table: the reservation covers all of it, and the free ids.
        using var world = new World();
        world.Index<Rating, int>();
        var prefab = new Prefab().Set(new Rating(0)).Set(new Region(-1)).Set(new Lease(0));
        const int count = 2000;
        var spawned = new Entity[count];
        // One instance lives its whole life first: the tables and the caches of the calls exist from then on.
        var first = world.Instantiate(prefab, new Rating(-1), new Region(-2));
        first.Destroy();
        first.Remove<Lease>();
        world.Reserve(prefab, count);
        long start = Allocations.Baseline();
        for (int i = 0; i < count; i++) spawned[i] = world.Instantiate(prefab, new Rating(i), new Region(i));
        long created = GC.GetAllocatedBytesForCurrentThread();
        foreach (var entity in spawned) entity.Destroy();
        long retired = GC.GetAllocatedBytesForCurrentThread();
        foreach (var entity in spawned) entity.Remove<Lease>(); // released: freed
        long freed = GC.GetAllocatedBytesForCurrentThread();
        Assert.That((created - start, retired - created, freed - retired), Is.EqualTo((0L, 0L, 0L)));
        Assert.That(world.EntityCount, Is.Zero);
    }

    [TestCase(true, false, false, false)]
    [TestCase(false, true, false, false)]
    [TestCase(true, false, true, false)]
    [TestCase(true, false, false, true)]
    [TestCase(false, true, false, true)]
    [TestCase(true, true, true, true)]
    public void RestoringAndLoadingAWorldWithIndexesDoesNotAllocateOnceWarm(bool restore, bool load, bool unique, bool links)
    {
        // Value, unique and relation indexes are emptied by each restore and load and filled again from the copy: their
        // lists come back from the arrays of the last one. Links are buffers: a restore copies them into the lists the
        // rows hold, a capture into the snapshot's.
        using var world = new World();
        var ratings = world.Index<Rating, int>();
        var parties = world.Relations<MemberOf>();
        var party = world.CreateEntity(new Position(0, 0));
        for (int i = 0; i < 300; i++)
        {
            var e = world.CreateEntity(new Rating(i % 7));
            if (unique) e.Set(new Region(i));
            if (links) e.Link(new MemberOf(party.Id));
        }
        var snapshot = world.Capture();
        var output = new NinoArrayBufferWriter(64 * 1024);
        world.Save(output);
        var bytes = output.WrittenSpan.ToArray();

        void Cycle()
        {
            if (restore)
            {
                world.Restore(snapshot);
                world.Capture(snapshot);
            }

            if (load) world.Load(bytes);
        }

        Assert.That(Allocations.Steady(Cycle, 50, 200), Is.Zero);
        Assert.That(ratings.Find(3).Count, Is.EqualTo(43));
        if (links) Assert.That(parties.Find(party.Id).Count, Is.EqualTo(300));
    }

    [Test]
    public void ParallelForEachDoesNotAllocateAfterItsFirstCall()
    {
        using var world = new World(new WorldOptions { MaxDegreeOfParallelism = 4 });
        world.CreateEntities(new Entity[World.MaxChunkSize * 4], new ParallelTests.Counter(0), new ParallelTests.Seen(1));
        world.AddSystem<ParallelTests.ChunkedIncrement>();
        Assert.That(Allocations.Steady(world.Update, 10, 500), Is.Zero);
    }

    [Test]
    public void MeasuredSystemsDoNotAllocate()
    {
        // Timing, bytes and entity counts of every run, in parallel stages and parallel [ForEach] passes too.
        using var world = new World(new WorldOptions { MeasureSystems = true, ParallelSystems = true, MaxDegreeOfParallelism = 4 });
        world.CreateEntities(new Entity[World.MaxChunkSize * 4], new ParallelTests.Counter(0), new ParallelTests.Seen(1));
        world.CreateEntities(new Entity[100], new Position(0, 0), new Velocity(1, 1));
        world.AddSystem<ParallelTests.ChunkedIncrement>();
        var moves = world.AddSystem<SystemTests.Moves>();
        Assert.That(Allocations.Steady(world.Update, 10, 500), Is.Zero);
        Assert.That(moves.Stats.LastEntities, Is.EqualTo(100));
    }

    [Test]
    public void AMeasurementDoesNotPayTheCastCacheAnUnloadedAssemblyDropped()
    {
        // A collectible assembly with an entry in the cast cache, left for the measurements' collections to collect: the
        // runtime drops the cache then, and the next cast through it allocates the new table (98,352 B at 4,096 entries;
        // the cause of fix-view-alloc-under-load). Allocations' settling rebuilds it before the window opens.
        var unloaded = CollectibleAssembly();
        long allocated = 0;
        for (int i = 0; i < 5; i++) allocated += Allocations.Of(CastThroughTheCache);
        Assert.That((unloaded.IsAlive, allocated), Is.EqualTo((false, 0L)));
    }

    // Not readonly: the JIT folds a test between two known types, and the cast must reach the cache.
    private static Type _castTarget = typeof(INoStructuralChanges), _castSource = typeof(NoChanges);

    private struct NoChanges : INoStructuralChanges;

    private static void CastThroughTheCache() => _castTarget.IsAssignableFrom(_castSource);

    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
    private static WeakReference CollectibleAssembly()
    {
        var assembly = System.Reflection.Emit.AssemblyBuilder.DefineDynamicAssembly(
            new System.Reflection.AssemblyName("CastCacheProbe"), System.Reflection.Emit.AssemblyBuilderAccess.RunAndCollect);
        var type = assembly.DefineDynamicModule("Probe").DefineType("Probe", System.Reflection.TypeAttributes.Public).CreateType();
        _ = typeof(IDisposable).IsAssignableFrom(type); // its entry in the cast cache
        return new WeakReference(assembly);
    }

    private struct Churned : IComponent;

    // Toggles a tag on the entity it runs on: entity.Run with a structural change inside.
    private struct Heal : IForEachEntity<Health>
    {
        public void Execute(Entity entity, ref Health health)
        {
            health.Value++;
            if (entity.Has<Stun>()) entity.Remove<Stun>();
            else entity.Set(new Stun(1));
        }
    }
}
