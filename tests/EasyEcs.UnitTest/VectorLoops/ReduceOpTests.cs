using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using NUnit.Framework;

namespace EasyEcs.UnitTest;

/// <summary>
/// Every operation of the generator's table (Kernel/ReduceOp.cs) into every destination a vector loop reduces to: the
/// caller's variable by ref (a number, a bool, a struct of them), a singleton, a Reduce&lt;T&gt; and an element loop's
/// variable. Each pass against the method itself called on the rows one by one, from a value that is no identity.
/// </summary>
public static partial class Folds
{
    // one value a row, of each lane type
    public record struct SByteCell(sbyte V) : IComponent;
    public record struct ByteCell(byte V) : IComponent;
    public record struct ShortCell(short V) : IComponent;
    public record struct UShortCell(ushort V) : IComponent;
    public record struct IntCell(int V) : IComponent { public int V = V; }
    public record struct UIntCell(uint V) : IComponent;
    public record struct LongCell(long V) : IComponent;
    public record struct ULongCell(ulong V) : IComponent;
    public record struct FloatCell(float V) : IComponent;
    public record struct DoubleCell(double V) : IComponent;

    public record struct Bits<T>(T Sum, T Down, T And, T Or, T Xor, T Rows) where T : struct;
    public record struct Range<T>(T Product, T Low, T High, T Lowest, T Highest) where T : struct;

    [ForEach(SimdMode = SimdMode.Require)]
    public static void Bits8(in SByteCell c, ref Bits<sbyte> t)
    {
        t.Sum += c.V;
        t.Down -= c.V;
        t.And &= c.V;
        t.Or |= c.V;
        t.Xor ^= c.V;
        t.Rows++;
    }

    [ForEach(SimdMode = SimdMode.Require)]
    public static void BitsMarked8(in SByteCell c, ref Bits<sbyte> t)
    {
        if (c.V > 9) t.Sum += c.V;
        t.Down -= c.V;
        if (c.V < 100) t.And &= c.V;
        if (c.V != 3) t.Or |= c.V;
        if (c.V > 40) t.Xor ^= c.V;
        t.Rows++;
    }

    [ForEach(SimdMode = SimdMode.Require)]
    public static void Range8(in SByteCell c, ref Range<sbyte> t)
    {
        t.Product *= c.V;
        t.Low = Math.Min(t.Low, c.V);
        t.High = Math.Max(c.V, t.High);
        if (c.V < t.Lowest) t.Lowest = c.V;
        if (t.Highest <= c.V) { t.Highest = c.V; }
    }

    [ForEach(SimdMode = SimdMode.Require)]
    public static void RangeMarked8(in SByteCell c, ref Range<sbyte> t)
    {
        if (c.V > 9) t.Product *= c.V;
        if (c.V > 9) t.Low = Math.Min(t.Low, c.V);
        t.High = Math.Max(c.V, t.High);
        if (c.V < t.Lowest) t.Lowest = c.V;
        if (t.Highest <= c.V) t.Highest = c.V;
    }

    [ForEach(SimdMode = SimdMode.Require)]
    public static void BitsU8(in ByteCell c, ref Bits<byte> t)
    {
        t.Sum += c.V;
        t.Down -= c.V;
        t.And &= c.V;
        t.Or |= c.V;
        t.Xor ^= c.V;
        t.Rows++;
    }

    [ForEach(SimdMode = SimdMode.Require)]
    public static void BitsMarkedU8(in ByteCell c, ref Bits<byte> t)
    {
        if (c.V > 9) t.Sum += c.V;
        t.Down -= c.V;
        if (c.V < 100) t.And &= c.V;
        if (c.V != 3) t.Or |= c.V;
        if (c.V > 40) t.Xor ^= c.V;
        t.Rows++;
    }

    [ForEach(SimdMode = SimdMode.Require)]
    public static void RangeU8(in ByteCell c, ref Range<byte> t)
    {
        t.Product *= c.V;
        t.Low = Math.Min(t.Low, c.V);
        t.High = Math.Max(c.V, t.High);
        if (c.V < t.Lowest) t.Lowest = c.V;
        if (t.Highest <= c.V) { t.Highest = c.V; }
    }

    [ForEach(SimdMode = SimdMode.Require)]
    public static void RangeMarkedU8(in ByteCell c, ref Range<byte> t)
    {
        if (c.V > 9) t.Product *= c.V;
        if (c.V > 9) t.Low = Math.Min(t.Low, c.V);
        t.High = Math.Max(c.V, t.High);
        if (c.V < t.Lowest) t.Lowest = c.V;
        if (t.Highest <= c.V) t.Highest = c.V;
    }

    [ForEach(SimdMode = SimdMode.Require)]
    public static void Bits16(in ShortCell c, ref Bits<short> t)
    {
        t.Sum += c.V;
        t.Down -= c.V;
        t.And &= c.V;
        t.Or |= c.V;
        t.Xor ^= c.V;
        t.Rows++;
    }

    [ForEach(SimdMode = SimdMode.Require)]
    public static void BitsMarked16(in ShortCell c, ref Bits<short> t)
    {
        if (c.V > 9) t.Sum += c.V;
        t.Down -= c.V;
        if (c.V < 100) t.And &= c.V;
        if (c.V != 3) t.Or |= c.V;
        if (c.V > 40) t.Xor ^= c.V;
        t.Rows++;
    }

    [ForEach(SimdMode = SimdMode.Require)]
    public static void Range16(in ShortCell c, ref Range<short> t)
    {
        t.Product *= c.V;
        t.Low = Math.Min(t.Low, c.V);
        t.High = Math.Max(c.V, t.High);
        if (c.V < t.Lowest) t.Lowest = c.V;
        if (t.Highest <= c.V) { t.Highest = c.V; }
    }

    [ForEach(SimdMode = SimdMode.Require)]
    public static void RangeMarked16(in ShortCell c, ref Range<short> t)
    {
        if (c.V > 9) t.Product *= c.V;
        if (c.V > 9) t.Low = Math.Min(t.Low, c.V);
        t.High = Math.Max(c.V, t.High);
        if (c.V < t.Lowest) t.Lowest = c.V;
        if (t.Highest <= c.V) t.Highest = c.V;
    }

    [ForEach(SimdMode = SimdMode.Require)]
    public static void BitsU16(in UShortCell c, ref Bits<ushort> t)
    {
        t.Sum += c.V;
        t.Down -= c.V;
        t.And &= c.V;
        t.Or |= c.V;
        t.Xor ^= c.V;
        t.Rows++;
    }

    [ForEach(SimdMode = SimdMode.Require)]
    public static void BitsMarkedU16(in UShortCell c, ref Bits<ushort> t)
    {
        if (c.V > 9) t.Sum += c.V;
        t.Down -= c.V;
        if (c.V < 100) t.And &= c.V;
        if (c.V != 3) t.Or |= c.V;
        if (c.V > 40) t.Xor ^= c.V;
        t.Rows++;
    }

