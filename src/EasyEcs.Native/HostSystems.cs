using System;
using System.Runtime.InteropServices;
using System.Threading;

namespace EasyEcs.Native;

/// <summary>
/// The systems hosts add from C (<c>easyecs_{query}_add_system</c>): each a system of the world's schedule made at run
/// time (no type; <c>SystemCode.Entry.Runtime</c>), whose update hands the host's callback every run of its query at once
/// (one call per update, not per run: a call from Node or Go costs more than a run's rows of a few components). The
/// callback runs on the updating thread, alone in its stage (its access runs alone: hosts such as Node take no call
/// from another thread), with the world's structure frozen: a structural call it makes into the library fails with a
/// status. A negative return fails the system as an exception would (<see cref="HostSystemException"/>: the world's
/// <c>SystemErrorPolicy</c> applies, and <c>easyecs_world_update</c> returns <see cref="NativeAbi.Failed"/> with its
/// message). Each system's state is a <see cref="Host"/>, by the number of its entry; numbers of removed systems are reused.
/// Add and remove take a lock (cold); an update's read is lock-free (copy-on-write array, each slot written whole), as
/// worlds of different threads update at once.
/// </summary>
internal static unsafe class HostSystems
{
    /// <summary>One host system: its callback, its query's columns and the runs it hands out.</summary>
    internal sealed class Host
    {
        public required string Name;
        public required nint Callback; // int32_t (*)(void* user, const {query}_run* runs, int32_t count)
        public required nint User;
        public required ushort[] Bits;
        public required int[] Sizes;
        public required int[] Ticks; // the change-tick column of each written tracked column, else -1
        public required int Kept; // the query's kept match (NativeQuery<TQuery>.Kept)
        public required nint[] Runs; // pinned, never empty (a host reads its pointer even for no run): the runs of the last update, grown, never shrunk
    }

    private static readonly Lock Gate = new();
    private static Host[] _hosts = new Host[8];
    private static int[] _free = new int[8]; // under Gate
    private static int _freeCount, _used;

    /// <summary>The set whose switch runs host systems: number n is <see cref="_hosts"/>[n].</summary>
    internal struct Set : ISystemSet
    {
        public static void Declare(ref SystemDeclarations systems) { }

        public static void Update(World world, int system, SystemHandle handle) => Run(world, Volatile.Read(ref _hosts)[system]);

        public static void Create(World world, int system, SystemHandle handle) { }

        public static void Destroy(World world, int system, SystemHandle handle) => Remove(system);
    }

    /// <summary>Takes a number for <paramref name="host"/>. Cold: the lock.</summary>
    public static int Add(Host host)
    {
        lock (Gate)
        {
            int id = _freeCount > 0 ? _free[--_freeCount] : _used++;
            var hosts = _hosts;
            if (id == hosts.Length)
            {
                Array.Resize(ref hosts, id * 2);
                Volatile.Write(ref _hosts, hosts);
            }

            Volatile.Write(ref hosts[id], host);
            return id;
        }
    }

    /// <summary>Gives number <paramref name="id"/> back (its system was removed, or its world disposed). Cold: the lock.</summary>
    public static void Remove(int id)
    {
        lock (Gate)
        {
            Volatile.Write(ref _hosts[id], null);
            if (_freeCount == _free.Length) Array.Resize(ref _free, _freeCount * 2);
            _free[_freeCount++] = id;
        }
    }

    /// <summary>
    /// One update of <paramref name="host"/>: its query's runs written into its buffer (the written tracked columns
    /// stamped), then its callback over all of them under the frozen structure. Allocation-free once the buffer holds
    /// the runs (it grows to the most an update had).
    /// </summary>
    private static void Run(World world, Host host)
    {
        var match = world.KeptMatch(host.Kept, host.Bits, default);
        int stride = 2 + host.Bits.Length, count;
        while (true)
        {
            fixed (nint* runs = host.Runs)
            {
                var cursor = new NativeExports.RunCursor(runs, host.Runs.Length / stride, host.Bits, host.Ticks, host.Sizes, world.ChangeTick);
                World.VisitRuns(match, ref cursor);
                count = cursor.Count;
            }

            if (count * stride <= host.Runs.Length) break;
            host.Runs = GC.AllocateArray<nint>(count * stride * 2, pinned: true); // cold: more runs than ever; walked again
        }

        int failures = LastError.Failures, status;
        bool froze = world.Gate.FreezeAlone();
        try
        {
            fixed (nint* runs = host.Runs)
                status = ((delegate* unmanaged<nint, nint, int, int>)host.Callback)(host.User, (nint)runs, count);
        }
        finally
        {
            if (froze) world.Gate.ThawAlone();
        }

        if (status < 0) throw new HostSystemException(host.Name, status, LastError.Failures != failures ? LastError.Message : null);
    }
}

/// <summary>A host system's callback returned a negative status: the system failed (its message names it, and the
/// failure of a call it made into the library, if any).</summary>
internal sealed class HostSystemException(string name, int status, string inner)
    : Exception($"the host system '{name}' returned {status}{(inner == null ? "" : $" after a call failed ({inner})")}");
