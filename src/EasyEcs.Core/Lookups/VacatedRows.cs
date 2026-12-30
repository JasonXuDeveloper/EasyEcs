using System;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Threading;

namespace EasyEcs;

/// <summary>
/// Which entities left their rows between two counts of <see cref="World.Vacated"/>, as a set the lists of a world
/// (<see cref="EntityList"/>) test their own ids against: a bit an entity, from the world's log of them
/// (<see cref="World.VacatedLog"/>). The set is small enough for the L1 or L2 cache, where asking the tables whether each kept row still
/// holds its entity is a read of its own per entity, anywhere in the world. Every list of the world shares it: many short lists
/// checked after the same changes build it once.
/// </summary>
/// <remarks>
/// It may name an entity that did not move (an id shares its bit with another's, or the set reaches further back than asked): that
/// one is looked up for nothing. It never misses one that did.
/// <para>
/// Threads: the systems of a parallel stage may ask at once. Nothing is vacated there, so they ask up to the same count: one
/// builds the set, the others check their rows themselves until it is there, and nobody clears a set that reaches that count.
/// </para>
/// </remarks>
internal sealed class VacatedRows
{
    /// <summary>The fewest ids of a set (4 KiB): clearing it is 64 cache lines.</summary>
    private const int LeastIds = 1 << 15;

    /// <summary>Ids of a set per entity in it, where the world has more: one in as many of the others is looked up for nothing.</summary>
    private const int IdsPerEntity = 256;

    /// <summary>The places of a new log (4 KiB).</summary>
    private const int LeastLog = 512;

    private readonly World _world;
    private ulong[] _bits = [];
    private int _mask;      // of an id: its bit
    private long _from, _to; // the entities of the counts (_from, _to] are in the set; written after its bits, _to last
    private int _building;  // 1 while a thread builds the set
    private long _asked;    // the entities checked without a set that reaches _askedTo
    private long _askedTo;

    public VacatedRows(World world) => _world = world;

    /// <summary>
    /// The set of the entities that left their rows in the counts (<paramref name="from"/>, <paramref name="to"/>], and more; entity
    /// <c>i</c>'s bit is <c>i &amp; mask</c>. Null when the log does not say, or while the set would cost more than it saves:
    /// <paramref name="checks"/> is how many entities the walk has left to check, <paramref name="to"/> the world's count now.
    /// </summary>
    public ulong[] Between(long from, long to, int checks, out int mask)
    {
        if (Volatile.Read(ref _to) == to && Volatile.Read(ref _from) <= from)
        {
            mask = _mask;
            return _bits;
        }

        return Build(from, to, checks, out mask);
    }

    private ulong[] Build(long from, long to, int checks, out int mask)
    {
        mask = 0;
        if (Volatile.Read(ref _world.VacatedLog) == null) // before Unlogged, which is written first
        {
            // From the first walk that finds rows vacated since the one before it: each entry costs the removal that writes it, which a
            // world whose lists are walked once, or only filled, would pay for nothing.
            if (from != 0) StartLog(to);
            return null;
        }

        if (from < _world.Unlogged) return null;
        // An entity in the set costs about what an entity checked without it does. A list with more left to check than that builds it
        // at once; short ones once they checked as many between them, so nobody pays for a set more than twice what it did without.
        // Counted without a lock: a count another thread's write drops only delays the set.
        if (_askedTo != to) (_askedTo, _asked) = (to, 0);
        long added = 2 * (_to == to ? _from - from : _from <= from && from < _to ? to - _to : to - from); // two a count at most
        if (added > _asked + checks)
        {
            _asked += Math.Min(checks, EntityList.Block);
            return null;
        }

        if (Interlocked.CompareExchange(ref _building, 1, 0) != 0) return null;
        try
        {
            return Extend(from, to) ? _bits : null;
        }
        finally
        {
            mask = _mask;
            Volatile.Write(ref _building, 0);
        }
    }

    /// <summary>The world logs what is vacated after the count <paramref name="now"/>. Threads of a parallel stage may ask at once: one starts it.</summary>
    [MethodImpl(MethodImplOptions.NoInlining)]
    private void StartLog(long now)
    {
        if (Interlocked.CompareExchange(ref _building, 1, 0) != 0) return;
        if (_world.VacatedLog == null)
        {
            _world.Unlogged = now;
            Volatile.Write(ref _world.VacatedLog, new long[LeastLog]);
        }

        Volatile.Write(ref _building, 0);
    }

    /// <summary>Make the set reach from <paramref name="from"/> or before to <paramref name="to"/>; false when it cannot. By one thread at a time.</summary>
    private bool Extend(long from, long to)
    {
        long entities = 2 * (to - Math.Min(from, _from)); // two a count at most
        int every = (int)BitOperations.RoundUpToPowerOf2((uint)Math.Max(_world.Hot.MetaLength, LeastIds)); // a bit an id
        bool roomy = _mask == every - 1 || entities * (IdsPerEntity / 16) <= _mask; // still few of the others share a bit
        if (_to == to)
        {
            // Other threads may be reading it: bits are only added.
            if (_from <= from) return true;
            if (!roomy || !Logged(from, to)) return false;
            Add(from, _from);
            Volatile.Write(ref _from, from);
            return true;
        }

        if (from < _to && _from <= from && roomy)
        {
            if (!Logged(_to, to)) return false;
            Add(_to, to);
        }
        else
        {
            if (!Logged(from, to)) return false;
            long few = 2 * (to - from) * IdsPerEntity;
            int ids = few >= every ? every : (int)Math.Max(BitOperations.RoundUpToPowerOf2((uint)few), LeastIds);
            if (_bits.Length < ids >> 6) _bits = new ulong[ids >> 6];
            else Array.Clear(_bits, 0, ids >> 6);
            _mask = ids - 1;
            Add(from, to);
            _from = from;
        }

        Volatile.Write(ref _to, to);
        return true;
    }

    /// <summary>
    /// Whether the log holds the entities of the counts (<paramref name="from"/>, <paramref name="to"/>]. One too short grows, for the
    /// next time as many leave their rows, up to a place for every other entity id of the world: 4 bytes an id.
    /// </summary>
    private bool Logged(long from, long to)
    {
        var log = _world.VacatedLog;
        if (from < _world.Unlogged) return false;
        if (to - from <= log.Length) return true;
        uint length = BitOperations.RoundUpToPowerOf2((uint)Math.Min(to - from, int.MaxValue / 2));
        if (length > BitOperations.RoundUpToPowerOf2((uint)Math.Max(_world.Hot.MetaLength / 2, LeastLog))) return false;
        var grown = new long[length];
        long kept = Math.Max(_world.Unlogged, to - log.Length);
        for (long count = kept + 1; count <= to; count++) grown[(int)count & (grown.Length - 1)] = log[(int)count & (log.Length - 1)];
        _world.Unlogged = kept;
        _world.VacatedLog = grown;
        return false;
    }

    /// <summary>Put the entities of the counts (<paramref name="from"/>, <paramref name="to"/>] into the set.</summary>
    private void Add(long from, long to)
    {
        var (log, bits, mask) = (_world.VacatedLog, _bits, _mask);
        for (long count = from + 1; count <= to; count++)
        {
            long two = log[(int)count & (log.Length - 1)];
            int id = (int)two & mask, other = (int)(two >> 32) & mask;
            bits[id >> 6] |= 1UL << id;
            bits[other >> 6] |= 1UL << other;
        }
    }
}