    [ForEach(SimdMode = SimdMode.Require)]
    public static void RangeU16(in UShortCell c, ref Range<ushort> t)
    {
        t.Product *= c.V;
        t.Low = Math.Min(t.Low, c.V);
        t.High = Math.Max(c.V, t.High);
        if (c.V < t.Lowest) t.Lowest = c.V;
        if (t.Highest <= c.V) { t.Highest = c.V; }
    }

    [ForEach(SimdMode = SimdMode.Require)]
    public static void RangeMarkedU16(in UShortCell c, ref Range<ushort> t)
    {
        if (c.V > 9) t.Product *= c.V;
        if (c.V > 9) t.Low = Math.Min(t.Low, c.V);
        t.High = Math.Max(c.V, t.High);
        if (c.V < t.Lowest) t.Lowest = c.V;
        if (t.Highest <= c.V) t.Highest = c.V;
    }

    [ForEach(SimdMode = SimdMode.Require)]
    public static void Bits32(in IntCell c, ref Bits<int> t)
    {
        t.Sum += c.V;
        t.Down -= c.V;
        t.And &= c.V;
        t.Or |= c.V;
        t.Xor ^= c.V;
        t.Rows++;
    }

    [ForEach(SimdMode = SimdMode.Require)]
    public static void BitsMarked32(in IntCell c, ref Bits<int> t)
    {
        if (c.V > 9) t.Sum += c.V;
        t.Down -= c.V;
        if (c.V < 100) t.And &= c.V;
        if (c.V != 3) t.Or |= c.V;
        if (c.V > 40) t.Xor ^= c.V;
        t.Rows++;
    }

    [ForEach(SimdMode = SimdMode.Require)]
    public static void Range32(in IntCell c, ref Range<int> t)
    {
        t.Product *= c.V;
        t.Low = Math.Min(t.Low, c.V);
        t.High = Math.Max(c.V, t.High);
        if (c.V < t.Lowest) t.Lowest = c.V;
        if (t.Highest <= c.V) { t.Highest = c.V; }
    }

    [ForEach(SimdMode = SimdMode.Require)]
    public static void RangeMarked32(in IntCell c, ref Range<int> t)
    {
        if (c.V > 9) t.Product *= c.V;
        if (c.V > 9) t.Low = Math.Min(t.Low, c.V);
        t.High = Math.Max(c.V, t.High);
        if (c.V < t.Lowest) t.Lowest = c.V;
        if (t.Highest <= c.V) t.Highest = c.V;
    }

    [ForEach(SimdMode = SimdMode.Require)]
    public static void BitsU32(in UIntCell c, ref Bits<uint> t)
    {
        t.Sum += c.V;
        t.Down -= c.V;
        t.And &= c.V;
        t.Or |= c.V;
        t.Xor ^= c.V;
        t.Rows++;
    }

    [ForEach(SimdMode = SimdMode.Require)]
    public static void BitsMarkedU32(in UIntCell c, ref Bits<uint> t)
    {
        if (c.V > 9) t.Sum += c.V;
        t.Down -= c.V;
        if (c.V < 100) t.And &= c.V;
        if (c.V != 3) t.Or |= c.V;
        if (c.V > 40) t.Xor ^= c.V;
        t.Rows++;
    }

    [ForEach(SimdMode = SimdMode.Require)]
    public static void RangeU32(in UIntCell c, ref Range<uint> t)
    {
        t.Product *= c.V;
        t.Low = Math.Min(t.Low, c.V);
        t.High = Math.Max(c.V, t.High);
        if (c.V < t.Lowest) t.Lowest = c.V;
        if (t.Highest <= c.V) { t.Highest = c.V; }
    }

    [ForEach(SimdMode = SimdMode.Require)]
    public static void RangeMarkedU32(in UIntCell c, ref Range<uint> t)
    {
        if (c.V > 9) t.Product *= c.V;
        if (c.V > 9) t.Low = Math.Min(t.Low, c.V);
        t.High = Math.Max(c.V, t.High);
        if (c.V < t.Lowest) t.Lowest = c.V;
        if (t.Highest <= c.V) t.Highest = c.V;
    }

    [ForEach(SimdMode = SimdMode.Require)]
    public static void Bits64(in LongCell c, ref Bits<long> t)
    {
        t.Sum += c.V;
        t.Down -= c.V;
        t.And &= c.V;
        t.Or |= c.V;
        t.Xor ^= c.V;
        t.Rows++;
    }

    [ForEach(SimdMode = SimdMode.Require)]
    public static void BitsMarked64(in LongCell c, ref Bits<long> t)
    {
        if (c.V > 9) t.Sum += c.V;
        t.Down -= c.V;
        if (c.V < 100) t.And &= c.V;
        if (c.V != 3) t.Or |= c.V;
        if (c.V > 40) t.Xor ^= c.V;
        t.Rows++;
    }

    [ForEach(SimdMode = SimdMode.Require)]
    public static void Range64(in LongCell c, ref Range<long> t)
    {
        t.Product *= c.V;
        t.Low = Math.Min(t.Low, c.V);
        t.High = Math.Max(c.V, t.High);
        if (c.V < t.Lowest) t.Lowest = c.V;
        if (t.Highest <= c.V) { t.Highest = c.V; }
    }

    [ForEach(SimdMode = SimdMode.Require)]
    public static void RangeMarked64(in LongCell c, ref Range<long> t)
    {
        if (c.V > 9) t.Product *= c.V;
        if (c.V > 9) t.Low = Math.Min(t.Low, c.V);
        t.High = Math.Max(c.V, t.High);
        if (c.V < t.Lowest) t.Lowest = c.V;
        if (t.Highest <= c.V) t.Highest = c.V;
    }

    [ForEach(SimdMode = SimdMode.Require)]
    public static void BitsU64(in ULongCell c, ref Bits<ulong> t)
    {
        t.Sum += c.V;
        t.Down -= c.V;
        t.And &= c.V;
        t.Or |= c.V;
        t.Xor ^= c.V;
        t.Rows++;
    }

    [ForEach(SimdMode = SimdMode.Require)]
    public static void BitsMarkedU64(in ULongCell c, ref Bits<ulong> t)
    {
        if (c.V > 9) t.Sum += c.V;
        t.Down -= c.V;
        if (c.V < 100) t.And &= c.V;
        if (c.V != 3) t.Or |= c.V;
        if (c.V > 40) t.Xor ^= c.V;
        t.Rows++;
    }

    [ForEach(SimdMode = SimdMode.Require)]
    public static void RangeU64(in ULongCell c, ref Range<ulong> t)
    {
        t.Product *= c.V;
        t.Low = Math.Min(t.Low, c.V);
        t.High = Math.Max(c.V, t.High);
        if (c.V < t.Lowest) t.Lowest = c.V;
        if (t.Highest <= c.V) { t.Highest = c.V; }
    }

    [ForEach(SimdMode = SimdMode.Require)]
    public static void RangeMarkedU64(in ULongCell c, ref Range<ulong> t)
    {
        if (c.V > 9) t.Product *= c.V;
        if (c.V > 9) t.Low = Math.Min(t.Low, c.V);
        t.High = Math.Max(c.V, t.High);
        if (c.V < t.Lowest) t.Lowest = c.V;
        if (t.Highest <= c.V) t.Highest = c.V;
    }

