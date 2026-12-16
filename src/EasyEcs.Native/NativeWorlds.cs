using System;
using System.Runtime.CompilerServices;
using System.Threading;

namespace EasyEcs.Native;

/// <summary>
/// The worlds a native host holds, by handle: <c>(version &lt;&lt; 32) | (index + 1)</c>, never 0. A destroyed world's
/// index is reused with the next version, so a stale handle finds nothing rather than another world (as an
/// <see cref="EntityId"/> does). Create and destroy take a lock (cold); <see cref="Get"/> reads without one, so hosts
/// driving different worlds from different threads never wait on each other: the entries array is copy-on-write
/// (published with <see cref="Volatile.Write{T}(ref T, T)"/>) and each slot holds an immutable entry, written whole.
/// </summary>
internal static class NativeWorlds
{
    private sealed class Entry(World world, uint version)
    {
        public readonly World World = world;
        public readonly uint Version = version;
    }

    private static readonly Lock Gate = new();
    private static Entry[] _entries = new Entry[4];
    private static uint[] _versions = new uint[4]; // under Gate: the version of the slot's last world (0: never used)
    private static int[] _free = new int[4]; // under Gate: indexes of destroyed worlds, reused first
    private static int _freeCount, _used;

    /// <summary>Hands out a handle for <paramref name="world"/>. Cold: takes the lock, grows the table by doubling.</summary>
    public static ulong Add(World world)
    {
        lock (Gate)
        {
            int index;
            if (_freeCount > 0) index = _free[--_freeCount];
            else
            {
                index = _used++;
                if (index == _entries.Length)
                {
                    var grown = new Entry[index * 2];
                    Array.Copy(_entries, grown, index);
                    Array.Resize(ref _versions, index * 2);
                    Volatile.Write(ref _entries, grown);
                }
            }

            uint version = _versions[index] + 1;
            if (version == 0) version = 1; // past 2^32 destroys of one slot: 0 stays "never"
            _versions[index] = version;
            Volatile.Write(ref _entries[index], new Entry(world, version));
            return ((ulong)version << 32) | (uint)(index + 1);
        }
    }

    /// <summary>The world of <paramref name="handle"/>, or null when it is 0, destroyed or never handed out. O(1), lock-free.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static World Get(ulong handle)
    {
        var entries = Volatile.Read(ref _entries);
        uint index = (uint)handle - 1; // handle 0 wraps to uint.MaxValue: out of range
        return index < (uint)entries.Length && entries[index] is { } entry && entry.Version == (uint)(handle >> 32)
            ? entry.World
            : null;
    }

    /// <summary>Takes <paramref name="handle"/>'s world out of the table (its handle stale from here on): null when it
    /// holds none. Cold: takes the lock.</summary>
    public static World Remove(ulong handle)
    {
        lock (Gate)
        {
            var world = Get(handle);
            if (world == null) return null;
            int index = (int)((uint)handle - 1);
            Volatile.Write(ref _entries[index], null);
            if (_freeCount == _free.Length) Array.Resize(ref _free, _free.Length * 2);
            _free[_freeCount++] = index;
            return world;
        }
    }
}
