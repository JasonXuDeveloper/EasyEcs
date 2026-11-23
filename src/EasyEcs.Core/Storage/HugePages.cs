using System;
using System.IO;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace EasyEcs;

/// <summary>
/// The large pinned arrays of the tables on 2 MiB pages (Linux transparent huge pages): the unmanaged columns and the
/// entity records whose size a reservation, the initial capacity or a copy of a table decided (not the steps of a
/// doubling, which a table grown row by row discards one after another). A random lookup across them (a
/// <see cref="Lookup{T}"/> chase, <c>world.TryGetEntity</c>) misses the TLB on nearly every read once they outgrow its
/// reach with 4 KiB pages (a second-level TLB of 1,536 to 2,048 entries reaches 6-8 MiB of them, 3-4 GiB of 2 MiB
/// ones): the page walks saved make such chases 1.1-1.4x faster at 1M entities and 1.3-1.7x at 16M
/// (LookupChaseHugePagesBenchmark).
/// <para>
/// How an array gets there: it is allocated uninitialized and its 2 MiB-aligned interior advised
/// <c>MADV_HUGEPAGE</c> before anything touches it. Each 2 MiB the process never touched is dropped
/// (<c>MADV_DONTNEED</c>: it reads as zero, and its first touch faults one zeroed huge page); each 2 MiB the GC hands
/// out again (resident, used by an array freed before) is zeroed in place, keeping the pages it has (huge ones stay
/// huge, small ones stay small until khugepaged collapses the advised range), since dropping and faulting it again
/// costs the kernel what the GC's own zeroing does not (dropping every 2 MiB made a world grown to 16M entities
/// 1.2-1.5x slower); the head and tail around the interior are zeroed here. Not advised after the GC zeroed the array:
/// pages it touched stay small, and a 16M-entity world was made 1.2-1.3x slower. Not collapsed (<c>MADV_COLLAPSE</c>): each synchronous collapse
/// costs 13-19 ms of kernel time and the chases gain the same without it.
/// </para>
/// <para>
/// The arrays a user's reservation sized (<c>Reserve</c>, <c>EnsureEntityCapacity</c>, the initial capacity: their
/// columns, entity rows, records and free-id list) are then faulted in, in one call per run of 2 MiB windows not yet
/// resident (<see cref="Populate{T}(T[])"/>: <c>MADV_POPULATE_WRITE</c>, Linux 5.14+, with 4 KiB pages too): a
/// reservation is there to pay before the tick that fills it, and with first-touch faults that tick paid them
/// (PageFaultBenchmark.Wave). Arrays written whole by the call that allocates them (a load, a restore, a snapshot, the
/// rows of <c>CreateEntities</c>) are not: each first touch faults a page right before the copy writes it, still in
/// the cache, where populating them all first zeroes the whole array ahead of the copy.
/// </para>
/// The unmanaged columns' native blocks (<see cref="ColumnBlock"/>) take the same treatment through <see cref="Prepare"/>,
/// <see cref="Clear"/> and <see cref="Populate(byte*, nint)"/>; a block a resize replaced is freed late, once no pass
/// runs (<see cref="NativeColumns"/>). Nothing elsewhere: other systems, THP set to <c>never</c>, a libc without
/// <c>madvise</c> or <c>mincore</c> (the first failure turns it off).
/// </summary>
internal static unsafe partial class HugePages
{
    /// <summary>
    /// Whether arrays are advised: Linux with transparent huge pages not set to <c>never</c>. Settable by tests and the
    /// benchmark's off / on comparison; nothing else writes it but a failed call.
    /// </summary>
    internal static bool Enabled = OperatingSystem.IsLinux() && ThpAvailable();

    /// <summary>A huge page: 2 MiB on x86-64 and on arm64 with 4 KiB base pages.</summary>
    internal const nint Page = 2 << 20;

    private const int BasePage = 4096;
    private const int MadvDontNeed = 4;
    private const int MadvHugePage = 14;
    private const int MadvPopulateWrite = 23;

