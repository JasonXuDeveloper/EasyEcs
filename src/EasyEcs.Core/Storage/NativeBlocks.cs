using System;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace EasyEcs;

/// <summary>
/// The native allocator of a world's unmanaged memory (its entity records, its tables' unmanaged columns and entity rows,
/// its free ids, its snapshots' copies of them; <see cref="NativeColumns"/>): mimalloc (MIT), built from one pinned release by
/// <c>tools/native/mimalloc.sh</c> and carried by the package as <c>runtimes/&lt;rid&gt;/native</c>. Its blocks are
/// 64-byte aligned without padding, stay mapped for a second when freed (<see cref="PurgeDelayMs"/>) and go to the next
/// block a world allocates (another world's included), and count toward no garbage collector budget: the pinned arrays they replace are large-object
/// allocations, and a world filling up started gen2 collections with them (D28).
/// <para>
/// Loaded once, at the first block a process allocates; where it cannot be (a runtime the package carries no
/// library for, a sandbox refusing it, the <c>EasyEcs.NativeColumns</c> switch set to false), every column stays on
/// the pinned heap (<see cref="ColumnBlock"/>), for the whole process. So it does on a Mac with Apple silicon, unless
/// the switch is set to true: there a world grows faster on mimalloc and ticks and copies slower (D170).
/// </para>
/// </summary>
internal static unsafe partial class NativeBlocks
{
    /// <summary>The <c>AppContext</c> switch that turns the native memory off, or on where it is not the default (D170).</summary>
    internal const string Switch = "EasyEcs.NativeColumns";

    /// <summary>Row 0 of every column starts on a cache line (<see cref="Archetype.Aligned"/>).</summary>
    private const nuint Alignment = Archetype.CacheLine;

    // Plain P/Invokes (blittable, nothing marshalled): resolved by the runtime from the package's runtimes/<rid>/native
    // (or the library beside a Native AOT executable), and linkable statically where a build asks (DirectPInvoke).
    [LibraryImport("mimalloc", EntryPoint = "mi_malloc_aligned")]
    private static partial void* MiMallocAligned(nuint size, nuint alignment);

    [LibraryImport("mimalloc", EntryPoint = "mi_free")]
    private static partial void MiFree(void* block);

    [LibraryImport("mimalloc", EntryPoint = "mi_option_set")]
    private static partial void MiOptionSet(int option, CLong value);

    /// <summary>mimalloc's <c>mi_option_purge_delay</c> (its <c>mi_option_t</c> index in v2.1.7).</summary>
    private const int PurgeDelay = 15;

    /// <summary>
    /// How long a freed block's pages stay mapped before mimalloc gives them back to the OS, in milliseconds (an arena's
    /// ten times as long). mimalloc's default, 10, gave back a disposed world's or a trimmed table's memory before
    /// the next one took it, which then faulted every page in again: creating a world of a million entities and
    /// disposing it took 2,817 minor faults and 4.7 ms of system time a round against the pinned heap's 954 and 1.9
    /// (PageFaultBenchmark.Create 1.07-1.16x, WorldCreate 1M 1.16x, FullCopyBenchmark.Grow 4M 1.30-1.47x). At one
    /// second they took 0.58-0.79x the pinned heap's time; never giving pages back was not much faster (0.56-0.89x)
    /// and would keep a trimmed world's memory for good; MADV_FREE instead of decommitting, 0.68-0.87x.
    /// </summary>
    private const nint PurgeDelayMs = 1000;

    /// <summary>Whether mimalloc loaded: its entry points resolved and the switch on.</summary>
    internal static readonly bool Loaded;

    /// <summary>
    /// Whether new blocks are native: <see cref="Loaded"/>, but for Apple silicon without the switch; a test may turn it on or off. A world may hold both kinds
    /// (each block knows its own), so flipping it between worlds or tables is safe. Read once per block allocated,
    /// never per row.
    /// </summary>
    internal static bool Enabled;

    static NativeBlocks()
    {
        bool chosen = AppContext.TryGetSwitch(Switch, out bool on);
        if (chosen && !on) return;
        try
        {
            MiFree(null); // a no-op that resolves the library and its entry point, or throws
            // mimalloc reads MIMALLOC_PURGE_DELAY when it loads: a process that sets it keeps its own.
            if (Environment.GetEnvironmentVariable("MIMALLOC_PURGE_DELAY") == null) MiOptionSet(PurgeDelay, new CLong(PurgeDelayMs));
            Loaded = true;
            Enabled = chosen || !(OperatingSystem.IsMacOS() && RuntimeInformation.ProcessArchitecture == Architecture.Arm64);
        }
        catch (Exception e) when (e is DllNotFoundException or EntryPointNotFoundException or BadImageFormatException)
        {
            // No library for this runtime, a loader refusing it (sandbox, another architecture): the pinned heap.
        }
    }

    /// <summary>
    /// <paramref name="bytes"/> uninitialized, 64-byte aligned. Throws <see cref="OutOfMemoryException"/> when the
    /// allocator has none. Only while <see cref="Loaded"/>.
    /// </summary>
    public static byte* Allocate(nint bytes)
    {
        var block = (byte*)MiMallocAligned((nuint)Math.Max(bytes, 1), Alignment);
        if (block == null) ThrowOutOfMemory(bytes);
        return block;
    }

    /// <summary>Give <paramref name="block"/> (from <see cref="Allocate"/>) back. Any thread.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static void Free(byte* block) => MiFree(block);

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static void ThrowOutOfMemory(nint bytes) =>
        throw new OutOfMemoryException($"mimalloc could not allocate a column of {bytes} bytes.");
}
