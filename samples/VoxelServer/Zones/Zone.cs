using EasyEcs;

namespace VoxelServer;

// The map as two worlds side by side, cut between two columns of chunks (Rules.BorderX), each ticked by a thread of its
// own. Three rules keep the systems as they would be written for one world:
//
// 1. One owner. A chunk belongs to the zone its column is in, a body to the zone its chunk belongs to, and only the owner
//    changes it. A body that walked over the border moves to the other zone between two ticks (Border.cs).
// 2. A ghost has what the neighbor reads and lacks what would make it act. A system names the components it writes, so a
//    ghost without them is not visited: the water flows into a ghost chunk's halo and never steps the ghost.
// 3. Each zone sends what happens in its own chunks, to every client that sees them. A client near the border has a ghost
//    of its player beyond, whose ViewCenter is its view of that side.

// The columns of chunks a world owns: From to To, To not included. The map as one world owns them all.
public record struct Zone(int From, int To) : ISingletonComponent
{
    public static readonly Zone All = new(int.MinValue, int.MaxValue);
    public static readonly Zone West = new(int.MinValue, Rules.BorderX), East = new(Rules.BorderX, int.MaxValue);

    public readonly bool Owns(ChunkPos chunk) => chunk.X >= From && chunk.X < To;

    // Whether the zone reaches within `chunks` columns of the chunk (none: it owns it).
    public readonly bool Within(ChunkPos chunk, int chunks) => chunk.X + (long)chunks >= From && chunk.X - (long)chunks < To;
}

// A copy of what stands beyond the border: a chunk of the column beside it (its blocks, its water, its scent), or a
// player close enough to see over it or be seen (where it stands). Seen, not touched: its owner alone changes it, and the
// exchange copies here what changed. A ghost chunk has no Viewers, Seed or FluidAhead, a ghost player no Velocity or
// Health, so no system loads, steps, moves, hurts or sends one.
public struct Ghost : IComponent;

// What a zone knows of the other besides its ghosts: whether a zombie hunts there (HuntSystem).
public record struct Beyond(bool Hunted) : ISingletonComponent;

// The change tick of a world when the exchange last read it: the next one copies what was written since. In the world, so
// a snapshot restores it with the rest; not in a save, as change ticks do not outlive the process.
[NotSaved]
public record struct Exchanged(ulong Tick) : ISingletonComponent;