    /// <summary>
    /// Whether the arrays a user's reservation sized are faulted in (<see cref="Populate{T}(T[])"/>): Linux, until a call
    /// fails. Settable by tests and the benchmark's off / on comparison.
    /// </summary>
    internal static bool Prefault = OperatingSystem.IsLinux();

    /// <summary>
    /// A zeroed array of <paramref name="length"/> elements on the pinned object heap, its whole 2 MiB pages on huge
    /// pages where they are on (an ordinary pinned array otherwise, or under two huge pages). O(length) for the zeroing,
    /// as <c>GC.AllocateArray</c>; a <c>mincore</c> call per 2 MiB.
    /// </summary>
    internal static T[] AllocatePinned<T>(int length) where T : struct
    {
        nint bytes = (nint)length * Unsafe.SizeOf<T>();
        if (bytes < 2 * Page) return GC.AllocateArray<T>(length, pinned: true);
        // An element with references (EntityMeta's table) comes zeroed by the GC whatever is asked: advised as it is; so
        // does every array where huge pages are off.
        bool zeroed = !Enabled || RuntimeHelpers.IsReferenceOrContainsReferences<T>();
        var array = zeroed ? GC.AllocateArray<T>(length, pinned: true) : GC.AllocateUninitializedArray<T>(length, pinned: true);
        byte* start = (byte*)Unsafe.AsPointer(ref MemoryMarshal.GetArrayDataReference(array));
        if (zeroed) Advise(start, bytes);
        else Prepare(start, bytes);
        return array;
    }

    /// <summary>
    /// The 2 MiB-aligned interior of the <paramref name="bytes"/> at <paramref name="start"/> (memory nothing touched
    /// since it was allocated) advised onto huge pages, where they are on; whether it was. Under two huge pages nothing.
    /// </summary>
    private static bool Advise(byte* start, nint bytes)
    {
        if (!Enabled || bytes < 2 * Page) return false;
        byte* first = (byte*)(((nuint)start + (nuint)Page - 1) & ~((nuint)Page - 1));
        byte* end = (byte*)(((nuint)start + (nuint)bytes) & ~((nuint)Page - 1));
        return Advise(first, (nuint)(end - first));
    }

    /// <summary>
    /// Zero the <paramref name="bytes"/> at <paramref name="start"/>, allocated uninitialized and untouched since (a large
    /// pinned array, or a native block a reservation, the initial capacity or a copy sized: <see cref="ColumnBlock"/>),
    /// their whole 2 MiB pages advised onto huge pages first: each 2 MiB the process never touched dropped, each resident
    /// one zeroed in place, the head and tail around them zeroed plainly (see the class). Where huge pages are off, or
    /// under two of them, a plain clear.
    /// </summary>
    internal static void Prepare(byte* start, nint bytes)
    {
        if (!Advise(start, bytes))
        {
            ClearPlain(start, bytes);
            return;
        }

        byte* first = (byte*)(((nuint)start + (nuint)Page - 1) & ~((nuint)Page - 1));
        byte* end = (byte*)(((nuint)start + (nuint)bytes) & ~((nuint)Page - 1));
        ClearPlain(start, (nint)(first - start));
        ClearPlain(end, (nint)(start + bytes - end));
        byte* residency = stackalloc byte[(int)(Page / BasePage)];
        for (byte* chunk = first; chunk < end; chunk += Page)
        {
            // Untouched: dropped (it may hold swapped-out data, so nothing is assumed zero); resident: zeroed in place.
            if (Untouched(chunk, residency)) madvise(chunk, (nuint)Page, MadvDontNeed);
            else ClearPlain(chunk, Page);
        }
    }

