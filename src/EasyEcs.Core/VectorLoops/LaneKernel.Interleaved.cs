using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Runtime.Intrinsics;
using System.Runtime.Intrinsics.Arm;
using System.Runtime.Intrinsics.X86;

namespace EasyEcs;

// The lane kernel's components of several fields (docs/plans/designs/lane-kernel.md, "Shape 7"): Interleaved's
// deinterleaving loads and interleaving stores as lane members, and the widths that have them. Generated code only.

/// <summary>
/// The index vectors of Interleaved's permutes, by the load or store they serve (<see cref="ILane{TSelf,T}.Shuffle"/>):
/// a walk reads each into a local before its loop and passes it to <c>Load2</c>-<c>4</c> / <c>Store2</c>-<c>4</c>.
/// </summary>
/// <remarks>
/// Read inside the loop, as Interleaved's own loads and stores read them, the walk's loop loaded each from memory
/// every vector (FusionBenchmark's Regenerate: four loads more a vector than the emitted loop, which holds them in
/// registers): constants the JIT does not hoist out of a walk's loop, as package F's broadcasts.
/// </remarks>
[EditorBrowsable(EditorBrowsableState.Never)]
public static class LaneShuffle
{
#pragma warning disable CS1591 // each is the index vector of its operation, A first
    public const int Load2A = 0, Load2B = 1, Store2A = 2, Store2B = 3;
    public const int Load3A = 4, Load3B = 5, Load3C = 6, Load3D = 7, Load3E = 8, Load3F = 9;
    public const int Store3A = 10, Store3B = 11, Store3C = 12, Store3D = 13, Store3E = 14, Store3F = 15;
    public const int Load4A = 16, Load4B = 17, Load4C = 18, Load4D = 19, Store4A = 20, Store4B = 21, Store4C = 22, Store4D = 23;
#pragma warning restore CS1591
}

public partial interface ILane<TSelf, T>
{
    /// <summary>
    /// The index vector <paramref name="table"/> (a <see cref="LaneShuffle"/> constant) of this width's Interleaved
    /// permutes, its bits as lanes of <typeparamref name="T"/>; zero where the width's form takes none.
    /// </summary>
    static abstract TSelf Shuffle(int table);

    /// <summary>
    /// The two fields of <see cref="Count"/> rows from row <paramref name="i"/> of a column of 2-field structs, one
    /// vector per field: Interleaved's shuffles at this width (AVX-512's and AVX2's permutes, NEON's LD2), with the
    /// index vectors <see cref="Shuffle"/> gave (<see cref="LaneShuffle.Load2A"/>, <see cref="LaneShuffle.Load2B"/>).
    /// A width runs them only where Interleaved has its form (<see cref="LaneKernel.RunInterleaved{TJob}"/>).
    /// </summary>
    static abstract void Load2(ref T at, nint i, TSelf a, TSelf b, out TSelf f0, out TSelf f1);

    /// <summary>The three fields (<see cref="Load2"/>; <see cref="LaneShuffle.Load3A"/> to <c>Load3F</c>).</summary>
    static abstract void Load3(ref T at, nint i, TSelf a, TSelf b, TSelf c, TSelf d, TSelf e, TSelf f, out TSelf f0, out TSelf f1, out TSelf f2);

    /// <summary>The four fields (<see cref="Load2"/>; <see cref="LaneShuffle.Load4A"/> to <c>Load4D</c>).</summary>
    static abstract void Load4(ref T at, nint i, TSelf a, TSelf b, TSelf c, TSelf d, out TSelf f0, out TSelf f1, out TSelf f2, out TSelf f3);

    /// <summary>The two fields written back, interleaved, to <see cref="Count"/> rows from row <paramref name="i"/> (<see cref="Load2"/>).</summary>
    static abstract void Store2(TSelf f0, TSelf f1, TSelf a, TSelf b, ref T at, nint i);

    /// <summary>The three fields written back (<see cref="Store2"/>).</summary>
    static abstract void Store3(TSelf f0, TSelf f1, TSelf f2, TSelf a, TSelf b, TSelf c, TSelf d, TSelf e, TSelf f, ref T at, nint i);

    /// <summary>The four fields written back (<see cref="Store2"/>).</summary>
    static abstract void Store4(TSelf f0, TSelf f1, TSelf f2, TSelf f3, TSelf a, TSelf b, TSelf c, TSelf d, ref T at, nint i);
}