    [ForEach(SimdMode = SimdMode.Require)]
    public static void RangeSingle(in FloatCell c, ref Range<float> t)
    {
        t.Low = Math.Min(t.Low, c.V);
        t.High = Math.Max(c.V, t.High);
    }

    [ForEach(SimdMode = SimdMode.Require)]
    public static void RangeMarkedSingle(in FloatCell c, ref Range<float> t)
    {
        t.Low = Math.Min(t.Low, c.V);
        if (c.V > 1) t.High = Math.Max(c.V, t.High);
    }

    [ForEach(SimdMode = SimdMode.Require, FloatMode = FloatMode.Fast)]
    public static void FastSingle(in FloatCell c, ref Range<float> t)
    {
        t.Low += c.V;
        t.High -= c.V;
        t.Product *= c.V;
    }

    [ForEach(SimdMode = SimdMode.Require, FloatMode = FloatMode.Fast)]
    public static void FastMarkedSingle(in FloatCell c, ref Range<float> t)
    {
        if (c.V > 1) t.Low += c.V;
        t.Product *= c.V;
    }

    [ForEach(SimdMode = SimdMode.Require)]
    public static void RangeDouble(in DoubleCell c, ref Range<double> t)
    {
        t.Low = Math.Min(t.Low, c.V);
        t.High = Math.Max(c.V, t.High);
    }

    [ForEach(SimdMode = SimdMode.Require)]
    public static void RangeMarkedDouble(in DoubleCell c, ref Range<double> t)
    {
        t.Low = Math.Min(t.Low, c.V);
        if (c.V > 1) t.High = Math.Max(c.V, t.High);
    }

    [ForEach(SimdMode = SimdMode.Require, FloatMode = FloatMode.Fast)]
    public static void FastDouble(in DoubleCell c, ref Range<double> t)
    {
        t.Low += c.V;
        t.High -= c.V;
        t.Product *= c.V;
    }

    [ForEach(SimdMode = SimdMode.Require, FloatMode = FloatMode.Fast)]
    public static void FastMarkedDouble(in DoubleCell c, ref Range<double> t)
    {
        if (c.V > 1) t.Low += c.V;
        t.Product *= c.V;
    }

    // the caller's variable itself, a number or a bool, one operation each (the lane kernel's walk where it is flat)
    [ForEach(SimdMode = SimdMode.Require)] public static void Sum(in IntCell c, ref int t) => t += c.V;
    [ForEach(SimdMode = SimdMode.Require)] public static void SumLong(in IntCell c, ref long t) => t += c.V;
    [ForEach(SimdMode = SimdMode.Require)] public static void SumSquares(in IntCell c, ref long t) => t += (long)c.V * c.V;
    [ForEach(SimdMode = SimdMode.Require)] public static void Product(in IntCell c, ref int t) => t = t * c.V;
    [ForEach(SimdMode = SimdMode.Require)] public static void And(in IntCell c, ref int t) => t &= c.V;
    [ForEach(SimdMode = SimdMode.Require)] public static void Or(in IntCell c, ref int t) => t = c.V | t;
    [ForEach(SimdMode = SimdMode.Require)] public static void OrLong(in IntCell c, ref long t) => t |= (long)c.V;
    [ForEach(SimdMode = SimdMode.Require)] public static void Xor(in IntCell c, ref int t) => t ^= c.V * 3;
    [ForEach(SimdMode = SimdMode.Require)] public static void Min(in IntCell c, ref int t) => t = Math.Min(c.V, t);
    [ForEach(SimdMode = SimdMode.Require)] public static void MaxLong(in IntCell c, ref long t) => t = Math.Max(t, c.V);
    [ForEach(SimdMode = SimdMode.Require)] public static void Count(in IntCell c, ref int t) { if (c.V > 40) t++; }
    [ForEach(SimdMode = SimdMode.Require)] public static void CountDown(in ByteCell c, ref int t) { if (c.V > 40) t--; }
    [ForEach(SimdMode = SimdMode.Require)] public static void CountLong(in FloatCell c, ref long t) { if (c.V > 2) t++; }
    [ForEach(SimdMode = SimdMode.Require)] public static void Guarded(in IntCell c, ref int t) { if (t < c.V) t = c.V; }

    [ForEach(SimdMode = SimdMode.Require)] public static void Any(in IntCell c, in int x, ref bool found) => found |= c.V == x;
    [ForEach(SimdMode = SimdMode.Require)] public static void AnyShort(in IntCell c, in int x, ref bool found) => found = found || c.V == x;
    [ForEach(SimdMode = SimdMode.Require)] public static void AnyIf(in IntCell c, in int x, ref bool found) { if (c.V == x) found = true; }
    [ForEach(SimdMode = SimdMode.Require)] public static void AnyByte(in ByteCell c, in int x, ref bool found) { if (c.V == 50) found = true; }
    [ForEach(SimdMode = SimdMode.Require)] public static void AnyLong(in LongCell c, in int x, ref bool found) => found |= c.V == x;
    [ForEach(SimdMode = SimdMode.Require)] public static void AnyMarked(in IntCell c, in int x, ref bool found) { if (c.V == x) found = true; }
    [ForEach(SimdMode = SimdMode.Require)] public static void All(in IntCell c, in int x, ref bool all) => all &= c.V != x;
    [ForEach(SimdMode = SimdMode.Require)] public static void AllShort(in ShortCell c, in int x, ref bool all) => all = all && c.V != 50;
    [ForEach(SimdMode = SimdMode.Require)] public static void AllIf(in DoubleCell c, in int x, ref bool all) { if (c.V == x) all = false; }
    [ForEach(SimdMode = SimdMode.Require)] public static void AllMarked(in IntCell c, in int x, ref bool all) { if (c.V == x) all = false; }
    [ForEach(SimdMode = SimdMode.Require)] public static void Parity(in IntCell c, in int x, ref bool odd) => odd ^= c.V > x;
    [ForEach(SimdMode = SimdMode.Require)] public static void ParityMarked(in IntCell c, in int x, ref bool odd) => odd ^= c.V > x;

    /// <summary>Fields it reduces into beside one it only reads.</summary>
    public struct Report { public int Limit; public int Over; public long Sum; public bool Hit; }

    [ForEach(SimdMode = SimdMode.Require)]
    public static void Fill(in IntCell c, ref Report r)
    {
        if (c.V <= r.Limit) return;
        r.Over++;
        r.Sum += c.V;
        r.Hit = true;
    }

    /// <summary>A quotient may throw for a row: its vector runs the method on the variable's copy.</summary>
    [ForEach(SimdMode = SimdMode.Require)]
    public static void Quotients(in IntCell c, ref int t, ref int or) { if (c.V != 9) t += 1000 / c.V; or |= c.V; }

    [Accumulate]
    public partial record struct Marks([Product] int Product, [Any] bool Any, [All] bool All, [Sum] int Rows) : ISingletonComponent;

    /// <summary>A hand-written Combine of the operations the attributes do not have.</summary>
    public record struct Masks(int Or, int And, int Xor, bool Any, bool All, bool Odd) : IReduction<Masks>, ISingletonComponent
    {
        public static Masks Identity => new(0, -1, 0, false, true, false);

