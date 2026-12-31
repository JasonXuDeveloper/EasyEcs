using System;
using System.ComponentModel;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;
using System.Runtime.Intrinsics.Arm;
using System.Runtime.Intrinsics.X86;

namespace EasyEcs;

/// <summary>
/// The loads and stores of a generated vector loop over components of several fields (<c>Position { X, Y, Z }</c>):
/// a column holds rows as <c>x0 y0 z0 x1 y1 z1 ...</c>, and the loop computes on one vector per field
/// (<c>x0 x1 x2 ...</c>). <c>Load2</c> / <c>Load3</c> / <c>Load4</c> split the rows of one vector into one vector per
/// field with shuffles, <c>Store2</c> / <c>Store3</c> / <c>Store4</c> put them back. The generator calls them; a
/// [ForEach] method never does. Lanes of 4 bytes (float, int, uint) or 8 bytes (double, long, ulong). <c>Lanes8</c> /
/// <c>Lanes16</c> / <c>Lanes32</c> / <c>Lanes64</c> turn the passing rows of a word (IForEachMasked) or an optional
/// column's presence bits into the lane mask of one vector.
/// </summary>
/// <remarks>
/// Each call reads or writes exactly the rows of one vector (<c>Vector&lt;T&gt;.Count</c> or
/// <c>Vector512&lt;T&gt;.Count</c> rows from <c>row</c>): the caller guarantees the column holds them.
/// Shuffles only move bits, so a lane of 4 bytes is moved as a float and one of 8 bytes as a double, whatever its type.
/// </remarks>
[EditorBrowsable(EditorBrowsableState.Never)]
public static partial class Interleaved
{
    /// <summary>
    /// Whether the loads and stores of <c>Vector&lt;T&gt;</c> run as shuffles on this hardware (NEON's LD2-4 / ST2-4
    /// at 128 bits on ARM64, AVX2 at 256, AVX-512 at 512); otherwise a generated loop leaves components of several
    /// fields to its rows one at a time.
    /// </summary>
    public static bool IsAccelerated
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        get => Vector<byte>.Count switch
        {
            16 => AdvSimd.Arm64.IsSupported,
            32 => Avx2.IsSupported,
            64 => Avx512F.IsSupported,
            _ => false,
        };
    }

    /// <summary>Whether the loads and stores of <c>Vector512&lt;T&gt;</c> run as shuffles on this hardware (AVX-512).</summary>
    public static bool IsAccelerated512
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        get => Avx512F.IsSupported;
    }

    /// <summary>
    /// The lane mask of the <c>Vector&lt;int&gt;.Count</c> rows from <paramref name="first"/> of a word whose passing
    /// rows are the bits of <paramref name="rows"/>: all bits set in lane j when row <c>first + j</c> passes.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Vector<int> Lanes32(ulong rows, int first)
    {
        var bits = Masks.Bits32;
        return Vector.Equals(new Vector<int>((int)(rows >> first)) & bits, bits);
    }

    /// <summary>
    /// <c>Vector.ConditionalSelect</c> of a generated Vector&lt;T&gt; or Vector128 loop with one select, the same bits
    /// on every hardware. On x64 without AVX, SSE4.1's BLENDVPS / PBLENDVB read their mask from XMM0; where the register
    /// allocator put a value the loop keeps in XMM0 (a hoisted constant, an accumulator), it stores and reloads it around
    /// the blend in every iteration, a store-to-load chain carried by the loop (KernelBenchmark's TallyGenerated under
    /// <c>DOTNET_EnableAVX=0</c>: 1.7 times the time of the same loop without it). There the select is three bitwise
    /// operations on any registers instead; with AVX (VEX blends take any register) and on ARM64 (BSL) it is
    /// ConditionalSelect. A loop with several selects keeps ConditionalSelect (<c>Kernel.Selects</c> in the generator
    /// says why).
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Vector<T> Select<T>(Vector<T> mask, Vector<T> whenTrue, Vector<T> whenFalse)
    {
        if (Sse41.IsSupported && !Avx.IsSupported) return whenFalse ^ ((whenTrue ^ whenFalse) & mask);
        return Vector.ConditionalSelect(mask, whenTrue, whenFalse);
    }

    /// <summary><see cref="Select{T}(Vector{T}, Vector{T}, Vector{T})"/> of float lanes under an int mask.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Vector<float> Select(Vector<int> mask, Vector<float> whenTrue, Vector<float> whenFalse) =>
        Select(mask.As<int, float>(), whenTrue, whenFalse);

    /// <summary><see cref="Select{T}(Vector{T}, Vector{T}, Vector{T})"/> of double lanes under a long mask.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Vector<double> Select(Vector<long> mask, Vector<double> whenTrue, Vector<double> whenFalse) =>
        Select(mask.As<long, double>(), whenTrue, whenFalse);

    /// <summary><see cref="Select{T}(Vector{T}, Vector{T}, Vector{T})"/> of a generated loop's Vector128 body.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Vector128<T> Select<T>(Vector128<T> mask, Vector128<T> whenTrue, Vector128<T> whenFalse)
    {
        if (Sse41.IsSupported && !Avx.IsSupported) return whenFalse ^ ((whenTrue ^ whenFalse) & mask);
        return Vector128.ConditionalSelect(mask, whenTrue, whenFalse);
    }

    /// <summary><see cref="Lanes32"/> for lanes of 8 bytes: <c>Vector&lt;long&gt;.Count</c> rows.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Vector<long> Lanes64(ulong rows, int first)
    {
        var bits = Masks.Bits64;
        return Vector.Equals(new Vector<long>((long)(rows >> first)) & bits, bits);
    }

    /// <summary><see cref="Lanes32"/> for <c>Vector512&lt;int&gt;</c>: 16 rows.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Vector512<int> Lanes32In512(ulong rows, int first)
    {
        var bits = Masks.Bits32x16;
        return Vector512.Equals(Vector512.Create((int)(rows >> first)) & bits, bits);
    }

    /// <summary><see cref="Lanes64"/> for <c>Vector512&lt;long&gt;</c>: 8 rows.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Vector512<long> Lanes64In512(ulong rows, int first)
    {
        var bits = Masks.Bits64x8;
        return Vector512.Equals(Vector512.Create((long)(rows >> first)) & bits, bits);
    }

    // The lanes of some fields of a flat loop's vector (Kernel.FieldLanes, D197): a column as lanes, no field split out, so
    // lane j of the place-th vector of a chunk of whole rows holds field (place * Count + j) % fields. Tables of the
    // fields' bits: a row of 2 as two rows of a row of 4.
    private static ReadOnlySpan<int> Fields3x32 => [1, 2, 4, 1, 2, 4, 1, 2, 4, 1, 2, 4, 1, 2, 4, 1, 2, 4, 1, 2, 4, 1, 2, 4, 1, 2, 4, 1, 2, 4, 1, 2, 4, 1, 2, 4, 1, 2, 4, 1, 2, 4, 1, 2, 4, 1, 2, 4];
    private static ReadOnlySpan<int> Fields4x32 => [1, 2, 4, 8, 1, 2, 4, 8, 1, 2, 4, 8, 1, 2, 4, 8];
    private static ReadOnlySpan<long> Fields3x64 => [1, 2, 4, 1, 2, 4, 1, 2, 4, 1, 2, 4, 1, 2, 4, 1, 2, 4, 1, 2, 4, 1, 2, 4];
    private static ReadOnlySpan<long> Fields4x64 => [1, 2, 4, 8, 1, 2, 4, 8];

    /// <summary>
    /// The lanes of the fields <paramref name="set"/> (bit f for field f) in the <paramref name="place"/>-th vector of a
    /// chunk of rows of <paramref name="fields"/> (2 to 4) lanes of 4 bytes: all bits set in those lanes. O(1).
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Vector<int> Fields32(int set, int fields, int place)
    {
        var bits = Vector.LoadUnsafe(ref MemoryMarshal.GetReference(fields == 3 ? Fields3x32 : Fields4x32), fields == 3 ? (nuint)(place * Vector<int>.Count) : 0);
        return Vector.Equals(new Vector<int>(fields == 2 ? set * 5 : set) & bits, bits);
    }

    /// <summary><see cref="Fields32"/> for lanes of 8 bytes. O(1).</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Vector<long> Fields64(int set, int fields, int place)
    {
        var bits = Vector.LoadUnsafe(ref MemoryMarshal.GetReference(fields == 3 ? Fields3x64 : Fields4x64), fields == 3 ? (nuint)(place * Vector<long>.Count) : 0);
        return Vector.Equals(new Vector<long>(fields == 2 ? set * 5 : set) & bits, bits);
    }

    /// <summary><see cref="Fields32"/> for <c>Vector512&lt;int&gt;</c>. O(1).</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Vector512<int> Fields32In512(int set, int fields, int place)
    {
        var bits = Vector512.LoadUnsafe(ref MemoryMarshal.GetReference(fields == 3 ? Fields3x32 : Fields4x32), fields == 3 ? (nuint)place * 16 : 0);
        return Vector512.Equals(Vector512.Create(fields == 2 ? set * 5 : set) & bits, bits);
    }

    /// <summary><see cref="Fields64"/> for <c>Vector512&lt;long&gt;</c>. O(1).</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Vector512<long> Fields64In512(int set, int fields, int place)
    {
        var bits = Vector512.LoadUnsafe(ref MemoryMarshal.GetReference(fields == 3 ? Fields3x64 : Fields4x64), fields == 3 ? (nuint)place * 8 : 0);
        return Vector512.Equals(Vector512.Create((long)(fields == 2 ? set * 5 : set)) & bits, bits);
    }

    /// <summary>
    /// <see cref="Lanes32"/> for lanes of 2 bytes: <c>Vector&lt;short&gt;.Count</c> rows (<see cref="Lanes16In512"/> at
    /// the width of <c>Vector&lt;T&gt;</c>).
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Vector<short> Lanes16(ulong rows, int first) => Vector<byte>.Count switch
    {
        16 => Lanes16In128(rows, first).AsVector(),
        32 => Lanes16In256(rows, first).AsVector(),
        _ => Lanes16In512(rows, first).AsVector(),
    };

    /// <summary>
    /// <see cref="Lanes32"/> for lanes of 1 byte: <c>Vector&lt;byte&gt;.Count</c> rows (<see cref="Lanes8In512"/> at the
    /// width of <c>Vector&lt;T&gt;</c>).
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Vector<sbyte> Lanes8(ulong rows, int first) => Vector<byte>.Count switch
    {
        16 => Lanes8In128(rows, first).AsVector(),
        32 => Lanes8In256(rows, first).AsVector(),
        _ => Lanes8In512(rows, first).AsVector(),
    };

    /// <summary>
    /// The lane mask of the <c>Vector512&lt;T&gt;.Count</c> rows from <paramref name="first"/> by the size of
    /// <typeparamref name="T"/> (<see cref="Lanes8In512"/>, <see cref="Lanes16In512"/>, <see cref="Lanes32In512"/>,
    /// <see cref="Lanes64In512"/>): the lane kernel's 512-bit passing lanes (<c>Lane512&lt;T&gt;.Rows</c>, <c>Keep</c>).
    /// A bare vector, so that a select taking it in its own expression keeps the compare in a mask register and blends
    /// by it (<c>vpcmpeqb k1; vpblendmb {k1}</c>). Wrapped in a lane struct, even one built in the same expression, the
    /// JIT gives the mask a temporary, and on x64 a temporary holding a mask is a vector: <c>vpmovm2b</c> out of the mask
    /// register, then <c>vpternlogd</c> for the select (lane-kernel.md, "Shape 20"). The sizes are conditionals the JIT
    /// folds by <typeparamref name="T"/>.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Vector512<T> LanesIn512<T>(ulong rows, int first) where T : unmanaged =>
        Unsafe.SizeOf<T>() == 1 ? Lanes8In512(rows, first).As<sbyte, T>()
        : Unsafe.SizeOf<T>() == 2 ? Lanes16In512(rows, first).As<short, T>()
        : Unsafe.SizeOf<T>() == 4 ? Lanes32In512(rows, first).As<int, T>()
        : Lanes64In512(rows, first).As<long, T>();

    // The lane masks of narrow lanes (Lanes8In512 ... Lanes16In128). The word is broadcast into every 8-byte lane, a
    // byte shuffle within each 16-byte lane (PSHUFB / VPSHUFB, NEON TBL; constant indices that stay in their 16-byte
    // lane, so the JIT emits the one in-lane instruction) gives each lane the byte of the word holding its row's bit, and
    // each lane is tested against its bit. Five instructions a vector: the shift, the broadcast, the shuffle, the and and
    // the compare. Each 8-byte lane spread by a multiply and inserted one at a time, as before, was 43 at 512 bits, two
    // thirds of a masked word of byte lanes (FlagLanes' holes rows, lane-kernel.md "Shape 17").
    // Index bytes: a byte lane i of 16-byte lane m reads byte 16m + k, which holds byte k of the word (k < 8).

    /// <summary><see cref="Lanes8"/> for <c>Vector512&lt;sbyte&gt;</c>: 64 rows, the whole word.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Vector512<sbyte> Lanes8In512(ulong rows, int first)
    {
        var bits = Vector512.Create(Bits8).AsSByte();
        // 8-byte lane j takes byte j of the word: index 16 (j / 2) + j
        var at = Vector512.Create(0, Each, 18 * Each, 19 * Each, 36 * Each, 37 * Each, 54 * Each, 55 * Each).AsByte();
        var spread = Vector512.Shuffle(Vector512.Create(rows >> first).AsByte(), at).AsSByte();
        return Vector512.Equals(spread & bits, bits);
    }

    /// <summary><see cref="Lanes8"/> for <c>Vector256&lt;sbyte&gt;</c>: 32 rows.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Vector256<sbyte> Lanes8In256(ulong rows, int first)
    {
        var bits = Vector256.Create(Bits8).AsSByte();
        var at = Vector256.Create(0, Each, 18 * Each, 19 * Each).AsByte();
        var spread = Vector256.Shuffle(Vector256.Create(rows >> first).AsByte(), at).AsSByte();
        return Vector256.Equals(spread & bits, bits);
    }

    /// <summary><see cref="Lanes8"/> for <c>Vector128&lt;sbyte&gt;</c>: 16 rows.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Vector128<sbyte> Lanes8In128(ulong rows, int first)
    {
        var bits = Vector128.Create(Bits8).AsSByte();
        var spread = Vector128.Shuffle(Vector128.Create(rows >> first).AsByte(), Vector128.Create(0, Each).AsByte()).AsSByte();
        return Vector128.Equals(spread & bits, bits);
    }

    /// <summary><see cref="Lanes16"/> for <c>Vector512&lt;short&gt;</c>: 32 rows.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Vector512<short> Lanes16In512(ulong rows, int first)
    {
        // the eight 16-bit lanes of 16-byte lane m are rows 8m to 8m + 7: both bytes of each take byte m of the word
        // (index 17m) and are tested against the row's bit; a lane passes when both bytes do
        var bits = Vector512.Create(Bits16Low, Bits16High, Bits16Low, Bits16High, Bits16Low, Bits16High, Bits16Low, Bits16High).AsSByte();
        var at = Vector512.Create(0, 0, 17 * Each, 17 * Each, 34 * Each, 34 * Each, 51 * Each, 51 * Each).AsByte();
        var spread = Vector512.Shuffle(Vector512.Create(rows >> first).AsByte(), at).AsSByte();
        return Vector512.Equals(spread & bits, bits).AsInt16();
    }

    /// <summary><see cref="Lanes16"/> for <c>Vector256&lt;short&gt;</c>: 16 rows.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Vector256<short> Lanes16In256(ulong rows, int first)
    {
        var bits = Vector256.Create(Bits16Low, Bits16High, Bits16Low, Bits16High).AsSByte();
        var at = Vector256.Create(0, 0, 17 * Each, 17 * Each).AsByte();
        var spread = Vector256.Shuffle(Vector256.Create(rows >> first).AsByte(), at).AsSByte();
        return Vector256.Equals(spread & bits, bits).AsInt16();
    }

    /// <summary><see cref="Lanes16"/> for <c>Vector128&lt;short&gt;</c>: 8 rows.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Vector128<short> Lanes16In128(ulong rows, int first)
    {
        var bits = Vector128.Create(Bits16Low, Bits16High).AsSByte();
        var spread = Vector128.Shuffle(Vector128.Create(rows >> first).AsByte(), Vector128<byte>.Zero).AsSByte();
        return Vector128.Equals(spread & bits, bits).AsInt16();
    }

    // Byte j of an 8-byte lane holds bit j; Bits16Low / High: 16-bit lane j of a 16-byte lane bit j in both bytes
    // (lanes 0-3, 4-7); Each: one value in every byte of an index lane
    private const ulong Bits8 = 0x8040_2010_0804_0201UL, Bits16Low = 0x0808_0404_0202_0101UL, Bits16High = 0x8080_4040_2020_1010UL,
        Each = 0x0101_0101_0101_0101UL;

    /// <summary>
    /// The last <paramref name="count"/> rows of a run (fewer than a vector's) copied from <paramref name="rows"/> into
    /// this thread's copy of 64 rows of <typeparamref name="T"/>, which a vector loop then reads whole: a loop whose rows
    /// must all take the vector form (it marks rows for a change after the pass) runs its last vector there, the lanes
    /// past <paramref name="count"/> masked off. <see cref="StoreTail{T}"/> writes the rows back. O(count).
    /// </summary>
    public static ref T LoadTail<T>(ref T rows, int count) where T : struct
    {
        var copy = Tail<T>.Rows ?? Tail<T>.Create();
        MemoryMarshal.CreateReadOnlySpan(ref rows, count).CopyTo(copy);
        return ref MemoryMarshal.GetArrayDataReference(copy);
    }

    /// <summary>Write the <paramref name="count"/> rows of this thread's copy (<see cref="LoadTail{T}"/>) back to <paramref name="rows"/>. O(count).</summary>
    public static void StoreTail<T>(ref T rows, int count) where T : struct =>
        Tail<T>.Rows.AsSpan(0, count).CopyTo(MemoryMarshal.CreateSpan(ref rows, count));

    // One copy per thread and type: a vector loop's columns are of distinct types, and it runs no other loop meanwhile.
    // The first copy of a type is a ThreadSetup step: every helper thread gets its own before it runs a chunk, as the
    // runner's other per-thread scratch, so no pass allocates it midway.
    private static class Tail<T>
    {
        [ThreadStatic] public static T[] Rows;
        private static int _setUp;

        /// <summary>This thread's copy, created, and every helper thread's (<see cref="ThreadSetup"/>).</summary>
        [MethodImpl(MethodImplOptions.NoInlining)]
        public static T[] Create()
        {
            ThreadSetup.Add(ref _setUp, static () => Rows ??= GC.AllocateArray<T>(64, pinned: true), typeof(Tail<T>));
            return Rows ??= GC.AllocateArray<T>(64, pinned: true); // the 128-bit loads take its address
        }
    }

    // The tables ARM64's loops read are static readonly vectors (the x64 forms' are vectors of literals: Masks,
    // Tables32 / Tables64): constants in a loop the JIT compiles once their class is initialized, a call of the
    // class-initialization helper per use otherwise. A runner is compiled at Tier1 after its first calls and never
    // again, so if those calls ran only loops that read no table (a table without holes runs the flat loop: no
    // permutes, no lane masks), every masked word after the first hole would pay the helper per vector and spill its
    // vectors around each call (Move2's masked loop: 6 calls, 91 instructions against 38). The classes are initialized
    // when the module loads instead, before any loop is compiled. Native AOT compiles every loop before any class is
    // initialized, so there only literals leave the check out of the loop.