    /// <summary>
    /// Fault in the pages of <paramref name="array"/> (a large array a user's reservation sized: a table's columns and
    /// entity rows, the entity records, the free-id list) now, keeping its values: see <see cref="Populate(byte*, nint)"/>.
    /// The array need not be pinned: the call is over before the GC could move it.
    /// </summary>
    internal static void Populate<T>(T[] array) where T : struct
    {
        nint bytes = (nint)array.Length * Unsafe.SizeOf<T>();
        if (bytes < 2 * Page || !Prefault) return;
        fixed (byte* start = &Unsafe.As<T, byte>(ref MemoryMarshal.GetArrayDataReference(array))) Populate(start, bytes);
    }

    /// <summary>
    /// Fault in every page of <paramref name="bytes"/> at <paramref name="start"/> in one call (<c>MADV_POPULATE_WRITE</c>,
    /// Linux 5.14+: the page tables filled as a write would, the contents kept), so the rows a reservation made room for
    /// are written later without a fault per page: on 4 KiB pages one call costs less than the faults of a first touch
    /// (PrefaultTouchBenchmark), and the faults leave the tick that fills the rows for the reservation, which is there
    /// to pay before it (PageFaultBenchmark.Wave). Huge pages advised before fault as huge pages. Only the 2 MiB windows
    /// with a page not resident are populated, a call per run of them: memory the GC hands out again (or zeroed itself)
    /// is resident already, and walking its pages again made creating a reserved 1M-entity world 1.05x slower.
    /// Nothing elsewhere: other systems, an older kernel (the first failure turns it off).
    /// </summary>
    internal static void Populate(byte* start, nint bytes)
    {
        if (!Prefault) return;
        byte* from = (byte*)((nuint)start & ~(nuint)(BasePage - 1)); // pages holding the array are committed whole
        byte* to = (byte*)(((nuint)start + (nuint)bytes + BasePage - 1) & ~(nuint)(BasePage - 1));
        byte* residency = stackalloc byte[(int)(Page / BasePage)];
        byte* run = null; // the start of the current run of windows to populate
        try
        {
            for (byte* window = from; window < to;)
            {
                byte* next = (byte*)Math.Min(((nuint)window + (nuint)Page) & ~((nuint)Page - 1), (nuint)to);
                bool resident = Every(window, (nuint)(next - window), residency, 1);
                if (!resident && run == null) run = window;
                else if (resident && run != null)
                {
                    if (!PopulateRun(run, window)) return;
                    run = null;
                }

                window = next;
            }

            if (run != null) PopulateRun(run, to);
        }
        catch (Exception) // no libc.so.6 (musl), or no madvise / mincore in it
        {
            Prefault = false;
        }
    }

    /// <summary>
    /// Whether <see cref="Clear"/> asks the kernel which pages are resident: Linux, until a call fails. Settable by tests.
    /// </summary>
    internal static bool ClearsResidentOnly = OperatingSystem.IsLinux();

    /// <summary>The least bytes <see cref="Clear"/> asks the kernel about: under it a plain clear costs less than the calls.</summary>
    internal const int ClearByResidency = 16 * BasePage;