        public static Masks Combine(Masks a, Masks b) => new()
        {
            Or = a.Or | b.Or, And = a.And & b.And, Xor = a.Xor ^ b.Xor, Any = a.Any || b.Any, All = a.All && b.All, Odd = a.Odd ^ b.Odd,
        };
    }

    public record struct Held(int Product, int Or, bool Any) : ISingletonComponent;

    [ForEach(SimdMode = SimdMode.Require)]
    public static void Mark(in IntCell c, ref Reduce<Marks> r, ref Reduce<Masks> m, ref Held held)
    {
        r.Value.Product *= c.V;
        r.Value.Any |= c.V == 77;
        if (c.V == 78) r.Value.All = false;
        r.Value.Rows++;
        m.Value.Or |= c.V;
        m.Value.And &= c.V;
        m.Value.Xor ^= c.V;
        if (c.V == 77) m.Value.Any = true;
        m.Value.All &= c.V != 77;
        m.Value.Odd ^= c.V > 50;
        held.Product *= c.V;
        held.Or |= c.V;
        if (c.V == 77) held.Any = true;
    }

    [ForEach(SimdMode = SimdMode.Require, Parallel = true)]
    public static void MarkParallel(in IntCell c, ref Reduce<Marks> r)
    {
        r.Value.Product *= c.V;
        r.Value.Any |= c.V == 77;
        if (c.V == 78) r.Value.All = false;
        r.Value.Rows++;
    }

    // the caller's variable in a row the pass reads: each row reads what the ones before it left
    [ForEach(SimdMode = SimdMode.Require)] public static void Total(in IntCell c, ref int t) => t += c.V;
    [ForEach(SimdMode = SimdMode.Require)] public static void Both(in IntCell c, ref int a, ref int b) { a += c.V; b += 1; }
    [ForEach] public static void Prefix(ref IntCell c, ref int t) { t += c.V; c.V = t; }

    [Flags] public enum Traits : byte { None = 0, Fast = 1, Armored = 2, Flying = 4 }
    public record struct TraitCell(Traits V) : IComponent;

    [ForEach(SimdMode = SimdMode.Require)] public static void AnyTrait(in TraitCell c, ref Traits t) => t |= c.V;
    [ForEach(SimdMode = SimdMode.Require)] public static void EveryTrait(in TraitCell c, ref Traits t) => t &= c.V;

    /// <summary>A component the row may lack: its rows reduce, the others do not.</summary>
    [ForEach(SimdMode = SimdMode.Require)]
#pragma warning disable EECS026 // the column beside the optional one is what this pass covers
    public static void Extra(in IntCell c, ReadOnlyMaybe<UIntCell> u, ref Bits<uint> t)
#pragma warning restore EECS026
    {
        t.Rows++;
        if (!u.HasValue) return;
        t.Or |= u.Value.V;
        t.And &= u.Value.V;
        t.Xor ^= u.Value.V;
    }

    [View] public ref struct Cells { public ref readonly IntCell Cell; }
    [ForEach] public static void TotalOfView(Cells v, ref int t) => t += v.Cell.V;

    /// <summary>What the loops over a row's buffer leave in their variables.</summary>
    public record struct Seen(int Product, int And, int Or, int Xor, bool Any, bool All, bool Odd) : IComponent;

    [ForEach]
    public static void Elements(in DynamicBuffer<int> b, ref Seen seen)
    {
        int product = 3, and = -1, or = 256, xor = 5;
        bool any = false, all = true, odd = true;
        foreach (int x in b.AsReadOnlySpan())
        {
            product *= x;
            and &= x;
            or |= x;
            if (x > 50) xor ^= x;
            if (x == 77) any = true;
            all &= x != 78;
            odd ^= x > 40;
        }
        seen = new Seen(product, and, or, xor, any, all, odd);
    }
}

public class ReduceOpTests
{
    private static readonly int[] Rows = [0, 1, 7, 16, 63, 64, 65, 129, 1003];

    public delegate void Row<T, TTotal>(in T cell, ref TTotal total) where T : struct, IComponent;

    private delegate void Asked<T>(in T cell, in int x, ref bool found) where T : struct, IComponent;

    /// <summary>A world of <paramref name="rows"/> cells, with <paramref name="holes"/> a third of them removed again, and their values in row order.</summary>
    private static (World World, List<(T Cell, bool Marked)> Values) Filled<T>(int rows, int seed, Func<Random, T> next, bool holes = false) where T : struct, IComponent
    {
        var world = new World();
        var random = new Random(seed);
        var values = new List<(T, bool)>();
        world.Reserve<T>(rows);
        for (int i = 0; i < rows; i++)
        {
            var cell = next(random);
            var entity = world.CreateEntity(cell);
            bool marked = random.Next(3) != 0;
            if (holes && !marked) entity.Remove<T>(); // its row stays: the pass takes the table's rows as masked words
            values.Add((cell, marked));
        }
        return (world, values);
    }

    /// <summary>The method on every row (or every marked row), one by one.</summary>
    private static TTotal ByRow<T, TTotal>(List<(T Cell, bool Marked)> values, TTotal total, Row<T, TTotal> method, bool marked = false) where T : struct, IComponent
    {
        foreach (var (cell, has) in values)
            if (has || !marked) method(in cell, ref total);
        return total;
    }

    /// <summary>Values that reach every bit, both ends of the type and, often, 1 (so that a product stays off zero).</summary>
    private static T Integer<T>(Random random) where T : struct, System.Numerics.IBinaryInteger<T>, System.Numerics.IMinMaxValue<T> => random.Next(8) switch
    {
        0 => T.MinValue,
        1 => T.MaxValue,
        2 => T.CreateTruncating(random.Next(100)),
        3 => T.One,
        _ => T.CreateTruncating(random.NextInt64()) | T.One,
    };

    private delegate void Pass<TTotal>(World world, ref TTotal total);

    private static void Same<T, TTotal>(Func<Random, T> next, TTotal start, Pass<TTotal> pass, Row<T, TTotal> method, bool marked = false) where T : struct, IComponent
    {
        foreach (int rows in Rows)
        {
            var (world, values) = Filled(rows, rows + 5, next, marked);
            using var _ = world;
            var total = start;
            pass(world, ref total);
            pass(world, ref total); // from what the first left
            Assert.That(total, Is.EqualTo(ByRow(values, ByRow(values, start, method, marked), method, marked)), $"{typeof(T).Name}, {rows} rows");
        }
    }