#pragma warning disable CA2255 // a library initializer on purpose: the loops' tables must be initialized before any JIT compiles a loop
    [ModuleInitializer]
#pragma warning restore CA2255
    internal static void InitializeTables()
    {
        RuntimeHelpers.RunClassConstructor(typeof(Masks.Narrow).TypeHandle);
    }

    /// <summary>
    /// Lane j holds bit j: the row of each lane in a word's bits. The x64 forms (128-, 256- and 512-bit) are vectors
    /// of literals, constants of the compiled code: under Native AOT a static readonly vector costs a
    /// class-initialization check on every iteration of the loop reading it, and the loop's vectors are spilled around
    /// the helper (Native AOT's default x64 baseline runs the 128-bit form: Step's masked loop 85 instructions with
    /// the check, 74 without). ARM64 keeps its static readonly vectors (<see cref="Narrow"/>): an ARM64 change ships
    /// only with the owner's M4 numbers (audit-vector-loops, "Read the loop the JIT wrote").
    /// </summary>
    private static class Masks
    {
        public static Vector<int> Bits32
        {
            [MethodImpl(MethodImplOptions.AggressiveInlining)]
            get => Vector<byte>.Count switch
            {
                64 => Bits32x16.AsVector(),
                32 => Vector256.Create(1, 2, 4, 8, 16, 32, 64, 128).AsVector(),
                _ when !AdvSimd.IsSupported => Vector128.Create(1, 2, 4, 8).AsVector(),
                _ => Narrow.Bits32,
            };
        }

        public static Vector<long> Bits64
        {
            [MethodImpl(MethodImplOptions.AggressiveInlining)]
            get => Vector<byte>.Count switch
            {
                64 => Bits64x8.AsVector(),
                32 => Vector256.Create(1L, 2, 4, 8).AsVector(),
                _ when !AdvSimd.IsSupported => Vector128.Create(1L, 2).AsVector(),
                _ => Narrow.Bits64,
            };
        }

        public static Vector512<int> Bits32x16
        {
            [MethodImpl(MethodImplOptions.AggressiveInlining)]
            get => Vector512.Create(1, 2, 4, 8, 16, 32, 64, 128, 256, 512, 1024, 2048, 4096, 8192, 16384, 32768);
        }

        public static Vector512<long> Bits64x8
        {
            [MethodImpl(MethodImplOptions.AggressiveInlining)]
            get => Vector512.Create(1L, 2, 4, 8, 16, 32, 64, 128);
        }

        /// <summary>ARM64's masks, unchanged (initialized when the module loads: InitializeTables).</summary>
        public static class Narrow
        {
            public static readonly Vector<int> Bits32 = Make32();
            public static readonly Vector<long> Bits64 = Make64();

            private static Vector<int> Make32()
            {
                Span<int> bits = stackalloc int[Vector<int>.Count];
                for (int j = 0; j < bits.Length; j++) bits[j] = 1 << j;
                return new Vector<int>(bits);
            }

            private static Vector<long> Make64()
            {
                Span<long> bits = stackalloc long[Vector<long>.Count];
                for (int j = 0; j < bits.Length; j++) bits[j] = 1L << j;
                return new Vector<long>(bits);
            }
        }
    }

    // ---------------- Vector<T>: the 128-bit (ARM64), 256-bit or 512-bit form, as wide as Vector<T> ----------------

    /// <summary>The two fields of <c>Vector&lt;T&gt;.Count</c> rows from <paramref name="row"/> of a column of 2-field structs.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static void Load2<T>(ref T column, nuint row, out Vector<T> f0, out Vector<T> f1)
    {
        if (Vector<byte>.Count == 64)
        {
            Load2(ref column, row, out Vector512<T> a, out Vector512<T> b);
            (f0, f1) = (a.AsVector(), b.AsVector());
            return;
        }
        if (Vector<byte>.Count == 16)
        {
            Load2(ref column, row, out Vector128<T> p, out Vector128<T> q);
            (f0, f1) = (p.AsVector(), q.AsVector());
            return;
        }
        Load2(ref column, row, out Vector256<T> x, out Vector256<T> y);
        (f0, f1) = (x.AsVector(), y.AsVector());
    }

    /// <summary>The three fields of <c>Vector&lt;T&gt;.Count</c> rows from <paramref name="row"/> of a column of 3-field structs.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static void Load3<T>(ref T column, nuint row, out Vector<T> f0, out Vector<T> f1, out Vector<T> f2)
    {
        if (Vector<byte>.Count == 64)
        {
            Load3(ref column, row, out Vector512<T> a, out Vector512<T> b, out Vector512<T> c);
            (f0, f1, f2) = (a.AsVector(), b.AsVector(), c.AsVector());
            return;
        }
        if (Vector<byte>.Count == 16)
        {
            Load3(ref column, row, out Vector128<T> p, out Vector128<T> q, out Vector128<T> r);
            (f0, f1, f2) = (p.AsVector(), q.AsVector(), r.AsVector());
            return;
        }
        Load3(ref column, row, out Vector256<T> x, out Vector256<T> y, out Vector256<T> z);
        (f0, f1, f2) = (x.AsVector(), y.AsVector(), z.AsVector());
    }

    /// <summary>The four fields of <c>Vector&lt;T&gt;.Count</c> rows from <paramref name="row"/> of a column of 4-field structs.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static void Load4<T>(ref T column, nuint row, out Vector<T> f0, out Vector<T> f1, out Vector<T> f2, out Vector<T> f3)
    {
        if (Vector<byte>.Count == 64)
        {
            Load4(ref column, row, out Vector512<T> a, out Vector512<T> b, out Vector512<T> c, out Vector512<T> d);
            (f0, f1, f2, f3) = (a.AsVector(), b.AsVector(), c.AsVector(), d.AsVector());
            return;
        }
        if (Vector<byte>.Count == 16)
        {
            Load4(ref column, row, out Vector128<T> p, out Vector128<T> q, out Vector128<T> r, out Vector128<T> t);
            (f0, f1, f2, f3) = (p.AsVector(), q.AsVector(), r.AsVector(), t.AsVector());
            return;
        }
        Load4(ref column, row, out Vector256<T> x, out Vector256<T> y, out Vector256<T> z, out Vector256<T> w);
        (f0, f1, f2, f3) = (x.AsVector(), y.AsVector(), z.AsVector(), w.AsVector());
    }

    /// <summary>Writes the two fields back to <c>Vector&lt;T&gt;.Count</c> rows from <paramref name="row"/>.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static void Store2<T>(Vector<T> f0, Vector<T> f1, ref T column, nuint row)
    {
        if (Vector<byte>.Count == 64) Store2(f0.AsVector512(), f1.AsVector512(), ref column, row);
        else if (Vector<byte>.Count == 16) Store2(f0.AsVector128(), f1.AsVector128(), ref column, row);
        else Store2(f0.AsVector256(), f1.AsVector256(), ref column, row);
    }

    /// <summary>Writes the three fields back to <c>Vector&lt;T&gt;.Count</c> rows from <paramref name="row"/>.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static void Store3<T>(Vector<T> f0, Vector<T> f1, Vector<T> f2, ref T column, nuint row)
    {
        if (Vector<byte>.Count == 64) Store3(f0.AsVector512(), f1.AsVector512(), f2.AsVector512(), ref column, row);
        else if (Vector<byte>.Count == 16) Store3(f0.AsVector128(), f1.AsVector128(), f2.AsVector128(), ref column, row);
        else Store3(f0.AsVector256(), f1.AsVector256(), f2.AsVector256(), ref column, row);
    }

    /// <summary>Writes the four fields back to <c>Vector&lt;T&gt;.Count</c> rows from <paramref name="row"/>.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static void Store4<T>(Vector<T> f0, Vector<T> f1, Vector<T> f2, Vector<T> f3, ref T column, nuint row)
    {
        if (Vector<byte>.Count == 64) Store4(f0.AsVector512(), f1.AsVector512(), f2.AsVector512(), f3.AsVector512(), ref column, row);
        else if (Vector<byte>.Count == 16) Store4(f0.AsVector128(), f1.AsVector128(), f2.AsVector128(), f3.AsVector128(), ref column, row);
        else Store4(f0.AsVector256(), f1.AsVector256(), f2.AsVector256(), f3.AsVector256(), ref column, row);
    }

    // ---------------- 128 bits (ARM64 NEON) ----------------

    // The 128-bit forms run only behind IsAccelerated (AdvSimd.Arm64): LD2 / LD3 / LD4 load and de-interleave in one
    // instruction, ST2 / ST3 / ST4 interleave and store. They take an address, so the column must not move (D197): a
    // table's columns do not (native blocks, pinned arrays), nor do the arrays that stand in for one (Tail<T>'s copy,
    // Maybe<T>'s zeros) or a ParallelFor's elements (pinned per chunk); memory that may move goes through LoadMoving2-4 /
    // StoreMoving2-4. Pinned at every call instead, the loop wrote each address to the frame and cleared it again, six
    // stores per four rows of Fall. Lanes move as float or double, whatever their type, as the shuffles do.

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static unsafe void Load2<T>(ref T column, nuint row, out Vector128<T> f0, out Vector128<T> f1)
    {
        if (Unsafe.SizeOf<T>() == 4)
        {
            var (a, b) = AdvSimd.Arm64.Load2xVector128AndUnzip((float*)Unsafe.AsPointer(ref column) + row * 2);
            (f0, f1) = (a.As<float, T>(), b.As<float, T>());
        }
        else
        {
            var (a, b) = AdvSimd.Arm64.Load2xVector128AndUnzip((double*)Unsafe.AsPointer(ref column) + row * 2);
            (f0, f1) = (a.As<double, T>(), b.As<double, T>());
        }
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static unsafe void Load3<T>(ref T column, nuint row, out Vector128<T> f0, out Vector128<T> f1, out Vector128<T> f2)
    {
        if (Unsafe.SizeOf<T>() == 4)
        {
            var (a, b, c) = AdvSimd.Arm64.Load3xVector128AndUnzip((float*)Unsafe.AsPointer(ref column) + row * 3);
            (f0, f1, f2) = (a.As<float, T>(), b.As<float, T>(), c.As<float, T>());
        }
        else
        {
            var (a, b, c) = AdvSimd.Arm64.Load3xVector128AndUnzip((double*)Unsafe.AsPointer(ref column) + row * 3);
            (f0, f1, f2) = (a.As<double, T>(), b.As<double, T>(), c.As<double, T>());
        }
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static unsafe void Load4<T>(ref T column, nuint row, out Vector128<T> f0, out Vector128<T> f1, out Vector128<T> f2, out Vector128<T> f3)
    {
        if (Unsafe.SizeOf<T>() == 4)
        {
            var (a, b, c, d) = AdvSimd.Arm64.Load4xVector128AndUnzip((float*)Unsafe.AsPointer(ref column) + row * 4);
            (f0, f1, f2, f3) = (a.As<float, T>(), b.As<float, T>(), c.As<float, T>(), d.As<float, T>());
        }
        else
        {
            var (a, b, c, d) = AdvSimd.Arm64.Load4xVector128AndUnzip((double*)Unsafe.AsPointer(ref column) + row * 4);
            (f0, f1, f2, f3) = (a.As<double, T>(), b.As<double, T>(), c.As<double, T>(), d.As<double, T>());
        }
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static unsafe void Store2<T>(Vector128<T> f0, Vector128<T> f1, ref T column, nuint row)
    {
        if (Unsafe.SizeOf<T>() == 4)
            AdvSimd.Arm64.StoreVectorAndZip((float*)Unsafe.AsPointer(ref column) + row * 2, (f0.AsSingle(), f1.AsSingle()));
        else
            AdvSimd.Arm64.StoreVectorAndZip((double*)Unsafe.AsPointer(ref column) + row * 2, (f0.AsDouble(), f1.AsDouble()));
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static unsafe void Store3<T>(Vector128<T> f0, Vector128<T> f1, Vector128<T> f2, ref T column, nuint row)
    {
        if (Unsafe.SizeOf<T>() == 4)
            AdvSimd.Arm64.StoreVectorAndZip((float*)Unsafe.AsPointer(ref column) + row * 3, (f0.AsSingle(), f1.AsSingle(), f2.AsSingle()));
        else
            AdvSimd.Arm64.StoreVectorAndZip((double*)Unsafe.AsPointer(ref column) + row * 3, (f0.AsDouble(), f1.AsDouble(), f2.AsDouble()));
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static unsafe void Store4<T>(Vector128<T> f0, Vector128<T> f1, Vector128<T> f2, Vector128<T> f3, ref T column, nuint row)
    {
        if (Unsafe.SizeOf<T>() == 4)
            AdvSimd.Arm64.StoreVectorAndZip((float*)Unsafe.AsPointer(ref column) + row * 4, (f0.AsSingle(), f1.AsSingle(), f2.AsSingle(), f3.AsSingle()));
        else
            AdvSimd.Arm64.StoreVectorAndZip((double*)Unsafe.AsPointer(ref column) + row * 4, (f0.AsDouble(), f1.AsDouble(), f2.AsDouble(), f3.AsDouble()));
    }

    // ---------------- memory the GC may move ----------------

    // Load2-4 / Store2-4 of Vector<T> for a caller's span, a tile's cells or a list of records: pinned for the call where
    // the width's form takes an address (128 bits), the plain form elsewhere (it reads through the ref).

    /// <summary><see cref="Load2{T}(ref T, nuint, out Vector{T}, out Vector{T})"/> of memory the GC may move. O(1).</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static unsafe void LoadMoving2<T>(ref T column, nuint row, out Vector<T> f0, out Vector<T> f1)
    {
        if (Vector<byte>.Count != 16) Load2(ref column, row, out f0, out f1);
        else fixed (byte* pinned = &Unsafe.As<T, byte>(ref column)) Load2(ref column, row, out f0, out f1);
    }

    /// <summary><see cref="Store2{T}(Vector{T}, Vector{T}, ref T, nuint)"/> to memory the GC may move. O(1).</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static unsafe void StoreMoving2<T>(Vector<T> f0, Vector<T> f1, ref T column, nuint row)
    {
        if (Vector<byte>.Count != 16) Store2(f0, f1, ref column, row);
        else fixed (byte* pinned = &Unsafe.As<T, byte>(ref column)) Store2(f0, f1, ref column, row);
    }

    /// <summary><see cref="Load3{T}(ref T, nuint, out Vector{T}, out Vector{T}, out Vector{T})"/> of memory the GC may move. O(1).</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static unsafe void LoadMoving3<T>(ref T column, nuint row, out Vector<T> f0, out Vector<T> f1, out Vector<T> f2)
    {
        if (Vector<byte>.Count != 16) Load3(ref column, row, out f0, out f1, out f2);
        else fixed (byte* pinned = &Unsafe.As<T, byte>(ref column)) Load3(ref column, row, out f0, out f1, out f2);
    }

    /// <summary><see cref="Store3{T}(Vector{T}, Vector{T}, Vector{T}, ref T, nuint)"/> to memory the GC may move. O(1).</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static unsafe void StoreMoving3<T>(Vector<T> f0, Vector<T> f1, Vector<T> f2, ref T column, nuint row)
    {
        if (Vector<byte>.Count != 16) Store3(f0, f1, f2, ref column, row);
        else fixed (byte* pinned = &Unsafe.As<T, byte>(ref column)) Store3(f0, f1, f2, ref column, row);
    }

    /// <summary><see cref="Load4{T}(ref T, nuint, out Vector{T}, out Vector{T}, out Vector{T}, out Vector{T})"/> of memory the GC may move. O(1).</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static unsafe void LoadMoving4<T>(ref T column, nuint row, out Vector<T> f0, out Vector<T> f1, out Vector<T> f2, out Vector<T> f3)
    {
        if (Vector<byte>.Count != 16) Load4(ref column, row, out f0, out f1, out f2, out f3);
        else fixed (byte* pinned = &Unsafe.As<T, byte>(ref column)) Load4(ref column, row, out f0, out f1, out f2, out f3);
    }

    /// <summary><see cref="Store4{T}(Vector{T}, Vector{T}, Vector{T}, Vector{T}, ref T, nuint)"/> to memory the GC may move. O(1).</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static unsafe void StoreMoving4<T>(Vector<T> f0, Vector<T> f1, Vector<T> f2, Vector<T> f3, ref T column, nuint row)
    {
        if (Vector<byte>.Count != 16) Store4(f0, f1, f2, f3, ref column, row);
        else fixed (byte* pinned = &Unsafe.As<T, byte>(ref column)) Store4(f0, f1, f2, f3, ref column, row);
    }

    // ---------------- 256 bits (AVX2) ----------------

    // The 256-bit forms run only behind IsAccelerated (AVX2): Avx / Avx2 calls have no software fallback here.
    //
    // Where AVX-512VL is there too, two fields and four fields of 4 bytes take the two-source permutes of the 512-bit
    // form at 256 bits (vpermt2ps / vpermt2pd): Load2 / Store2 2 shuffles instead of 4, Load4 / Store4 8 instead of 12
    // (llvm-mca of KernelBenchmark's Move2 masked loop: 10.1 -> 8.1 cycles per vector on Ice Lake, 14.1 -> 8.1 on
    // Skylake-SP). A generated loop takes this 256-bit form on an AVX-512 machine only where the runtime reports
    // Vector512.IsHardwareAccelerated false, else it runs the Vector512 loop: by default that is Intel Skylake-SP / X,
    // Cascade Lake and Cooper Lake, the parts that downclock under 512-bit work, on which .NET 8 and later keep
    // Vector512 unaccelerated (Ice Lake and later report it accelerated:
    // https://devblogs.microsoft.com/dotnet/dotnet-8-hardware-intrinsics/), and any machine run with
    // DOTNET_PreferredVectorBitWidth=256. Three fields keep their blends (3 permutes and 6 blends: 3.0 cycles per
    // vector against 6.0 for the two-source form, which takes 6 permutes on port 5) and four 8-byte fields their
    // transpose (8 shuffles either way, 8.0 cycles both: llvm-mca of probes of both forms, feat-interleaved-256).

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static void Load2<T>(ref T column, nuint row, out Vector256<T> f0, out Vector256<T> f1)
    {
        if (Avx512F.VL.IsSupported)
        {
            if (Unsafe.SizeOf<T>() == 4)
            {
                ref float s = ref Unsafe.As<T, float>(ref column);
                var a = Vector256.LoadUnsafe(ref s, row * 2);
                var b = Vector256.LoadUnsafe(ref s, row * 2 + 8);
                f0 = Avx512F.VL.PermuteVar8x32x2(a, Tables256.Even32, b).As<float, T>();
                f1 = Avx512F.VL.PermuteVar8x32x2(a, Tables256.Odd32, b).As<float, T>();
            }
            else
            {
                ref double s = ref Unsafe.As<T, double>(ref column);
                var a = Vector256.LoadUnsafe(ref s, row * 2);
                var b = Vector256.LoadUnsafe(ref s, row * 2 + 4);
                f0 = Avx512F.VL.PermuteVar4x64x2(a, Tables256.Even64, b).As<double, T>();
                f1 = Avx512F.VL.PermuteVar4x64x2(a, Tables256.Odd64, b).As<double, T>();
            }
            return;
        }
        if (Unsafe.SizeOf<T>() == 4)
        {
            ref float s = ref Unsafe.As<T, float>(ref column);
            var a = Vector256.LoadUnsafe(ref s, row * 2);     // x0 y0 x1 y1 | x2 y2 x3 y3
            var b = Vector256.LoadUnsafe(ref s, row * 2 + 8); // x4 y4 x5 y5 | x6 y6 x7 y7
            // x0 x1 x4 x5 | x2 x3 x6 x7, then the 64-bit pairs in order 0 2 1 3
            f0 = Avx2.Permute4x64(Avx.Shuffle(a, b, 0b10_00_10_00).AsDouble(), 0b11_01_10_00).As<double, T>();
            f1 = Avx2.Permute4x64(Avx.Shuffle(a, b, 0b11_01_11_01).AsDouble(), 0b11_01_10_00).As<double, T>();
        }
        else
        {
            ref double s = ref Unsafe.As<T, double>(ref column);
            var a = Vector256.LoadUnsafe(ref s, row * 2);     // x0 y0 | x1 y1
            var b = Vector256.LoadUnsafe(ref s, row * 2 + 4); // x2 y2 | x3 y3
            f0 = Avx2.Permute4x64(Avx.UnpackLow(a, b), 0b11_01_10_00).As<double, T>();  // x0 x2 | x1 x3 -> 0 1 2 3
            f1 = Avx2.Permute4x64(Avx.UnpackHigh(a, b), 0b11_01_10_00).As<double, T>();
        }
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static void Store2<T>(Vector256<T> f0, Vector256<T> f1, ref T column, nuint row)
    {
        if (Avx512F.VL.IsSupported)
        {
            if (Unsafe.SizeOf<T>() == 4)
            {
                ref float d = ref Unsafe.As<T, float>(ref column);
                Avx512F.VL.PermuteVar8x32x2(f0.AsSingle(), Tables256.ZipLow32, f1.AsSingle()).StoreUnsafe(ref d, row * 2);
                Avx512F.VL.PermuteVar8x32x2(f0.AsSingle(), Tables256.ZipHigh32, f1.AsSingle()).StoreUnsafe(ref d, row * 2 + 8);
            }
            else
            {
                ref double d = ref Unsafe.As<T, double>(ref column);
                Avx512F.VL.PermuteVar4x64x2(f0.AsDouble(), Tables256.ZipLow64, f1.AsDouble()).StoreUnsafe(ref d, row * 2);
                Avx512F.VL.PermuteVar4x64x2(f0.AsDouble(), Tables256.ZipHigh64, f1.AsDouble()).StoreUnsafe(ref d, row * 2 + 4);
            }
            return;
        }
        if (Unsafe.SizeOf<T>() == 4)
        {
            ref float d = ref Unsafe.As<T, float>(ref column);
            var lo = Avx.UnpackLow(f0.AsSingle(), f1.AsSingle());  // x0 y0 x1 y1 | x4 y4 x5 y5
            var hi = Avx.UnpackHigh(f0.AsSingle(), f1.AsSingle()); // x2 y2 x3 y3 | x6 y6 x7 y7
            Avx.Permute2x128(lo, hi, 0x20).StoreUnsafe(ref d, row * 2);
            Avx.Permute2x128(lo, hi, 0x31).StoreUnsafe(ref d, row * 2 + 8);
        }
        else
        {
            ref double d = ref Unsafe.As<T, double>(ref column);
            var x = Avx2.Permute4x64(f0.AsDouble(), 0b11_01_10_00); // x0 x2 | x1 x3 (the order 0 2 1 3 is its own inverse)
            var y = Avx2.Permute4x64(f1.AsDouble(), 0b11_01_10_00);
            Avx.UnpackLow(x, y).StoreUnsafe(ref d, row * 2);
            Avx.UnpackHigh(x, y).StoreUnsafe(ref d, row * 2 + 4);
        }
    }

    // Three fields: the elements of one field sit in distinct lanes of the three loaded vectors (3 and the lane count
    // are coprime), so two blends gather them into one vector and one permute puts them in row order.

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static void Load3<T>(ref T column, nuint row, out Vector256<T> f0, out Vector256<T> f1, out Vector256<T> f2)
    {
        if (Unsafe.SizeOf<T>() == 4)
        {
            ref float s = ref Unsafe.As<T, float>(ref column);
            var a = Vector256.LoadUnsafe(ref s, row * 3);      // x0 y0 z0 x1 y1 z1 x2 y2
            var b = Vector256.LoadUnsafe(ref s, row * 3 + 8);  // z2 x3 y3 z3 x4 y4 z4 x5
            var c = Vector256.LoadUnsafe(ref s, row * 3 + 16); // y5 z5 x6 y6 z6 x7 y7 z7
            f0 = Avx2.PermuteVar8x32(Avx.Blend(Avx.Blend(a, b, 0b1001_0010), c, 0b0010_0100), Permute3X).As<float, T>();
            f1 = Avx2.PermuteVar8x32(Avx.Blend(Avx.Blend(a, b, 0b0010_0100), c, 0b0100_1001), Permute3Y).As<float, T>();
            f2 = Avx2.PermuteVar8x32(Avx.Blend(Avx.Blend(a, b, 0b0100_1001), c, 0b1001_0010), Permute3Z).As<float, T>();
        }
        else
        {
            ref double s = ref Unsafe.As<T, double>(ref column);
            var a = Vector256.LoadUnsafe(ref s, row * 3);     // x0 y0 z0 x1
            var b = Vector256.LoadUnsafe(ref s, row * 3 + 4); // y1 z1 x2 y2
            var c = Vector256.LoadUnsafe(ref s, row * 3 + 8); // z2 x3 y3 z3
            f0 = Avx2.Permute4x64(Avx.Blend(Avx.Blend(a, b, 0b0100), c, 0b0010), 0b01_10_11_00).As<double, T>(); // x0 x3 x2 x1
            f1 = Avx2.Permute4x64(Avx.Blend(Avx.Blend(a, b, 0b1001), c, 0b0100), 0b10_11_00_01).As<double, T>(); // y1 y0 y3 y2
            f2 = Avx2.Permute4x64(Avx.Blend(Avx.Blend(a, b, 0b0010), c, 0b1001), 0b11_00_01_10).As<double, T>(); // z2 z1 z0 z3
        }
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static void Store3<T>(Vector256<T> f0, Vector256<T> f1, Vector256<T> f2, ref T column, nuint row)
    {
        if (Unsafe.SizeOf<T>() == 4)
        {
            ref float d = ref Unsafe.As<T, float>(ref column);
            var x = Avx2.PermuteVar8x32(f0.AsSingle(), Permute3X); // the permutes of Load3, inverted
            var y = Avx2.PermuteVar8x32(f1.AsSingle(), Unpermute3Y);
            var z = Avx2.PermuteVar8x32(f2.AsSingle(), Permute3Z);
            Avx.Blend(Avx.Blend(x, y, 0b1001_0010), z, 0b0010_0100).StoreUnsafe(ref d, row * 3);
            Avx.Blend(Avx.Blend(x, y, 0b0010_0100), z, 0b0100_1001).StoreUnsafe(ref d, row * 3 + 8);
            Avx.Blend(Avx.Blend(x, y, 0b0100_1001), z, 0b1001_0010).StoreUnsafe(ref d, row * 3 + 16);
        }
        else
        {
            ref double d = ref Unsafe.As<T, double>(ref column);
            var x = Avx2.Permute4x64(f0.AsDouble(), 0b01_10_11_00); // each permute of Load3 is its own inverse
            var y = Avx2.Permute4x64(f1.AsDouble(), 0b10_11_00_01);
            var z = Avx2.Permute4x64(f2.AsDouble(), 0b11_00_01_10);
            Avx.Blend(Avx.Blend(x, y, 0b0010), z, 0b0100).StoreUnsafe(ref d, row * 3);
            Avx.Blend(Avx.Blend(y, z, 0b0010), x, 0b0100).StoreUnsafe(ref d, row * 3 + 4);
            Avx.Blend(Avx.Blend(z, x, 0b0010), y, 0b0100).StoreUnsafe(ref d, row * 3 + 8);
        }
    }

    // Vectors of literals: constants of the compiled code, no static to initialize under Native AOT (see Masks).
    internal static Vector256<int> Permute3X { [MethodImpl(MethodImplOptions.AggressiveInlining)] get => Vector256.Create(0, 3, 6, 1, 4, 7, 2, 5); } // its own inverse
    internal static Vector256<int> Permute3Y { [MethodImpl(MethodImplOptions.AggressiveInlining)] get => Vector256.Create(1, 4, 7, 2, 5, 0, 3, 6); }
    internal static Vector256<int> Unpermute3Y { [MethodImpl(MethodImplOptions.AggressiveInlining)] get => Vector256.Create(5, 0, 3, 6, 1, 4, 7, 2); }
    internal static Vector256<int> Permute3Z { [MethodImpl(MethodImplOptions.AggressiveInlining)] get => Vector256.Create(2, 5, 0, 3, 6, 1, 4, 7); } // its own inverse

    // Four fields: a 4 x 4 transpose (per 128-bit half for 4-byte lanes).

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static void Load4<T>(ref T column, nuint row, out Vector256<T> f0, out Vector256<T> f1, out Vector256<T> f2, out Vector256<T> f3)
    {
        if (Unsafe.SizeOf<T>() == 4 && Avx512F.VL.IsSupported)
        {
            ref float s = ref Unsafe.As<T, float>(ref column);
            var r0 = Vector256.LoadUnsafe(ref s, row * 4);      // rows 0 1
            var r1 = Vector256.LoadUnsafe(ref s, row * 4 + 8);  // rows 2 3
            var r2 = Vector256.LoadUnsafe(ref s, row * 4 + 16); // rows 4 5
            var r3 = Vector256.LoadUnsafe(ref s, row * 4 + 24); // rows 6 7
            var xy0 = Avx512F.VL.PermuteVar8x32x2(r0, Tables256.Load4XY, r1); // x0 x1 x2 x3 y0 y1 y2 y3
            var zw0 = Avx512F.VL.PermuteVar8x32x2(r0, Tables256.Load4ZW, r1); // z0 z1 z2 z3 w0 w1 w2 w3
            var xy1 = Avx512F.VL.PermuteVar8x32x2(r2, Tables256.Load4XY, r3); // x4 .. x7 y4 .. y7
            var zw1 = Avx512F.VL.PermuteVar8x32x2(r2, Tables256.Load4ZW, r3);
            f0 = Avx512F.VL.PermuteVar8x32x2(xy0, Tables256.Halves0, xy1).As<float, T>(); // the low halves
            f1 = Avx512F.VL.PermuteVar8x32x2(xy0, Tables256.Halves1, xy1).As<float, T>(); // the high halves
            f2 = Avx512F.VL.PermuteVar8x32x2(zw0, Tables256.Halves0, zw1).As<float, T>();
            f3 = Avx512F.VL.PermuteVar8x32x2(zw0, Tables256.Halves1, zw1).As<float, T>();
            return;
        }
        if (Unsafe.SizeOf<T>() == 4)
        {
            ref float s = ref Unsafe.As<T, float>(ref column);
            var r0 = Vector256.LoadUnsafe(ref s, row * 4);      // row 0 | row 1
            var r1 = Vector256.LoadUnsafe(ref s, row * 4 + 8);  // row 2 | row 3
            var r2 = Vector256.LoadUnsafe(ref s, row * 4 + 16); // row 4 | row 5
            var r3 = Vector256.LoadUnsafe(ref s, row * 4 + 24); // row 6 | row 7
            var q0 = Avx.Permute2x128(r0, r2, 0x20); // row 0 | row 4
            var q1 = Avx.Permute2x128(r0, r2, 0x31); // row 1 | row 5
            var q2 = Avx.Permute2x128(r1, r3, 0x20); // row 2 | row 6
            var q3 = Avx.Permute2x128(r1, r3, 0x31); // row 3 | row 7
            var t0 = Avx.UnpackLow(q0, q1);  // x0 x1 y0 y1 | x4 x5 y4 y5
            var t1 = Avx.UnpackHigh(q0, q1); // z0 z1 w0 w1 | z4 z5 w4 w5
            var t2 = Avx.UnpackLow(q2, q3);
            var t3 = Avx.UnpackHigh(q2, q3);
            f0 = Avx.Shuffle(t0, t2, 0b01_00_01_00).As<float, T>();
            f1 = Avx.Shuffle(t0, t2, 0b11_10_11_10).As<float, T>();
            f2 = Avx.Shuffle(t1, t3, 0b01_00_01_00).As<float, T>();
            f3 = Avx.Shuffle(t1, t3, 0b11_10_11_10).As<float, T>();
        }
        else
        {
            ref double s = ref Unsafe.As<T, double>(ref column);
            var a = Vector256.LoadUnsafe(ref s, row * 4);
            var b = Vector256.LoadUnsafe(ref s, row * 4 + 4);
            var c = Vector256.LoadUnsafe(ref s, row * 4 + 8);
            var d = Vector256.LoadUnsafe(ref s, row * 4 + 12);
            var t0 = Avx.UnpackLow(a, b);  // x0 x1 | z0 z1
            var t1 = Avx.UnpackHigh(a, b); // y0 y1 | w0 w1
            var t2 = Avx.UnpackLow(c, d);
            var t3 = Avx.UnpackHigh(c, d);
            f0 = Avx.Permute2x128(t0, t2, 0x20).As<double, T>();
            f1 = Avx.Permute2x128(t1, t3, 0x20).As<double, T>();
            f2 = Avx.Permute2x128(t0, t2, 0x31).As<double, T>();
            f3 = Avx.Permute2x128(t1, t3, 0x31).As<double, T>();
        }
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static void Store4<T>(Vector256<T> f0, Vector256<T> f1, Vector256<T> f2, Vector256<T> f3, ref T column, nuint row)
    {
        if (Unsafe.SizeOf<T>() == 4 && Avx512F.VL.IsSupported)
        {
            ref float d = ref Unsafe.As<T, float>(ref column);
            // Load4's steps backwards: each field's halves joined (xy of rows 0-3 | 4-7), then the rows interleaved
            var xy0 = Avx512F.VL.PermuteVar8x32x2(f0.AsSingle(), Tables256.Halves0, f1.AsSingle()); // x0..x3 y0..y3
            var xy1 = Avx512F.VL.PermuteVar8x32x2(f0.AsSingle(), Tables256.Halves1, f1.AsSingle()); // x4..x7 y4..y7
            var zw0 = Avx512F.VL.PermuteVar8x32x2(f2.AsSingle(), Tables256.Halves0, f3.AsSingle());
            var zw1 = Avx512F.VL.PermuteVar8x32x2(f2.AsSingle(), Tables256.Halves1, f3.AsSingle());
            Avx512F.VL.PermuteVar8x32x2(xy0, Tables256.Store4Low, zw0).StoreUnsafe(ref d, row * 4);
            Avx512F.VL.PermuteVar8x32x2(xy0, Tables256.Store4High, zw0).StoreUnsafe(ref d, row * 4 + 8);
            Avx512F.VL.PermuteVar8x32x2(xy1, Tables256.Store4Low, zw1).StoreUnsafe(ref d, row * 4 + 16);
            Avx512F.VL.PermuteVar8x32x2(xy1, Tables256.Store4High, zw1).StoreUnsafe(ref d, row * 4 + 24);
            return;
        }
        if (Unsafe.SizeOf<T>() == 4)
        {
            ref float d = ref Unsafe.As<T, float>(ref column);
            var t0 = Avx.UnpackLow(f0.AsSingle(), f1.AsSingle());  // x0 y0 x1 y1 | x4 y4 x5 y5
            var t1 = Avx.UnpackHigh(f0.AsSingle(), f1.AsSingle()); // x2 y2 x3 y3 | x6 y6 x7 y7
            var t2 = Avx.UnpackLow(f2.AsSingle(), f3.AsSingle());
            var t3 = Avx.UnpackHigh(f2.AsSingle(), f3.AsSingle());
            var q0 = Avx.Shuffle(t0, t2, 0b01_00_01_00); // row 0 | row 4
            var q1 = Avx.Shuffle(t0, t2, 0b11_10_11_10); // row 1 | row 5
            var q2 = Avx.Shuffle(t1, t3, 0b01_00_01_00); // row 2 | row 6
            var q3 = Avx.Shuffle(t1, t3, 0b11_10_11_10); // row 3 | row 7
            Avx.Permute2x128(q0, q1, 0x20).StoreUnsafe(ref d, row * 4);
            Avx.Permute2x128(q2, q3, 0x20).StoreUnsafe(ref d, row * 4 + 8);
            Avx.Permute2x128(q0, q1, 0x31).StoreUnsafe(ref d, row * 4 + 16);
            Avx.Permute2x128(q2, q3, 0x31).StoreUnsafe(ref d, row * 4 + 24);
        }
        else
        {
            ref double d = ref Unsafe.As<T, double>(ref column);
            var t0 = Avx.Permute2x128(f0.AsDouble(), f2.AsDouble(), 0x20); // x0 x1 | z0 z1
            var t2 = Avx.Permute2x128(f0.AsDouble(), f2.AsDouble(), 0x31); // x2 x3 | z2 z3
            var t1 = Avx.Permute2x128(f1.AsDouble(), f3.AsDouble(), 0x20);
            var t3 = Avx.Permute2x128(f1.AsDouble(), f3.AsDouble(), 0x31);
            Avx.UnpackLow(t0, t1).StoreUnsafe(ref d, row * 4);
            Avx.UnpackHigh(t0, t1).StoreUnsafe(ref d, row * 4 + 4);
            Avx.UnpackLow(t2, t3).StoreUnsafe(ref d, row * 4 + 8);
            Avx.UnpackHigh(t2, t3).StoreUnsafe(ref d, row * 4 + 12);
        }
    }

    // ---------------- 512 bits (AVX-512F): two-source permutes (vpermt2ps / vpermt2pd) ----------------
    // Index tables are vectors of literals (Tables32 / Tables64 at the end of the file), one set per lane size.

    /// <summary>The two fields of <c>Vector512&lt;T&gt;.Count</c> rows from <paramref name="row"/> of a column of 2-field structs.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static void Load2<T>(ref T column, nuint row, out Vector512<T> f0, out Vector512<T> f1)
    {
        if (Unsafe.SizeOf<T>() == 4)
        {
            ref float s = ref Unsafe.As<T, float>(ref column);
            var a = Vector512.LoadUnsafe(ref s, row * 2);
            var b = Vector512.LoadUnsafe(ref s, row * 2 + 16);
            f0 = Avx512F.PermuteVar16x32x2(a, Tables32.Load2A, b).As<float, T>();
            f1 = Avx512F.PermuteVar16x32x2(a, Tables32.Load2B, b).As<float, T>();
        }
        else
        {
            ref double s = ref Unsafe.As<T, double>(ref column);
            var a = Vector512.LoadUnsafe(ref s, row * 2);
            var b = Vector512.LoadUnsafe(ref s, row * 2 + 8);
            f0 = Avx512F.PermuteVar8x64x2(a, Tables64.Load2A, b).As<double, T>();
            f1 = Avx512F.PermuteVar8x64x2(a, Tables64.Load2B, b).As<double, T>();
        }
    }

    /// <summary>Writes the two fields back to <c>Vector512&lt;T&gt;.Count</c> rows from <paramref name="row"/>.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static void Store2<T>(Vector512<T> f0, Vector512<T> f1, ref T column, nuint row)
    {
        if (Unsafe.SizeOf<T>() == 4)
        {
            ref float d = ref Unsafe.As<T, float>(ref column);
            Avx512F.PermuteVar16x32x2(f0.AsSingle(), Tables32.Store2A, f1.AsSingle()).StoreUnsafe(ref d, row * 2);
            Avx512F.PermuteVar16x32x2(f0.AsSingle(), Tables32.Store2B, f1.AsSingle()).StoreUnsafe(ref d, row * 2 + 16);
        }
        else
        {
            ref double d = ref Unsafe.As<T, double>(ref column);
            Avx512F.PermuteVar8x64x2(f0.AsDouble(), Tables64.Store2A, f1.AsDouble()).StoreUnsafe(ref d, row * 2);
            Avx512F.PermuteVar8x64x2(f0.AsDouble(), Tables64.Store2B, f1.AsDouble()).StoreUnsafe(ref d, row * 2 + 8);
        }
    }

    /// <summary>The three fields of <c>Vector512&lt;T&gt;.Count</c> rows from <paramref name="row"/> of a column of 3-field structs.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static void Load3<T>(ref T column, nuint row, out Vector512<T> f0, out Vector512<T> f1, out Vector512<T> f2)
    {
        // Each field: a permute of the first two vectors, then one that takes the third's elements into it.
        if (Unsafe.SizeOf<T>() == 4)
        {
            ref float s = ref Unsafe.As<T, float>(ref column);
            var a = Vector512.LoadUnsafe(ref s, row * 3);
            var b = Vector512.LoadUnsafe(ref s, row * 3 + 16);
            var c = Vector512.LoadUnsafe(ref s, row * 3 + 32);
            f0 = Avx512F.PermuteVar16x32x2(Avx512F.PermuteVar16x32x2(a, Tables32.Load3A, b), Tables32.Load3B, c).As<float, T>();
            f1 = Avx512F.PermuteVar16x32x2(Avx512F.PermuteVar16x32x2(a, Tables32.Load3C, b), Tables32.Load3D, c).As<float, T>();
            f2 = Avx512F.PermuteVar16x32x2(Avx512F.PermuteVar16x32x2(a, Tables32.Load3E, b), Tables32.Load3F, c).As<float, T>();
        }
        else
        {
            ref double s = ref Unsafe.As<T, double>(ref column);
            var a = Vector512.LoadUnsafe(ref s, row * 3);
            var b = Vector512.LoadUnsafe(ref s, row * 3 + 8);
            var c = Vector512.LoadUnsafe(ref s, row * 3 + 16);
            f0 = Avx512F.PermuteVar8x64x2(Avx512F.PermuteVar8x64x2(a, Tables64.Load3A, b), Tables64.Load3B, c).As<double, T>();
            f1 = Avx512F.PermuteVar8x64x2(Avx512F.PermuteVar8x64x2(a, Tables64.Load3C, b), Tables64.Load3D, c).As<double, T>();
            f2 = Avx512F.PermuteVar8x64x2(Avx512F.PermuteVar8x64x2(a, Tables64.Load3E, b), Tables64.Load3F, c).As<double, T>();
        }
    }

    /// <summary>Writes the three fields back to <c>Vector512&lt;T&gt;.Count</c> rows from <paramref name="row"/>.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static void Store3<T>(Vector512<T> f0, Vector512<T> f1, Vector512<T> f2, ref T column, nuint row)
    {
        if (Unsafe.SizeOf<T>() == 4)
        {
            ref float d = ref Unsafe.As<T, float>(ref column);
            Vector512<float> x = f0.AsSingle(), y = f1.AsSingle(), z = f2.AsSingle();
            Avx512F.PermuteVar16x32x2(Avx512F.PermuteVar16x32x2(x, Tables32.Store3A, y), Tables32.Store3B, z).StoreUnsafe(ref d, row * 3);
            Avx512F.PermuteVar16x32x2(Avx512F.PermuteVar16x32x2(x, Tables32.Store3C, y), Tables32.Store3D, z).StoreUnsafe(ref d, row * 3 + 16);
            Avx512F.PermuteVar16x32x2(Avx512F.PermuteVar16x32x2(x, Tables32.Store3E, y), Tables32.Store3F, z).StoreUnsafe(ref d, row * 3 + 32);
        }
        else
        {
            ref double d = ref Unsafe.As<T, double>(ref column);
            Vector512<double> x = f0.AsDouble(), y = f1.AsDouble(), z = f2.AsDouble();
            Avx512F.PermuteVar8x64x2(Avx512F.PermuteVar8x64x2(x, Tables64.Store3A, y), Tables64.Store3B, z).StoreUnsafe(ref d, row * 3);
            Avx512F.PermuteVar8x64x2(Avx512F.PermuteVar8x64x2(x, Tables64.Store3C, y), Tables64.Store3D, z).StoreUnsafe(ref d, row * 3 + 8);
            Avx512F.PermuteVar8x64x2(Avx512F.PermuteVar8x64x2(x, Tables64.Store3E, y), Tables64.Store3F, z).StoreUnsafe(ref d, row * 3 + 16);
        }
    }

    /// <summary>The four fields of <c>Vector512&lt;T&gt;.Count</c> rows from <paramref name="row"/> of a column of 4-field structs.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static void Load4<T>(ref T column, nuint row, out Vector512<T> f0, out Vector512<T> f1, out Vector512<T> f2, out Vector512<T> f3)
    {
        // Two rounds: the first two vectors to (x y) and (z w) halves of their rows, the same for the last two, then
        // the halves of both joined per field.
        if (Unsafe.SizeOf<T>() == 4)
        {
            ref float s = ref Unsafe.As<T, float>(ref column);
            var a = Vector512.LoadUnsafe(ref s, row * 4);
            var b = Vector512.LoadUnsafe(ref s, row * 4 + 16);
            var c = Vector512.LoadUnsafe(ref s, row * 4 + 32);
            var d = Vector512.LoadUnsafe(ref s, row * 4 + 48);
            var xy0 = Avx512F.PermuteVar16x32x2(a, Tables32.Load4A, b);
            var zw0 = Avx512F.PermuteVar16x32x2(a, Tables32.Load4B, b);
            var xy1 = Avx512F.PermuteVar16x32x2(c, Tables32.Load4A, d);
            var zw1 = Avx512F.PermuteVar16x32x2(c, Tables32.Load4B, d);
            f0 = Avx512F.PermuteVar16x32x2(xy0, Tables32.Load4C, xy1).As<float, T>();
            f1 = Avx512F.PermuteVar16x32x2(xy0, Tables32.Load4D, xy1).As<float, T>();
            f2 = Avx512F.PermuteVar16x32x2(zw0, Tables32.Load4C, zw1).As<float, T>();
            f3 = Avx512F.PermuteVar16x32x2(zw0, Tables32.Load4D, zw1).As<float, T>();
        }
        else
        {
            ref double s = ref Unsafe.As<T, double>(ref column);
            var a = Vector512.LoadUnsafe(ref s, row * 4);
            var b = Vector512.LoadUnsafe(ref s, row * 4 + 8);
            var c = Vector512.LoadUnsafe(ref s, row * 4 + 16);
            var d = Vector512.LoadUnsafe(ref s, row * 4 + 24);
            var xy0 = Avx512F.PermuteVar8x64x2(a, Tables64.Load4A, b);
            var zw0 = Avx512F.PermuteVar8x64x2(a, Tables64.Load4B, b);
            var xy1 = Avx512F.PermuteVar8x64x2(c, Tables64.Load4A, d);
            var zw1 = Avx512F.PermuteVar8x64x2(c, Tables64.Load4B, d);
            f0 = Avx512F.PermuteVar8x64x2(xy0, Tables64.Load4C, xy1).As<double, T>();
            f1 = Avx512F.PermuteVar8x64x2(xy0, Tables64.Load4D, xy1).As<double, T>();
            f2 = Avx512F.PermuteVar8x64x2(zw0, Tables64.Load4C, zw1).As<double, T>();
            f3 = Avx512F.PermuteVar8x64x2(zw0, Tables64.Load4D, zw1).As<double, T>();
        }
    }

    /// <summary>Writes the four fields back to <c>Vector512&lt;T&gt;.Count</c> rows from <paramref name="row"/>.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static void Store4<T>(Vector512<T> f0, Vector512<T> f1, Vector512<T> f2, Vector512<T> f3, ref T column, nuint row)
    {
        if (Unsafe.SizeOf<T>() == 4)
        {
            ref float d = ref Unsafe.As<T, float>(ref column);
            Vector512<float> x = f0.AsSingle(), y = f1.AsSingle(), z = f2.AsSingle(), w = f3.AsSingle();
            var xy0 = Avx512F.PermuteVar16x32x2(x, Tables32.Store4A, y);
            var xy1 = Avx512F.PermuteVar16x32x2(x, Tables32.Store4B, y);
            var zw0 = Avx512F.PermuteVar16x32x2(z, Tables32.Store4A, w);
            var zw1 = Avx512F.PermuteVar16x32x2(z, Tables32.Store4B, w);
            Avx512F.PermuteVar16x32x2(xy0, Tables32.Store4C, zw0).StoreUnsafe(ref d, row * 4);
            Avx512F.PermuteVar16x32x2(xy0, Tables32.Store4D, zw0).StoreUnsafe(ref d, row * 4 + 16);
            Avx512F.PermuteVar16x32x2(xy1, Tables32.Store4C, zw1).StoreUnsafe(ref d, row * 4 + 32);
            Avx512F.PermuteVar16x32x2(xy1, Tables32.Store4D, zw1).StoreUnsafe(ref d, row * 4 + 48);
        }
        else
        {
            ref double d = ref Unsafe.As<T, double>(ref column);
            Vector512<double> x = f0.AsDouble(), y = f1.AsDouble(), z = f2.AsDouble(), w = f3.AsDouble();
            var xy0 = Avx512F.PermuteVar8x64x2(x, Tables64.Store4A, y);
            var xy1 = Avx512F.PermuteVar8x64x2(x, Tables64.Store4B, y);
            var zw0 = Avx512F.PermuteVar8x64x2(z, Tables64.Store4A, w);
            var zw1 = Avx512F.PermuteVar8x64x2(z, Tables64.Store4B, w);
            Avx512F.PermuteVar8x64x2(xy0, Tables64.Store4C, zw0).StoreUnsafe(ref d, row * 4);
            Avx512F.PermuteVar8x64x2(xy0, Tables64.Store4D, zw0).StoreUnsafe(ref d, row * 4 + 8);
            Avx512F.PermuteVar8x64x2(xy1, Tables64.Store4C, zw1).StoreUnsafe(ref d, row * 4 + 16);
            Avx512F.PermuteVar8x64x2(xy1, Tables64.Store4D, zw1).StoreUnsafe(ref d, row * 4 + 24);
        }
    }

    // The permute indices of the 512-bit forms (16 lanes of 4 bytes, 8 of 8). In a two-source permute, index i < lanes
    // takes lane i of the first vector, lanes + i lane i of the second. Load2: field f of row j is element 2j + f.
    // Store2: element q is field q % 2 of row q / 2. Load3, per field f: the first permute takes the elements 3j + f of
    // the first two vectors, the second keeps them and takes those of the third; Store3, per output vector k, the
    // reverse (fields 0 and 1 first, then field 2). Load4: split two vectors into x / y and z / w halves, then join the
    // halves of two such vectors per field; Store4: interleave x with y and z with w, then the pairs into rows.
    // Each table is a vector of literals, a constant of the compiled code: no static to initialize, which a static
    // readonly vector built at run time would need under Native AOT (a class-initialization check on every iteration
    // of the loop, and the loop's vectors spilled around it).
    /// <summary>
    /// The index vectors of the 256-bit two-source permutes (AVX-512VL): an index below the lane count picks from the
    /// first source, one at or above it from the second. Literals, as Tables32's (no class-initialization check).
    /// </summary>
    internal static class Tables256
    {
        public static Vector256<int> Even32 { [MethodImpl(MethodImplOptions.AggressiveInlining)] get => Vector256.Create(0, 2, 4, 6, 8, 10, 12, 14); }
        public static Vector256<int> Odd32 { [MethodImpl(MethodImplOptions.AggressiveInlining)] get => Vector256.Create(1, 3, 5, 7, 9, 11, 13, 15); }
        public static Vector256<int> ZipLow32 { [MethodImpl(MethodImplOptions.AggressiveInlining)] get => Vector256.Create(0, 8, 1, 9, 2, 10, 3, 11); }
        public static Vector256<int> ZipHigh32 { [MethodImpl(MethodImplOptions.AggressiveInlining)] get => Vector256.Create(4, 12, 5, 13, 6, 14, 7, 15); }
        public static Vector256<long> Even64 { [MethodImpl(MethodImplOptions.AggressiveInlining)] get => Vector256.Create(0L, 2, 4, 6); }
        public static Vector256<long> Odd64 { [MethodImpl(MethodImplOptions.AggressiveInlining)] get => Vector256.Create(1L, 3, 5, 7); }
        public static Vector256<long> ZipLow64 { [MethodImpl(MethodImplOptions.AggressiveInlining)] get => Vector256.Create(0L, 4, 1, 5); }
        public static Vector256<long> ZipHigh64 { [MethodImpl(MethodImplOptions.AggressiveInlining)] get => Vector256.Create(2L, 6, 3, 7); }
        // Four fields: rows 0-1 (a) and 2-3 (b) -> x0 x1 x2 x3 y0 y1 y2 y3 and z0 .. z3 w0 .. w3
        public static Vector256<int> Load4XY { [MethodImpl(MethodImplOptions.AggressiveInlining)] get => Vector256.Create(0, 4, 8, 12, 1, 5, 9, 13); }
        public static Vector256<int> Load4ZW { [MethodImpl(MethodImplOptions.AggressiveInlining)] get => Vector256.Create(2, 6, 10, 14, 3, 7, 11, 15); }
        // The low halves of two vectors, and the high ones
        public static Vector256<int> Halves0 { [MethodImpl(MethodImplOptions.AggressiveInlining)] get => Vector256.Create(0, 1, 2, 3, 8, 9, 10, 11); }
        public static Vector256<int> Halves1 { [MethodImpl(MethodImplOptions.AggressiveInlining)] get => Vector256.Create(4, 5, 6, 7, 12, 13, 14, 15); }
        // xy (x0..x3 y0..y3) and zw -> rows 0 1 and rows 2 3
        public static Vector256<int> Store4Low { [MethodImpl(MethodImplOptions.AggressiveInlining)] get => Vector256.Create(0, 4, 8, 12, 1, 5, 9, 13); }
        public static Vector256<int> Store4High { [MethodImpl(MethodImplOptions.AggressiveInlining)] get => Vector256.Create(2, 6, 10, 14, 3, 7, 11, 15); }
    }

    internal static class Tables32
    {
        public static Vector512<int> Load2A { [MethodImpl(MethodImplOptions.AggressiveInlining)] get => Vector512.Create(0, 2, 4, 6, 8, 10, 12, 14, 16, 18, 20, 22, 24, 26, 28, 30); }
        public static Vector512<int> Load2B { [MethodImpl(MethodImplOptions.AggressiveInlining)] get => Vector512.Create(1, 3, 5, 7, 9, 11, 13, 15, 17, 19, 21, 23, 25, 27, 29, 31); }
        public static Vector512<int> Store2A { [MethodImpl(MethodImplOptions.AggressiveInlining)] get => Vector512.Create(0, 16, 1, 17, 2, 18, 3, 19, 4, 20, 5, 21, 6, 22, 7, 23); }
        public static Vector512<int> Store2B { [MethodImpl(MethodImplOptions.AggressiveInlining)] get => Vector512.Create(8, 24, 9, 25, 10, 26, 11, 27, 12, 28, 13, 29, 14, 30, 15, 31); }
        public static Vector512<int> Load3A { [MethodImpl(MethodImplOptions.AggressiveInlining)] get => Vector512.Create(0, 3, 6, 9, 12, 15, 18, 21, 24, 27, 30, 0, 0, 0, 0, 0); }
        public static Vector512<int> Load3B { [MethodImpl(MethodImplOptions.AggressiveInlining)] get => Vector512.Create(0, 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 17, 20, 23, 26, 29); }
        public static Vector512<int> Load3C { [MethodImpl(MethodImplOptions.AggressiveInlining)] get => Vector512.Create(1, 4, 7, 10, 13, 16, 19, 22, 25, 28, 31, 0, 0, 0, 0, 0); }
        public static Vector512<int> Load3D { [MethodImpl(MethodImplOptions.AggressiveInlining)] get => Vector512.Create(0, 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 18, 21, 24, 27, 30); }
        public static Vector512<int> Load3E { [MethodImpl(MethodImplOptions.AggressiveInlining)] get => Vector512.Create(2, 5, 8, 11, 14, 17, 20, 23, 26, 29, 0, 0, 0, 0, 0, 0); }
        public static Vector512<int> Load3F { [MethodImpl(MethodImplOptions.AggressiveInlining)] get => Vector512.Create(0, 1, 2, 3, 4, 5, 6, 7, 8, 9, 16, 19, 22, 25, 28, 31); }
        public static Vector512<int> Store3A { [MethodImpl(MethodImplOptions.AggressiveInlining)] get => Vector512.Create(0, 16, 0, 1, 17, 0, 2, 18, 0, 3, 19, 0, 4, 20, 0, 5); }
        public static Vector512<int> Store3B { [MethodImpl(MethodImplOptions.AggressiveInlining)] get => Vector512.Create(0, 1, 16, 3, 4, 17, 6, 7, 18, 9, 10, 19, 12, 13, 20, 15); }
        public static Vector512<int> Store3C { [MethodImpl(MethodImplOptions.AggressiveInlining)] get => Vector512.Create(21, 0, 6, 22, 0, 7, 23, 0, 8, 24, 0, 9, 25, 0, 10, 26); }
        public static Vector512<int> Store3D { [MethodImpl(MethodImplOptions.AggressiveInlining)] get => Vector512.Create(0, 21, 2, 3, 22, 5, 6, 23, 8, 9, 24, 11, 12, 25, 14, 15); }
        public static Vector512<int> Store3E { [MethodImpl(MethodImplOptions.AggressiveInlining)] get => Vector512.Create(0, 11, 27, 0, 12, 28, 0, 13, 29, 0, 14, 30, 0, 15, 31, 0); }
        public static Vector512<int> Store3F { [MethodImpl(MethodImplOptions.AggressiveInlining)] get => Vector512.Create(26, 1, 2, 27, 4, 5, 28, 7, 8, 29, 10, 11, 30, 13, 14, 31); }
        public static Vector512<int> Load4A { [MethodImpl(MethodImplOptions.AggressiveInlining)] get => Vector512.Create(0, 4, 8, 12, 16, 20, 24, 28, 1, 5, 9, 13, 17, 21, 25, 29); }
        public static Vector512<int> Load4B { [MethodImpl(MethodImplOptions.AggressiveInlining)] get => Vector512.Create(2, 6, 10, 14, 18, 22, 26, 30, 3, 7, 11, 15, 19, 23, 27, 31); }
        public static Vector512<int> Load4C { [MethodImpl(MethodImplOptions.AggressiveInlining)] get => Vector512.Create(0, 1, 2, 3, 4, 5, 6, 7, 16, 17, 18, 19, 20, 21, 22, 23); }
        public static Vector512<int> Load4D { [MethodImpl(MethodImplOptions.AggressiveInlining)] get => Vector512.Create(8, 9, 10, 11, 12, 13, 14, 15, 24, 25, 26, 27, 28, 29, 30, 31); }
        public static Vector512<int> Store4A { [MethodImpl(MethodImplOptions.AggressiveInlining)] get => Vector512.Create(0, 16, 1, 17, 2, 18, 3, 19, 4, 20, 5, 21, 6, 22, 7, 23); }
        public static Vector512<int> Store4B { [MethodImpl(MethodImplOptions.AggressiveInlining)] get => Vector512.Create(8, 24, 9, 25, 10, 26, 11, 27, 12, 28, 13, 29, 14, 30, 15, 31); }
        public static Vector512<int> Store4C { [MethodImpl(MethodImplOptions.AggressiveInlining)] get => Vector512.Create(0, 1, 16, 17, 2, 3, 18, 19, 4, 5, 20, 21, 6, 7, 22, 23); }
        public static Vector512<int> Store4D { [MethodImpl(MethodImplOptions.AggressiveInlining)] get => Vector512.Create(8, 9, 24, 25, 10, 11, 26, 27, 12, 13, 28, 29, 14, 15, 30, 31); }
    }

    internal static class Tables64
    {
        public static Vector512<long> Load2A { [MethodImpl(MethodImplOptions.AggressiveInlining)] get => Vector512.Create(0L, 2, 4, 6, 8, 10, 12, 14); }
        public static Vector512<long> Load2B { [MethodImpl(MethodImplOptions.AggressiveInlining)] get => Vector512.Create(1L, 3, 5, 7, 9, 11, 13, 15); }
        public static Vector512<long> Store2A { [MethodImpl(MethodImplOptions.AggressiveInlining)] get => Vector512.Create(0L, 8, 1, 9, 2, 10, 3, 11); }
        public static Vector512<long> Store2B { [MethodImpl(MethodImplOptions.AggressiveInlining)] get => Vector512.Create(4L, 12, 5, 13, 6, 14, 7, 15); }
        public static Vector512<long> Load3A { [MethodImpl(MethodImplOptions.AggressiveInlining)] get => Vector512.Create(0L, 3, 6, 9, 12, 15, 0, 0); }
        public static Vector512<long> Load3B { [MethodImpl(MethodImplOptions.AggressiveInlining)] get => Vector512.Create(0L, 1, 2, 3, 4, 5, 10, 13); }
        public static Vector512<long> Load3C { [MethodImpl(MethodImplOptions.AggressiveInlining)] get => Vector512.Create(1L, 4, 7, 10, 13, 0, 0, 0); }
        public static Vector512<long> Load3D { [MethodImpl(MethodImplOptions.AggressiveInlining)] get => Vector512.Create(0L, 1, 2, 3, 4, 8, 11, 14); }
        public static Vector512<long> Load3E { [MethodImpl(MethodImplOptions.AggressiveInlining)] get => Vector512.Create(2L, 5, 8, 11, 14, 0, 0, 0); }
        public static Vector512<long> Load3F { [MethodImpl(MethodImplOptions.AggressiveInlining)] get => Vector512.Create(0L, 1, 2, 3, 4, 9, 12, 15); }
        public static Vector512<long> Store3A { [MethodImpl(MethodImplOptions.AggressiveInlining)] get => Vector512.Create(0L, 8, 0, 1, 9, 0, 2, 10); }
        public static Vector512<long> Store3B { [MethodImpl(MethodImplOptions.AggressiveInlining)] get => Vector512.Create(0L, 1, 8, 3, 4, 9, 6, 7); }
        public static Vector512<long> Store3C { [MethodImpl(MethodImplOptions.AggressiveInlining)] get => Vector512.Create(0L, 3, 11, 0, 4, 12, 0, 5); }
        public static Vector512<long> Store3D { [MethodImpl(MethodImplOptions.AggressiveInlining)] get => Vector512.Create(10L, 1, 2, 11, 4, 5, 12, 7); }
        public static Vector512<long> Store3E { [MethodImpl(MethodImplOptions.AggressiveInlining)] get => Vector512.Create(13L, 0, 6, 14, 0, 7, 15, 0); }
        public static Vector512<long> Store3F { [MethodImpl(MethodImplOptions.AggressiveInlining)] get => Vector512.Create(0L, 13, 2, 3, 14, 5, 6, 15); }
        public static Vector512<long> Load4A { [MethodImpl(MethodImplOptions.AggressiveInlining)] get => Vector512.Create(0L, 4, 8, 12, 1, 5, 9, 13); }
        public static Vector512<long> Load4B { [MethodImpl(MethodImplOptions.AggressiveInlining)] get => Vector512.Create(2L, 6, 10, 14, 3, 7, 11, 15); }
        public static Vector512<long> Load4C { [MethodImpl(MethodImplOptions.AggressiveInlining)] get => Vector512.Create(0L, 1, 2, 3, 8, 9, 10, 11); }
        public static Vector512<long> Load4D { [MethodImpl(MethodImplOptions.AggressiveInlining)] get => Vector512.Create(4L, 5, 6, 7, 12, 13, 14, 15); }
        public static Vector512<long> Store4A { [MethodImpl(MethodImplOptions.AggressiveInlining)] get => Vector512.Create(0L, 8, 1, 9, 2, 10, 3, 11); }
        public static Vector512<long> Store4B { [MethodImpl(MethodImplOptions.AggressiveInlining)] get => Vector512.Create(4L, 12, 5, 13, 6, 14, 7, 15); }
        public static Vector512<long> Store4C { [MethodImpl(MethodImplOptions.AggressiveInlining)] get => Vector512.Create(0L, 1, 8, 9, 2, 3, 10, 11); }
        public static Vector512<long> Store4D { [MethodImpl(MethodImplOptions.AggressiveInlining)] get => Vector512.Create(4L, 5, 12, 13, 6, 7, 14, 15); }
    }
}