    /// <summary>
    /// Zero <paramref name="bytes"/> at <paramref name="start"/> (the part of an array allocated uninitialized that a
    /// resize did not copy into) without touching the pages the process never touched: resident 4 KiB pages are cleared,
    /// runs of the others dropped (<c>MADV_DONTNEED</c>: a page never touched reads zero anyway, one swapped out is
    /// discarded and reads zero), the partial pages at either end cleared. Fresh memory the GC zeroes for free (it knows
    /// it is) stays unfaulted, as a zeroed allocation leaves it: a plain clear faulted it in and wrote each page the kernel had
    /// just zeroed again, and a tail a trim drops right after was faulted for nothing. A <c>mincore</c> call per 2 MiB and a
    /// <c>madvise</c> per run not resident; a plain clear under <see cref="ClearByResidency"/> bytes, elsewhere, or after a
    /// failed call.
    /// </summary>
    internal static void Clear(byte* start, nint bytes)
    {
        if (bytes < ClearByResidency || !ClearsResidentOnly)
        {
            ClearPlain(start, bytes);
            return;
        }

        byte* first = (byte*)(((nuint)start + BasePage - 1) & ~(nuint)(BasePage - 1));
        byte* end = (byte*)(((nuint)start + (nuint)bytes) & ~(nuint)(BasePage - 1));
        ClearPlain(start, (nint)(first - start));
        ClearPlain(end, (nint)(start + bytes - end));
        byte* residency = stackalloc byte[(int)(Page / BasePage)];
        try
        {
            for (byte* chunk = first; chunk < end; chunk += Page)
            {
                nint length = Math.Min(Page, (nint)(end - chunk));
                int pages = (int)(length / BasePage);
                if (mincore(chunk, (nuint)length, residency) != 0)
                {
                    ClearPlain(chunk, (nint)(end - chunk)); // unknown: the rest the plain way
                    ClearsResidentOnly = false;
                    return;
                }

                for (int page = 0; page < pages;)
                {
                    int state = residency[page] & 1, run = page + 1;
                    while (run < pages && (residency[run] & 1) == state) run++;
                    byte* from = chunk + (nint)page * BasePage;
                    nint size = (nint)(run - page) * BasePage;
                    if (state == 1 || madvise(from, (nuint)size, MadvDontNeed) != 0) ClearPlain(from, size);
                    page = run;
                }
            }
        }
        catch (Exception) // no libc.so.6 (musl), or no madvise / mincore in it: clearing the interior (again) is right either way
        {
            ClearsResidentOnly = false;
            ClearPlain(first, (nint)(end - first));
        }
    }

    private static void ClearPlain(byte* start, nint bytes)
    {
        for (nint done = 0; done < bytes; done += int.MaxValue)
            new Span<byte>(start + done, (int)Math.Min(bytes - done, int.MaxValue)).Clear();
    }

    /// <summary>One <c>MADV_POPULATE_WRITE</c> call over [<paramref name="from"/>, <paramref name="to"/>); a failure turns prefault off.</summary>
    private static bool PopulateRun(byte* from, byte* to)
    {
        if (madvise(from, (nuint)(to - from), MadvPopulateWrite) == 0) return true;
        Prefault = false; // EINVAL before 5.14
        return false;
    }

    /// <summary>Whether no 4 KiB page of the 2 MiB at <paramref name="chunk"/> is resident (false when unknown).</summary>
    private static bool Untouched(byte* chunk, byte* residency) => Every(chunk, (nuint)Page, residency, 0);

    /// <summary>
    /// Whether every 4 KiB page of the <paramref name="length"/> bytes (at most 2 MiB) at <paramref name="chunk"/> has
    /// residency <paramref name="state"/> (1 resident, 0 not); false when <c>mincore</c> fails.
    /// </summary>
    private static bool Every(byte* chunk, nuint length, byte* residency, int state)
    {
        if (mincore(chunk, length, residency) != 0) return false;
        int pages = (int)((length + BasePage - 1) / BasePage);
        for (int i = 0; i < pages; i++)
            if ((residency[i] & 1) != state) return false;
        return true;
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static bool Advise(void* first, nuint length)
    {
        try
        {
            if (madvise(first, length, MadvHugePage) != 0) return false;
            byte probe;
            return mincore(first, (nuint)BasePage, &probe) == 0; // both calls exist: the loop above can use them
        }
        catch (Exception) // no libc.so.6 (musl), or no madvise / mincore in it
        {
            Enabled = false;
            return false;
        }
    }

    private static bool ThpAvailable()
    {
        try
        {
            return !File.ReadAllText("/sys/kernel/mm/transparent_hugepage/enabled").Contains("[never]", StringComparison.Ordinal);
        }
        catch (Exception)
        {
            return false;
        }
    }

    [LibraryImport("libc.so.6", EntryPoint = "madvise")]
    private static partial int madvise(void* address, nuint length, int advice);

    [LibraryImport("libc.so.6", EntryPoint = "mincore")]
    private static partial int mincore(void* address, nuint length, byte* residency);
}