    [Test]
    public void EveryIntegerOperationIsTheMethodsAtEveryLaneSize()
    {
        Same(r => new Folds.SByteCell(Integer<sbyte>(r)), new Folds.Bits<sbyte>(5, 6, 127, 8, 9, 10), (World w, ref Folds.Bits<sbyte> t) => Folds.Bits8(w, ref t), Folds.Bits8);
        Same(r => new Folds.SByteCell(Integer<sbyte>(r)), new Folds.Bits<sbyte>(5, 6, 127, 8, 9, 10), (World w, ref Folds.Bits<sbyte> t) => Folds.BitsMarked8(w, ref t), Folds.BitsMarked8, true);
        Same(r => new Folds.SByteCell(Integer<sbyte>(r)), new Folds.Range<sbyte>(3, 20, 21, 22, 23), (World w, ref Folds.Range<sbyte> t) => Folds.Range8(w, ref t), Folds.Range8);
        Same(r => new Folds.SByteCell(Integer<sbyte>(r)), new Folds.Range<sbyte>(3, 20, 21, 22, 23), (World w, ref Folds.Range<sbyte> t) => Folds.RangeMarked8(w, ref t), Folds.RangeMarked8, true);
        Same(r => new Folds.ByteCell(Integer<byte>(r)), new Folds.Bits<byte>(5, 6, 127, 8, 9, 10), (World w, ref Folds.Bits<byte> t) => Folds.BitsU8(w, ref t), Folds.BitsU8);
        Same(r => new Folds.ByteCell(Integer<byte>(r)), new Folds.Bits<byte>(5, 6, 127, 8, 9, 10), (World w, ref Folds.Bits<byte> t) => Folds.BitsMarkedU8(w, ref t), Folds.BitsMarkedU8, true);
        Same(r => new Folds.ByteCell(Integer<byte>(r)), new Folds.Range<byte>(3, 20, 21, 22, 23), (World w, ref Folds.Range<byte> t) => Folds.RangeU8(w, ref t), Folds.RangeU8);
        Same(r => new Folds.ByteCell(Integer<byte>(r)), new Folds.Range<byte>(3, 20, 21, 22, 23), (World w, ref Folds.Range<byte> t) => Folds.RangeMarkedU8(w, ref t), Folds.RangeMarkedU8, true);
        Same(r => new Folds.ShortCell(Integer<short>(r)), new Folds.Bits<short>(5, 6, 127, 8, 9, 10), (World w, ref Folds.Bits<short> t) => Folds.Bits16(w, ref t), Folds.Bits16);
        Same(r => new Folds.ShortCell(Integer<short>(r)), new Folds.Bits<short>(5, 6, 127, 8, 9, 10), (World w, ref Folds.Bits<short> t) => Folds.BitsMarked16(w, ref t), Folds.BitsMarked16, true);
        Same(r => new Folds.ShortCell(Integer<short>(r)), new Folds.Range<short>(3, 20, 21, 22, 23), (World w, ref Folds.Range<short> t) => Folds.Range16(w, ref t), Folds.Range16);
        Same(r => new Folds.ShortCell(Integer<short>(r)), new Folds.Range<short>(3, 20, 21, 22, 23), (World w, ref Folds.Range<short> t) => Folds.RangeMarked16(w, ref t), Folds.RangeMarked16, true);
        Same(r => new Folds.UShortCell(Integer<ushort>(r)), new Folds.Bits<ushort>(5, 6, 127, 8, 9, 10), (World w, ref Folds.Bits<ushort> t) => Folds.BitsU16(w, ref t), Folds.BitsU16);
        Same(r => new Folds.UShortCell(Integer<ushort>(r)), new Folds.Bits<ushort>(5, 6, 127, 8, 9, 10), (World w, ref Folds.Bits<ushort> t) => Folds.BitsMarkedU16(w, ref t), Folds.BitsMarkedU16, true);
        Same(r => new Folds.UShortCell(Integer<ushort>(r)), new Folds.Range<ushort>(3, 20, 21, 22, 23), (World w, ref Folds.Range<ushort> t) => Folds.RangeU16(w, ref t), Folds.RangeU16);
        Same(r => new Folds.UShortCell(Integer<ushort>(r)), new Folds.Range<ushort>(3, 20, 21, 22, 23), (World w, ref Folds.Range<ushort> t) => Folds.RangeMarkedU16(w, ref t), Folds.RangeMarkedU16, true);
        Same(r => new Folds.IntCell(Integer<int>(r)), new Folds.Bits<int>(5, 6, 127, 8, 9, 10), (World w, ref Folds.Bits<int> t) => Folds.Bits32(w, ref t), Folds.Bits32);
        Same(r => new Folds.IntCell(Integer<int>(r)), new Folds.Bits<int>(5, 6, 127, 8, 9, 10), (World w, ref Folds.Bits<int> t) => Folds.BitsMarked32(w, ref t), Folds.BitsMarked32, true);
        Same(r => new Folds.IntCell(Integer<int>(r)), new Folds.Range<int>(3, 20, 21, 22, 23), (World w, ref Folds.Range<int> t) => Folds.Range32(w, ref t), Folds.Range32);
        Same(r => new Folds.IntCell(Integer<int>(r)), new Folds.Range<int>(3, 20, 21, 22, 23), (World w, ref Folds.Range<int> t) => Folds.RangeMarked32(w, ref t), Folds.RangeMarked32, true);
        Same(r => new Folds.UIntCell(Integer<uint>(r)), new Folds.Bits<uint>(5, 6, 127, 8, 9, 10), (World w, ref Folds.Bits<uint> t) => Folds.BitsU32(w, ref t), Folds.BitsU32);
        Same(r => new Folds.UIntCell(Integer<uint>(r)), new Folds.Bits<uint>(5, 6, 127, 8, 9, 10), (World w, ref Folds.Bits<uint> t) => Folds.BitsMarkedU32(w, ref t), Folds.BitsMarkedU32, true);
        Same(r => new Folds.UIntCell(Integer<uint>(r)), new Folds.Range<uint>(3, 20, 21, 22, 23), (World w, ref Folds.Range<uint> t) => Folds.RangeU32(w, ref t), Folds.RangeU32);
        Same(r => new Folds.UIntCell(Integer<uint>(r)), new Folds.Range<uint>(3, 20, 21, 22, 23), (World w, ref Folds.Range<uint> t) => Folds.RangeMarkedU32(w, ref t), Folds.RangeMarkedU32, true);
        Same(r => new Folds.LongCell(Integer<long>(r)), new Folds.Bits<long>(5, 6, 127, 8, 9, 10), (World w, ref Folds.Bits<long> t) => Folds.Bits64(w, ref t), Folds.Bits64);
        Same(r => new Folds.LongCell(Integer<long>(r)), new Folds.Bits<long>(5, 6, 127, 8, 9, 10), (World w, ref Folds.Bits<long> t) => Folds.BitsMarked64(w, ref t), Folds.BitsMarked64, true);
        Same(r => new Folds.LongCell(Integer<long>(r)), new Folds.Range<long>(3, 20, 21, 22, 23), (World w, ref Folds.Range<long> t) => Folds.Range64(w, ref t), Folds.Range64);
        Same(r => new Folds.LongCell(Integer<long>(r)), new Folds.Range<long>(3, 20, 21, 22, 23), (World w, ref Folds.Range<long> t) => Folds.RangeMarked64(w, ref t), Folds.RangeMarked64, true);
        Same(r => new Folds.ULongCell(Integer<ulong>(r)), new Folds.Bits<ulong>(5, 6, 127, 8, 9, 10), (World w, ref Folds.Bits<ulong> t) => Folds.BitsU64(w, ref t), Folds.BitsU64);
        Same(r => new Folds.ULongCell(Integer<ulong>(r)), new Folds.Bits<ulong>(5, 6, 127, 8, 9, 10), (World w, ref Folds.Bits<ulong> t) => Folds.BitsMarkedU64(w, ref t), Folds.BitsMarkedU64, true);
        Same(r => new Folds.ULongCell(Integer<ulong>(r)), new Folds.Range<ulong>(3, 20, 21, 22, 23), (World w, ref Folds.Range<ulong> t) => Folds.RangeU64(w, ref t), Folds.RangeU64);
        Same(r => new Folds.ULongCell(Integer<ulong>(r)), new Folds.Range<ulong>(3, 20, 21, 22, 23), (World w, ref Folds.Range<ulong> t) => Folds.RangeMarkedU64(w, ref t), Folds.RangeMarkedU64, true);
    }

