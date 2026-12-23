using EasyEcs;

namespace VoxelServer;

// Not part of the lesson: the check that a tick in steady state allocates nothing. A world that grows to a new peak
// (more entities in one chunk than any chunk held before, a longer list of packets, a bigger chunk read back) still
// allocates the room for it, once, so a tick is in steady state when the world has been through it before. The check
// makes such ticks: it captures each zone's world (a snapshot) and copies its region files, runs Ticks ticks, a rehearsal that
// reaches every peak of those ticks, then puts the world and the files back and runs the same ticks again, counting
// the bytes the threads that run the world allocated: the zones' own, and the helper threads that run systems beside it and
// the chunks of parallel passes (the world measures its systems on whichever thread runs them). A restore keeps the
// lists, tables and indexes the rehearsal grew, and every pool keeps what it was given back, so the replay allocates
// nothing; a byte that does fails the run. The helper threads are a fixed set, and what one sets up for a method (a
// tile's texture) they all have, so it does not matter which of them runs what. There are two rehearsals: a capture
// leaves the world's buffers sharing their lists with the snapshot until written, and a restore gives the rows written
// since lists of their own, so the first run after the capture starts from other rows than every run after it. Not
// counted: the runtime's own threads (the JIT compiles a method that turned hot on a thread of its own, and may
// allocate doing so).
//
// The snapshot holds what the server never does: the buffers' lists as they were at the capture, kept while the rows
// written since hold copies, up to as many as the world held then, past the lists the server reserved. Past its
// reserve a pool is not exact: each thread keeps up to 64 lists of its own, and whether the thread that needs one finds
// it depends on how the threads spread them, which a rehearsal cannot settle (a replay of the water's step took 2 or 6
// new lists of a chunk's water in about one run in 70). So the check reserves the buffers again after its capture: the
// pools then hold the server's reserve besides every list in use, the snapshot's among them.
public static class Steady
{
    public const int Ticks = 5 * Rules.TicksPerSecond;

    // The rehearsals reach the peaks of one zone, not those of both at once: the lists that Emit<T> fills come from one pool
    // per process, and how many two zones hold at the same moment, and how long, is up to the threads. That warm-up ends
    // (each list grows to its longest, once); a tick that allocates by itself does so in every replay and fails them all.
    const int Rehearsals = 2, Replays = 10;

    public static void Check(Map map, in Capacity capacity)
    {
        var snapshots = new List<WorldSnapshot>();
        var files = new List<RegionFiles>();
        foreach (var world in map.Zones)
        {
            snapshots.Add(world.Capture());
            ref readonly var prefabs = ref world.Prefabs;
            world.ReserveBuffers(prefabs.Chunk, capacity.Chunks); // the lists free again, as many as the server reserved
            world.ReserveBuffers(prefabs.Player, capacity.Players);
            var copy = new RegionFiles(capacity.Chunks * 4);
            world.Regions.Files.CopyTo(copy);
            files.Add(copy);
        }
        long allocated = 0;
        int replays = map.Zones.Length == 1 ? 1 : Replays;
        for (int round = 0; round <= Rehearsals || allocated != 0 && round < Rehearsals + replays; round++)
        {
            for (int z = 0; z < files.Count; z++)
            {
                files[z].CopyTo(map.Files[z]);
                map.Zones[z].Restore(snapshots[z]);
            }
            long before = Bytes(map);
            for (int i = 0; i < Ticks; i++) map.Tick();
            allocated = Bytes(map) - before;
        }
        foreach (var copy in files) copy.Dispose();
        Console.Error.WriteLine($"steady state: {allocated} bytes allocated in {Ticks} ticks replayed");
        if (allocated == 0) return;
        Console.Error.WriteLine("error: a tick in steady state allocated");
        Environment.ExitCode = 1;
    }

    // What this thread (the west zone, the exchange) and the east zone's allocated so far, and the systems on every thread
    // that ran them or the chunks of their passes. A system run on a zone's thread counts twice: the difference of two sums
    // is 0 only when nothing allocated.
    static long Bytes(Map map)
    {
        long bytes = map.ThreadBytes;
        foreach (var world in map.Zones)
        foreach (var system in world.Systems) bytes += system.Stats.TotalAllocated;
        return bytes + GC.GetAllocatedBytesForCurrentThread();
    }
}