// Each width's members are Interleaved's sequences of 4-byte lanes (the lane kernel's) with the index vectors as
// arguments, and at 512 bits those of 8-byte lanes too (Tables64, shape 9: read inside the members, Interleaved's own
// forms loaded each index vector every vector); the 256-bit forms of 8-byte lanes take immediates, Interleaved's own.
public partial struct Lane512<T>
{
#pragma warning disable CS1591
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Lane512<T> Shuffle(int table) => Unsafe.SizeOf<T>() == 8 ? new((table switch
    {
        // 8-byte lanes (shape 9): the same 24 index vectors over eight lanes, Interleaved's Tables64
        LaneShuffle.Load2A => Interleaved.Tables64.Load2A, LaneShuffle.Load2B => Interleaved.Tables64.Load2B,
        LaneShuffle.Store2A => Interleaved.Tables64.Store2A, LaneShuffle.Store2B => Interleaved.Tables64.Store2B,
        LaneShuffle.Load3A => Interleaved.Tables64.Load3A, LaneShuffle.Load3B => Interleaved.Tables64.Load3B,
        LaneShuffle.Load3C => Interleaved.Tables64.Load3C, LaneShuffle.Load3D => Interleaved.Tables64.Load3D,
        LaneShuffle.Load3E => Interleaved.Tables64.Load3E, LaneShuffle.Load3F => Interleaved.Tables64.Load3F,
        LaneShuffle.Store3A => Interleaved.Tables64.Store3A, LaneShuffle.Store3B => Interleaved.Tables64.Store3B,
        LaneShuffle.Store3C => Interleaved.Tables64.Store3C, LaneShuffle.Store3D => Interleaved.Tables64.Store3D,
        LaneShuffle.Store3E => Interleaved.Tables64.Store3E, LaneShuffle.Store3F => Interleaved.Tables64.Store3F,
        LaneShuffle.Load4A => Interleaved.Tables64.Load4A, LaneShuffle.Load4B => Interleaved.Tables64.Load4B,
        LaneShuffle.Load4C => Interleaved.Tables64.Load4C, LaneShuffle.Load4D => Interleaved.Tables64.Load4D,
        LaneShuffle.Store4A => Interleaved.Tables64.Store4A, LaneShuffle.Store4B => Interleaved.Tables64.Store4B,
        LaneShuffle.Store4C => Interleaved.Tables64.Store4C, _ => Interleaved.Tables64.Store4D,
    }).As<long, T>()) : new((table switch
    {
        LaneShuffle.Load2A => Interleaved.Tables32.Load2A, LaneShuffle.Load2B => Interleaved.Tables32.Load2B,
        LaneShuffle.Store2A => Interleaved.Tables32.Store2A, LaneShuffle.Store2B => Interleaved.Tables32.Store2B,
        LaneShuffle.Load3A => Interleaved.Tables32.Load3A, LaneShuffle.Load3B => Interleaved.Tables32.Load3B,
        LaneShuffle.Load3C => Interleaved.Tables32.Load3C, LaneShuffle.Load3D => Interleaved.Tables32.Load3D,
        LaneShuffle.Load3E => Interleaved.Tables32.Load3E, LaneShuffle.Load3F => Interleaved.Tables32.Load3F,
        LaneShuffle.Store3A => Interleaved.Tables32.Store3A, LaneShuffle.Store3B => Interleaved.Tables32.Store3B,
        LaneShuffle.Store3C => Interleaved.Tables32.Store3C, LaneShuffle.Store3D => Interleaved.Tables32.Store3D,
        LaneShuffle.Store3E => Interleaved.Tables32.Store3E, LaneShuffle.Store3F => Interleaved.Tables32.Store3F,
        LaneShuffle.Load4A => Interleaved.Tables32.Load4A, LaneShuffle.Load4B => Interleaved.Tables32.Load4B,
        LaneShuffle.Load4C => Interleaved.Tables32.Load4C, LaneShuffle.Load4D => Interleaved.Tables32.Load4D,
        LaneShuffle.Store4A => Interleaved.Tables32.Store4A, LaneShuffle.Store4B => Interleaved.Tables32.Store4B,
        LaneShuffle.Store4C => Interleaved.Tables32.Store4C, _ => Interleaved.Tables32.Store4D,
    }).As<int, T>());

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static void Load2(ref T at, nint i, Lane512<T> a, Lane512<T> b, out Lane512<T> f0, out Lane512<T> f1)
    {
        if (Unsafe.SizeOf<T>() == 8)
        {
            ref double s8 = ref Unsafe.As<T, double>(ref at);
            var q0 = Vector512.LoadUnsafe(ref s8, (nuint)i * 2);
            var q1 = Vector512.LoadUnsafe(ref s8, (nuint)i * 2 + 8);
            f0 = new(Avx512F.PermuteVar8x64x2(q0, a.V.AsInt64(), q1).As<double, T>());
            f1 = new(Avx512F.PermuteVar8x64x2(q0, b.V.AsInt64(), q1).As<double, T>());
            return;
        }
        if (Unsafe.SizeOf<T>() != 4)
        {
            Interleaved.Load2(ref at, (nuint)i, out Vector512<T> x, out Vector512<T> y);
            f0 = new(x);
            f1 = new(y);
            return;
        }
        ref float s = ref Unsafe.As<T, float>(ref at);
        var r0 = Vector512.LoadUnsafe(ref s, (nuint)i * 2);
        var r1 = Vector512.LoadUnsafe(ref s, (nuint)i * 2 + 16);
        f0 = new(Avx512F.PermuteVar16x32x2(r0, a.V.AsInt32(), r1).As<float, T>());
        f1 = new(Avx512F.PermuteVar16x32x2(r0, b.V.AsInt32(), r1).As<float, T>());
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static void Load3(ref T at, nint i, Lane512<T> a, Lane512<T> b, Lane512<T> c, Lane512<T> d, Lane512<T> e, Lane512<T> f,
        out Lane512<T> f0, out Lane512<T> f1, out Lane512<T> f2)
    {
        if (Unsafe.SizeOf<T>() == 8)
        {
            ref double s8 = ref Unsafe.As<T, double>(ref at);
            var q0 = Vector512.LoadUnsafe(ref s8, (nuint)i * 3);
            var q1 = Vector512.LoadUnsafe(ref s8, (nuint)i * 3 + 8);
            var q2 = Vector512.LoadUnsafe(ref s8, (nuint)i * 3 + 16);
            f0 = new(Avx512F.PermuteVar8x64x2(Avx512F.PermuteVar8x64x2(q0, a.V.AsInt64(), q1), b.V.AsInt64(), q2).As<double, T>());
            f1 = new(Avx512F.PermuteVar8x64x2(Avx512F.PermuteVar8x64x2(q0, c.V.AsInt64(), q1), d.V.AsInt64(), q2).As<double, T>());
            f2 = new(Avx512F.PermuteVar8x64x2(Avx512F.PermuteVar8x64x2(q0, e.V.AsInt64(), q1), f.V.AsInt64(), q2).As<double, T>());
            return;
        }
        if (Unsafe.SizeOf<T>() != 4)
        {
            Interleaved.Load3(ref at, (nuint)i, out Vector512<T> x, out Vector512<T> y, out Vector512<T> z);
            f0 = new(x);
            f1 = new(y);
            f2 = new(z);
            return;
        }
        ref float s = ref Unsafe.As<T, float>(ref at);
        var r0 = Vector512.LoadUnsafe(ref s, (nuint)i * 3);
        var r1 = Vector512.LoadUnsafe(ref s, (nuint)i * 3 + 16);
        var r2 = Vector512.LoadUnsafe(ref s, (nuint)i * 3 + 32);
        f0 = new(Avx512F.PermuteVar16x32x2(Avx512F.PermuteVar16x32x2(r0, a.V.AsInt32(), r1), b.V.AsInt32(), r2).As<float, T>());
        f1 = new(Avx512F.PermuteVar16x32x2(Avx512F.PermuteVar16x32x2(r0, c.V.AsInt32(), r1), d.V.AsInt32(), r2).As<float, T>());
        f2 = new(Avx512F.PermuteVar16x32x2(Avx512F.PermuteVar16x32x2(r0, e.V.AsInt32(), r1), f.V.AsInt32(), r2).As<float, T>());
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static void Load4(ref T at, nint i, Lane512<T> a, Lane512<T> b, Lane512<T> c, Lane512<T> d,
        out Lane512<T> f0, out Lane512<T> f1, out Lane512<T> f2, out Lane512<T> f3)
    {
        if (Unsafe.SizeOf<T>() == 8)
        {
            ref double s8 = ref Unsafe.As<T, double>(ref at);
            var q0 = Vector512.LoadUnsafe(ref s8, (nuint)i * 4);
            var q1 = Vector512.LoadUnsafe(ref s8, (nuint)i * 4 + 8);
            var q2 = Vector512.LoadUnsafe(ref s8, (nuint)i * 4 + 16);
            var q3 = Vector512.LoadUnsafe(ref s8, (nuint)i * 4 + 24);
            var p0 = Avx512F.PermuteVar8x64x2(q0, a.V.AsInt64(), q1);
            var p2 = Avx512F.PermuteVar8x64x2(q0, b.V.AsInt64(), q1);
            var p1 = Avx512F.PermuteVar8x64x2(q2, a.V.AsInt64(), q3);
            var p3 = Avx512F.PermuteVar8x64x2(q2, b.V.AsInt64(), q3);
            f0 = new(Avx512F.PermuteVar8x64x2(p0, c.V.AsInt64(), p1).As<double, T>());
            f1 = new(Avx512F.PermuteVar8x64x2(p0, d.V.AsInt64(), p1).As<double, T>());
            f2 = new(Avx512F.PermuteVar8x64x2(p2, c.V.AsInt64(), p3).As<double, T>());
            f3 = new(Avx512F.PermuteVar8x64x2(p2, d.V.AsInt64(), p3).As<double, T>());
            return;
        }
        if (Unsafe.SizeOf<T>() != 4)
        {
            Interleaved.Load4(ref at, (nuint)i, out Vector512<T> x, out Vector512<T> y, out Vector512<T> z, out Vector512<T> w);
            f0 = new(x);
            f1 = new(y);
            f2 = new(z);
            f3 = new(w);
            return;
        }
        ref float s = ref Unsafe.As<T, float>(ref at);
        var r0 = Vector512.LoadUnsafe(ref s, (nuint)i * 4);
        var r1 = Vector512.LoadUnsafe(ref s, (nuint)i * 4 + 16);
        var r2 = Vector512.LoadUnsafe(ref s, (nuint)i * 4 + 32);
        var r3 = Vector512.LoadUnsafe(ref s, (nuint)i * 4 + 48);
        var xy0 = Avx512F.PermuteVar16x32x2(r0, a.V.AsInt32(), r1);
        var zw0 = Avx512F.PermuteVar16x32x2(r0, b.V.AsInt32(), r1);
        var xy1 = Avx512F.PermuteVar16x32x2(r2, a.V.AsInt32(), r3);
        var zw1 = Avx512F.PermuteVar16x32x2(r2, b.V.AsInt32(), r3);
        f0 = new(Avx512F.PermuteVar16x32x2(xy0, c.V.AsInt32(), xy1).As<float, T>());
        f1 = new(Avx512F.PermuteVar16x32x2(xy0, d.V.AsInt32(), xy1).As<float, T>());
        f2 = new(Avx512F.PermuteVar16x32x2(zw0, c.V.AsInt32(), zw1).As<float, T>());
        f3 = new(Avx512F.PermuteVar16x32x2(zw0, d.V.AsInt32(), zw1).As<float, T>());
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static void Store2(Lane512<T> f0, Lane512<T> f1, Lane512<T> a, Lane512<T> b, ref T at, nint i)
    {
        if (Unsafe.SizeOf<T>() == 8)
        {
            ref double s8 = ref Unsafe.As<T, double>(ref at);
            Avx512F.PermuteVar8x64x2(f0.V.AsDouble(), a.V.AsInt64(), f1.V.AsDouble()).StoreUnsafe(ref s8, (nuint)i * 2);
            Avx512F.PermuteVar8x64x2(f0.V.AsDouble(), b.V.AsInt64(), f1.V.AsDouble()).StoreUnsafe(ref s8, (nuint)i * 2 + 8);
            return;
        }
        if (Unsafe.SizeOf<T>() != 4)
        {
            Interleaved.Store2(f0.V, f1.V, ref at, (nuint)i);
            return;
        }
        ref float s = ref Unsafe.As<T, float>(ref at);
        Avx512F.PermuteVar16x32x2(f0.V.AsSingle(), a.V.AsInt32(), f1.V.AsSingle()).StoreUnsafe(ref s, (nuint)i * 2);
        Avx512F.PermuteVar16x32x2(f0.V.AsSingle(), b.V.AsInt32(), f1.V.AsSingle()).StoreUnsafe(ref s, (nuint)i * 2 + 16);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static void Store3(Lane512<T> f0, Lane512<T> f1, Lane512<T> f2, Lane512<T> a, Lane512<T> b, Lane512<T> c, Lane512<T> d,
        Lane512<T> e, Lane512<T> f, ref T at, nint i)
    {
        if (Unsafe.SizeOf<T>() == 8)
        {
            ref double s8 = ref Unsafe.As<T, double>(ref at);
            Vector512<double> x8 = f0.V.AsDouble(), y8 = f1.V.AsDouble(), z8 = f2.V.AsDouble();
            Avx512F.PermuteVar8x64x2(Avx512F.PermuteVar8x64x2(x8, a.V.AsInt64(), y8), b.V.AsInt64(), z8).StoreUnsafe(ref s8, (nuint)i * 3);
            Avx512F.PermuteVar8x64x2(Avx512F.PermuteVar8x64x2(x8, c.V.AsInt64(), y8), d.V.AsInt64(), z8).StoreUnsafe(ref s8, (nuint)i * 3 + 8);
            Avx512F.PermuteVar8x64x2(Avx512F.PermuteVar8x64x2(x8, e.V.AsInt64(), y8), f.V.AsInt64(), z8).StoreUnsafe(ref s8, (nuint)i * 3 + 16);
            return;
        }
        if (Unsafe.SizeOf<T>() != 4)
        {
            Interleaved.Store3(f0.V, f1.V, f2.V, ref at, (nuint)i);
            return;
        }
        ref float s = ref Unsafe.As<T, float>(ref at);
        Vector512<float> x = f0.V.AsSingle(), y = f1.V.AsSingle(), z = f2.V.AsSingle();
        Avx512F.PermuteVar16x32x2(Avx512F.PermuteVar16x32x2(x, a.V.AsInt32(), y), b.V.AsInt32(), z).StoreUnsafe(ref s, (nuint)i * 3);
        Avx512F.PermuteVar16x32x2(Avx512F.PermuteVar16x32x2(x, c.V.AsInt32(), y), d.V.AsInt32(), z).StoreUnsafe(ref s, (nuint)i * 3 + 16);
        Avx512F.PermuteVar16x32x2(Avx512F.PermuteVar16x32x2(x, e.V.AsInt32(), y), f.V.AsInt32(), z).StoreUnsafe(ref s, (nuint)i * 3 + 32);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static void Store4(Lane512<T> f0, Lane512<T> f1, Lane512<T> f2, Lane512<T> f3, Lane512<T> a, Lane512<T> b, Lane512<T> c,
        Lane512<T> d, ref T at, nint i)
    {
        if (Unsafe.SizeOf<T>() == 8)
        {
            ref double s8 = ref Unsafe.As<T, double>(ref at);
            var p0 = Avx512F.PermuteVar8x64x2(f0.V.AsDouble(), a.V.AsInt64(), f1.V.AsDouble());
            var p1 = Avx512F.PermuteVar8x64x2(f0.V.AsDouble(), b.V.AsInt64(), f1.V.AsDouble());
            var p2 = Avx512F.PermuteVar8x64x2(f2.V.AsDouble(), a.V.AsInt64(), f3.V.AsDouble());
            var p3 = Avx512F.PermuteVar8x64x2(f2.V.AsDouble(), b.V.AsInt64(), f3.V.AsDouble());
            Avx512F.PermuteVar8x64x2(p0, c.V.AsInt64(), p2).StoreUnsafe(ref s8, (nuint)i * 4);
            Avx512F.PermuteVar8x64x2(p0, d.V.AsInt64(), p2).StoreUnsafe(ref s8, (nuint)i * 4 + 8);
            Avx512F.PermuteVar8x64x2(p1, c.V.AsInt64(), p3).StoreUnsafe(ref s8, (nuint)i * 4 + 16);
            Avx512F.PermuteVar8x64x2(p1, d.V.AsInt64(), p3).StoreUnsafe(ref s8, (nuint)i * 4 + 24);
            return;
        }
        if (Unsafe.SizeOf<T>() != 4)
        {
            Interleaved.Store4(f0.V, f1.V, f2.V, f3.V, ref at, (nuint)i);
            return;
        }
        ref float s = ref Unsafe.As<T, float>(ref at);
        var xy0 = Avx512F.PermuteVar16x32x2(f0.V.AsSingle(), a.V.AsInt32(), f1.V.AsSingle());
        var xy1 = Avx512F.PermuteVar16x32x2(f0.V.AsSingle(), b.V.AsInt32(), f1.V.AsSingle());
        var zw0 = Avx512F.PermuteVar16x32x2(f2.V.AsSingle(), a.V.AsInt32(), f3.V.AsSingle());
        var zw1 = Avx512F.PermuteVar16x32x2(f2.V.AsSingle(), b.V.AsInt32(), f3.V.AsSingle());
        Avx512F.PermuteVar16x32x2(xy0, c.V.AsInt32(), zw0).StoreUnsafe(ref s, (nuint)i * 4);
        Avx512F.PermuteVar16x32x2(xy0, d.V.AsInt32(), zw0).StoreUnsafe(ref s, (nuint)i * 4 + 16);
        Avx512F.PermuteVar16x32x2(xy1, c.V.AsInt32(), zw1).StoreUnsafe(ref s, (nuint)i * 4 + 32);
        Avx512F.PermuteVar16x32x2(xy1, d.V.AsInt32(), zw1).StoreUnsafe(ref s, (nuint)i * 4 + 48);
    }
#pragma warning restore CS1591
}

// 256 bits: AVX-512VL's two-source permutes where it is there (two fields, four), else AVX2's shuffles; three fields
// take their blends and AVX2's one-source permutes either way (Interleaved's choices, feat-interleaved-256).
public partial struct Lane256<T>
{
#pragma warning disable CS1591
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Lane256<T> Shuffle(int table) => new((table switch
    {
        LaneShuffle.Load2A => Interleaved.Tables256.Even32, LaneShuffle.Load2B => Interleaved.Tables256.Odd32,
        LaneShuffle.Store2A => Interleaved.Tables256.ZipLow32, LaneShuffle.Store2B => Interleaved.Tables256.ZipHigh32,
        LaneShuffle.Load3A => Interleaved.Permute3X, LaneShuffle.Load3B => Interleaved.Permute3Y, LaneShuffle.Load3C => Interleaved.Permute3Z,
        LaneShuffle.Store3A => Interleaved.Permute3X, LaneShuffle.Store3B => Interleaved.Unpermute3Y, LaneShuffle.Store3C => Interleaved.Permute3Z,
        LaneShuffle.Load4A => Interleaved.Tables256.Load4XY, LaneShuffle.Load4B => Interleaved.Tables256.Load4ZW,
        LaneShuffle.Load4C => Interleaved.Tables256.Halves0, LaneShuffle.Load4D => Interleaved.Tables256.Halves1,
        LaneShuffle.Store4A => Interleaved.Tables256.Halves0, LaneShuffle.Store4B => Interleaved.Tables256.Halves1,
        LaneShuffle.Store4C => Interleaved.Tables256.Store4Low, LaneShuffle.Store4D => Interleaved.Tables256.Store4High,
        _ => Vector256<int>.Zero,
    }).As<int, T>());

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static void Load2(ref T at, nint i, Lane256<T> a, Lane256<T> b, out Lane256<T> f0, out Lane256<T> f1)
    {
        if (Unsafe.SizeOf<T>() == 4 && Avx512F.VL.IsSupported)
        {
            ref float s = ref Unsafe.As<T, float>(ref at);
            var r0 = Vector256.LoadUnsafe(ref s, (nuint)i * 2);
            var r1 = Vector256.LoadUnsafe(ref s, (nuint)i * 2 + 8);
            f0 = new(Avx512F.VL.PermuteVar8x32x2(r0, a.V.AsInt32(), r1).As<float, T>());
            f1 = new(Avx512F.VL.PermuteVar8x32x2(r0, b.V.AsInt32(), r1).As<float, T>());
            return;
        }
        Interleaved.Load2(ref at, (nuint)i, out Vector256<T> x, out Vector256<T> y);
        f0 = new(x);
        f1 = new(y);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static void Load3(ref T at, nint i, Lane256<T> a, Lane256<T> b, Lane256<T> c, Lane256<T> d, Lane256<T> e, Lane256<T> f,
        out Lane256<T> f0, out Lane256<T> f1, out Lane256<T> f2)
    {
        if (Unsafe.SizeOf<T>() == 4)
        {
            ref float s = ref Unsafe.As<T, float>(ref at);
            var r0 = Vector256.LoadUnsafe(ref s, (nuint)i * 3);
            var r1 = Vector256.LoadUnsafe(ref s, (nuint)i * 3 + 8);
            var r2 = Vector256.LoadUnsafe(ref s, (nuint)i * 3 + 16);
            f0 = new(Avx2.PermuteVar8x32(Avx.Blend(Avx.Blend(r0, r1, 0b1001_0010), r2, 0b0010_0100), a.V.AsInt32()).As<float, T>());
            f1 = new(Avx2.PermuteVar8x32(Avx.Blend(Avx.Blend(r0, r1, 0b0010_0100), r2, 0b0100_1001), b.V.AsInt32()).As<float, T>());
            f2 = new(Avx2.PermuteVar8x32(Avx.Blend(Avx.Blend(r0, r1, 0b0100_1001), r2, 0b1001_0010), c.V.AsInt32()).As<float, T>());
            return;
        }
        Interleaved.Load3(ref at, (nuint)i, out Vector256<T> x, out Vector256<T> y, out Vector256<T> z);
        f0 = new(x);
        f1 = new(y);
        f2 = new(z);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static void Load4(ref T at, nint i, Lane256<T> a, Lane256<T> b, Lane256<T> c, Lane256<T> d,
        out Lane256<T> f0, out Lane256<T> f1, out Lane256<T> f2, out Lane256<T> f3)
    {
        if (Unsafe.SizeOf<T>() == 4 && Avx512F.VL.IsSupported)
        {
            ref float s = ref Unsafe.As<T, float>(ref at);
            var r0 = Vector256.LoadUnsafe(ref s, (nuint)i * 4);
            var r1 = Vector256.LoadUnsafe(ref s, (nuint)i * 4 + 8);
            var r2 = Vector256.LoadUnsafe(ref s, (nuint)i * 4 + 16);
            var r3 = Vector256.LoadUnsafe(ref s, (nuint)i * 4 + 24);
            var xy0 = Avx512F.VL.PermuteVar8x32x2(r0, a.V.AsInt32(), r1);
            var zw0 = Avx512F.VL.PermuteVar8x32x2(r0, b.V.AsInt32(), r1);
            var xy1 = Avx512F.VL.PermuteVar8x32x2(r2, a.V.AsInt32(), r3);
            var zw1 = Avx512F.VL.PermuteVar8x32x2(r2, b.V.AsInt32(), r3);
            f0 = new(Avx512F.VL.PermuteVar8x32x2(xy0, c.V.AsInt32(), xy1).As<float, T>());
            f1 = new(Avx512F.VL.PermuteVar8x32x2(xy0, d.V.AsInt32(), xy1).As<float, T>());
            f2 = new(Avx512F.VL.PermuteVar8x32x2(zw0, c.V.AsInt32(), zw1).As<float, T>());
            f3 = new(Avx512F.VL.PermuteVar8x32x2(zw0, d.V.AsInt32(), zw1).As<float, T>());
            return;
        }
        Interleaved.Load4(ref at, (nuint)i, out Vector256<T> x, out Vector256<T> y, out Vector256<T> z, out Vector256<T> w);
        f0 = new(x);
        f1 = new(y);
        f2 = new(z);
        f3 = new(w);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static void Store2(Lane256<T> f0, Lane256<T> f1, Lane256<T> a, Lane256<T> b, ref T at, nint i)
    {
        if (Unsafe.SizeOf<T>() == 4 && Avx512F.VL.IsSupported)
        {
            ref float s = ref Unsafe.As<T, float>(ref at);
            Avx512F.VL.PermuteVar8x32x2(f0.V.AsSingle(), a.V.AsInt32(), f1.V.AsSingle()).StoreUnsafe(ref s, (nuint)i * 2);
            Avx512F.VL.PermuteVar8x32x2(f0.V.AsSingle(), b.V.AsInt32(), f1.V.AsSingle()).StoreUnsafe(ref s, (nuint)i * 2 + 8);
            return;
        }
        Interleaved.Store2(f0.V, f1.V, ref at, (nuint)i);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static void Store3(Lane256<T> f0, Lane256<T> f1, Lane256<T> f2, Lane256<T> a, Lane256<T> b, Lane256<T> c, Lane256<T> d,
        Lane256<T> e, Lane256<T> f, ref T at, nint i)
    {
        if (Unsafe.SizeOf<T>() == 4)
        {
            ref float s = ref Unsafe.As<T, float>(ref at);
            var x = Avx2.PermuteVar8x32(f0.V.AsSingle(), a.V.AsInt32()); // the permutes of Load3, inverted
            var y = Avx2.PermuteVar8x32(f1.V.AsSingle(), b.V.AsInt32());
            var z = Avx2.PermuteVar8x32(f2.V.AsSingle(), c.V.AsInt32());
            Avx.Blend(Avx.Blend(x, y, 0b1001_0010), z, 0b0010_0100).StoreUnsafe(ref s, (nuint)i * 3);
            Avx.Blend(Avx.Blend(x, y, 0b0010_0100), z, 0b0100_1001).StoreUnsafe(ref s, (nuint)i * 3 + 8);
            Avx.Blend(Avx.Blend(x, y, 0b0100_1001), z, 0b1001_0010).StoreUnsafe(ref s, (nuint)i * 3 + 16);
            return;
        }
        Interleaved.Store3(f0.V, f1.V, f2.V, ref at, (nuint)i);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static void Store4(Lane256<T> f0, Lane256<T> f1, Lane256<T> f2, Lane256<T> f3, Lane256<T> a, Lane256<T> b, Lane256<T> c,
        Lane256<T> d, ref T at, nint i)
    {
        if (Unsafe.SizeOf<T>() == 4 && Avx512F.VL.IsSupported)
        {
            ref float s = ref Unsafe.As<T, float>(ref at);
            var xy0 = Avx512F.VL.PermuteVar8x32x2(f0.V.AsSingle(), a.V.AsInt32(), f1.V.AsSingle());
            var xy1 = Avx512F.VL.PermuteVar8x32x2(f0.V.AsSingle(), b.V.AsInt32(), f1.V.AsSingle());
            var zw0 = Avx512F.VL.PermuteVar8x32x2(f2.V.AsSingle(), a.V.AsInt32(), f3.V.AsSingle());
            var zw1 = Avx512F.VL.PermuteVar8x32x2(f2.V.AsSingle(), b.V.AsInt32(), f3.V.AsSingle());
            Avx512F.VL.PermuteVar8x32x2(xy0, c.V.AsInt32(), zw0).StoreUnsafe(ref s, (nuint)i * 4);
            Avx512F.VL.PermuteVar8x32x2(xy0, d.V.AsInt32(), zw0).StoreUnsafe(ref s, (nuint)i * 4 + 8);
            Avx512F.VL.PermuteVar8x32x2(xy1, c.V.AsInt32(), zw1).StoreUnsafe(ref s, (nuint)i * 4 + 16);
            Avx512F.VL.PermuteVar8x32x2(xy1, d.V.AsInt32(), zw1).StoreUnsafe(ref s, (nuint)i * 4 + 24);
            return;
        }
        Interleaved.Store4(f0.V, f1.V, f2.V, f3.V, ref at, (nuint)i);
    }
#pragma warning restore CS1591
}

// 128 bits: NEON's LD2-4 / ST2-4 take no index vector (ARM64 only: RunInterleaved runs this width nowhere else).
public partial struct Lane128<T>
{
#pragma warning disable CS1591
    [MethodImpl(MethodImplOptions.AggressiveInlining)] public static Lane128<T> Shuffle(int table) => default;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static void Load2(ref T at, nint i, Lane128<T> a, Lane128<T> b, out Lane128<T> f0, out Lane128<T> f1)
    {
        Interleaved.Load2(ref at, (nuint)i, out Vector128<T> x, out Vector128<T> y);
        f0 = new(x);
        f1 = new(y);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static void Load3(ref T at, nint i, Lane128<T> a, Lane128<T> b, Lane128<T> c, Lane128<T> d, Lane128<T> e, Lane128<T> f,
        out Lane128<T> f0, out Lane128<T> f1, out Lane128<T> f2)
    {
        Interleaved.Load3(ref at, (nuint)i, out Vector128<T> x, out Vector128<T> y, out Vector128<T> z);
        f0 = new(x);
        f1 = new(y);
        f2 = new(z);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static void Load4(ref T at, nint i, Lane128<T> a, Lane128<T> b, Lane128<T> c, Lane128<T> d,
        out Lane128<T> f0, out Lane128<T> f1, out Lane128<T> f2, out Lane128<T> f3)
    {
        Interleaved.Load4(ref at, (nuint)i, out Vector128<T> x, out Vector128<T> y, out Vector128<T> z, out Vector128<T> w);
        f0 = new(x);
        f1 = new(y);
        f2 = new(z);
        f3 = new(w);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static void Store2(Lane128<T> f0, Lane128<T> f1, Lane128<T> a, Lane128<T> b, ref T at, nint i) =>
        Interleaved.Store2(f0.V, f1.V, ref at, (nuint)i);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static void Store3(Lane128<T> f0, Lane128<T> f1, Lane128<T> f2, Lane128<T> a, Lane128<T> b, Lane128<T> c, Lane128<T> d,
        Lane128<T> e, Lane128<T> f, ref T at, nint i) => Interleaved.Store3(f0.V, f1.V, f2.V, ref at, (nuint)i);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static void Store4(Lane128<T> f0, Lane128<T> f1, Lane128<T> f2, Lane128<T> f3, Lane128<T> a, Lane128<T> b, Lane128<T> c,
        Lane128<T> d, ref T at, nint i) => Interleaved.Store4(f0.V, f1.V, f2.V, f3.V, ref at, (nuint)i);
#pragma warning restore CS1591
}

public static partial class LaneKernel
{
    /// <summary>
    /// <see cref="Run{TJob}"/> for a job that reads a component of several fields (<see cref="ILane{TSelf,T}.Load2"/>):
    /// its widths are the ones Interleaved has a form for, 512 bits (AVX-512), 256 (AVX2), 128 (NEON's LD2-4) on ARM64
    /// only. x64's 128-bit vectors have none, so there the rows after the 256-bit vectors are the method's, and with
    /// neither AVX2 nor AVX-512 the whole run is: the widths and rows of the emitted loops, which run Vector512 and
    /// Vector&lt;T&gt; where <c>Interleaved.IsAccelerated512</c> / <c>IsAccelerated</c> hold. Members of their own, not a
    /// flag of <see cref="Run{TJob}"/>: a parameter more in the importer's trees of every flat job moved their runners'
    /// loops (lane-kernel.md, "Shape 5"), and <see cref="Run{TJob}"/>'s chain past 256 bits would import the 128-bit walk,
    /// whose NEON calls x64 cannot run.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static nint RunInterleaved<TJob>(ref TJob job, nint rows) where TJob : struct, ILaneWalk4, allows ref struct
    {
        nint e128 = InterleavedEnds(rows, out nint e512, out nint e256);
        if (e128 != 0) WalkInterleaved(job, e512, e256, e128); // a run too short for any vector makes no call
        return e128;
    }

    /// <summary><see cref="RunInterleaved{TJob}"/> with the walks inlined into the caller (<see cref="RunInlined{TJob}"/>'s rule).</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static nint RunInterleavedInlined<TJob>(ref TJob job, nint rows) where TJob : struct, ILaneWalk4, allows ref struct
    {
        nint e128 = InterleavedEnds(rows, out nint e512, out nint e256);
        if (e128 == 0) return 0; // a run too short for any vector broadcasts nothing
        var copy = job;
        if (Vector512.IsHardwareAccelerated)
        {
            // the 512-bit walk inlined, the one 256-bit vector a run may leave (8 to 15 rows) through a call: an inlined
            // walk lands at each of the runner's call sites per width, and a runner of two systems' fused walk
            // (OrderingBenchmark's Trade and Spend) reached the JIT's 512 locals with both widths inlined
            copy.Walk<Lane512<float>, Lane512<int>, Lane512<long>, EveryRow>(0, e512, 0);
            if (e256 != e512) WalkInterleaved256(copy, e512, e256);
            return e128;
        }
        InterleavedWidths<TJob, EveryRow>(ref copy, e512, e256, e128, 0);
        return e128;
    }

    // RunInterleavedInlined's 256-bit vector after the 512-bit ones: a method of its own, called once per run at most
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static void WalkInterleaved256<TJob>(TJob copy, nint e512, nint e256) where TJob : struct, ILaneWalk4, allows ref struct =>
        copy.Walk<Lane256<float>, Lane256<int>, Lane256<long>, EveryRow>(e512, e256, 0);

    /// <summary>A masked word of a job of <see cref="RunInterleaved{TJob}"/>'s: <see cref="RunMasked{TJob}"/> on its widths.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static nint RunInterleavedMasked<TJob>(ref TJob job, ulong pass, nint rows) where TJob : struct, ILaneWalk4, allows ref struct
    {
        nint e512 = Vector512.IsHardwareAccelerated && rows >= 16 ? rows & ~(nint)15 : 0;
        nint e256 = Vector256.IsHardwareAccelerated && Avx2.IsSupported && rows - e512 >= 8 ? rows - ((rows - e512) & 7) : e512;
        nint e128 = AdvSimd.Arm64.IsSupported && rows - e256 >= 4 ? rows - ((rows - e256) & 3) : e256;
        var copy = job;
        InterleavedWidths<TJob, PassingRows>(ref copy, e512, e256, e128, pass);
        return e128;
    }

    // RunInterleaved's ends: Ends at the widths Interleaved has a form for (the 128-bit one NEON's alone)
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static nint InterleavedEnds(nint rows, out nint e512, out nint e256)
    {
        e512 = Vector512.IsHardwareAccelerated && rows >= 16 ? rows - rows % 16 : 0;
        e256 = Vector256.IsHardwareAccelerated && Avx2.IsSupported && rows - e512 >= 8 ? rows - (rows - e512) % 8 : e512;
        return AdvSimd.Arm64.IsSupported && rows - e256 >= 4 ? rows - (rows - e256) % 4 : e256;
    }

    // Walk's form for RunInterleaved: one NoInlining method per run, the job by value
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static void WalkInterleaved<TJob>(TJob copy, nint e512, nint e256, nint e128) where TJob : struct, ILaneWalk4, allows ref struct =>
        InterleavedWidths<TJob, EveryRow>(ref copy, e512, e256, e128, 0);

    /// <summary>
    /// <see cref="RunInterleaved{TJob}"/> over 8-byte lanes (shape 9, <see cref="ILaneWalk8"/>): a component of several
    /// double or long fields, 8 rows a vector at 512 bits, 4 at 256 with AVX2, 2 at 128 on ARM64 only.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static nint RunInterleaved8<TJob>(ref TJob job, nint rows) where TJob : struct, ILaneWalk8, allows ref struct
    {
        nint e128 = InterleavedEnds8(rows, out nint e512, out nint e256);
        if (e128 != 0) WalkInterleaved8(job, e512, e256, e128);
        return e128;
    }

    /// <summary><see cref="RunInterleaved8{TJob}"/> with the walks inlined into the caller (<see cref="RunInterleavedInlined{TJob}"/>'s form).</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static nint RunInterleavedInlined8<TJob>(ref TJob job, nint rows) where TJob : struct, ILaneWalk8, allows ref struct
    {
        nint e128 = InterleavedEnds8(rows, out nint e512, out nint e256);
        if (e128 == 0) return 0;
        var copy = job;
        if (Vector512.IsHardwareAccelerated)
        {
            // the 512-bit walk inlined, the one 256-bit vector a run may leave (4 to 7 rows) through a call
            copy.Walk<Lane512<double>, Lane512<long>, EveryRow>(0, e512, 0);
            if (e256 != e512) WalkInterleaved256x8(copy, e512, e256);
            return e128;
        }
        InterleavedWidths8<TJob, EveryRow>(ref copy, e512, e256, e128, 0);
        return e128;
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static void WalkInterleaved256x8<TJob>(TJob copy, nint e512, nint e256) where TJob : struct, ILaneWalk8, allows ref struct =>
        copy.Walk<Lane256<double>, Lane256<long>, EveryRow>(e512, e256, 0);

    /// <summary>A masked word of a job of <see cref="RunInterleaved8{TJob}"/>'s, on its widths.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static nint RunInterleavedMasked8<TJob>(ref TJob job, ulong pass, nint rows) where TJob : struct, ILaneWalk8, allows ref struct
    {
        if (Vector512.IsHardwareAccelerated && rows == 64)
        {
            var walk = job;
            walk.Walk<Lane512<double>, Lane512<long>, PassingRows>(0, 64, pass); // a whole word: whole vectors at 512 bits (RunMasked8's form)
            return 64;
        }

        var copy = job;
        nint e512 = Vector512.IsHardwareAccelerated && rows >= 8 ? rows & ~(nint)7 : 0;
        nint e256 = Vector256.IsHardwareAccelerated && Avx2.IsSupported && rows - e512 >= 4 ? rows - ((rows - e512) & 3) : e512;
        nint e128 = AdvSimd.Arm64.IsSupported && rows - e256 >= 2 ? rows - ((rows - e256) & 1) : e256;
        InterleavedWidths8<TJob, PassingRows>(ref copy, e512, e256, e128, pass);
        return e128;
    }

    // RunInterleaved8's ends: 8, 4 and 2 rows a vector at the widths Interleaved has a form for
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static nint InterleavedEnds8(nint rows, out nint e512, out nint e256)
    {
        e512 = Vector512.IsHardwareAccelerated && rows >= 8 ? rows & ~(nint)7 : 0;
        e256 = Vector256.IsHardwareAccelerated && Avx2.IsSupported && rows - e512 >= 4 ? rows - ((rows - e512) & 3) : e512;
        return AdvSimd.Arm64.IsSupported && rows - e256 >= 2 ? rows - ((rows - e256) & 1) : e256;
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static void WalkInterleaved8<TJob>(TJob copy, nint e512, nint e256, nint e128) where TJob : struct, ILaneWalk8, allows ref struct =>
        InterleavedWidths8<TJob, EveryRow>(ref copy, e512, e256, e128, 0);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void InterleavedWidths8<TJob, M>(ref TJob copy, nint e512, nint e256, nint e128, ulong pass)
        where TJob : struct, ILaneWalk8, allows ref struct where M : struct, IMode
    {
        if (Vector512.IsHardwareAccelerated) copy.Walk<Lane512<double>, Lane512<long>, M>(0, e512, pass);
        if (Vector256.IsHardwareAccelerated && Avx2.IsSupported) copy.Walk<Lane256<double>, Lane256<long>, M>(e512, e256, pass);
        if (AdvSimd.Arm64.IsSupported) copy.Walk<Lane128<double>, Lane128<long>, M>(e256, e128, pass);
    }

    // Widths at the widths Interleaved has a form for: a width it lacks is not imported (x64's 128-bit walk would call NEON)
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void InterleavedWidths<TJob, M>(ref TJob copy, nint e512, nint e256, nint e128, ulong pass)
        where TJob : struct, ILaneWalk4, allows ref struct where M : struct, IMode
    {
        if (Vector512.IsHardwareAccelerated) copy.Walk<Lane512<float>, Lane512<int>, Lane512<long>, M>(0, e512, pass);
        if (Vector256.IsHardwareAccelerated && Avx2.IsSupported) copy.Walk<Lane256<float>, Lane256<int>, Lane256<long>, M>(e512, e256, pass);
        if (AdvSimd.Arm64.IsSupported) copy.Walk<Lane128<float>, Lane128<int>, Lane128<long>, M>(e256, e128, pass);
    }
}