    [Test]
    public void AFloatExtremumIsTheMethodsBitForBit()
    {
        foreach (bool nan in new[] { false, true })
        {
            Func<Random, float> single = r => r.Next(6) switch { 0 => -0f, 1 => 0f, 2 when nan && r.Next(40) == 0 => float.NaN, 3 => float.NegativeInfinity * (r.Next(2) == 0 ? 1 : -1), _ => r.NextSingle() * 10 - 5 };
            Func<Random, double> wide = r => single(r);
            Same(r => new Folds.FloatCell(single(r)), new Folds.Range<float>(1, 3, -0f, 0, 0), (World w, ref Folds.Range<float> t) => Folds.RangeSingle(w, ref t), Folds.RangeSingle);
            Same(r => new Folds.FloatCell(single(r)), new Folds.Range<float>(1, 3, -0f, 0, 0), (World w, ref Folds.Range<float> t) => Folds.RangeMarkedSingle(w, ref t), Folds.RangeMarkedSingle, true);
            Same(r => new Folds.DoubleCell(wide(r)), new Folds.Range<double>(1, 3, -0d, 0, 0), (World w, ref Folds.Range<double> t) => Folds.RangeDouble(w, ref t), Folds.RangeDouble);
            Same(r => new Folds.DoubleCell(wide(r)), new Folds.Range<double>(1, 3, -0d, 0, 0), (World w, ref Folds.Range<double> t) => Folds.RangeMarkedDouble(w, ref t), Folds.RangeMarkedDouble, true);
        }
        foreach (int rows in new[] { 1, 16, 70 }) // -0 against 0: record equality takes them for one
        {
            var (world, _) = Filled(rows, 1, _ => new Folds.FloatCell(-0f));
            using var __ = world;
            var range = new Folds.Range<float>(1, 0f, -0f, 0, 0);
            Folds.RangeSingle(world, ref range);
            Assert.That(BitConverter.SingleToInt32Bits(range.Low), Is.EqualTo(BitConverter.SingleToInt32Bits(-0f)));
            Assert.That(BitConverter.SingleToInt32Bits(range.High), Is.EqualTo(BitConverter.SingleToInt32Bits(-0f)));
        }
    }

    [Test]
    public void AFastFloatSumAndProductTakeEveryRowOnce()
    {
        // whole numbers and powers of two: exact in any order
        Func<Random, float> single = r => r.Next(4) switch { 0 => 2f, 1 => 0.5f, 2 => -1f, _ => 1f };
        Func<Random, double> wide = r => single(r);
        Same(r => new Folds.FloatCell(single(r)), new Folds.Range<float>(3, 4, 5, 0, 0), (World w, ref Folds.Range<float> t) => Folds.FastSingle(w, ref t), Folds.FastSingle);
        Same(r => new Folds.FloatCell(single(r)), new Folds.Range<float>(3, 4, 5, 0, 0), (World w, ref Folds.Range<float> t) => Folds.FastMarkedSingle(w, ref t), Folds.FastMarkedSingle, true);
        Same(r => new Folds.DoubleCell(wide(r)), new Folds.Range<double>(3, 4, 5, 0, 0), (World w, ref Folds.Range<double> t) => Folds.FastDouble(w, ref t), Folds.FastDouble);
        Same(r => new Folds.DoubleCell(wide(r)), new Folds.Range<double>(3, 4, 5, 0, 0), (World w, ref Folds.Range<double> t) => Folds.FastMarkedDouble(w, ref t), Folds.FastMarkedDouble, true);
    }

    [Test]
    public void ACallersNumberIsTheMethods()
    {
        Func<Random, Folds.IntCell> next = r => new Folds.IntCell(Integer<int>(r));
        Same(next, (int)12, (World w, ref int t) => Folds.Sum(w, ref t), Folds.Sum);
        Same(next, (long)12, (World w, ref long t) => Folds.SumLong(w, ref t), Folds.SumLong);
        Same(next, (long)12, (World w, ref long t) => Folds.SumSquares(w, ref t), Folds.SumSquares);
        Same(next, (int)12, (World w, ref int t) => Folds.Product(w, ref t), Folds.Product);
        Same(next, (int)-5, (World w, ref int t) => Folds.And(w, ref t), Folds.And);
        Same(next, (int)12, (World w, ref int t) => Folds.Or(w, ref t), Folds.Or);
        Same(next, (long)12, (World w, ref long t) => Folds.OrLong(w, ref t), Folds.OrLong);
        Same(next, (int)12, (World w, ref int t) => Folds.Xor(w, ref t), Folds.Xor);
        Same(next, (int)12, (World w, ref int t) => Folds.Min(w, ref t), Folds.Min);
        Same(next, (long)12, (World w, ref long t) => Folds.MaxLong(w, ref t), Folds.MaxLong);
        Same(next, (int)12, (World w, ref int t) => Folds.Count(w, ref t), Folds.Count);
        Same(next, (int)12, (World w, ref int t) => Folds.Guarded(w, ref t), Folds.Guarded);
        Same(r => new Folds.ByteCell(Integer<byte>(r)), 12, (World w, ref int t) => Folds.CountDown(w, ref t), Folds.CountDown);
        Same(r => new Folds.FloatCell(r.NextSingle() * 4), 12L, (World w, ref long t) => Folds.CountLong(w, ref t), Folds.CountLong);
        Same(r => new Folds.IntCell(r.Next(1, 50)), (Sum: 12, Or: 64), (World w, ref (int Sum, int Or) t) => Folds.Quotients(w, ref t.Sum, ref t.Or),
            (in Folds.IntCell c, ref (int Sum, int Or) t) => Folds.Quotients(in c, ref t.Sum, ref t.Or));
    }

    [Test]
    public void ACallersBoolIsTheMethods()
    {
        Asks(r => new Folds.IntCell((int)r.Next(100)), c => (int)c.V, (World w, in int x, ref bool b) => Folds.Any(w, in x, ref b), Folds.Any, false);
        Asks(r => new Folds.IntCell((int)r.Next(100)), c => (int)c.V, (World w, in int x, ref bool b) => Folds.AnyShort(w, in x, ref b), Folds.AnyShort, false);
        Asks(r => new Folds.IntCell((int)r.Next(100)), c => (int)c.V, (World w, in int x, ref bool b) => Folds.AnyIf(w, in x, ref b), Folds.AnyIf, false);
        Asks(r => new Folds.ByteCell((byte)r.Next(100)), c => (int)c.V, (World w, in int x, ref bool b) => Folds.AnyByte(w, in x, ref b), Folds.AnyByte, false);
        Asks(r => new Folds.LongCell((long)r.Next(100)), c => (int)c.V, (World w, in int x, ref bool b) => Folds.AnyLong(w, in x, ref b), Folds.AnyLong, false);
        Asks(r => new Folds.IntCell((int)r.Next(100)), c => (int)c.V, (World w, in int x, ref bool b) => Folds.AnyMarked(w, in x, ref b), Folds.AnyMarked, true);
        Asks(r => new Folds.IntCell((int)r.Next(100)), c => (int)c.V, (World w, in int x, ref bool b) => Folds.All(w, in x, ref b), Folds.All, false);
        Asks(r => new Folds.ShortCell((short)r.Next(100)), c => (int)c.V, (World w, in int x, ref bool b) => Folds.AllShort(w, in x, ref b), Folds.AllShort, false);
        Asks(r => new Folds.DoubleCell((double)r.Next(100)), c => (int)c.V, (World w, in int x, ref bool b) => Folds.AllIf(w, in x, ref b), Folds.AllIf, false);
        Asks(r => new Folds.IntCell((int)r.Next(100)), c => (int)c.V, (World w, in int x, ref bool b) => Folds.AllMarked(w, in x, ref b), Folds.AllMarked, true);
        Asks(r => new Folds.IntCell((int)r.Next(100)), c => (int)c.V, (World w, in int x, ref bool b) => Folds.Parity(w, in x, ref b), Folds.Parity, false);
        Asks(r => new Folds.IntCell((int)r.Next(100)), c => (int)c.V, (World w, in int x, ref bool b) => Folds.ParityMarked(w, in x, ref b), Folds.ParityMarked, true);
    }

    private delegate void AskedPass(World world, in int x, ref bool found);

    private static void Asks<T>(Func<Random, T> next, Func<T, int> value, AskedPass pass, Asked<T> method, bool marked) where T : struct, IComponent
    {
        foreach (int rows in Rows)
        {
            var (world, values) = Filled(rows, rows + 1, next, marked);
            using var _ = world;
            foreach (int x in new[] { -1, 0, 50, 99, rows > 0 ? value(values[^1].Cell) : 7, rows > 0 ? value(values[0].Cell) : 7 })
                foreach (bool start in new[] { false, true })
                {
                    bool found = start, expected = start;
                    pass(world, in x, ref found);
                    foreach (var (cell, has) in values)
                        if (has || !marked) method(in cell, in x, ref expected);
                    Assert.That(found, Is.EqualTo(expected), $"{rows} rows, {x}, from {start}");
                }
        }
    }

    [Test]
    public void AStructOfTheCallersKeepsTheFieldItReads()
    {
        Same(r => new Folds.IntCell(r.Next(100)), new Folds.Report { Limit = 30, Over = 1, Sum = 2 }, (World w, ref Folds.Report t) => Folds.Fill(w, ref t), Folds.Fill);
        Same(r => new Folds.IntCell(r.Next(100)), new Folds.Report { Limit = 100, Over = 1, Sum = 2 }, (World w, ref Folds.Report t) => Folds.Fill(w, ref t), Folds.Fill);
    }

    [Test]
    public void AReduceAndASingletonTakeEveryOperation()
    {
        foreach (int rows in Rows)
            foreach (int top in new[] { 60, 78, 79 })
            {
                var (world, values) = Filled(rows, rows, r => new Folds.IntCell(r.Next(1, top)));
                using var _ = world;
                world.GetOrAddSingleton<Folds.Held>() = new Folds.Held(5, 256, false);
                Folds.Mark(world);
                var (marks, masks, held) = (new Reduce<Folds.Marks> { Value = Folds.Marks.Identity }, new Reduce<Folds.Masks> { Value = Folds.Masks.Identity }, new Folds.Held(5, 256, false));
                foreach (var (cell, _) in values) Folds.Mark(in cell, ref marks, ref masks, ref held);
                Assert.That(world.GetSingleton<Folds.Marks>(), Is.EqualTo(marks.Value));
                Assert.That(world.GetSingleton<Folds.Masks>(), Is.EqualTo(masks.Value));
                Assert.That(world.GetSingleton<Folds.Held>(), Is.EqualTo(held));
                world.GetOrAddSingleton<Folds.Marks>() = Folds.Marks.Identity;
                Folds.MarkParallel(world);
                Assert.That(world.GetSingleton<Folds.Marks>(), Is.EqualTo(marks.Value));
            }
    }

    [Test]
    public void AVariableInARowThePassReadsIsReadAsEachRowLeavesIt([Values(1, 16, 65, 200)] int rows)
    {
        foreach (int at in new[] { 0, rows / 2, rows - 1 })
            foreach (bool marked in new[] { false, true })
            {
                var world = new World();
                using var _ = world;
                var entities = new Entity[rows];
                var values = new Folds.IntCell[rows];
                world.Reserve<Folds.IntCell>(rows);
                for (int i = 0; i < rows; i++)
                {
                    entities[i] = world.CreateEntity(values[i] = new Folds.IntCell(i + 1));
                }
                ref int inRow = ref entities[at].Get<Folds.IntCell>().V;
                for (int i = 1; marked && i < rows; i += 3) entities[i].Remove<Folds.IntCell>();
                Folds.Total(world, ref inRow);
                for (int i = 0; i < rows; i++)
                    if (!marked || i % 3 != 1) Folds.Total(in values[i], ref values[at].V);
                Assert.That(inRow, Is.EqualTo(values[at].V), $"row {at} of {rows}, marked {marked}");

                if (marked) continue;
                Folds.Prefix(world, ref inRow);
                for (int i = 0; i < rows; i++) Folds.Prefix(ref values[i], ref values[at].V);
                for (int i = 0; i < rows; i++) Assert.That(entities[i].Get<Folds.IntCell>(), Is.EqualTo(values[i]), $"row {i}, the total in row {at}");
            }
    }

    [Test]
    public void OneVariableGivenTwiceTakesBothOfEachRowsWrites()
    {
        var (world, values) = Filled(100, 3, r => new Folds.IntCell(r.Next(100)));
        using var _ = world;
        int both = 7, expected = 7;
        Folds.Both(world, ref both, ref both);
        foreach (var (cell, _) in values) Folds.Both(in cell, ref expected, ref expected);
        Assert.That(both, Is.EqualTo(expected));
    }

    [Test]
    public void TheBitsOfAnEnumAreTheMethods()
    {
        Same(r => new Folds.TraitCell((Folds.Traits)(1 << r.Next(3))), Folds.Traits.None, (World w, ref Folds.Traits t) => Folds.AnyTrait(w, ref t), Folds.AnyTrait);
        Same(r => new Folds.TraitCell((Folds.Traits)(r.Next(8) | 2)), (Folds.Traits)7, (World w, ref Folds.Traits t) => Folds.EveryTrait(w, ref t), Folds.EveryTrait);
    }

    [Test]
    public void AComponentTheRowMayLackReducesWhereItIsThere([Values(1, 20, 200)] int rows)
    {
        using var world = new World();
        var random = new Random(rows);
        var (total, expected) = (new Folds.Bits<uint>(0, 0, 255, 1, 2, 3), new Folds.Bits<uint>(0, 0, 255, 1, 2, 3));
        world.Reserve<Folds.IntCell, Folds.UIntCell>(rows);
        for (int i = 0; i < rows; i++)
        {
            uint value = (uint)random.Next(1000);
            var entity = world.CreateEntity(new Folds.IntCell(i), new Folds.UIntCell(value));
            expected.Rows++;
            if (i % 3 == 1) { entity.Remove<Folds.UIntCell>(); continue; }
            expected.Or |= value;
            expected.And &= value;
            expected.Xor ^= value;
        }
        Folds.Extra(world, ref total);
        Assert.That(total, Is.EqualTo(expected));
    }

    [Test]
    public void ALambdasReductionsAreTheRows([Values(0, 1, 20, 200)] int rows)
    {
        var (world, values) = Filled(rows, rows, r => new Folds.IntCell(r.Next(1, 90) | 1));
        using var _ = world;
        world.GetOrAddSingleton<Folds.Held>() = new Folds.Held(3, 256, false);
        world.ForEach(static (in Folds.IntCell c, ref Folds.Held h) => { h.Product *= c.V; h.Or |= c.V; if (c.V == 77) h.Any = true; });
        world.ForEach(static (in Folds.IntCell c, ref Reduce<Folds.Masks> m) => { m.Value.Xor ^= c.V; m.Value.And &= c.V; m.Value.Any |= c.V == 77; m.Value.Odd ^= c.V > 50; });
        var (held, masks) = (new Folds.Held(3, 256, false), Folds.Masks.Identity);
        foreach (var (cell, _) in values)
        {
            held = new Folds.Held(held.Product * cell.V, held.Or | cell.V, held.Any || cell.V == 77);
            masks = masks with { Xor = masks.Xor ^ cell.V, And = masks.And & cell.V, Any = masks.Any || cell.V == 77, Odd = masks.Odd ^ cell.V > 50 };
        }
        Assert.That(world.GetSingleton<Folds.Held>(), Is.EqualTo(held));
        Assert.That(world.GetSingleton<Folds.Masks>(), Is.EqualTo(masks));
    }

    [Test]
    public void AnElementLoopsVariablesAreTheLoops()
    {
        using var world = new World();
        var random = new Random(9);
        var expected = new Dictionary<Entity, Folds.Seen>();
        foreach (int length in new[] { 0, 1, 15, 16, 17, 64, 100, 333 })
            foreach (int top in new[] { 60, 78, 79 })
            {
                var entity = world.CreateEntity(new DynamicBuffer<int>(), new Folds.Seen());
                var seen = new Folds.Seen(3, -1, 256, 5, false, true, true);
                for (int i = 0; i < length; i++)
                {
                    int x = random.Next(1, top) | (i % 7 == 0 ? 1 : 0);
                    entity.Get<DynamicBuffer<int>>().Add(x);
                    seen = new Folds.Seen(seen.Product * x, seen.And & x, seen.Or | x, x > 50 ? seen.Xor ^ x : seen.Xor, seen.Any || x == 77, seen.All && x != 78, seen.Odd ^ x > 40);
                }
                expected[entity] = seen;
            }
        Folds.Elements(world);
        foreach (var (entity, seen) in expected) Assert.That(entity.Get<Folds.Seen>(), Is.EqualTo(seen));
    }

    [Test]
    public void AVariableInARowAViewReadsIsReadAsEachRowLeavesIt([Values(1, 16, 65)] int rows)
    {
        using var world = new World();
        var values = new int[rows];
        var entities = new Entity[rows];
        world.Reserve<Folds.IntCell>(rows);
        for (int i = 0; i < rows; i++) entities[i] = world.CreateEntity(new Folds.IntCell(values[i] = i + 1));
        ref int inRow = ref entities[rows / 2].Get<Folds.IntCell>().V;
        Folds.TotalOfView(world, ref inRow);
        for (int i = 0; i < rows; i++) values[rows / 2] += values[i];
        Assert.That(inRow, Is.EqualTo(values[rows / 2]));
    }

    // Each form is a vector loop: without this a pass that went back to its rows would still give the right results.
    [TestCase("[ForEach] static void M(in A a, ref int t) => t *= a.V;", "ProductFold")]
    [TestCase("[ForEach] static void M(in A a, ref bool t) { if (a.V == 3) t = true; }", "AnyAcross")]
    [TestCase("[ForEach] static void M(ref DynamicBuffer<int> b) { bool all = true; foreach (int x in b.AsSpan()) all &= x != 3; if (all) b.Clear(); }", "AllAcross")]
    [TestCase("[ForEach] static void M(ref DynamicBuffer<int> b) { int n = 0; foreach (int x in b.AsSpan()) n ^= x; b.Add(n); }", "XorFold")]
    [TestCase("static void M(World w) => w.ForEach(static (in A a, ref H h) => h.N |= a.V);", "OrFold")]
    [TestCase("static void M(World w) => w.ForEach(static (in A a, ref Reduce<R> r) => { r.Value.Any |= a.V == 3; r.Value.N *= a.V; });", "AnyAcross")]
    public void TheFormFoldsLanes(string method, string fold)
    {
        const string types = "using EasyEcs; public struct A : IComponent { public int V; } public struct H : ISingletonComponent { public int N; } "
            + "public partial struct R : ISingletonComponent { [Any] public bool Any; [Product] public int N; } ";
        string code = Code(types + $"public static partial class S {{ {method} }}");
        Assert.That(code, Does.Contain(fold), code);
    }

    [TestCase("if (a.V < 0) { e.Destroy(); t++; }", false)]
    [TestCase("if (a.V < 0) { e.Destroy(); n++; }", true)] // no component holds a long
    public void ALoopThatMarksRowsTakesNoVariableThatMayLieInThem(string body, bool vector)
    {
        string source = "using EasyEcs; public struct A : IComponent { public int V; } public static partial class S { [ForEach] static void M(Entity e, in A a, "
            + (vector ? "ref long n" : "ref int t") + $") {{ {body} }} }}";
        var reasons = GeneratorTests.Analyze([source]).Result.Where(d => d.Id is "EECS055" or "EECS056").Select(d => d.GetMessage()).ToArray();
        if (vector) Assert.That(reasons, Is.Empty);
        else Assert.That(string.Concat(reasons), Does.Contain("it takes by ref a variable of a type its components, those it looks up, other values or static fields hold"));
    }

    internal static string Code(string source)
    {
        var tree = CSharpSyntaxTree.ParseText(source, GeneratorTests.Parse, path: "/src/Reductions.cs");
        GeneratorTests.Driver().RunGeneratorsAndUpdateCompilation(GeneratorTests.Compile(GeneratorTests.Components).AddSyntaxTrees(tree), out var output, out _);
        Assert.That(output.GetDiagnostics().Where(d => d.Severity == DiagnosticSeverity.Error), Is.Empty);
        return string.Concat(output.SyntaxTrees.Where(t => t.FilePath.EndsWith(".g.cs")).Select(t => t.ToString())); // a lambda's file too
    }
}
