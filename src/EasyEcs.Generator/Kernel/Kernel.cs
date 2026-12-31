using System.Collections.Generic;
using System.Collections.Immutable;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Operations;

namespace EasyEcs.Generator;

/// <summary>
/// A [ForEach] method written for one row, translated into a <c>System.Numerics.Vector&lt;T&gt;</c> loop over its runs of
/// rows (the idea of Burst and ISPC: the method is the kernel of one lane, the generator writes the vector loop). A
/// method qualifies when every component it takes holds 1 to 4 fields of primitive lane types of one size (float, int
/// and uint, or double, long and ulong: one lane count; a component of several fields is split into one vector per
/// field, <c>EasyEcs.Interleaved</c>), and its body is arithmetic, comparisons, patterns, <c>?:</c>, <c>if</c> /
/// <c>else</c>, <c>return</c>, conversions between those types and <c>Math</c> / <c>MathF</c> functions with an exact
/// vector counterpart, on those fields, locals and uniform values (constants, static readonly fields, singletons and
/// context values, broadcast once per run). Branches become masks: an assignment under a condition is a
/// <c>ConditionalSelect</c>, a <c>return</c> clears its lanes. The rows left after the last whole vector run the method
/// itself, so the results are those of the scalar loop, bit for bit: every operation used is the same IEEE operation per
/// lane (no reassociation, no fused multiply-add the method did not write), integer arithmetic wraps both ways, and
/// conversions saturate like C#'s. An operation that would throw for some lane (<c>Math.Clamp</c> with its min above its
/// max, an integer divided by 0, <c>Math.Abs(int.MinValue)</c>) sends the rows of its vector to the method itself.
/// Anything else (other calls, checked arithmetic, the integer division of 8-byte lanes by what is not a power of two)
/// leaves the method scalar, as written. Lanes of 1 and 2 bytes (byte, sbyte, short,
/// ushort), whose arithmetic C# computes in int, are Kernel.Narrow.cs.
/// </summary>
internal sealed partial class Kernel
{
    /// <param name="Columns">The lane type of each component's column (its first field), in job order (<c>float</c>).</param>
    /// <param name="Setup">Statements before the vector loop: the uniform values and their broadcasts.</param>
    /// <param name="Body">The vector loop's body up to the stores: loads, the translated method.</param>
    /// <param name="Stores">The stores of the components the method writes.</param>
    /// <param name="MaskedBody">
    /// <paramref name="Body"/> for a word of rows of which some pass (<c>__pass</c>, a lane mask): the loaded values of
    /// the components the method writes are kept too.
    /// </param>
    /// <param name="MaskedStores">The stores of a masked body: the lanes <c>__pass</c> leaves out get the values loaded.</param>
    /// <param name="Restore">Statements that set the reductions' lane accumulators back to before this vector (a bail).</param>
    /// <param name="Fold">
    /// Statements after the loop: each reduction's lanes combined into its partial result in lane order
    /// (<c>Reduce&lt;T&gt;.Combine</c>).
    /// </param>
    /// <param name="Size">The lanes' size in bytes: 1, 2, 4 or 8.</param>
    /// <param name="Mask">The element type of a lane mask: <c>sbyte</c>, <c>short</c>, <c>int</c> or <c>long</c>.</param>
    /// <param name="Lane">
    /// The lane type of the narrowest columns, whose vector count is the loop's step (a column of lanes twice as wide is
    /// read as two vectors per step).
    /// </param>
    /// <param name="Interleaves">A component has several fields: the loop needs <c>EasyEcs.Interleaved.IsAccelerated</c>.</param>
    /// <param name="Bails">
    /// The body sets <c>__bail</c> when a lane would throw: the rows of that vector then run the method itself, before any
    /// store.
    /// </param>
    /// <param name="Flat">
    /// The loop over flat lanes when the method treats each field alike (<see cref="FlatCode"/>), else null: words of rows
    /// of which only some pass still take the loop above.
    /// </param>
    /// <param name="Cold">The reason of the first cold branch (what the loop cannot express under a condition it computes:
    /// a vector with a lane that takes it runs the method), or null.</param>
    /// <param name="Wide">
    /// A component is wide (Kernel.Wide.cs): the job's layout checks the loop also needs (<c>__layout1 &amp;&amp; ...</c>),
    /// in the forms that pay (<see cref="Code.Wide512"/>, <see cref="Code.Wide128"/>; masked words too, their lanes kept where rows do not pass); else null.
    /// </param>
    /// <param name="Statics">The job's static members: the permutes' and table lookups' indexes and the layout checks.</param>
    internal sealed record Code(EquatableArray<string> Columns, string Setup, string Body, string Stores, string MaskedBody,
        string MaskedStores, string Restore, string Fold, int Size, string Mask, string Lane, bool Interleaves, bool Bails, FlatCode? Flat, string? Cold = null,
        string? Wide = null, string Statics = "")
    {
        /// <summary>
        /// The static arrays the loop reads without a check, each as the test that it is there and long enough
        /// (<c>Waypoints.Xs is { Length: >= 16 }</c>): a run where one fails is the method's, row by row (Kernel.Arrays.cs).
        /// </summary>
        public EquatableArray<string> Arrays { get; init; } = new([]);

        /// <summary>
        /// The structural change the loop marks rows for, applied after the pass ("Set global::Dead", "Destroy"; at
        /// most one), with the job's fields <c>d0</c> (the marks) and <c>v0</c> (a Set's value): Kernel.Structural.cs.
        /// </summary>
        public EquatableArray<string> StructuralChanges { get; init; } = new([]);

        /// <summary>
        /// Every row must take the vector form (it marks rows or emits records, which the method itself would do at
        /// once): the rows past the last whole vector run it through a copy, and hardware without the loop's vectors
        /// runs the method's own job.
        /// </summary>
        public bool VectorTail { get; init; }

        /// <summary>
        /// What a pass that must take every row in vectors tests once before it (<c>__p2.Low &lt;= __p2.High</c>, the
        /// values of parameters by their index): the bounds of a Math.Clamp that would throw. Where one is false the
        /// method's own job runs, which throws as written.
        /// </summary>
        public EquatableArray<string> InOrder { get; init; } = new([]);

        /// <summary>
        /// It reduces, keeps a running total or emits: a row its own destroy would have taken out of the pass before its turn
        /// (a child of the destroyed entity) would be counted, so <c>World.DestroysAlone</c> asks for more.
        /// </summary>
        public bool CountsRows { get; init; }

        /// <summary>
        /// It emits records of several 8-byte lanes: only 512-bit vectors take it. With four rows a vector, telling which
        /// pass and moving them costs more than the rows one by one where a tenth or fewer pass (1.1 - 1.4 times).
        /// </summary>
        public bool Records512 { get; init; }

        /// <summary>
        /// Statements that read the setup's values again after the method ran a vector's rows, or "" when it never does
        /// (<see cref="Reread"/>).
        /// </summary>
        public string Reread { get; init; } = "";

        /// <summary>The job columns (1-based) the loop writes: a tail copies them back.</summary>
        public EquatableArray<int> Written { get; init; } = new([]);

        /// <summary>The loop gathers other entities' fields (Kernel.Lookups.cs): it runs where <c>LookupLanes.IsAccelerated</c>.</summary>
        public bool Gathers { get; init; }

        /// <summary>
        /// The loop draws EntityRandom numbers (Kernel.Random.cs): six 8-byte multiplies per lane, which pay at 256 bits
        /// and up; it runs where <c>RandomLanes.IsAccelerated</c> (the Vector512 loop where <c>IsAccelerated512</c>).
        /// </summary>
        public bool Draws { get; init; }

        /// <summary>
        /// The reductions' accumulators that carry a chain from one vector to the next as long as a floating-point add,
        /// Min or Max (3-4 cycles, against 1 for integers), as <c>name|op</c> (<c>__a1_0|+</c>, <c>__a2_1|Min</c>):
        /// the loop over whole vectors runs two vectors per iteration into two sets of them, which halves the chain
        /// (<c>SystemGenerator.VectorLoops</c>). A float sum is here only under FloatMode.Fast, which allows another
        /// order of its rows; Min and Max give the same result in any order.
        /// </summary>
        public EquatableArray<Chain> Chains { get; init; } = new([]);

        /// <summary>
        /// The Lookup parameters whose chases the loop prefetches ahead of each vector (Kernel.Lookups.cs) when the job's
        /// <c>f{i}</c> says the pass is past the last-level cache (<c>Lookup&lt;T&gt;.PrefetchesPastLastLevel</c>, set once per pass).
        /// </summary>
        public EquatableArray<int> Prefetched { get; init; } = new([]);

        /// <summary>
        /// The job columns (1-based) the loop over whole vectors writes without reading (Kernel.Streams.cs): a run past
        /// the last-level cache streams them (<c>StreamingStores.Pays</c>, once per run). Only for a loop that runs every
        /// vector alike: no bail, gather, wide component, marked rows, records, reduction or Maybe&lt;T&gt; (its column is
        /// a ref struct of the run, which a method of the job cannot take with the column refs).
        /// </summary>
        public EquatableArray<int> Streamed { get; init; } = new([]);

        /// <summary>The loop streams a column past the last-level cache: its own, or its flat loop's.</summary>
        public bool Streams => Streamed.Length > 0 || Flat is { Streamed.Length: > 0 };

        /// <summary>
        /// A wide component's AVX-512 form pays (its lines start with <see cref="Mark512"/>): the Vector512 loop runs it
        /// where <c>Avx512F.IsSupported</c>.
        /// </summary>
        public bool Wide512 { get; init; }

        /// <summary>
        /// A wide component's 128-bit form pays (its lines start with <see cref="Mark128"/>): the Vector&lt;T&gt; loop
        /// runs it where <c>Interleaved.IsWideAccelerated</c> (ARM64).
        /// </summary>
        public bool Wide128 { get; init; }

        /// <summary>
        /// A component holds more lanes than a loop over rows splits (an inline array, Kernel.Unrolled.cs): only
        /// <see cref="Flat"/> runs, its masked words too where a power of two of 4- or 8-byte lanes makes a row
        /// (SystemGenerator.MaskedFlat, shape 30), else the method; the row loop's texts are not a loop.
        /// </summary>
        public bool FlatOnly { get; init; }

        /// <summary>The masked words' loop declares more locals than the JIT inlines (Kernel.Unrolled.cs): they run the method.</summary>
        public bool MaskedScalar { get; init; }

        /// <summary>
        /// The loop keeps its emitted form, not the lane kernel's: a method sharing its walk with others (a system's
        /// fused group) whose lane walk would push the runner, which inlines every method of the group, past the
        /// locals the JIT inlines into it (<c>SystemGenerator.WithSharedWalks</c>).
        /// </summary>
        public bool LoopsKept { get; init; }

        /// <summary>
        /// A wide component's AVX2 form pays (its lines start with <see cref="Mark256"/>, heavy math only): a Vector&lt;T&gt;
        /// loop of its own runs it where <c>Interleaved.IsWide256</c> and the AVX-512 form does not run.
        /// </summary>
        public bool Wide256 { get; init; }

        /// <summary>
        /// The largest index the vector form holds exactly in its narrow lanes (<see cref="Lane.IndexFits"/>), which the
        /// caller checks before entering it; 0 when it assumes none.
        /// </summary>
        public long IndexTop { get; init; }

        /// <summary>
        /// The loop of a pair method (Kernel.Neighbors.cs): <see cref="Setup"/> before the clusters, <see cref="Body"/>
        /// the loads of a cluster's rows, <see cref="MaskedBody"/> one neighbor against them (its values broadcast
        /// first), <see cref="MaskedStores"/> the cluster's stores; the lanes are a cluster's (<c>__pass</c>).
        /// </summary>
        public bool Pairs { get; init; }

        /// <summary>
        /// The mask local that every write of the loop is under (the method's last statement an <c>if</c> without an
        /// <c>else</c>, nothing before it writing), or null: the emitted loops skip a vector whose rows none passes
        /// before its stores (<c>if (__m0 == Zero) continue;</c>, SystemGenerator.VectorLoops), as the method skips
        /// the rows it does not change. Only for a loop with nothing after the body but its stores: no reduction,
        /// bail, gather, wide component, marked rows, records or lanes of two sizes.
        /// </summary>
        public string? Skip { get; init; }

        /// <summary>
        /// Whole runs take the Vector512 loop alone, the rows past it the method; masked words every width. A vector
        /// type's equality (<c>Kernel.VectorEquality</c>, shape 32): the method compares a row in one instruction, the
        /// loop deinterleaves both values first (Load4 each), which pays at 16 rows a vector and not at 8 (Sync at 1,000
        /// rows 40 % slower with AVX2 than the method); a masked word's rows the method tests bit by bit, which the
        /// loop beats at both widths.
        /// </summary>
        public bool Whole512 { get; init; }

        /// <summary>
        /// A <see cref="Whole512"/> loop whose <see cref="Skip"/> is a vector type's <c>!=</c> of two columns that are each
        /// the whole vector (Sync's <c>facing.Value != sent.Value</c>), as "left right lanes": below AVX-512 a whole run
        /// compares the rows as they lie, two or four a Vector256, skips a vector whose rows are all equal and runs the
        /// method on the rows of any other and the rows after them, a block untested, or, where a block's rows mix, this
        /// loop's <c>Vector&lt;T&gt;</c> form (SystemGenerator.RowTest; shapes 33 and 35: where the deinterleave cost more
        /// than the method's one compare a row, the flat compare costs less).
        /// </summary>
        public string? RowTest { get; init; }
    }

    /// <summary>
    /// A loop that reads the columns as flat arrays of lanes, <paramref name="Fields"/> lanes per row (a row's fields are
    /// consecutive): what the method does to field i of each component it does to every field i alike, so every lane
    /// runs the same operations and no deinterleaving is needed. The loop variable <c>i</c> counts lanes.
    /// </summary>
    /// <param name="Setup">The uniform values and broadcasts.</param>
    /// <param name="Body">Loads (one vector per component) and the method's statements for one field.</param>
    /// <param name="Stores">The stores of the components the method writes.</param>
    /// <param name="Fields">The fields of every component: lanes per row.</param>
    internal sealed record FlatCode(string Setup, string Body, string Stores, int Fields)
    {
        /// <summary>The columns the flat loop writes without reading (<see cref="Code.Streamed"/>).</summary>
        public EquatableArray<int> Streamed { get; init; } = new([]);

        /// <summary>
        /// A whole value written under a condition, several rows a Vector512 (shape 32): every written column is stored
        /// under its select's mask (<c>Interleaved.StoreSelected</c>, AVX-512's masked store), never loaded, and only the
        /// Vector512 loop runs (SystemGenerator.FlatLoops); without AVX-512 the rows run the method.
        /// </summary>
        public bool Selected512 { get; init; }

        /// <summary>
        /// A statement of the body is of some fields only (<see cref="FieldLanes"/>): its writes are selected under the
        /// lanes of those fields.
        /// </summary>
        public bool Partial { get; init; }
    }

    /// <summary>
    /// A token of a partial flat loop's text (<see cref="FlatCode.Partial"/>): the vector's place in a chunk of whole rows,
    /// 0 to <see cref="FlatCode.Fields"/> - 1. A vector of a power of two of lanes starts at field 0 of a row of 2 or 4
    /// lanes, and at another field each time of a row of 3: there the loop writes the body once per place, each with its
    /// own lanes of the fields (SystemGenerator.FlatLoops).
    /// </summary>
    internal const string Place = "\u0001Place";

    /// <summary>The lanes of the fields <paramref name="set"/> (bit f for field f) of a flat loop's vector, declared once per run.</summary>
    private string FieldLanes(int set, int fields)
    {
        string name = $"__f{set}_{Place}";
        if (_fieldSets.Add(set))
            _setup.Append($"var {name} = {Interleaved}.Fields{_size * 8}{LanesForm}({set}, {fields}, {Place});\n");
        return name;
    }

    private readonly HashSet<int> _fieldSets = new();

    /// <summary>
    /// The vector type the loop names, as a token: <c>SystemGenerator.VectorLoops</c> writes the Vector512 loop and the
    /// Vector&lt;T&gt; loop from one text by replacing this token alone (and <see cref="SquareRoot"/>), never text that
    /// names user types (a setup line holds <c>ref readonly global::System.Numerics.Vector3 __p1</c> as written). The
    /// prefix U+0001 occurs in no C# token outside a literal, and the loop's literals are formatted here.
    /// </summary>
    internal const string V = "\u0001Vector";

    /// <summary>
    /// A loop's text for a width that runs on x64 without AVX (Vector&lt;T&gt;, Vector128): a loop with one select
    /// selects through <c>Interleaved.Select</c>, the same bits. There SSE4.1's blend reads its mask from XMM0, and where
    /// the register allocator put a value the loop keeps (a hoisted constant, an accumulator) in XMM0, it stores and
    /// reloads it around the blend in every iteration: a store-to-load chain carried by the loop, which bounds a short
    /// loop (KernelBenchmark under DOTNET_EnableAVX=0: Tally, Cool, Brighten and Step took 1.4-2.3 times as long with
    /// the blend as with the xor form). A loop with several selects keeps ConditionalSelect: the xor form costs two
    /// uops more per select and three cycles of latency where the blend takes one, which a chain of nested selects adds
    /// up (Grade 18-22 % slower), and its temporaries count against the JIT's hoisting, which then loads every constant
    /// in each iteration (Gate 24 % slower at 100k), while the spill, where there is one, costs an iteration once for
    /// all its selects. Called before <see cref="V"/> is replaced, on the text of one loop. The Vector512 text keeps
    /// ConditionalSelect (AVX-512 masks).
    /// </summary>
    internal static string Selects(string text) =>
        Count(text, ConditionalSelect) == 1 ? text.Replace(ConditionalSelect, "global::EasyEcs.Interleaved.Select(") : text;

    /// <inheritdoc cref="Selects(string)"/>
    internal static System.Text.StringBuilder Selects(System.Text.StringBuilder text) =>
        Count(text.ToString(), ConditionalSelect) == 1 ? text.Replace(ConditionalSelect, "global::EasyEcs.Interleaved.Select(") : text;

    private const string ConditionalSelect = V + ".ConditionalSelect(";

    /// <summary>How many times <paramref name="token"/> occurs in <paramref name="text"/>, not overlapping.</summary>
    private static int Count(string text, string token)
    {
        int count = 0;
        for (int at = text.IndexOf(token, System.StringComparison.Ordinal); at >= 0; at = text.IndexOf(token, at + token.Length, System.StringComparison.Ordinal)) count++;
        return count;
    }

    /// <summary>The token of the lane masks' form: <c>Interleaved.Lanes32</c>, <c>Interleaved.Lanes32In512</c>.</summary>
    internal const string LanesForm = "\u0001In512";

    /// <summary>
    /// The token of the rows a loop visits, as bits (<c>MaybeColumn.StampPresent</c>): every row of a run
    /// (<c>ulong.MaxValue</c>), or a masked word's <c>pass</c>.
    /// </summary>
    internal const string Visited = "\u0001Visited";

    /// <summary>
    /// The token of the statements that leave the loop over vectors for the rows up to <c>__end</c>, which run the method
    /// before the loop goes on after them: a lookup whose entities live in several tables takes it before the gathers it
    /// would waste (Kernel.Lookups.cs).
    /// </summary>
    internal const string RunRows = "\u0001RunRows";

    /// <summary>The reason a method reading other entities keeps its rows one by one unless it asks for the gathers.</summary>
    internal const string GathersOnRequest = "it reads other entities through a Lookup<T>: a vector loop gathers them, faster over many rows and where a vector's targets share a table, else up to 1.2 times as slow over 1,000 rows and 1.5 over a few; SimdMode = SimdMode.Require asks for it";

    /// <summary>The token of the square root: Vector.SquareRoot, Vector512.Sqrt.</summary>
    internal const string SquareRoot = V + ".SquareRoot(";
    private const string Interleaved = "global::EasyEcs.Interleaved";

    /// <summary>The most fields a component of a vector loop has: the forms of <c>EasyEcs.Interleaved</c>.</summary>
    private const int MaxFields = 4;

    private int _size;      // bytes per lane: 1, 2, 4 or 8 (twice _base while a half of a pair is translated)
    private string _mask;   // the lane type of masks: sbyte, short, int or long (all bits set where true)
    /// <summary>The components: their index (job column k), their lane fields in memory order, and whether they are written.</summary>
    private readonly Dictionary<IParameterSymbol, (int Index, LaneField[] Fields, bool Ref)> _components = new(SymbolEqualityComparer.Default);
    private readonly Dictionary<IParameterSymbol, string> _uniformParams = new(SymbolEqualityComparer.Default);
    /// <summary>The Reduce&lt;T&gt; parameters: T's fields, how T.Combine combines each (<see cref="ReduceOp"/>), the run's partial result.</summary>
    private readonly Dictionary<IParameterSymbol, Reduction> _reductions = new(SymbolEqualityComparer.Default);

    /// <summary>
    /// The scalar counters of sums whose every write adds 1 under a condition (<see cref="Counted"/>): the counter's
    /// name (<c>__a{index}_{field}c</c>, an accumulator's name so a cell pass hoists it with the others), its reduction
    /// and field.
    /// </summary>
    private readonly Dictionary<string, (Reduction Reduction, int Field)> _counters = new();
    private readonly Dictionary<ILocalSymbol, string> _locals = new(SymbolEqualityComparer.Default);
    private readonly Dictionary<string, string> _broadcasts = new();
    private readonly StringBuilder _setup = new();
    private readonly Body _body = new();
    private readonly HashSet<int> _written = new();
    /// <summary>
    /// The Maybe&lt;T&gt; / ReadOnlyMaybe&lt;T&gt; parameters: their position i (the job's column <c>m{i}</c>) and T's lane
    /// fields. Each is a lane mask <c>__has{i}</c> (the rows that have T) and one vector per field <c>__q{i}_{f}</c>.
    /// </summary>
    private readonly Dictionary<IParameterSymbol, (int Index, LaneField[] Fields)> _optionals = new(SymbolEqualityComparer.Default);
    /// <summary>The paths from each component (or optional's T) to its lanes, in lane order (<see cref="Paths"/>).</summary>
    private readonly Dictionary<IParameterSymbol, IFieldSymbol[][]> _paths = new(SymbolEqualityComparer.Default);
    private readonly HashSet<int> _writtenOptionals = new();
    /// <summary>
    /// What each mask atom (a mask temp, or one negated: <c>~__m3</c>) proves: the optionals whose component every lane
    /// it holds has. A read of <c>m.Value</c> under a mask that proves m needs no check.
    /// </summary>
    private readonly Dictionary<string, HashSet<int>> _implied = new();
    private readonly HashSet<string> _guarded = new();
    private string? _active;  // the lanes the expression being translated is evaluated for (null: every lane)
    private string? _alive; // lanes that have not returned yet, once a return under a condition cleared some
    private IOperation? _skipBranch; // the method's last statement, an if without an else after locals alone (Code.Skip)
    private string? _skip; // its mask local, once translated
    private (IOperation Op, int Left, int Right, int Lanes)? _rowTest; // a != of two whole vector columns (Code.RowTest)
    private bool _skipsByRowTest; // the skip's condition is that != alone
    private bool _equality; // a vector type's == / != (Code.Whole512)
    private bool _bails;
    private string? _cold; // the reason of the first cold branch: what its rows run the method for
    private bool _fast; // FloatMode.Fast: float sums reordered and the vector approximations of Sin, Exp, Log and kin
    private int _temps;
    private int _flat = -1; // translating the statements of field _flat of a flat loop: that field is lane 0, others refused
    private HashSet<int>? _spread; // a flat loop's components of one field per row beside whole values: each row's value spread over its lanes

    private Kernel(int size)
    {
        _size = _base = size;
        _mask = MaskOf(size);
    }

    /// <summary>
    /// The loop's statements as two texts: for every row of a vector, and for a word of rows of which some pass
    /// (<c>__pass</c>), where a write of what the loop stores (a component's lane, a reduction's accumulator, an optional's
    /// lane) also leaves the lanes that do not pass as they are: <c>__pass</c> joins its mask, so no store or fold
    /// selects them back afterwards (<see cref="Write"/>).
    /// </summary>
    private sealed class Body
    {
        private readonly StringBuilder _all = new(), _masked = new();

        public Body Append(string text)
        {
            _all.Append(text);
            _masked.Append(text);
            return this;
        }

        /// <summary>A statement written one way for whole vectors, another for masked words.</summary>
        public void Append(string all, string masked)
        {
            _all.Append(all);
            _masked.Append(masked);
        }

        public void Insert(int at, string text)
        {
            _all.Insert(at, text);
            _masked.Insert(at, text);
        }

        /// <summary>
        /// The texts from <paramref name="from"/> on (<see cref="Length"/>), each rewritten by <paramref name="rewrite"/>
        /// (Kernel.Unrolled.cs: a step's locals named as the first step's).
        /// </summary>
        public void Rewrite((int All, int Masked) from, System.Func<string, string> rewrite)
        {
            string all = rewrite(_all.ToString(from.All, _all.Length - from.All)), masked = rewrite(_masked.ToString(from.Masked, _masked.Length - from.Masked));
            _all.Length = from.All;
            _masked.Length = from.Masked;
            _all.Append(all);
            _masked.Append(masked);
        }

        /// <summary>The text for whole vectors from <paramref name="from"/> on.</summary>
        public string From(int from) => _all.ToString(from, _all.Length - from);

        /// <summary>Both texts' lengths, to undo a branch (<see cref="Save"/>).</summary>
        public (int All, int Masked) Length
        {
            get => (_all.Length, _masked.Length);
            set => (_all.Length, _masked.Length) = value;
        }

        /// <summary>Drops the lines <paramref name="line"/>; false when there is none.</summary>
        public bool Remove(string line)
        {
            if (!Contains(line)) return false;
            _all.Replace(line, "");
            _masked.Replace(line, "");
            return true;
        }

        public bool Contains(string text) => _all.ToString().Contains(text);

        /// <summary>
        /// Drops the narrow values (<c>var __wN = ...;</c>, pure vector arithmetic) that nothing reads: a sum is followed
        /// both wrapping and saturated (<see cref="Wide"/>), and only one of them may reach a comparison or a store. The
        /// JIT does not always drop an unused vector chain, and every value left counts toward its local budget.
        /// <paramref name="elsewhere"/> is the rest of the loop's text (setup, stores, masked stores), which may read one.
        /// </summary>
        public void Prune(string elsewhere)
        {
            for (bool dropped = true; dropped;)
            {
                dropped = false;
                string all = _all.ToString(), masked = _masked.ToString();
                foreach (Match m in Declared.Matches(all))
                {
                    string id = m.Groups[1].Value;
                    var name = new Regex($@"\b{id}\b");
                    int declarations = Count(all, m.Value) + Count(masked, m.Value);
                    if (name.Matches(all).Count + name.Matches(masked).Count + name.Matches(elsewhere).Count > declarations) continue;
                    _all.Replace(m.Value, "");
                    _masked.Replace(m.Value, "");
                    dropped = true;
                }
            }
        }

        private static readonly Regex Declared = new(@"(?m)^var (__w\d+) = [^\n]*;\n");

        /// <summary>
        /// Turns the one statement <c>{name} |= x;</c> of each text into its declaration <c>var {name} = x;</c>, or, where x
        /// is a local no later line writes, drops it and names x where the text names {name}; false (nothing changed) when
        /// either text ORs into it more or less than once, or the statement is not on a line of its own at the start (a
        /// nested block would scope the declaration). The caller appends the lines reading {name} first.
        /// </summary>
        public bool DeclareOnce(string name)
        {
            string or = name + " |= ";
            string all = _all.ToString(), masked = _masked.ToString();
            if (Count(all, or) != 1 || Count(masked, or) != 1) return false;
            int a = all.IndexOf(or, System.StringComparison.Ordinal), m = masked.IndexOf(or, System.StringComparison.Ordinal);
            if (a > 0 && all[a - 1] != '\n' || m > 0 && masked[m - 1] != '\n') return false;
            Swap(_all, DeclaredIn(all, a, name, or));
            Swap(_masked, DeclaredIn(masked, m, name, or));
            return true;
        }

        /// <summary><see cref="DeclareOnce"/> in one text, whose statement starts at <paramref name="at"/>.</summary>
        private static string DeclaredIn(string text, int at, string name, string or)
        {
            if (Alias(text, at + or.Length) is not { } source) return text.Substring(0, at) + "var " + name + " = " + text.Substring(at + or.Length);
            // name |= x; of a plain local nothing writes after: the local itself, without a second name
            int end = text.IndexOf('\n', at) + 1;
            return text.Substring(0, at) + new Regex($@"\b{name}\b").Replace(text.Substring(end), source);
        }

        /// <summary>
        /// The local the statement at <paramref name="at"/> ORs in when it is a plain name no later line writes, else null.
        /// </summary>
        private static string? Alias(string text, int at)
        {
            int end = text.IndexOf(";\n", at, System.StringComparison.Ordinal);
            if (end < 0) return null;
            string value = text.Substring(at, end - at);
            if (!Identifier.IsMatch(value)) return null;
            return new Regex($@"\b{value}\s*[|&^+\-*/]?=[^=]").IsMatch(text.Substring(end)) ? null : value;
        }

        private static readonly Regex Identifier = new(@"^[A-Za-z_][A-Za-z0-9_]*$");

        private static void Swap(System.Text.StringBuilder sb, string text)
        {
            sb.Clear();
            sb.Append(text);
        }

        /// <summary>The text for masked words.</summary>
        public string Masked => _masked.ToString();

        public override string ToString() => _all.ToString();
    }

    /// <summary>The text <see cref="Live"/> replaces with the lanes a statement is computed for.</summary>
    private const string LiveLanes = "__lanes";

    /// <summary>
    /// A statement over the lanes it is computed for (<see cref="LiveLanes"/> in <paramref name="statement"/>): the lanes
    /// <paramref name="active"/> holds (null: every lane) of a whole vector, and of them the rows that pass
    /// (<c>__pass</c>) in a masked word. Written in place rather than kept in a local, since every local counts towards
    /// the 32 a runner inlines (<see cref="SystemGenerator.InlinedLocals"/>). Every lane of a whole vector stays written
    /// <c>AllBitsSet</c> in a bail's test (<c>(AllBitsSet &amp; m) != Zero</c>), though the JIT folds the and: written
    /// <c>m != Zero</c>, the test moved after the division it guards in KernelBenchmark's Share (the same instructions),
    /// which measured about 10 % slower at 1,000 rows (feat-generated-text-2; GeneratedTextTests counts these).
    /// </summary>
    private void Live(string? active, string statement) => _body.Append(
        statement.Replace(LiveLanes, active ?? $"{Vec(_mask)}.AllBitsSet"),
        statement.Replace(LiveLanes, active == null ? "__pass" : $"(__pass & {active})"));

    /// <summary>The lane type of masks of lanes of <paramref name="size"/> bytes.</summary>
    private static string MaskOf(int size) => size switch { 1 => "sbyte", 2 => "short", 4 => "int", _ => "long" };

    /// <param name="Index">The parameter's position: its accumulators are <c>__a{Index}_{field}</c>.</param>
    /// <param name="Name">T's name, or the variable's: for messages.</param>
    /// <param name="Fields">T's fields, in declaration order; or the one lane of a variable an element loop sums into.</param>
    /// <param name="Ops">How T.Combine combines each field, or how the method writes the variable.</param>
    /// <param name="Partial">The run's partial result (a <c>Reduce&lt;T&gt;</c> local of the job), or the variable.</param>
    /// <param name="Type">T, the singleton reduced into; null for a variable of the method an element loop sums into
    /// (Kernel.Loops.cs), whose lanes fold into the variable itself.</param>
    /// <param name="Running">
    /// A singleton taken by ref whose written fields are running totals (<see cref="RunningTotals"/>): its lanes fold into
    /// the singleton's fields themselves (<c>s{i}.F</c>), not into a Reduce&lt;T&gt;'s partial result. A struct of the
    /// caller's taken by ref the same (<c>l{i}.F</c>, the run's copy of it).
    /// </param>
    private sealed record Reduction(int Index, string Name, LaneField[] Fields, ReduceOp[] Ops, string Partial, INamedTypeSymbol? Type, bool Running = false, KeptRow? Kept = null)
    {
        /// <summary>The value field <paramref name="f"/>'s lanes fold into, as the generated code names it.</summary>
        public string Into(int f) => Type == null ? Partial : Running ? $"{Partial}.{Fields[f].Name}" : $"{Partial}.Value.{Fields[f].Name}";
    }

    /// <summary>
    /// A <c>[MinBy]</c> / <c>[MaxBy]</c> reduction kept per lane (MPI's MINLOC): its key in <c>__a{i}_0</c> (field 0 of the
    /// reduction) and the row the key came from in <c>__a{i}_1</c> (an int lane per row, -1 for none), folded after the
    /// loop into the key and the entity of the best row; <see cref="Key"/> and <see cref="Holder"/> are the members as code names them, the entity's an
    /// <c>Entity</c> (<see cref="IsEntity"/>) or an <c>EntityId</c>.
    /// </summary>
    private sealed record KeptRow(string Key, string Holder, bool IsEntity, bool Lowest);

    /// <summary>
    /// Why the method runs one row at a time: the first construct the vector loop cannot express. <c>IsFixable</c> when
    /// the user can rewrite it without changing what the method computes, and the reason then names the rewrite;
    /// <c>SplitComponent</c> is the component whose used fields the reason advises to move into a component of their own.
    /// </summary>
    private sealed class Unsupported(string reason, bool isFixable = false, string? splitComponent = null) : System.Exception(reason)
    {
        public string Reason { get; } = reason;
        public bool IsFixable { get; } = isFixable;
        public string? SplitComponent { get; } = splitComponent;

        /// <summary>About the whole method (its structural change, its records), not one branch: no cold branch takes it.</summary>
        public bool IsWholeMethod { get; init; }
    }

    /// <summary>
    /// Why <see cref="Vectorize(IMethodSymbol, MethodDeclarationSyntax, SemanticModel, System.Func{int, Symbols.ParamKind, string}, System.Threading.CancellationToken, out ScalarReason?)"/>
    /// left a method scalar: <paramref name="Text"/>, what EECS055 and EECS056 report; <paramref name="IsFixable"/>,
    /// whether the user can rewrite the method for a vector loop (the text then names the rewrite: EECS055 warns) or the
    /// algorithm needs what stops it (EECS055 suggests); <paramref name="SplitComponent"/>, the fully qualified name of
    /// the component whose used fields the text advises to split out (EECS091 leaves that component to EECS055).
    /// </summary>
    public sealed record ScalarReason(string Text, bool IsFixable, string? SplitComponent);

    /// <summary>
    /// The vector loop of a [ForEach] method, or null with the reason it runs one row at a time
    /// (<paramref name="reason"/>: "component Position has 5 fields"). The one test of what qualifies: the generator
    /// emits the loop it returns, and the analyzer reports the reason (EECS055, EECS056), so a method the generator
    /// leaves scalar is exactly a method reported. <paramref name="fieldOf"/> names the job field holding parameter i
    /// (a singleton's <c>s{i}</c>, a context value's <c>x{i}</c>).
    /// </summary>
    public static Code? Vectorize(IMethodSymbol method, MethodDeclarationSyntax syntax, SemanticModel model,
        System.Func<int, Symbols.ParamKind, string> fieldOf, System.Threading.CancellationToken ct, out string? reason)
    {
        var code = Vectorize(method, syntax, model, fieldOf, ct, out ScalarReason? why);
        reason = why?.Text;
        return code;
    }

    /// <summary>The same test, with the kind of its reason (<see cref="ScalarReason"/>), for the analyzer.</summary>
    public static Code? Vectorize(IMethodSymbol method, MethodDeclarationSyntax syntax, SemanticModel model,
        System.Func<int, Symbols.ParamKind, string> fieldOf, System.Threading.CancellationToken ct, out ScalarReason? reason)
    {
        try
        {
            return VectorizeMethod(method, syntax, model, fieldOf, ct, out reason);
        }
        catch (System.Exception e) when (e is not System.OperationCanceledException)
        {
            reason = Failed(e);
            return null;
        }
    }

    /// <summary>
    /// The reason of a method whose translation threw: a bug of the generator, not of the method. The method keeps its
    /// row-by-row job and the analyzer reports this (the same call), so one method's failure never drops the files of
    /// the others (a generator that throws loses all of its output, and the build then fails on every name it writes).
    /// </summary>
    private static ScalarReason Failed(System.Exception e) => new(FailedTo("translate it", e), false, null);

    /// <summary>
    /// The reason of any stage that reads a method's body and threw (<paramref name="what"/>: what it failed to do): the
    /// stage falls back to the method's plain form and the analyzer reports this text through the same call.
    /// </summary>
    internal static string FailedTo(string what, System.Exception e) =>
        $"the generator failed to {what} ({e.GetType().Name}: {e.Message} Please report this as an EasyEcs bug)";

    private const string SharesWithRows = "it takes by ref a variable of a type its components, those it looks up, other values or static fields hold: one that lies in what the rows read needs its rows one by one, which a loop that marks rows or emits records cannot run (count into a Reduce<T> or a singleton)";

    private static Code? VectorizeMethod(IMethodSymbol method, MethodDeclarationSyntax syntax, SemanticModel model,
        System.Func<int, Symbols.ParamKind, string> fieldOf, System.Threading.CancellationToken ct, out ScalarReason? reason)
    {
        reason = Symbols.Simd(method) == Symbols.SimdOff ? new ScalarReason("SimdMode = SimdMode.Off", false, null)
            : !method.IsStatic ? new ScalarReason("it is not static: make it static", true, null)
            : Declined(method, syntax, model) is { } declined ? new ScalarReason(declined.Reason, declined.IsFixable, null)
            : null;
        if (reason != null) return null;
        // Whether the job may change structure is the method's as written (the generator's job follows it), helpers or not.
        var declaration = method;
        (syntax, model) = Symbols.WithBody(method, syntax, model); // Declined: it returns nothing and is not generic
        bool stable = Symbols.IsStable(method, syntax, model);
        var written = (Syntax: syntax, Model: model);
        IOperation root;
        // Views: the method as written without them (Kernel.Views.cs), whose loop is the view method's.
        if (method.Parameters.Any(p => Symbols.Classify(p, Symbols.IsRunner(method)) == Symbols.ParamKind.View))
        {
            if (Desugar(method, syntax, model, ct, out var viewReason) is not var (desugared, desugaredBody, desugaredModel))
            {
                reason = new ScalarReason(viewReason ?? "a view member cannot be inlined", false, null);
                return null;
            }
            (method, root, model) = (desugared, desugaredBody, desugaredModel);
        }
        else
        {
            if (model.GetOperation(syntax, ct) is not IMethodBodyOperation body)
            {
                reason = new ScalarReason("it has no body", false, null);
                return null;
            }
            root = (IOperation?)body.BlockBody ?? body.ExpressionBody!;
            // The user's own calls inlined (Kernel.Inlining.cs): the loop of the body a hand would write without them.
            if (InlineCalls(method, syntax, model, root, ct) is var (inlined, speculative) && speculative.GetOperation(inlined, ct) is { } inlinedBody)
                (root, model) = (inlinedBody, speculative);
        }

        var lane = new Lane(method, Symbols.IsRunner(declaration), Symbols.IsParallel(declaration), Symbols.FastFloats(declaration), model, stable, declaration)
            { Pairs = PairForm.IsPairMethod(declaration) }; // a pair method's loop is the body of its j loop (Kernel.Neighbors.cs)
        var memory = BodyMemory.Of(declaration, written.Syntax, written.Model, lane.Outside, ct);
        if (memory.Unlocated is var (kept, through, early))
        {
            reason = early != null ? new ScalarReason(ReadsConditionally(early.ContainingType, early.Name), true, null)
                : new ScalarReason(ReadsUnlocated(kept.Name, through), false, null);
            return null;
        }
        var code = Vectorize(lane, root, fieldOf, ct, out reason);
        // Gathers win over many rows and where a vector's targets share a table, and lose elsewhere (D131): how many and
        // where is the data's, not the code's, so the loop that gathers is the method's to ask for.
        if (code is { Gathers: true } && Symbols.Simd(declaration) != Symbols.SimdRequire)
        {
            reason = new ScalarReason(GathersOnRequest, false, null);
            return null;
        }
        if (code is { VectorTail: true } && memory.Reads.Length > 0) // its rows cannot run one by one (SystemGenerator.EmitInPlace)
        {
            reason = new ScalarReason(SharesWithRows, false, null);
            return null;
        }
        return code;
    }

    /// <summary>Why a caller's variable by <c>ref</c> keeps the method row by row (<see cref="Symbols.Unlocated"/>).</summary>
    private static string ReadsUnlocated(string value, string of) =>
        $"it takes '{value}' by ref, which may lie in what a row reads through {of}: each row must then see what the row before it wrote, and no test before the rows run can tell (count into a Reduce<T> or a singleton)";

    /// <summary>
    /// The vector loop of a lambda pass (<c>world.ForEach(static (ref P p) =&gt; …)</c>, SystemGenerator.Lambdas.cs), or
    /// null with the reason: the test of a [ForEach] method, on the lambda's parameters and body. <paramref name="stable"/>
    /// says whether the body can make structural changes (<see cref="LambdaPass.IsStable"/>), as a method's
    /// declaration would.
    /// </summary>
    public static Code? Vectorize(IMethodSymbol lambda, IAnonymousFunctionOperation function, bool parallel, bool stable,
        SemanticModel model, System.Func<int, Symbols.ParamKind, string> fieldOf, System.Threading.CancellationToken ct, out string? reason)
    {
        try
        {
            IOperation root = function.Body;
            var declaration = lambda;
            // Views: the lambda as written without them, as a method's (Kernel.Views.cs), bound in the method the call is in.
            if (lambda.Parameters.Any(p => Symbols.Classify(p, true) == Symbols.ParamKind.View))
            {
                if (function.Syntax is not ParenthesizedLambdaExpressionSyntax syntax)
                {
                    reason = "its views could not be desugared";
                    return null;
                }
                if (Desugar(lambda, syntax, model, ct, out var viewReason) is not var (desugared, desugaredBody, desugaredModel))
                {
                    reason = viewReason ?? "a view member cannot be inlined";
                    return null;
                }
                (lambda, root, model) = (desugared, desugaredBody, desugaredModel);
            }
            var lane = new Lane(lambda, true, parallel, false, model, stable, declaration);
            if (Declined(lane) is { } declined)
            {
                reason = declined.Reason;
                return null;
            }
            var code = Vectorize(lane, root, fieldOf, ct, out ScalarReason? why);
            reason = why?.Text;
            return code;
        }
        catch (System.Exception e) when (e is not System.OperationCanceledException)
        {
            reason = Failed(e).Text; // as a method's (above)
            return null;
        }
    }

    /// <summary>
    /// The vector loop of a ParallelFor lambda over a buffer's elements (<c>static (ref Hit hit, float keep) =&gt; …</c>):
    /// its first parameter is the loop's one column, one lane per element, as an element loop's span (Kernel.Loops.cs),
    /// and the others are values of the call, the job's fields <c>x{i}</c>. Null with the reason when it stays scalar.
    /// </summary>
    public static Code? VectorizeElements(IMethodSymbol lambda, IAnonymousFunctionOperation function, SemanticModel model,
        System.Threading.CancellationToken ct, out string? reason)
    {
        try
        {
            var lane = new Lane(lambda, true, false, false, model, true, lambda)
            {
                Streams = new HashSet<IParameterSymbol>(lambda.Parameters.Take(1), SymbolEqualityComparer.Default),
            };
            var code = Vectorize(lane, function.Body, static (i, _) => $"x{i}", ct, out ScalarReason? why);
            reason = why?.Text;
            if (code is { Wide: not null } or { Statics.Length: > 0 } or { Gathers: true } or { VectorTail: true } or { StructuralChanges.Length: > 0 })
            {
                reason = "it needs a form of the vector loop a ParallelFor over elements does not take (a wide element, gathers, records)";
                return null;
            }
            return code;
        }
        catch (System.Exception e) when (e is not System.OperationCanceledException)
        {
            reason = Failed(e).Text;
            return null;
        }
    }

    private static Code? Vectorize(Lane lane, IOperation root, System.Func<int, Symbols.ParamKind, string> fieldOf,
        System.Threading.CancellationToken ct, out ScalarReason? reason)
    {
        reason = null;
        try
        {
            // A whole value of 5 to 16 lanes (Lanes) takes only the flat loop; where the method's flat loop fails, the
            // component is read again as before: a loop gathering the fields used (Kernel.Wide.cs) or the reason.
            var wholes = new Wholes();
            try
            {
                return Translate(lane, root, fieldOf, ct, wholes);
            }
            catch (Unsupported) when (wholes.Taken)
            {
                try
                {
                    return Translate(lane, root, fieldOf, ct, null);
                }
                catch (Unsupported scalar) when (scalar.Reason == $"component {wholes.Name} has {wholes.Lanes} fields (a vector loop splits up to {MaxFields})")
                {
                    // no gathering form either: the reason says what the flat loop needed
                    throw new Unsupported(scalar.Reason + (wholes.Why != null ? $"; {wholes.Why}" : ": a whole value of more is a flat loop, when the method does the same to each of its lanes,"
                        + " every statement on one lane of each whole value, and reads a component of one field as its row's value without writing it"));
                }
            }
        }
        catch (Unsupported unsupported)
        {
            reason = new ScalarReason(unsupported.Reason, unsupported.IsFixable, unsupported.SplitComponent);
            return null;
        }
    }

    /// <summary>
    /// The code of one lane: a [ForEach] method or a lambda (its parameters), whether the values it takes are a
    /// caller's (<paramref name="Outside"/> a system: <see cref="Symbols.Classify(IParameterSymbol, bool)"/>), whether
    /// it runs in parallel, whether it allows .NET's vector approximations (FloatMode.Fast), the model of its body and
    /// whether that body can make structural changes.
    /// </summary>
    /// <param name="Declaration">The method as declared, whose attributes the lane follows: <paramref name="Method"/> itself,
    /// or the method a view's desugared local function stands for (Kernel.Views.cs).</param>
    private sealed record Lane(IMethodSymbol Method, bool Outside, bool Parallel, bool Fast, SemanticModel Model, bool Stable, IMethodSymbol? Declaration = null)
    {
        /// <summary>A pair method ([Neighbor] parameters): the loop is the body of one neighbor against a cluster of rows (Kernel.Neighbors.cs).</summary>
        public bool Pairs { get; init; }

        /// <summary>
        /// An element loop's body (Kernel.Loops.cs): its parameters that stand for the elements of a span (the loop's
        /// columns, one lane per element) are these; every other parameter is a value of the loop, the same for every
        /// element (a variable of the method the loop does not write). Null for a [ForEach] method or a lambda pass.
        /// </summary>
        public HashSet<IParameterSymbol>? Streams { get; init; }

        /// <summary>
        /// An element loop's body: its parameters no vector form can take (a batch method's EntitySpan, another span), which only
        /// a cold branch, run by the loop as written, may read.
        /// </summary>
        public HashSet<IParameterSymbol>? Apart { get; init; }

        /// <summary>
        /// An element loop's body: its parameters that stand for variables of the method the loop sums into (by ref), with
        /// the operation: reductions whose lanes fold into the variable (<see cref="Summed"/>).
        /// </summary>
        public Dictionary<IParameterSymbol, ReduceOp>? Sums { get; init; }

        /// <summary>A cell method's body: its <c>ref Reduce&lt;T&gt;</c> results per tile, which the lanes fold into (<see cref="Reduced"/>).</summary>
        public HashSet<IParameterSymbol>? Results { get; init; }

        /// <summary>An element loop's body: its parameter that is the loop's index read as a value (<c>s[i] = i</c>), or null.</summary>
        public IParameterSymbol? Index { get; init; }

        /// <summary>
        /// The caller runs the vector form only while every index fits the unsigned lanes of a narrow loop (a cell's X
        /// under its tile's Width, checked where the JIT folds it): the index is then an exact value there, which
        /// comparisons read (<see cref="Code.IndexTop"/>).
        /// </summary>
        public bool IndexFits { get; init; }

        /// <summary>What parameter <paramref name="p"/> is to the loop: <see cref="Symbols.Classify(IParameterSymbol, bool)"/>'s kind, or an element loop's.</summary>
        public Symbols.ParamKind Kind(IParameterSymbol p) => Streams == null ? Symbols.Classify(p, Outside)
            : Streams.Contains(p) ? Symbols.ParamKind.Component
            : Sums != null && Sums.ContainsKey(p) || Results != null && Results.Contains(p) ? Symbols.ParamKind.Reduction
            : p.Type.IsRefLikeType || p.RefKind != RefKind.None ? Symbols.ParamKind.Invalid
            : Symbols.ParamKind.Context;
    }

    /// <summary>
    /// Whether a method <see cref="Vectorize"/> leaves scalar looks meant for a vector loop, so EECS055 names the reason:
    /// it is static, takes only components (by <c>ref</c> or <c>in</c>), Maybe&lt;T&gt; of them, singletons and values (no
    /// Entity, World, span or Mut), and each component is a struct of lane-type fields only (float, double, int, uint,
    /// long, ulong, byte, sbyte, short, ushort).
    /// The reason is then about its components or its body.
    /// </summary>
    public static bool LooksEligible(IMethodSymbol method) => method.IsStatic && LooksEligible(method, Symbols.IsRunner(method));

    /// <summary><see cref="LooksEligible(IMethodSymbol)"/> for a method or a lambda whose values are a caller's when <paramref name="outside"/>.</summary>
    public static bool LooksEligible(IMethodSymbol method, bool outside)
    {
        bool any = false;
        foreach (var p in method.Parameters)
            switch (Symbols.Classify(p, outside))
            {
                case Symbols.ParamKind.Component when IsTagStruct(p.Type): // a filter with no lanes
                    break;
                case Symbols.ParamKind.Component:
                    if (!LaneFields(p.Type)) return false;
                    any = true;
                    break;
                case Symbols.ParamKind.Optional when Symbols.MaybeElement(p.Type) is { } element && (LaneFields(element) || IsTagStruct(element)):
                    break;
                case Symbols.ParamKind.Lookup when Symbols.LookupElement(p.Type) is { } read && LaneFields(read): // gathered (Kernel.Lookups.cs)
                    break;
                case Symbols.ParamKind.Singleton or Symbols.ParamKind.Context or Symbols.ParamKind.Reduction or Symbols.ParamKind.Entity or Symbols.ParamKind.Emit: // their uses decide (Kernel.Structural.cs)
                    break;
                case Symbols.ParamKind.View when Views.IsValid(p.Type) && Views.Fields((INamedTypeSymbol)p.Type).All(f => !f.Mut && LaneFields(f.Component)):
                    any = true;
                    break;
                default:
                    return false;
            }
        return any;
    }

    /// <summary>
    /// A tag (a struct of no fields) taken as a component: a filter with nothing to read, so no column and no lanes; as a
    /// Maybe&lt;T&gt; its presence is the lane mask and nothing else.
    /// </summary>
    private static bool IsTagStruct(ITypeSymbol? type) =>
        type is INamedTypeSymbol { TypeKind: TypeKind.Struct, IsGenericType: false, SpecialType: SpecialType.None } && Symbols.IsTag(type);

    /// <summary>The element type a component's column is read as: its first lane's, or byte for a tag (one byte per row).</summary>
    private static string ColumnOf(LaneField[] fields) => fields.Length == 0 ? "byte" : Column(fields[0].Type);

    /// <summary>A ParallelFor's element that a vector loop could take (<see cref="LaneFields"/>): the reason it does not is worth a message.</summary>
    public static bool LaneStruct(ITypeSymbol element) => LaneFields(element);

    /// <summary>
    /// A struct of plain values (numbers, bools, enums, and structs of them): what a vector loop could take, so the reason
    /// it does not (a bool field, a field of another size) is worth a message.
    /// </summary>
    private static bool LaneFields(ITypeSymbol type, int depth = 0) =>
        type is INamedTypeSymbol { TypeKind: TypeKind.Struct } && depth < 4
        && type.GetMembers().OfType<IFieldSymbol>().Where(f => !f.IsStatic).ToArray() is { Length: > 0 } fields
        && fields.All(f => f.Type.SpecialType is >= SpecialType.System_Boolean and <= SpecialType.System_Double || f.Type.TypeKind == TypeKind.Enum
            || f.Type.SpecialType == SpecialType.None && LaneFields(f.Type, depth + 1));

    /// <summary>The type argument of a Scratch&lt;T&gt; / Lookup&lt;T&gt; parameter, for a reason.</summary>
    private static string? Element(ITypeSymbol type) => type is INamedTypeSymbol { TypeArguments.Length: 1 } named ? named.TypeArguments[0].Name : null;

    /// <summary>
    /// The lane type a value of <paramref name="type"/> is held as: an enum's underlying integer type (its lanes are its
    /// values' bits, and its comparisons, bitwise operations and conversions those of the integer), any other type itself.
    /// </summary>
    private static ITypeSymbol Under(ITypeSymbol type) => type is INamedTypeSymbol { TypeKind: TypeKind.Enum, EnumUnderlyingType: { } underlying } ? underlying : type;

    private static bool IsEnum(ITypeSymbol? type) => type?.TypeKind == TypeKind.Enum;

    /// <summary>A conversion C# calls an enumeration conversion: an enum to an integer, an integer to an enum, or between enums.</summary>
    private static bool IsEnumConversion(IConversionOperation c) => Microsoft.CodeAnalysis.CSharp.CSharpExtensions.GetConversion(c).IsEnumeration;

    private static bool IsLaneType(ITypeSymbol? type) => type != null && Under(type).SpecialType is SpecialType.System_Single or SpecialType.System_Double
        or SpecialType.System_Byte or SpecialType.System_SByte or SpecialType.System_Int16 or SpecialType.System_UInt16
        or SpecialType.System_Int32 or SpecialType.System_UInt32 or SpecialType.System_Int64 or SpecialType.System_UInt64;

    private static int SizeOf(ITypeSymbol type) => Under(type).SpecialType switch
    {
        SpecialType.System_Boolean or SpecialType.System_Byte or SpecialType.System_SByte => 1,
        SpecialType.System_Int16 or SpecialType.System_UInt16 => 2,
        SpecialType.System_Single or SpecialType.System_Int32 or SpecialType.System_UInt32 => 4,
        _ => 8,
    };

    /// <summary>
    /// The reason <see cref="Translate"/> would give from the method's signature alone, found before its body is bound
    /// and without an exception (a Mut, an Entity, a span: most scalar methods): its first parameter that rules a vector
    /// loop out, unless a component or optional parameter before it may give its own reason. Null to translate.
    /// </summary>
    private static Unsupported? Declined(IMethodSymbol method, MethodDeclarationSyntax syntax, SemanticModel model)
    {
        if (!method.ReturnsVoid) return new Unsupported("it returns a value");
        if (method.IsGenericMethod) return new Unsupported("it is generic");
        if (Symbols.WithBody(method, syntax, model).Item1 is { Body: null, ExpressionBody: null }) return null; // Vectorize: "it has no body"
        return Declined(method, Symbols.IsRunner(method), Symbols.IsParallel(method));
    }

    /// <summary><see cref="Declined(IMethodSymbol, MethodDeclarationSyntax, SemanticModel)"/> for a lambda.</summary>
    private static Unsupported? Declined(Lane lane) =>
        lane.Method.IsGenericMethod ? new Unsupported("it is generic") // a lambda's value is dropped: LambdaPass.Discards
            : Declined(lane.Method, lane.Outside, lane.Parallel);

    private static Unsupported? Declined(IMethodSymbol method, bool outside, bool parallel)
    {
        foreach (var p in method.Parameters)
        {
            var kind = Symbols.Classify(p, outside);
            if (Refused(p, kind, parallel) is { } refused) return new Unsupported(refused);
            if (kind is Symbols.ParamKind.Component or Symbols.ParamKind.Optional) return null; // its lanes decide
        }

        return null;
    }

    /// <summary>
    /// Why parameter <paramref name="p"/> of kind <paramref name="kind"/> rules a vector loop out whatever its type, or null.
    /// None is fixable: each parameter does what the method needs. A value taken by ref is one thread's: its lanes fold into
    /// it once per run (<see cref="RunningTotals"/>, <see cref="Summed"/>).
    /// </summary>
    private static string? Refused(IParameterSymbol p, Symbols.ParamKind kind, bool parallel) => kind switch
    {
        Symbols.ParamKind.Component or Symbols.ParamKind.Singleton or Symbols.ParamKind.Reduction or Symbols.ParamKind.View => null,
        Symbols.ParamKind.Context => p.RefKind == RefKind.Ref && parallel ? $"it takes '{p.Name}' by ref in parallel, one variable for every thread: reduce into a Reduce<T>" : null,
        Symbols.ParamKind.Optional => null, // its presence bits per run (MaybeColumn), on one thread or in a parallel chunk
        Symbols.ParamKind.Entity or Symbols.ParamKind.Emit => null, // its uses decide (Kernel.Structural.cs)
        Symbols.ParamKind.Entities => "it takes the EntitySpan",
        Symbols.ParamKind.World => "it takes the World",
        Symbols.ParamKind.ComponentSpan => "it takes spans: a batch method writes its own loop",
        Symbols.ParamKind.Mutable => $"it takes a Mut<{Symbols.MutOf(p)?.Name}>",
        Symbols.ParamKind.Scratch => $"it takes a Scratch<{Element(p.Type)}>: working memory a row at a time, not one per lane",
        Symbols.ParamKind.Lookup => null, // its reads decide (Kernel.Lookups.cs)
        Symbols.ParamKind.Neighbor => NeighborRefused(p), // Kernel.Neighbors.cs
        Symbols.ParamKind.Tile => $"it takes a Tile ('{p.Name}'), whose cells a step walks by hand: write the step as a cell method (a Cell<TCell, TTile> parameter and an out cell) for a vector loop over each row of cells",
        _ =>$"parameter '{p.Name}' is not a component, a singleton, a Reduce<T> or a value",
    };

    /// <summary>
    /// Whether <see cref="Translate"/> took a component as a whole value of more than <see cref="MaxFields"/> lanes
    /// (<see cref="Lanes(ITypeSymbol, out bool, Wholes)"/>): a flat loop's alone, which the caller retries without.
    /// </summary>
    private sealed class Wholes
    {
        public bool Taken;
        public string? Name; // the first whole value's component and its lanes, for the reason
        public int Lanes;
        public string? Why; // a flat loop the whole value took and the method's form refused (a write under a condition)
    }

    /// <summary>The most lanes a whole value has in a flat loop (<see cref="Lanes(ITypeSymbol, out bool, Wholes)"/>): 16, a 4x4 matrix of floats.</summary>
    private const int MaxWholeLanes = 16;

    /// <summary>A flat loop's body that only loads columns and copies lanes of one into another (Snapshot): no work a vector loop shortens.</summary>
    private static readonly System.Text.RegularExpressions.Regex WholeCopy = new(@"^(\s*(var __c\d+_0 = [^\n]*\.LoadUnsafe\([^\n]*\);|__c\d+_0 = __c\d+_0;))+\s*$");

    private static Code Translate(Lane lane, IOperation body, System.Func<int, Symbols.ParamKind, string> fieldOf,
        System.Threading.CancellationToken ct, Wholes? wholes)
    {
        var (method, model) = (lane.Method, lane.Model);
        ITypeSymbol? first = null;
        var components = new List<LaneField[]>();
        var componentTypes = new List<ITypeSymbol>();
        var wides = new List<WideLayout?>();
        var optionals = new List<LaneField[]>();
        bool outside = lane.Outside;
        HashSet<IParameterSymbol>? whole = null;
        Dictionary<IParameterSymbol, List<(IFieldSymbol[] Path, ISymbol[] Access)>>? touched = null;
        List<int>? flatOnly = null; // the job columns of components of more lanes than a row loop splits (Lanes)
        (IParameterSymbol Parameter, int Lanes)? flatOnlyOf = null; // the first of them
        // A row loop would split more lanes than Interleaved does: the flat loop is the only one, else this reason.
        Unsupported FlatOnly()
        {
            var (p, lanes) = flatOnlyOf!.Value;
            string reason = $"component {p.Type.Name} holds an inline array and has {lanes} lanes: a vector loop splits up to {MaxFields} fields of a row, and takes more only when the method does the same to each lane (a flat loop)";
            // A method that reads none of the array: the fields it uses, moved into a component of their own, get a loop.
            whole ??= new HashSet<IParameterSymbol>(SymbolEqualityComparer.Default);
            touched ??= Touched(body, whole);
            if (!whole.Contains(p) && touched.TryGetValue(p, out var used) && used.Count <= MaxFields
                && used.All(u => IsLaneType(u.Path[u.Path.Length - 1].Type) && SizeOf(u.Path[u.Path.Length - 1].Type) == SizeOf(used[0].Path[used[0].Path.Length - 1].Type)))
            {
                string names = string.Join(", ", used.Select(u => string.Join(".", u.Path.Select(Symbols.MemberName))));
                return new Unsupported(reason + $"; it uses {used.Count} of {p.Type.Name}'s fields ({names}) and not the array: move {(used.Count == 1 ? "it" : "them")} into a component of {(used.Count == 1 ? "its" : "their")} own (a component of {(used.Count == 1 ? "one field" : $"{used.Count} fields")} gets a vector loop)",
                    true, p.Type.ToDisplayString());
            }
            return new Unsupported(reason);
        }
        // A component the loop does not split (more than MaxFields lanes, a field that is not a lane, lanes of two sizes)
        // still has a vector loop when the method uses only 4-byte or only 8-byte lanes of it (Kernel.Wide.cs); else the reason,
        // and the advice to split the lanes it uses into a component of their own when they are few.
        WideLayout WideOr(IParameterSymbol p, Unsupported reason)
        {
            whole ??= new HashSet<IParameterSymbol>(SymbolEqualityComparer.Default);
            touched ??= Touched(body, whole);
            if (WideComponent(p, touched.TryGetValue(p, out var used) ? used : null, whole, model.Compilation) is { } wide) return wide with { Reason = reason.Reason };
            throw Advised(reason.Reason, p.Type, used != null && !whole.Contains(p) ? used.Select(u => u.Path).ToArray() : null, reason.IsFixable);
        }
        Unsupported? split = null;
        foreach (var p in method.Parameters)
        {
            if (lane.Apart?.Contains(p) == true) continue;
            var kind = lane.Kind(p);
            switch (kind)
            {
                case Symbols.ParamKind.Component when IsTagStruct(p.Type):
                    components.Add([]); // a filter: its column is never loaded
                    componentTypes.Add(p.Type);
                    wides.Add(null);
                    break;
                case Symbols.ParamKind.Component when Symbols.BufferElement(p.Type) is { } element:
                    throw new Unsupported($"it takes a DynamicBuffer<{element.Name}> ('{p.Name}'), a list per row, which no lane holds: the method runs row by row, and its loops over the buffer's elements get vector forms of their own");
                case Symbols.ParamKind.Component:
                    LaneField[] fields;
                    WideLayout? wide = null;
                    try
                    {
                        fields = Lanes(p.Type, out bool many, wholes);
                        if (many)
                        {
                            (flatOnly ??= new List<int>()).Add(components.Count + 1);
                            flatOnlyOf ??= (p, fields.Length);
                        }
                        if (fields.Length > 1 && fields.FirstOrDefault(f => IsBool(f.Type)) is { } flag)
                            throw new Unsupported($"field {p.Type.Name}.{flag.Name} is a bool among {fields.Length} fields: a vector loop takes a bool in a component of its own (one byte per row)", true); // always the user's to fix (EECS055 Warning); WideOr adds the split advice when the method uses that bool alone
                        if (fields.Any(f => SizeOf(f.Type) != SizeOf(fields[0].Type)))
                            throw new Unsupported($"lane types {fields[0].Type.ToDisplayString()} and {fields.First(f => SizeOf(f.Type) != SizeOf(fields[0].Type)).Type.ToDisplayString()} differ in size");
                    }
                    catch (Unsupported unsupported)
                    {
                        try
                        {
                            wide = WideOr(p, unsupported);
                        }
                        catch (Unsupported advised) when (advised.IsFixable)
                        {
                            // The split is the fix only when no later parameter keeps the method scalar (the World,
                            // a Mut<T>, ...): that reason wins, so the advice waits for the end of the parameters.
                            split ??= advised;
                            break;
                        }
                        fields = wide.Paths.Select(path => LaneField.Of(path[path.Length - 1])).ToArray();
                    }
                    components.Add(fields);
                    componentTypes.Add(p.Type);
                    wides.Add(wide);
                    break;
                case Symbols.ParamKind.Optional:
                    optionals.Add(IsTagStruct(Symbols.MaybeElement(p.Type)) ? [] : Lanes(Symbols.MaybeElement(p.Type)!)); // a tag: its presence only
                    break;
                case Symbols.ParamKind.Neighbor when lane.Pairs: // a value per neighbor, broadcast in its j loop
                    if (NeighborRefused(p) is { } refusedNeighbor) throw new Unsupported(refusedNeighbor);
                    break;
                default:
                    if (Refused(p, kind, lane.Parallel) is { } refused) throw new Unsupported(refused);
                    break;
            }
        }
        if (split != null) throw split;
        if (components.Count == 0) throw new Unsupported("it takes no component");
        if (components.All(f => f.Length == 0)) throw new Unsupported("it takes only tags, which have no lanes: a vector loop computes on the lanes of a component's fields");
        // The loop's lanes are the narrowest columns'; a column of lanes twice as wide is a pair of vectors per row
        // vector (Kernel.Pairs.cs), but a component the loop gathers (Kernel.Wide.cs) takes lanes of its own size only.
        first = components.Where(f => f.Length > 0).Select(f => f[0].Type).OrderBy(SizeOf).First();
        for (int k = 0; k < components.Count; k++)
        {
            if (components[k].Length == 0) continue; // a tag
            var field = components[k][0];
            int size = SizeOf(field.Type);
            if (size == SizeOf(first)) continue;
            if (size != 2 * SizeOf(first) || wides.Any(w => w != null))
                throw new Unsupported($"lane types {first.ToDisplayString()} and {field.Type.ToDisplayString()} differ in size"
                    + (size == 2 * SizeOf(first) ? "" : $": a vector loop takes lanes of one size and of twice that size, not {size / SizeOf(first)} times;"
                        + $" widen the {first.ToDisplayString()} to {size / 2}-byte lanes, or split the method so each takes lanes of one size"));
            if (components[k].Length > 1 && size < 4)
                throw new Unsupported($"component {componentTypes[k].Name} has {components[k].Length} fields of {field.Type.ToDisplayString()}, twice as wide as the {first.ToDisplayString()} lanes: a vector loop splits fields of 4 or 8 bytes");
        }
        foreach (var field in optionals.SelectMany(f => f))
            if (SizeOf(first) != SizeOf(field.Type))
                throw new Unsupported($"lane types {first.ToDisplayString()} and {field.Type.ToDisplayString()} differ in size");

        // The parameters of a kernel: the main one, and one per field of a flat loop (Flat) with the same setup.
        Kernel Make(bool reductions)
        {
            var made = new Kernel(SizeOf(first)) { _fast = lane.Fast, _compilation = model.Compilation, _model = model, _stable = lane.Stable, _owner = (lane.Declaration ?? lane.Method).ContainingType,
                _noArrays = lane.Pairs ? "in a loop over neighbors, which takes none yet" : lane.Streams != null ? "in a loop over elements, which takes none yet: read the element into a local before the loop" : null,
                _required = Symbols.Simd(lane.Declaration ?? lane.Method) == Symbols.SimdRequire,
                _lambda = lane.Method.MethodKind == MethodKind.AnonymousFunction };
            made._pairs = components.Any(f => f.Length > 0 && SizeOf(f[0].Type) > SizeOf(first));
            for (int i = 0, k = 0, o = 0; i < method.Parameters.Length; i++)
            {
                var p = method.Parameters[i];
                if (SymbolEqualityComparer.Default.Equals(p, lane.Index))
                {
                    made._index = p; // an element loop's index read as a value: its lanes are the elements' indexes
                    made._indexFits = lane.IndexFits;
                    continue;
                }
                if (lane.Apart?.Contains(p) == true) continue;
                var kind = lane.Kind(p);
                if (kind == Symbols.ParamKind.Component)
                {
                    made._components[p] = (k + 1, components[k], p.RefKind == RefKind.Ref);
                    if (components[k].Length > 0 && SizeOf(components[k][0].Type) > SizeOf(first)) made._doubled.Add(k + 1);
                    if (wides[k] is { } wide) (made._paths[p], made._wideOf[p]) = (wide.Paths, wide);
                    else made._paths[p] = IsLaneType(p.Type) ? [[]] : components[k].Length == 0 ? [] : Paths(p.Type, p.Type.Name); // an element stream of numbers: the lane is the value itself
                    k++;
                    continue;
                }
                if (kind == Symbols.ParamKind.Optional)
                {
                    // The column of the run (or 64 rows of zeros the row mask keeps at row 0, for a table without it).
                    var fields = optionals[o++];
                    made._optionals[p] = (i, fields);
                    made._implied[$"__has{i}"] = [i];
                    if (fields.Length == 0) // a tag: its presence bits, nothing to load
                    {
                        made._paths[p] = [];
                        continue;
                    }
                    made._paths[p] = Paths(Symbols.MaybeElement(p.Type)!, p.Type.Name);
                    string t = Symbols.MaybeElement(p.Type)!.ToDisplayString(Symbols.Fqn);
                    made._setup.Append($"ref {Elem(fields[0].Type)} __r{i} = ref global::System.Runtime.CompilerServices.Unsafe.As<{t}, {Elem(fields[0].Type)}>(ref m{i}.Lanes);\n");
                    made._setup.Append($"var __z{i} = m{i}.RowMask;\n");
                    continue;
                }
                if (kind == Symbols.ParamKind.View) continue; // desugared: its fields are the component parameters at the end
                if (kind == Symbols.ParamKind.Reduction)
                {
                    if (reductions) made._reductions[p] = lane.Sums != null && lane.Sums.TryGetValue(p, out var op)
                        ? made.Summed(p, i, op, fieldOf(i, kind), lane.Fast, "loop")
                        : made.Reduced(p, i, fieldOf(i, kind), lane.Fast, model.Compilation, ct);
                    continue;
                }
                if (kind == Symbols.ParamKind.Entity)
                {
                    made._entity = p;
                    continue;
                }
                if (kind == Symbols.ParamKind.Emit)
                {
                    made._emits[p] = (i, false);
                    continue;
                }
                if (kind == Symbols.ParamKind.Neighbor)
                {
                    made._uniformParams[p] = Neighbor(i); // the job's j loop declares it (Kernel.Neighbors.cs)
                    continue;
                }
                // the caller's variable by ref: the run's copy of it (l{i}), as a Reduce<T>'s partial result
                bool held = kind == Symbols.ParamKind.Context && p.RefKind == RefKind.Ref;
                string source = fieldOf(i, held ? Symbols.ParamKind.Reduction : kind);
                if (held && lane.Pairs) throw new Unsupported($"it takes '{p.Name}' by ref: a pair method's vector loop holds no partial result");
                if ((held || kind == Symbols.ParamKind.Singleton && p.RefKind == RefKind.Ref) && reductions && !lane.Parallel)
                {
                    if (held && (IsLaneType(p.Type) || IsBool(p.Type)))
                    {
                        if (ReduceOp.Of(body, x => IsParameter(x, p)) is { } written)
                        {
                            made._reductions[p] = made.Summed(p, i, written, source, lane.Fast, "method");
                            continue;
                        }
                    }
                    else if (made.RunningTotals(p, i, source, body, lane.Fast) is { } running)
                        made._reductions[p] = running; // its written fields; the others stay values read once per run (below)
                }
                string name = $"__p{i}";
                if (kind == Symbols.ParamKind.Lookup)
                {
                    // The loop's own Lookup<T> over the job's World (Kernel.Lookups.cs); its index is the method's.
                    var element = Symbols.LookupElement(p.Type)!;
                    made._uniformParams[p] = name;
                    made._lookupParams[p] = (name, element);
                    made._lookupOrdinals[p] = i;
                    made._setup.Append($"var {name} = new global::EasyEcs.Lookup<{element.ToDisplayString(Symbols.Fqn)}>(World, null);\n");
                    continue;
                }
                made._uniformParams[p] = name;
                made._setup.Append(p.RefKind == RefKind.None
                    ? $"var {name} = {source};\n"
                    : $"ref readonly {p.Type.ToDisplayString(Symbols.Fqn)} {name} = ref {source};\n");
            }
            return made;
        }

        var kernel = Make(true);
        // A component of several fields is deinterleaved into one vector per field (Interleaved: shuffles, which move
        // bits, so fields of another type of the same size are reinterpreted after the load), and written back whole:
        // the fields the method does not write keep the values loaded.
        // Each column's loads, with the names that use them: a column the loop never reads nor stores is not loaded
        // (an unused load of a byref stays in the JIT's code, as it may fault).
        var columns = new List<(string[] Names, string Loads)>();
        var stores = new StringBuilder();
        foreach (var (p, (index, fields, _)) in kernel._components.OrderBy(c => c.Value.Index).Select(c => (c.Key, c.Value)))
        {
            if (fields.Length == 0) continue; // a tag: a filter, no column to load
            string column = Column(fields[0].Type);
            var loads = new StringBuilder();
            columns.Add(([kernel._wideOf.ContainsKey(p) ? "" : $"__c{index}_"], ""));
            if (kernel._wideOf.TryGetValue(p, out var wide)) kernel.WideLoads(index, wide, column, loads);
            else if (flatOnly?.Contains(index) == true) { } // only the flat loop reads it
            else
                foreach (var (h, row) in kernel.Rows(index, column))
                {
                    if (fields.Length == 1 && IsBool(fields[0].Type)) loads.Append($"var __c{index}_0{h} = {BoolLoad($"{V}.LoadUnsafe(ref e{index}, {row})")};\n");
                    else if (fields.Length == 1) loads.Append($"var __c{index}_0{h} = {V}.LoadUnsafe(ref e{index}, {row});\n");
                    else
                    {
                        // Each field is loaded into its name; a field of another type of the lane size is loaded as the
                        // column's lanes and reinterpreted. No copy of the loaded value: the JIT inlines no method of more
                        // than 32 IL locals (MAX_INL_LCLS, even AggressiveInlining), and a copy per field is what pushed
                        // masked jobs (Move3, Move4) past it, so the runner called them per 64-row word (D126).
                        loads.Append($"{Interleaved}.Load{fields.Length}(ref e{index}, {row}, {string.Join(", ", fields.Select((fd, f) => $"out {Vec(column)} {(Elem(fd.Type) == column ? "__c" : "__s")}{index}_{f}{h}"))});\n");
                        for (int f = 0; f < fields.Length; f++)
                            if (Elem(fields[f].Type) != column)
                                loads.Append($"var __c{index}_{f}{h} = {As(column, Elem(fields[f].Type), $"__s{index}_{f}{h}")};\n");
                    }
                }
            columns[columns.Count - 1] = (columns[columns.Count - 1].Names, loads.ToString());
        }
        foreach (var (index, fields) in kernel._optionals.Values.OrderBy(o => o.Index))
        {
            var loads = new StringBuilder();
            loads.Append($"var __has{index} = {Interleaved}.Lanes{kernel._size * 8}{LanesForm}(m{index}.Present(i), 0);\n");
            if (fields.Length == 0) // a tag: only its presence
            {
                columns.Add(([$"__has{index}"], loads.ToString()));
                continue;
            }
            string column = Elem(fields[0].Type), row = $"(nuint)i & __z{index}";
            if (fields.Length == 1) loads.Append($"var __q{index}_0 = {V}.LoadUnsafe(ref __r{index}, {row});\n");
            else
            {
                loads.Append($"{Interleaved}.Load{fields.Length}(ref __r{index}, {row}, {string.Join(", ", fields.Select((fd, f) => $"out {Vec(column)} {(Elem(fd.Type) == column ? "__q" : "__t")}{index}_{f}"))});\n");
                for (int f = 0; f < fields.Length; f++)
                    if (Elem(fields[f].Type) != column)
                        loads.Append($"var __q{index}_{f} = {As(column, Elem(fields[f].Type), $"__t{index}_{f}")};\n");
            }
            columns.Add(([$"__q{index}_", $"__has{index}"], loads.ToString()));
        }
        var root = body;
        kernel._skipBranch = SkipBranch(root);
        try { kernel.Statement(root, null); }
        catch (Unsupported) when (flatOnly != null)
        {
            // what the row loop could not translate does not matter: only a flat loop takes such a component
            throw FlatOnly();
        }
        kernel.FinishChanges(lane.Declaration ?? method);
        // A masked word keeps the values loaded of what the method writes, and stores them back in the lanes that do not
        // pass: the rows are left as they were (their memory is the table's, whether a component is absent or not).
        var kept = new StringBuilder();
        var masked = new StringBuilder();
        foreach (var (p, (index, fields, _)) in kernel._components.Where(c => kernel._written.Contains(c.Value.Index)).OrderBy(c => c.Value.Index).Select(c => (c.Key, c.Value)))
        {
            string column = Column(fields[0].Type);
            // A wide component's write-back, the same in a masked word: its lanes' writes kept the rows that do not pass
            // (Kernel.Write), so each vector of rows is stored whole, those rows' words as loaded. Written once: the
            // gate counts its moves.
            if (kernel._wideOf.TryGetValue(p, out var wide))
            {
                var back = new StringBuilder();
                kernel.WideStores(index, wide, column, back);
                stores.Append(back);
                masked.Append(back);
                continue;
            }
            if (flatOnly?.Contains(index) == true) continue; // only the flat loop writes it
            foreach (var (h, row) in kernel.Rows(index, column))
            {
                // A pair's halves are written in every lane: their passing lanes are selected here. The other columns'
                // writes kept the lanes that do not pass (Kernel.Write).
                string Blend(int f) => h.Length == 0 ? $"__c{index}_{f}" : $"{V}.ConditionalSelect({kernel.PassAs(h, Elem(fields[f].Type))}, __c{index}_{f}{h}, __o{index}_{f}{h})";
                if (h.Length > 0) for (int f = 0; f < fields.Length; f++) kept.Append($"var __o{index}_{f}{h} = __c{index}_{f}{h};\n");
                string One(string value) => IsBool(fields[0].Type) ? BoolStore(value) : value; // a bool: its mask as 0 or 1
                stores.Append(fields.Length == 1
                    ? $"{V}.StoreUnsafe({One($"__c{index}_0{h}")}, ref e{index}, {row});\n"
                    : $"{Interleaved}.Store{fields.Length}({string.Join(", ", fields.Select((field, f) => As(Elem(field.Type), column, $"__c{index}_{f}{h}")))}, ref e{index}, {row});\n");
                masked.Append(fields.Length == 1
                    ? $"{V}.StoreUnsafe({One(Blend(0))}, ref e{index}, {row});\n"
                    : $"{Interleaved}.Store{fields.Length}({string.Join(", ", fields.Select((field, f) => As(Elem(field.Type), column, Blend(f))))}, ref e{index}, {row});\n");
            }
        }
        // A written optional column is stored whole, the lanes of rows without the component as loaded (a read or a
        // write of m.Value runs only where the row has it, else the vector's rows go to the method); nothing for a table
        // without the column. Its stamps: the rows that have it, as the method stamps them.
        foreach (var (index, fields) in kernel._optionals.Values.Where(o => kernel._writtenOptionals.Contains(o.Index)).OrderBy(o => o.Index))
        {
            string column = Elem(fields[0].Type);
            string Store(System.Func<int, string> value) => fields.Length == 1
                ? $"if (__z{index} != 0) {V}.StoreUnsafe({value(0)}, ref __r{index}, (nuint)i);\n"
                : $"if (__z{index} != 0) {Interleaved}.Store{fields.Length}({string.Join(", ", fields.Select((field, f) => As(Elem(field.Type), column, value(f))))}, ref __r{index}, (nuint)i);\n";
            stores.Append(Store(f => $"__q{index}_{f}"));
            masked.Append(Store(f => $"__q{index}_{f}")); // its writes kept the lanes that do not pass
            kernel._setup.Append($"m{index}.StampPresent((int)rows, {Visited});\n");
        }
        // The reductions' lane accumulators: kept before the body (a bail sets them back, a masked word keeps the lanes
        // that do not pass), folded after the loop into the run's partial result.
        var held = new StringBuilder();
        var restore = new StringBuilder();
        var fold = new StringBuilder();
        // An integer field of a reduction the body never writes (a field the method leaves alone, a count kept by a
        // counter: Counts) holds its identity: its accumulators are not started or folded. A fold per run is what a run of
        // a few rows pays most for: Cycle's four Min / Max folds, read lane by lane when measured, cost more than its 1,000
        // rows' arithmetic.
        // (A float's stay: its chains are paired by name, SystemGenerator.Paired.)
        string written = kernel._body.ToString() + kernel._body.Masked;
        bool Unused(string acc, ITypeSymbol type) => !IsFloat(type) && !System.Text.RegularExpressions.Regex.IsMatch(written, $@"\b{acc}\b");
        foreach (var r in kernel._reductions.Values)
            for (int f = 0; f < r.Fields.Length; f++)
                foreach (var h in kernel.AccHalves(r.Fields[f].Type))
                    if (Unused($"__a{r.Index}_{f}{h}", r.Fields[f].Type))
                        kernel._setup.Replace(SetupLine(kernel._setup.ToString(), $"__a{r.Index}_{f}{h}"), "");
        foreach (var entry in kernel._counters.OrderBy(c => c.Key, System.StringComparer.Ordinal))
        {
            var (counter, (r, f)) = (entry.Key, entry.Value);
            string ft = r.Fields[f].Type.ToDisplayString(Symbols.Fqn), into = r.Into(f);
            held.Append($"var __h{counter.Substring(3)} = {counter};\n");
            restore.Append($"{counter} = __h{counter.Substring(3)};\n");
            fold.Append($"{into} = unchecked(({ft})({into} + {counter}));\n");
        }
        foreach (var r in kernel._reductions.Values.OrderBy(r => r.Index))
        {
            if (r.Kept is { } row)
            {
                // a vector sent to the method (a bail, an unresolved lookup) would write the partial out of the rows' order
                if (kernel._bails || kernel._lookups.Count > 0)
                    throw new Unsupported($"it reduces into {r.Name}, which keeps a row, and sends some vectors to the method: the row kept would depend on which vectors went");
                // a kept row: the best lane by key, a tie to the earlier row, then the partial replaced only by a strictly
                // better key (it holds the earlier rows), its holder read from the run's entities at that row
                string key = $"__a{r.Index}_0", at = $"__a{r.Index}_1", into = $"{r.Partial}.Value";
                string kt = r.Fields[0].Type.ToDisplayString(Symbols.Fqn), better = row.Lowest ? "<" : ">";
                held.Append($"var __h{r.Index}_0 = {key};\nvar __h{r.Index}_1 = {at};\n");
                restore.Append($"{key} = __h{r.Index}_0;\n{at} = __h{r.Index}_1;\n");
                // the lanes' best by a tree of halves (LaneKernel.KeptRow): read lane by lane at a variable index, each
                // lane stored the vector to the stack again (lane-kernel.md, "Shape 23")
                fold.Append($"{{\n    int __best = global::EasyEcs.LaneKernel.KeptRow({key}, {at}, {(row.Lowest ? "true" : "false")}, out {kt} __key);\n");
                fold.Append($"    if (__best >= 0 && __key {better} {into}.{row.Key}) {{ {into}.{row.Key} = __key; {into}.{row.Holder} = entities[__best]{(row.IsEntity ? "" : ".Id")}; }}\n}}\n");
                continue;
            }
            // each field on its own into its partial (a variable, a Reduce<T>'s field: T.Combine combines each field on its
            // own, Reduced; a running total's field), by its operation's fold (ReduceOp.Fold). Lane by lane, through the
            // variable's ref or Combine per lane, cost a call of the vector form more than the whole loop on short spans (a
            // cell pass's short rows: 16 bytes of a voxel chunk), and a lane read at a variable index stored the whole vector
            // to the stack for each lane (lane-kernel.md, "Shape 24").
            for (int f = 0; f < r.Fields.Length; f++)
            {
                string acc = $"__a{r.Index}_{f}";
                var halves = new List<string>();
                foreach (var h in kernel.AccHalves(r.Fields[f].Type))
                {
                    if (Unused(acc + h, r.Fields[f].Type)) continue;
                    halves.Add(acc + h);
                    held.Append($"var __h{r.Index}_{f}{h} = {acc}{h};\n");
                    restore.Append($"{acc}{h} = __h{r.Index}_{f}{h};\n");
                    if (h.Length > 0) masked.Insert(0, $"{acc}{h} = {V}.ConditionalSelect({kernel.PassAs(h, Elem(r.Fields[f].Type))}, {acc}{h}, __h{r.Index}_{f}{h});\n");
                }
                foreach (var line in r.Ops[f].Fold(r.Into(f), r.Fields[f].Type, kernel.LaneOf(r.Fields[f].Type), halves)) fold.Append(line);
            }
        }
        if (!lane.Parallel && lane.Streams == null && Symbols.Unlocated(method, lane.Outside) is var (total, of))
            throw new Unsupported(ReadsUnlocated(total.Name, $"'{of.Name}' ({of.Type.ToDisplayString(SymbolDisplayFormat.MinimallyQualifiedFormat)})"));
        if ((kernel._changes.Count > 0 || kernel._emits.Values.Any(e => e.Added)) && !lane.Parallel && lane.Sums == null && Symbols.MayShareMemory(method, lane.Outside).Any())
            throw new Unsupported(SharesWithRows);
        bool everyRow = kernel._changes.Count > 0 || kernel._emits.Values.Any(e => e.Added);
        var arrays = kernel.ArrayTests(everyRow); // Kernel.Arrays.cs
        kernel.CheckInitialized(everyRow);
        string prologue = kernel._bails ? "bool __bail = false;\n" : "";
        string hold = kernel._bails || kernel._lookups.Count > 0 ? held.ToString() : ""; // a lookup sends unresolved vectors to the method too (Kernel.RunRows)
        // A masked word holds the accumulators for a bail and for a pair's fold.
        string maskedHold = kernel._bails || kernel._lookups.Count > 0 || kernel._reductions.Values.Any(r => r.Fields.Any(f => kernel.IsDoubled(f.Type))) ? held.ToString() : "";
        if (kernel._narrow) kernel._body.Prune(stores.ToString() + masked + kernel._setup);
        if (kernel._wideOf.Count > 0) kernel.Gate(Symbols.Simd(lane.Declaration ?? lane.Method) == Symbols.SimdRequire);
        string uses = kernel._body.ToString() + stores + masked + kernel._setup;
        var read = new StringBuilder();
        foreach (var (names, text) in columns)
            if (names.Any(n => n.Length == 0 || uses.Contains(n))) read.Append(text);
        if (kernel._wideOf.Count > 0) kernel.FitLocals(kernel._setup.ToString() + prologue + read + hold + kernel._body + stores);
        var flat = Flat(kernel, root, () => Make(false));
        if (flatOnly != null && flat == null) throw FlatOnly();
        // A whole value written under a condition (shape 12: Respawn, Show) stays scalar: the select loads each row's
        // value and stores every row, where the method copies the passing rows only, and the copy is already a vector
        // move of the row (a 64-byte matrix is one or two of them). Where the row's condition is predicted (1,000 rows,
        // the same each tick) the method ran 1.2-2.3x faster. Where a Vector512 holds several rows (32 bytes or less a
        // row) AVX-512's masked store writes the passing rows' lanes alone and loads nothing (shape 32: Respawn), the
        // only width it runs (vpmaskmovd, AVX2's, is microcoded on Zen 2 and 3); a row a vector (Show's matrix) stores
        // what the method copies, one row at a time, and the method's learned branch won at 1,000 rows.
        if (wholes is { Taken: true } && flat != null && flat.Body.Contains(".ConditionalSelect("))
            flat = Selected512(flat, kernel._size) ?? throw new Unsupported(wholes.Why = "it writes a whole value under a condition: a vector loop would load and store every row's value where the method copies the passing rows alone");
        // A whole value copied and nothing computed (Snapshot) stays scalar too: the method's copy is the row's vector moves
        // already, so the flat loop only adds its own (SSE4.1 at 1,000 rows 1.26x slower, level elsewhere).
        if (wholes is { Taken: true } && flat != null && WholeCopy.IsMatch(flat.Body))
            throw new Unsupported(wholes.Why = "it only copies whole values: the method's copy of a row is already vector moves, which a vector loop would not shorten");
        kernel.FitUnrolled(kernel._setup.ToString() + prologue + read + hold + kernel._body + stores, kernel._components.Count);
        kernel.GatePerLane(kernel._body.ToString(), Symbols.Simd(lane.Declaration ?? lane.Method) == Symbols.SimdRequire); // Kernel.PerLane.cs
        // Narrow lanes have no shuffles: a component of several fields takes the flat loop or none.
        if (kernel._narrow && flat == null && kernel._components.FirstOrDefault(c => c.Value.Fields.Length > 1 && !kernel._doubled.Contains(c.Value.Index)) is { Key: { } narrow, Value.Fields: { } several })
        {
            whole ??= new HashSet<IParameterSymbol>(SymbolEqualityComparer.Default);
            touched ??= Touched(body, whole);
            throw Advised($"component {several[0].Owner.Name} has {several.Length} fields of {several[0].Type.ToDisplayString()}: a vector loop splits fields of 4 or 8 bytes, and takes narrower ones only when the method does the same to each field",
                narrow.Type, !whole.Contains(narrow) && touched.TryGetValue(narrow, out var used) ? used.Select(u => u.Path).ToArray() : null, false);
        }
        // The passing rows of a masked word as masks of a pair's halves, for the stores and the lanes of what it writes.
        if (kernel._halvesPass) kept.Insert(0, $"var __pw_0 = {V}.WidenLower(__pass);\nvar __pw_1 = {V}.WidenUpper(__pass);\n");
        // Each lookup's backoff (Lookup.Resolve): after a miss, the vectors of the run to send to the method without trying.
        for (int g = 0; g < kernel._lookups.Count; g++) kernel._setup.Append($"int __b{g} = 0;\n");
        if (lane.Pairs) return kernel.ForPairs(read.ToString() + kept, masked.ToString(), Elem(first)); // Kernel.Neighbors.cs
        // a vector whose rows none passes skips its stores: not with what a vector does whatever its rows (Code.Skip)
        string? skip = kernel._skip != null && !kernel._bails && kernel._lookups.Count == 0 && kernel._wideOf.Count == 0 && kernel._changes.Count == 0
            && kernel._emits.Count == 0 && kernel._reductions.Count == 0 && kernel._doubled.Count == 0 && fold.Length == 0 && kernel._cold == null ? kernel._skip : null;
        return new Code(new EquatableArray<string>(kernel._components.Values.OrderBy(c => c.Index).Select(c => ColumnOf(c.Fields)).ToArray()),
            kernel._setup.ToString(), prologue + read + hold + kernel._body, stores.ToString(), prologue + read + kept + maskedHold + kernel._body.Masked, masked.ToString(),
            restore.ToString(), fold.ToString(), kernel._size, kernel._mask, Column(first), kernel._components.Any(c => c.Value.Fields.Length > 1 && !kernel._wideOf.ContainsKey(c.Key)),
            kernel._bails, flat, kernel._cold, kernel._wideOf.Count == 0 ? null : string.Join(" && ", kernel._components.Where(c => kernel._wideOf.ContainsKey(c.Key)).Select(c => $"__layout{c.Value.Index}")),
            kernel.WideStatics() + string.Concat(kernel._accessors.Values))
        {
            Reread = kernel.Reread(),
            Arrays = arrays,
            Wide512 = kernel._wide512,
            Wide128 = kernel._wide128,
            FlatOnly = flatOnly != null,
            MaskedScalar = !kernel.MaskedFits(kernel._setup.ToString() + prologue + read + kept + maskedHold + kernel._body.Masked + masked, kernel._components.Count),
            Wide256 = kernel._wide256,
            IndexTop = kernel._indexTop,
            StructuralChanges = kernel.StructuralChanges(),
            VectorTail = kernel._changes.Count > 0 || kernel._emits.Values.Any(e => e.Added),
            InOrder = new EquatableArray<string>(kernel._testedOnce.ToArray()),
            CountsRows = kernel._reductions.Count > 0 || kernel._emits.Count > 0,
            Records512 = kernel._records512,
            Written = new EquatableArray<int>(kernel._written.OrderBy(k => k).ToArray()),
            Gathers = kernel._lookups.Count > 0,
            Draws = kernel._draws,
            Prefetched = new EquatableArray<int>(kernel._prefetched.OrderBy(i => i).ToArray()),
            Streamed = new(kernel._bails || kernel._lookups.Count > 0 || kernel._wideOf.Count > 0 || kernel._changes.Count > 0 || kernel._emits.Count > 0 || kernel._reductions.Count > 0 || kernel._optionals.Count > 0
                ? [] : WriteOnly(prologue + read + hold + kernel._body, kernel._written.Where(k => kernel._components.Values.First(c => c.Index == k).Fields.Length == 1))),
            // a kept row's key stays one chain: its row lanes go with it, select for select
            Whole512 = kernel._equality,
            RowTest = kernel._equality && skip != null && kernel._skipsByRowTest && kernel._rowTest is { } test ? $"{test.Left} {test.Right} {test.Lanes}" : null,
            Skip = skip,
            Chains = new EquatableArray<Chain>(kernel._reductions.Values.Where(r => r.Kept == null).OrderBy(r => r.Index)
                .SelectMany(r => Enumerable.Range(0, r.Fields.Length).Where(f => r.Ops[f].Chained(r.Fields[f].Type))
                    .SelectMany(f => kernel.AccHalves(r.Fields[f].Type).Where(h => !Unused($"__a{r.Index}_{f}{h}", r.Fields[f].Type))
                        .Select(h => new Chain($"__a{r.Index}_{f}{h}", r.Ops[f], r.Ops[f].Ordered(r.Fields[f].Type)))))
                .ToArray()),
        };
    }

    /// <summary>
    /// The branch whose mask every write of the method is under (<see cref="Code.Skip"/>): the body's last statement, an
    /// <c>if</c> without an <c>else</c>, after declarations of locals alone; or null.
    /// </summary>
    private static IOperation? SkipBranch(IOperation root)
    {
        var last = root is IBlockOperation block ? block.Operations.LastOrDefault(o => o is not IEmptyOperation) : root;
        if (last is not IConditionalOperation { Type: null, WhenFalse: null }) return null;
        if (root is IBlockOperation b && b.Operations.Any(o => o != last && o is not (IEmptyOperation or IVariableDeclarationGroupOperation))) return null;
        return last;
    }

    /// <summary>
    /// <paramref name="flat"/> with each written column stored under its select (<see cref="FlatCode.Selected512"/>), or
    /// null: rows of <paramref name="size"/>-byte lanes that fill less than a Vector512 (several rows a vector), and each
    /// written column's lane loaded, assigned once as <c>c = Select(m, x, c)</c> (m and x not reading it) and stored,
    /// nothing else reading it. The load and the select go; the store is <c>Interleaved.StoreSelected(m, x, ref e, i)</c>.
    /// </summary>
    private static FlatCode? Selected512(FlatCode flat, int size)
    {
        if (flat.Fields * size >= 64 || size is not (4 or 8)) return null;
        string body = flat.Body, stores = flat.Stores;
        foreach (System.Text.RegularExpressions.Match store in FlatStoreLine.Matches(flat.Stores))
        {
            string lane = store.Groups[1].Value, column = store.Groups[2].Value;
            var load = System.Text.RegularExpressions.Regex.Match(body, $@"(?m)^var {lane} = {System.Text.RegularExpressions.Regex.Escape(V)}\.LoadUnsafe\(ref {column}, \(nuint\)i\);
");
            var select = System.Text.RegularExpressions.Regex.Match(body, $@"(?m)^{lane} = {System.Text.RegularExpressions.Regex.Escape(ConditionalSelect)}([^
]*), {lane}\);
");
            if (!load.Success || !select.Success) return null;
            // the select's mask and value: its arguments but the last, split at the top-level comma
            string args = select.Groups[1].Value;
            int depth = 0, comma = -1;
            for (int k = 0; k < args.Length && comma < 0; k++)
                if (args[k] is '(' or '<') depth++;
                else if (args[k] is ')' or '>') depth--;
                else if (args[k] == ',' && depth == 0) comma = k;
            if (comma < 0) return null;
            string mask = args.Substring(0, comma), value = args.Substring(comma + 2);
            if (Generator.Code.Word(args, lane) >= 0) return null;
            string rest = body.Remove(select.Index, select.Length).Remove(load.Index, load.Length);
            if (Generator.Code.Word(rest, lane) >= 0 || select.Index < load.Index) return null; // read elsewhere
            body = rest;
            stores = stores.Replace(store.Value, $"global::EasyEcs.Interleaved.StoreSelected({mask}, {value}, ref {column}, (nuint)i);");
        }
        return stores == flat.Stores ? null : flat with { Body = body, Stores = stores, Streamed = new([]), Selected512 = true };
    }

    /// <summary>A flat loop's store of a column: the value and the column's ref.</summary>
    private static readonly System.Text.RegularExpressions.Regex FlatStoreLine = new(System.Text.RegularExpressions.Regex.Escape(V) + @"\.StoreUnsafe\((__c\d+_0), ref (e\d+), \(nuint\)i\);");

    /// <summary>The line of <paramref name="setup"/> declaring <paramref name="name"/>, or an empty string.</summary>
    private static string SetupLine(string setup, string name) =>
        System.Text.RegularExpressions.Regex.Match(setup, $@"(?m)^var {name} = [^\n]*\n").Value is { Length: > 0 } line ? line : "\u0000";

    /// <summary>
    /// The flat loop of a method that treats each field alike, or some of them alone (<see cref="FlatCode.Partial"/>), or null. Every component has the same 2 to
    /// <see cref="MaxFields"/> fields of one type; the method declares no local, returns nowhere, reduces into nothing
    /// and has no call that bails; each of its statements reads and writes field i of the components for one i; and
    /// the statements of each field, translated with that field as the only lane, are one text (the same operations
    /// on the same uniform values, in the same order), or each statement is selected under the lanes of the fields it is of.
    /// Then field i of every row runs those operations, as in the method: lane by lane, the results are the method's bit
    /// for bit (a field a statement is not of keeps its bits: selected, not computed with a neutral value, which would quiet
    /// a NaN, or the packed bits a float field may hold).
    /// </summary>
    private static FlatCode? Flat(Kernel main, IOperation root, System.Func<Kernel> make)
    {
        if (main._changes.Count > 0 || main._emits.Count > 0 || main._bails || main._index != null || main._lookups.Count > 0 || main._alive != null || main._reductions.Count > 0 || main._locals.Count > 0 || main._wides.Count > 0 || main._structs.Count > 0 || main._optionals.Count > 0 || main._wideOf.Count > 0) return null;
        var components = main._components.Values.ToArray();
        if (components.Any(c => c.Fields.Length == 0)) return null; // a tag's column holds no lanes to flatten
        int fields = components.Max(c => c.Fields.Length);
        var type = components.First(c => c.Fields.Length == fields).Fields[0].Type;
        // Beside a component of several lanes (whole values, inline arrays, and 2 or 4 fields since shape 32: Wholes'
        // Turn), a component of one field of the same type is each row's value read by every lane of the row: spread
        // over them (LoadRows, one permute a vector where the row loop deinterleaves and interleaves every field), for a
        // power of two of lanes per row. Read only: a write of it would be one lane of the row's n.
        var spread = new HashSet<int>(components.Where(c => c.Fields.Length == 1 && fields > 1).Select(c => c.Index));
        if (spread.Count > 0 && ((fields & (fields - 1)) != 0 || components.Any(c => spread.Contains(c.Index) && c.Ref && main._written.Contains(c.Index))))
            return null;
        if (fields < 2 || components.Any(c => !spread.Contains(c.Index) && (c.Fields.Length != fields || c.Fields.Any(f => !SymbolEqualityComparer.Default.Equals(f.Type, type)))
                || spread.Contains(c.Index) && SizeOf(c.Fields[0].Type) != SizeOf(type)))
            return null; // (a row's value of another type of the lane size is its column's lanes: a visible flag beside a matrix of floats)
        if (spread.Count == components.Length) return null; // (a whole value read by no lane)

        // The statements, a loop of a constant trip count as one statement per step with its variable bound (Kernel.Unrolled.cs).
        var statements = new List<(IOperation Op, (Unrolled Loop, int Step)[] Bound)>();
        void Flatten(IOperation op, (Unrolled, int)[] bound)
        {
            if (op is IBlockOperation block) foreach (var inner in block.Operations) Flatten(inner, bound);
            else if (op is ILoopOperation loop)
            {
                var unrolled = main.UnrolledLoop(loop); // main translated it: it unrolls
                for (int k = 0; k < unrolled.Steps.Length; k++) Flatten(unrolled.Body, [.. bound, (unrolled, k)]);
            }
            else if (op is not (IEmptyOperation or IReturnOperation { IsImplicit: true, ReturnedValue: null }) // a lambda's own end
                && !(op is ILocalFunctionOperation f && Recorded.AccessOf(f.Symbol) != null)) statements.Add((op, bound));
        }
        Flatten(root, []);
        void Bind(Kernel kernel, (Unrolled Loop, int Step)[] bound) { foreach (var (loop, step) in bound) loop.Bind(kernel, step); }
        void Unbind(Kernel kernel, (Unrolled Loop, int Step)[] bound) { foreach (var (loop, _) in bound) loop.Unbind(kernel); }
        var groups = new List<(IOperation, (Unrolled, int)[])>[fields];
        for (int f = 0; f < fields; f++) groups[f] = new();
        foreach (var statement in statements)
        {
            int field = -1;
            bool every = false, mixed = false; // position = new Position(position.Value + velocity.Value * dt): each lane alike
            Bind(main, statement.Bound);
            try
            {
                foreach (var op in statement.Op.DescendantsAndSelf())
                {
                    if (main.Covers(op) is > 0 and var covered)
                    {
                        if (covered != fields) return null;
                        every = true;
                        continue;
                    }
                    if (main.LaneOf(op) is not { } lane || spread.Contains(lane.Index)) continue; // a row's value: every field's
                    mixed |= field >= 0 && lane.Field != field;
                    field = lane.Field;
                }
            }
            finally
            {
                Unbind(main, statement.Bound);
            }
            // A statement of one field goes to its group; one that writes every lane of a struct (position = new
            // Position(position.X + velocity.X, position.Y + velocity.Y)) to every group, where each field's
            // translation reads only that field (a read of another fails it: new Position(position.Y, position.X)).
            if (!every && (field < 0 || mixed)) return null;
            if (every) foreach (var group in groups) group.Add(statement);
            else groups[field].Add(statement);
        }

        string? setup = null, body = null;
        Kernel? first = null;
        for (int f = 0; f < fields; f++)
        {
            if (groups[f].Count == 0) return Partial(); // a field the method leaves alone
            var kernel = make();
            kernel._flat = f;
            kernel._spread = spread;
            try
            {
                foreach (var (statement, bound) in groups[f])
                {
                    Bind(kernel, bound);
                    try
                    {
                        kernel.Statement(statement, null);
                    }
                    finally
                    {
                        Unbind(kernel, bound);
                    }
                }
            }
            catch (Unsupported)
            {
                return null;
            }
            if (kernel._bails) return null; // a branch of one field cold: the loop with bails
            if (f == 0)
            {
                (setup, body, first) = (kernel._setup.ToString(), kernel._body.ToString(), kernel);
                continue;
            }
            if (kernel._setup.ToString() != setup || kernel._body.ToString() != body) return Partial();
        }

        return Looped(setup!, body!, first!, false);

        FlatCode? Looped(string setup, string body, Kernel first, bool partial)
        {
            var loads = new StringBuilder();
            var stores = new StringBuilder();
            if (spread.Overlaps(first._written)) return null;
            foreach (var (index, _, _) in first._components.Values.OrderBy(c => c.Index))
            {
                if (spread.Contains(index))
                {
                    loads.Append($"var __c{index}_0 = {Interleaved}.Rows{LanesForm}(ref e{index}, i, {fields});\n");
                    continue;
                }
                loads.Append($"var __c{index}_0 = {V}.LoadUnsafe(ref e{index}, (nuint)i);\n");
                if (first._written.Contains(index)) stores.Append($"{V}.StoreUnsafe(__c{index}_0, ref e{index}, (nuint)i);\n");
            }
            return new FlatCode(setup, loads + body, stores.ToString(), fields)
            {
                Streamed = partial ? new([]) : new(WriteOnly(loads + body, first._written)),
                Partial = partial,
            };
        }

        // Fields the method treats differently (D197): the statements of all fields as one sequence, each once with the
        // fields it is of. A field's statements keep their order; fields read nothing of each other, so statements of
        // different fields run in any. Only where that costs less than splitting every field out and back.
        FlatCode? Partial()
        {
            if (main._size < 4 || fields > 4 || spread.Count > 0) return null;
            var sequence = new List<(string Key, IOperation Op, (Unrolled, int)[] Bound, int Field, int Set)>();
            for (int f = 0; f < fields; f++)
            {
                var kernel = make();
                kernel._flat = f;
                int at = 0;
                foreach (var (statement, bound) in groups[f])
                {
                    if (Text(kernel, statement, bound, null) is not { } key) return null;
                    int same = sequence.FindIndex(at, s => s.Key == key);
                    if (same >= 0) sequence[same] = sequence[same] with { Set = sequence[same].Set | 1 << f };
                    else sequence.Insert(same = at, (key, statement, bound, f, 1 << f));
                    at = same + 1;
                }
                if (kernel._bails) return null;
            }
            var merged = make();
            foreach (var (_, statement, bound, field, set) in sequence)
            {
                merged._flat = field;
                if (Text(merged, statement, bound, set == (1 << fields) - 1 ? null : merged.FieldLanes(set, fields)) == null) return null;
            }
            if (merged._bails) return null;
            string text = merged._body.ToString();
            // The flat loop runs every statement over all the fields' vectors, whichever fields it is of; the other splits
            // them out of each component it reads and packs them back into each it writes, a shuffle a vector for two
            // fields, two for three or four. A shuffle counted as an operation: Fall and Turn of AxisLoopBenchmark run
            // in 0.45-0.7 and 0.59-0.8 of the time, Wrap and Settle, refused, took 1.1-1.4 and 1.0-1.25 (D197).
            int moves = merged._components.Count + merged._written.Count;
            return Work(text) * fields >= Work(main._body.ToString()) + (fields == 2 ? 2 : 2 * fields) * moves ? null
                : Looped(merged._setup.ToString(), text, merged, true);
        }

        // The operations of a text, a mask's cast none of them.
        static int Work(string text) => Operations(text.Replace(V + ".As<", "As<"));

        // One statement's text for the lanes of mask, its uniforms by value and its temporaries by their order (two fields'
        // same statement is then one text), or null where it has none.
        string? Text(Kernel kernel, IOperation statement, (Unrolled, int)[] bound, string? mask)
        {
            int from = kernel._body.Length.All;
            kernel._lastWrite = null;
            Bind(kernel, bound);
            try { kernel.Statement(statement, mask); }
            catch (Unsupported) { return null; }
            finally { Unbind(kernel, bound); }
            var values = kernel._broadcasts.ToDictionary(b => b.Value, b => b.Key);
            var names = new Dictionary<string, string>();
            return Temporary.Replace(kernel._body.From(from), m => values.TryGetValue(m.Value, out var value) ? value
                : names.TryGetValue(m.Value, out var name) ? name : names[m.Value] = $"#{names.Count}");
        }
    }

    /// <summary>A name <see cref="Temp"/> gave (<c>__u3</c>, <c>__m0</c>), not a column's (<c>__c1_0</c>).</summary>
    private static readonly System.Text.RegularExpressions.Regex Temporary = new(@"\b__[a-z]+\d+\b(?!_)");

    /// <summary>
    /// The lanes of a component, in memory order: 1 to <see cref="MaxFields"/> primitive lane values with C# arithmetic
    /// of their own type (no promotion to int), laid out without padding (sequential, declared in one place); a field
    /// that is a struct of lanes (<c>System.Numerics.Vector3</c>, another struct of floats) gives its own lanes in its
    /// place. Otherwise the reason it has no lanes.
    /// </summary>
    private static LaneField[] Lanes(ITypeSymbol type)
    {
        if (IsLaneType(type)) return [new LaneField(type, "", type)]; // an element stream of numbers (Kernel.Loops.cs): one lane, the value
        if (type is not INamedTypeSymbol { TypeKind: TypeKind.Struct } named) throw new Unsupported($"component {type.Name} is not a struct");
        if (!SequentialLayout(named))
            throw new Unsupported($"component {type.Name} sets its layout ([StructLayout] with Explicit, Pack or Size)");
        var paths = Paths(type, $"component {type.Name}");
        if (paths.Length > MaxFields) throw new Unsupported($"component {type.Name} has {paths.Length} fields (a vector loop splits up to {MaxFields})");
        return paths.Select(p => LaneField.Of(p[p.Length - 1])).ToArray();
    }

    /// <summary>
    /// <see cref="Lanes(ITypeSymbol)"/>, or for a component of more than <see cref="MaxFields"/> lanes that holds an
    /// inline array (or is one) all of its lanes: a loop over its rows cannot split them, but a flat loop takes them when
    /// the method does the same to each (<see cref="Flat"/>, the only loop such a component gets: <see cref="Code.FlatOnly"/>).
    /// So does a whole value of up to <see cref="MaxWholeLanes"/> lanes of one type when <paramref name="wholes"/> is given,
    /// which records it: its caller translates the method again without it where the flat loop fails.
    /// </summary>
    private static LaneField[] Lanes(ITypeSymbol type, out bool many, Wholes? wholes)
    {
        many = false;
        if (IsLaneType(type) || type is not INamedTypeSymbol { TypeKind: TypeKind.Struct } named || !SequentialLayout(named))
            return Lanes(type);
        var paths = Paths(type, $"component {type.Name}");
        if (paths.Length <= MaxFields) return Lanes(type);
        if (!IsInlineArray(type) && !paths.Any(p => p.Any(f => IsInlineArray(f.Type))))
        {
            // A whole value (a matrix, a struct of eight stats): the flat loop takes it when every lane is of one type
            // of 4 or 8 bytes, at most 64 bytes in all, and the method does the same to each (lane-kernel.md, shape 12).
            var leaf = paths[0][paths[0].Length - 1].Type;
            if (wholes == null || paths.Length > MaxWholeLanes || !IsLaneType(leaf) || SizeOf(leaf) is not (4 or 8) || paths.Length * SizeOf(leaf) > 64
                || paths.Any(p => !SymbolEqualityComparer.Default.Equals(p[p.Length - 1].Type, leaf)))
                return Lanes(type);
            if (!wholes.Taken) (wholes.Name, wholes.Lanes) = (type.Name, paths.Length);
            wholes.Taken = true;
        }
        many = true;
        return paths.Select(p => LaneField.Of(p[p.Length - 1])).ToArray();
    }

    /// <summary>
    /// A lane of a component or element (<see cref="Lanes"/>): its type, the name of the field that holds it ("" for an
    /// element that is the lane itself, a number of an element loop's span) and the type declaring that field.
    /// </summary>
    private sealed record LaneField(ITypeSymbol Type, string Name, ITypeSymbol Owner)
    {
        public static LaneField Of(IFieldSymbol field) => new(field.Type, Symbols.MemberName(field), field.ContainingType);
    }

    /// <summary>
    /// The paths from <paramref name="type"/> to each of its lanes (a primitive lane field, or one inside a nested struct
    /// of them), in memory order; otherwise the reason (<paramref name="what"/> names the type in it).
    /// </summary>
    private static IFieldSymbol[][] Paths(ITypeSymbol type, string what)
    {
        if (type is not INamedTypeSymbol { TypeKind: TypeKind.Struct } named) throw new Unsupported($"{what} is not a struct");
        if (named.IsGenericType) throw new Unsupported($"{what} is generic");
        // An inline array is as many values as its length, one after another, behind a struct of one field: a lane per
        // element (Kernel.Unrolled.cs), never the one field, which would take the row for a fraction of its size.
        if (IsInlineArray(named)) return ElementPaths(named, [], what).ToArray();
        if (Symbols.FieldsInSeveralParts(named))
            throw new Unsupported($"{what} declares fields in several parts, so the order of its fields is not defined: declare them in one part", true);
        var fields = named.GetMembers().OfType<IFieldSymbol>().Where(f => !f.IsStatic).ToArray();
        if (fields.Length == 0) throw new Unsupported($"{what} has no fields");
        var paths = new List<IFieldSymbol[]>();
        foreach (var field in fields)
        {
            string name = $"{type.Name}.{Symbols.MemberName(field)}";
            if (IsInlineArray(field.Type)) paths.AddRange(ElementPaths(field.Type, [field], $"field {name}"));
            else if (!field.IsFixedSizeBuffer && (IsLaneType(field.Type) || IsBool(field.Type))) paths.Add([field]);
            else if (!field.IsFixedSizeBuffer && field.Type is INamedTypeSymbol { TypeKind: TypeKind.Struct, SpecialType: SpecialType.None } inner
                     && SequentialLayout(inner) && paths.Count < MaxFields * 4)
                foreach (var path in Paths(inner, $"field {name}"))
                    paths.Add([field, .. path]);
            else throw new Unsupported($"field {name} is a {field.Type.ToDisplayString()}, not a lane type (float, double, int, uint, long, ulong, byte, sbyte, short, ushort or an enum of them)");
        }
        return paths.ToArray();
    }

    /// <summary>
    /// A struct's fields lie in declaration order, as C# lays out a struct by default: no [StructLayout], or a sequential
    /// one without Pack or Size (the interop habit <c>[StructLayout(LayoutKind.Sequential)]</c> changes nothing).
    /// </summary>
    internal static bool SequentialLayout(INamedTypeSymbol type) =>
        type.GetAttributes().FirstOrDefault(a => a.AttributeClass?.Name == "StructLayoutAttribute") is not { } layout
        || layout.ConstructorArguments.Length == 1 && layout.ConstructorArguments[0].Value is 0 && layout.NamedArguments.All(n => n.Key is not ("Pack" or "Size") || n.Value.Value is 0);

    /// <summary>Whether a struct type flattens into lanes (<see cref="Paths"/>), for a test that does not throw.</summary>
    private static IFieldSymbol[][]? TryPaths(ITypeSymbol? type)
    {
        if (type is not INamedTypeSymbol { TypeKind: TypeKind.Struct, SpecialType: SpecialType.None } || IsLaneType(type)) return null;
        try
        {
            return Paths(type, type.Name);
        }
        catch (Unsupported)
        {
            return null;
        }
    }

    // ---------------- types ----------------

    /// <summary>A lane type of this kernel: byte, sbyte (1 byte), short, ushort (2), float, int, uint (4) or double, long, ulong (8), its size.</summary>
    private bool IsLane(ITypeSymbol? type) => IsLaneType(type) && SizeOf(type!) == _size;

    private static bool IsBool(ITypeSymbol? type) => type?.SpecialType == SpecialType.System_Boolean;
    private static bool IsFloat(ITypeSymbol? t) => t?.SpecialType is SpecialType.System_Single or SpecialType.System_Double;
    private static bool IsSigned(ITypeSymbol? t) => t != null && Under(t).SpecialType is SpecialType.System_Int32 or SpecialType.System_Int64
        or SpecialType.System_SByte or SpecialType.System_Int16 || IsFloat(t);
    private static string Elem(ITypeSymbol type) => Under(type).ToDisplayString(Symbols.Fqn);

    /// <summary>
    /// The lane type of a component's column: its first field's, a bool's as byte (0 or 1). A bool field's vector in the
    /// loop is a mask (<see cref="BoolLoad"/>, <see cref="BoolStore"/>), as every bool value is.
    /// </summary>
    private static string Column(ITypeSymbol type) => IsBool(type) ? "byte" : Elem(type);

    /// <summary>A bool column's bytes as the 1-byte loop's mask: all ones where the byte is not 0.</summary>
    private static string BoolLoad(string bytes) => $"{V}.As<byte, sbyte>({V}.GreaterThan({bytes}, {Vec("byte")}.Zero))";

    /// <summary>A mask stored as a bool column's bytes: exactly 1 (true) or 0, as C# writes a bool.</summary>
    private static string BoolStore(string mask) => $"{V}.As<sbyte, byte>(-{mask})";
    private static string Vec(string element) => $"{V}<{element}>";

    /// <summary>The lanes a reduction of <paramref name="type"/> adds up in: a bool's a mask of the loop's.</summary>
    private string LaneOf(ITypeSymbol type) => IsBool(type) ? MaskOf(_base) : Elem(type);

    /// <summary>The vector type of a value of <paramref name="type"/>: its lanes, or the mask type for a bool.</summary>
    private string VecOf(ITypeSymbol? type) => Vec(IsBool(type) ? _mask : Elem(type!));

    /// <summary><paramref name="value"/>, a vector of <paramref name="from"/>, as one of <paramref name="to"/> (the same bits).</summary>
    private static string As(string from, string to, string value) => from == to ? value : $"{V}.As<{from}, {to}>({value})";

    /// <summary>A mask (vector of the mask type) as a vector of <paramref name="type"/>'s lanes, for a ConditionalSelect.</summary>
    private string MaskAs(string mask, ITypeSymbol type) => As(_mask, IsBool(type) ? _mask : Elem(type), mask);

    private string Temp(string prefix) => $"__{prefix}{_temps++}";
    private static string? And(string? a, string? b) => a == null ? b : b == null ? a : $"({a} & {b})";

    // ---------------- statements ----------------

    /// <summary>Translates <paramref name="op"/> for the lanes of <paramref name="mask"/> (null: every lane).</summary>
    /// <returns>False after a return every remaining lane takes: what follows is not reached.</returns>
    private bool Statement(IOperation op, string? mask)
    {
        _held.Clear(); // the values a pair's halves share are a statement's, read before it writes
        switch (op)
        {
            case IBlockOperation block:
                return Statements(block.Operations, 0, mask);
            case IEmptyOperation:
                return true;
            case ILocalFunctionOperation f when Recorded.AccessOf(f.Symbol) != null:
                return true; // a placeholder of an inlined recorded body: its calls are the fields it stands for
            case IVariableDeclarationGroupOperation group:
                foreach (var declaration in group.Declarations)
                foreach (var declarator in declaration.Declarators)
                {
                    var local = declarator.Symbol;
                    var init = declarator.GetVariableInitializer()?.Value ?? declaration.Initializer?.Value;
                    if (local.IsRef) throw new Unsupported($"ref local '{local.Name}' is not supported: name the parameter's fields instead", true);
                    if (init == null) throw new Unsupported($"local '{local.Name}' has no initializer: give it its value where it is declared", true);
                    if (DeclareLookup(local, init)) continue; // var at = lookup[id]: names the lookup's value
                    if (PairLocal(local, init))
                    {
                        _active = And(mask, _alive);
                        var (lower, upper) = Halves(() => Expr(init));
                        string pair = Temp("l");
                        _body.Append($"var {pair}_0 = {lower};\nvar {pair}_1 = {upper};\n");
                        _locals[local] = pair;
                        _pairLocals.Add(local);
                        continue;
                    }
                    if (_narrow && IsInt(local.Type))
                    {
                        _active = And(mask, _alive);
                        DeclareWide(local, WideOf(init));
                        continue;
                    }
                    if (StructPaths(local.Type) != null)
                    {
                        _active = And(mask, _alive);
                        DeclareStruct(local, init);
                        continue;
                    }
                    if (!IsLane(local.Type) && !IsBool(local.Type))
                        throw new Unsupported($"local '{local.Name}' is a {local.Type.ToDisplayString()}, not a lane type of {LaneSizes} bytes");
                    string name = Temp("l");
                    _active = And(mask, _alive);
                    string value = Expr(init);
                    _locals[local] = name;
                    _body.Append($"var {name} = {value};\n"); // a fresh local: its value in other lanes is never read
                    Alias(name, value);
                }
                return true;
            case IExpressionStatementOperation or IReturnOperation { IsImplicit: true, ReturnedValue: not null }: // an expression lambda's value, dropped (LambdaPass.Discards)
            {
                var e = op is IExpressionStatementOperation statement ? statement.Operation : ((IReturnOperation)op).ReturnedValue!;
                _active = And(mask, _alive);
                if (!Deferred(e)) Assignment(e, mask);
                return true;
            }
            case IConditionalOperation branch when branch.Type == null && (KeptRowWrite(branch, mask) || GuardedExtremum(branch, mask)):
                return true;
            case IConditionalOperation { WhenTrue: var whenTrue, WhenFalse: var whenFalse } branch when branch.Type == null:
            {
                string held = Temp("m");
                _active = And(mask, _alive);
                string tested = Expr(branch.Condition);
                // An optional's presence (__has1) is never written: tested where it is. Anything else is held before
                // either branch writes what it reads.
                string condition = System.Text.RegularExpressions.Regex.IsMatch(tested, @"^__has\d+$") ? tested : held;
                if (condition != tested)
                {
                    _body.Append($"var {condition} = {tested};\n");
                    Alias(condition, tested);
                }
                Prove(condition, branch.Condition);
                if (branch == _skipBranch && mask == null && _alive == null && condition == held && _written.Count == 0 && _writtenOptionals.Count == 0)
                {
                    _skip = held;
                    _skipsByRowTest = _rowTest?.Op == branch.Condition;
                }
                bool cold = Branch(whenTrue, And(mask, condition)!);
                // Both arms cold: every row takes one, and no vector of them would ever run here.
                if (whenFalse != null && Branch(whenFalse, And(mask, $"~{condition}")!) && cold) throw new Unsupported(_cold!);
                return true;
            }
            case ISwitchOperation select:
                Switch(select, mask); // Kernel.Switches.cs
                return true;
            case ILoopOperation loop: // of a constant trip count, its steps one after another (Kernel.Unrolled.cs)
                return Unroll(loop, mask);
            case IReturnOperation { ReturnedValue: null }:
                if (mask == null) return false;
                if (_alive == null)
                {
                    _alive = Temp("alive");
                    _body.Append($"var {_alive} = ~{mask};\n");
                    _implied[_alive] = ImpliedNot(mask);
                }
                else
                {
                    _body.Append($"{_alive} &= ~{mask};\n");
                    _implied[_alive].UnionWith(ImpliedNot(mask)); // the lanes left are fewer: what they have, they keep
                }
                return true;
            default:
                throw Not(op);
        }
    }

    /// <summary>
    /// The statements of a block from <paramref name="from"/> on (<see cref="Statement"/>'s contract). Those after an
    /// <c>if (c) return;</c> are a branch under the lanes left, as in <c>if (!c) { ... }</c>, so what the loop cannot
    /// express there makes them cold; unless the user can rewrite it, as the rest of a method is most often its work.
    /// </summary>
    private bool Statements(ImmutableArray<IOperation> statements, int from, string? mask)
    {
        for (int k = from; k < statements.Length; k++)
        {
            bool all = _alive == null;
            if (!Statement(statements[k], mask)) return false;
            if (!all || _alive == null || !_stable || k + 1 == statements.Length) continue;
            bool reached = true;
            Branch(() => reached = Statements(statements, k + 1, mask), mask, rest: true);
            return reached;
        }
        return true;
    }

    /// <summary>
    /// A branch under a condition the loop computes: translated, or, when it holds what the loop cannot express (a call,
    /// a loop, logging, the entity, a write of a value the loop reads once per run), a cold branch: a vector with a lane
    /// that takes it sends its rows to the method itself before any store, as a Math.Clamp that would throw does. The rows
    /// that never take it stay in the vector loop.
    /// </summary>
    private bool Branch(IOperation op, string mask) => Branch(() => Statement(op, mask), mask);

    /// <summary>
    /// <see cref="Branch(IOperation, string)"/> of the statements <paramref name="translate"/> translates, for the lanes
    /// of <paramref name="mask"/> that have not returned; <paramref name="rest"/>: the rest of a block (<see cref="Statements"/>).
    /// Whether it turned out cold.
    /// </summary>
    private bool Branch(System.Action translate, string? mask, bool rest = false)
    {
        var saved = Save();
        try
        {
            translate();
            return false;
        }
        catch (Unsupported unsupported) when (!unsupported.IsWholeMethod && !(rest && unsupported.IsFixable))
        {
            // A method that changes structure cannot run its own rows during the pass (it is frozen): no cold branch.
            if (!_stable)
                throw FixableReason($"{unsupported.Reason}, in a branch of a method that changes structure: a vector loop sends such a branch's rows to the method, "
                    + "which cannot change structure during the pass; move that branch into a [ForEach] method of its own");
            Restore(saved);
            _cold ??= unsupported.Reason;
            _bails = true;
            Live(And(mask, _alive)!, $"__bail |= {LiveLanes} != {Vec(_mask)}.Zero; // a cold branch: the method runs these rows\n");
            return true;
        }
    }

    /// <summary>What a translation changes, kept to undo a branch that turns out cold.</summary>
    private sealed record State((int, int) Body, int Setup, int Temps, Dictionary<ILocalSymbol, string> Locals, HashSet<ILocalSymbol> PairLocals, Dictionary<ILocalSymbol, Wide> Wides,
        Dictionary<ILocalSymbol, string?[]> Structs, HashSet<int> Written, HashSet<int> WrittenOptionals, Dictionary<string, HashSet<int>> Implied,
        HashSet<string> Guarded, Dictionary<string, string> Broadcasts, Dictionary<string, (string, string)> MaskHalves, string? Alive, bool Bails,
        Dictionary<string, int> Resolved, Dictionary<ILocalSymbol, int> LookupLocals, Dictionary<string, string> Gathered, int Lookups,
        Dictionary<string, string> TableColumns, Dictionary<string, ArrayRead> Arrays, Dictionary<INamedTypeSymbol, (string, bool)> Initialized);

    private State Save() => new(_body.Length, _setup.Length, _temps, new(_locals, SymbolEqualityComparer.Default),
        new(_pairLocals, SymbolEqualityComparer.Default), new(_wides, SymbolEqualityComparer.Default),
        new(_structs, SymbolEqualityComparer.Default), [.. _written], [.. _writtenOptionals],
        _implied.ToDictionary(e => e.Key, e => new HashSet<int>(e.Value)), [.. _guarded], new(_broadcasts), new(_maskHalves), _alive, _bails,
        new(_resolved), new(_lookupLocals, SymbolEqualityComparer.Default), new(_gathered), _lookups.Count,
        new(_columns), new(_arrays), new(_initialized, SymbolEqualityComparer.Default));

    private void Restore(State state)
    {
        _body.Length = state.Body;
        _setup.Length = state.Setup;
        _temps = state.Temps;
        static void Reset<TKey, TValue>(Dictionary<TKey, TValue> into, Dictionary<TKey, TValue> from)
        {
            into.Clear();
            foreach (var e in from) into[e.Key] = e.Value;
        }
        Reset(_locals, state.Locals);
        _pairLocals.Clear();
        _pairLocals.UnionWith(state.PairLocals);
        Reset(_wides, state.Wides);
        Reset(_structs, state.Structs);
        Reset(_implied, state.Implied);
        Reset(_broadcasts, state.Broadcasts);
        Reset(_maskHalves, state.MaskHalves);
        _written.Clear();
        _written.UnionWith(state.Written);
        _writtenOptionals.Clear();
        _writtenOptionals.UnionWith(state.WrittenOptionals);
        _guarded.Clear();
        _guarded.UnionWith(state.Guarded);
        (_alive, _bails) = (state.Alive, state.Bails);
        Reset(_resolved, state.Resolved);
        Reset(_lookupLocals, state.LookupLocals);
        Reset(_gathered, state.Gathered);
        Reset(_columns, state.TableColumns);
        Reset(_arrays, state.Arrays);
        Reset(_initialized, state.Initialized);
        _lookups.RemoveRange(state.Lookups, _lookups.Count - state.Lookups);
    }

    private void Assignment(IOperation op, string? mask)
    {
        // A write of a value twice as wide as the lanes: each half of the pair, the lower lanes first (each reads only
        // its own half of what the other writes, and the values of the lanes' width both read are held before).
        if (_half < 0 && Counts(op, mask)) return;
        bool pair = PairTarget(op);
        if (pair && _half < 0)
        {
            EachHalf(() => Assignment(op, mask));
            return;
        }
        if (!pair && _half >= 0) throw new Unsupported($"'{Text(op)}' writes lanes of two sizes in one statement");
        if (Reduces(op, mask)) return;
        IOperation target;
        string value;
        switch (op)
        {
            case ISimpleAssignmentOperation { IsRef: false } a when StructPaths(a.Target.Type) != null:
                WriteStruct(a.Target, StructOf(a.Value), mask);
                return;
            case ICompoundAssignmentOperation { OperatorMethod: { } method, IsChecked: false } a when KnownVector(method.ContainingType) && StructPaths(a.Target.Type) != null:
                WriteStruct(a.Target, VectorBinary(a.OperatorKind, a.Target, a.Value, a.Target), mask); // position.Value += v * dt
                return;
            case ISimpleAssignmentOperation { IsRef: false } a when _narrow && IsInt(a.Target.Type):
                WriteWide(a.Target, WideOf(a.Value), mask);
                return;
            case ISimpleAssignmentOperation { IsRef: false } a:
                Writable(a.Target);
                if (a.Value is ISimpleAssignmentOperation inner) // a = b = value: b first, then a from it
                {
                    Assignment(inner, mask);
                    value = Expr(inner.Target);
                }
                else value = Expr(a.Value);
                target = a.Target;
                break;
            case ICompoundAssignmentOperation a when _narrow && !a.IsChecked && a.OperatorMethod == null && (IsLane(a.Target.Type) || IsInt(a.Target.Type)):
            {
                // b += x is b = (byte)(b + x): the operation on ints, truncated back to the field's type
                var computed = WideBinary(a.OperatorKind, WideOf(a.Target), WideOf(a.Value), a);
                if (IsInt(a.Target.Type))
                {
                    WriteWide(a.Target, computed, mask);
                    return;
                }
                target = a.Target;
                value = Truncate(computed, a.Target.Type!, a);
                break;
            }
            case ICompoundAssignmentOperation a when !a.IsChecked && a.OperatorMethod == null && a.InConversion.IsIdentity && a.OutConversion.IsIdentity:
                Writable(a.Target);
                target = a.Target;
                value = Binary(a.OperatorKind, a.Target, a.Value, a.Target.Type);
                break;
            case IIncrementOrDecrementOperation { IsChecked: false, OperatorMethod: null } a when _narrow && IsInt(a.Type):
                WriteWide(a.Target, WideBinary(a.Kind == OperationKind.Increment ? BinaryOperatorKind.Add : BinaryOperatorKind.Subtract,
                    WideOf(a.Target), Constant(1), a), mask);
                return;
            case IIncrementOrDecrementOperation { IsChecked: false, OperatorMethod: null } a when IsLane(a.Type):
                target = a.Target;
                value = $"({Expr(a.Target)} {(a.Kind == OperationKind.Increment ? "+" : "-")} {VecOf(a.Type)}.One)";
                break;
            case IDeconstructionAssignmentOperation d: // (nearest, next) = (d, i), var (x, y) = points[i]: Kernel.Deconstruction.cs
                Deconstruct(d, mask);
                return;
            default:
                throw Not(op);
        }

        string name = Target(target);
        Write(name, value, target.Type!, mask);
    }

    /// <summary>
    /// <paramref name="name"/> = <paramref name="value"/> in the lanes of <paramref name="mask"/> that have not returned;
    /// in a masked word, a value the loop stores (<see cref="Kept"/>) in the passing lanes only.
    /// </summary>
    private void Write(string name, string value, ITypeSymbol type, string? mask) => WriteIn(name, value, type, And(mask, _alive));

    /// <summary><paramref name="name"/> = <paramref name="value"/> in the lanes of <paramref name="active"/> (null: every lane).</summary>
    private void WriteIn(string name, string value, ITypeSymbol type, string? active)
    {
        _maskHalves.Remove(name); // a bool local written: the halves it held are not its value any more
        // The two branches of an if / else writing one lane, nothing between them (x = Select(m, a, x); x = Select(~m, b,
        // x)): one write of Select(m, a, b) in the lanes of either. b was computed after the first write, which left its
        // lanes (~m) as they were, and a before it: each reads in its own lanes what it read as written. A masked word
        // then selects by __pass once, not once per branch.
        if (active != null && _half < 0 && _lastWrite is { } last && last.Name == name && last.After == _body.Length
            && Union(last.Active, active) is { } union)
        {
            _body.Length = last.Before;
            _lastWrite = null;
            WriteIn(name, $"{V}.ConditionalSelect({MaskAs(last.Active, type)}, {last.Value}, {value})", type, union.Length == 0 ? null : union);
            _lastWrite = null;
            return;
        }
        var before = _body.Length;
        string Select(string? lanes) => lanes == null ? $"{name} = {value};\n"
            : $"{name} = {V}.ConditionalSelect({(_half < 0 ? MaskAs(lanes, type) : As(_mask, IsBool(type) ? _mask : Elem(type), WidenMask(lanes)))}, {value}, {name});\n";
        _body.Append(Select(active), _half < 0 && Kept(name) ? Select(And(active, "__pass")) : Select(active));
        _lastWrite = active == null ? null : (name, active, value, before, _body.Length);
    }

    /// <summary>The last lane write under a mask (<see cref="WriteIn"/>), and the body's lengths before and after it.</summary>
    private (string Name, string Active, string Value, (int All, int Masked) Before, (int All, int Masked) After)? _lastWrite;

    /// <summary>
    /// The lanes of <paramref name="a"/> or <paramref name="b"/> when they are complements (<c>m</c> and <c>~m</c>, or
    /// <c>(p &amp; m)</c> and <c>(p &amp; ~m)</c>): "" for every lane, else <c>p</c>; null when they are not.
    /// </summary>
    private static string? Union(string a, string b)
    {
        if (b == "~" + a || a == "~" + b) return "";
        if (a.Length < 2 || b.Length < 2 || a[0] != '(' || b[0] != '(' || a[a.Length - 1] != ')' || b[b.Length - 1] != ')') return null;
        int x = a.LastIndexOf(" & ", System.StringComparison.Ordinal), y = b.LastIndexOf(" & ", System.StringComparison.Ordinal);
        if (x < 0 || y < 0 || a.Substring(1, x - 1) != b.Substring(1, y - 1)) return null;
        string ma = a.Substring(x + 3, a.Length - x - 4), mb = b.Substring(y + 3, b.Length - y - 4);
        return mb == "~" + ma || ma == "~" + mb ? a.Substring(1, x - 1) : null;
    }

    /// <summary>
    /// A vector the loop stores or folds after the body: a component's lane (<c>__c1_0</c>), a reduction's accumulator
    /// (<c>__a2_0</c>) or an optional's lane (<c>__q1_0</c>), not a pair's half (<c>__c1_0_1</c>). Its writes in a
    /// masked word keep the lanes that do not pass, so it is stored or folded as it is.
    /// </summary>
    private static bool Kept(string name) =>
        name.Length > 3 && name.StartsWith("__", System.StringComparison.Ordinal) && name[2] is 'c' or 'a' or 'q' && char.IsDigit(name[3])
        && name.Count(c => c == '_') == 3;

    /// <summary>
    /// Refuses a write to a singleton or a value before its value is translated, so the reason names the write (a sum
    /// into a singleton: Reduce&lt;T&gt;), not an operation of the value the loop could not have used anyway.
    /// </summary>
    private void Writable(IOperation target)
    {
        var root = target;
        while (root is IMemberReferenceOperation { Instance: { } instance }) root = instance;
        if (root is IParameterReferenceOperation { Parameter: { RefKind: RefKind.Ref } held } && _uniformParams.ContainsKey(held) && !Symbols.Implements(held.Type, Symbols.Singleton))
            throw new Unsupported($"it writes '{Text(target)}', the caller's by ref, other than as one reduction ({ReduceOp.Forms(Text(target))}), or reads it besides: each row then needs what the rows before it left");
        if (root is IParameterReferenceOperation { Parameter: var p } && _uniformParams.ContainsKey(p))
            throw new Unsupported($"it writes '{Text(target)}', which is neither a local nor the lane of a component taken by ref");
    }

    /// <summary>The vector a write goes to: a kernel local, or the lane field of a component taken by ref.</summary>
    private string Target(IOperation target)
    {
        if (target is ILocalReferenceOperation { Local: var local } && _locals.TryGetValue(local, out var name)) return Local(local, name, target);
        if (StructLocalLane(target) is { } lane) return lane;
        if (LaneOf(target) is { Ref: true } c)
        {
            _written.Add(c.Index);
            return ComponentLane(c.Index, c.Field, target);
        }
        if (OptionalLane(target) is { } q)
        {
            Guard(q.Index);
            _writtenOptionals.Add(q.Index);
            return $"__q{q.Index}_{q.Field}";
        }
        throw new Unsupported($"it writes '{Text(target)}', which is neither a local nor the lane of a component taken by ref");
    }

    // ---------------- reductions ----------------

    /// <summary>
    /// A <c>Reduce&lt;T&gt;</c> parameter the vector loop can carry in lanes: T's fields are lane fields of the kernel's
    /// size, and T.Combine combines each field on its own by an operation of the table (<see cref="ReduceOp"/>) of both
    /// sides' field, which does not depend on the order of the rows; a float sum or product does, by rounding: only with
    /// FloatMode.Fast. Each lane starts at T.Identity.
    /// </summary>
    private Reduction Reduced(IParameterSymbol p, int index, string partial, bool fast, Compilation compilation, System.Threading.CancellationToken ct)
    {
        if (p.Type is not INamedTypeSymbol { TypeArguments.Length: 1 } reduce || reduce.TypeArguments[0] is not INamedTypeSymbol type) throw new Unsupported($"parameter '{p.Name}' is not a Reduce<T>");
        string name = type.Name;
        if (Parts.Of(type) is { KeptOf: { } kept } && (Parts.Declares(type, Parts.MinBy) || Parts.Declares(type, Parts.MaxBy)))
            return KeptReduction(index, partial, type, kept);
        var fields = type.GetMembers().OfType<IFieldSymbol>().Where(f => !f.IsStatic).ToArray();
        if (fields.Length == 0) throw new Unsupported($"reduction {name} has no fields");
        foreach (var field in fields)
        {
            // the lanes fold into the member as code names it: a field, or a property it may set (a positional record's)
            string member = Symbols.MemberName(field);
            if (Symbols.Associated(field) is IPropertySymbol { SetMethod: null or { IsInitOnly: true } } property)
                throw new Unsupported($"property {name}.{property.Name} of the reduction cannot be set: {(type.IsReadOnly ? $"remove readonly from {name}" : "give it a set accessor")}", true);
            NotComputed(field, name);
            if (field.IsReadOnly) throw new Unsupported($"field {name}.{member} of the reduction is readonly: remove readonly", true);
            if (!IsLaneType(field.Type) && !IsBool(field.Type)) throw new Unsupported($"field {name}.{member} of the reduction is a {field.Type.ToDisplayString()}, not a lane type of {LaneSizes} bytes");
            if (IsDoubled(field.Type)) _pairs = true;
        }

        var ops = AttributeOps(type, fields) ?? CombineOps(type, fields, compilation, ct);
        for (int f = 0; f < fields.Length; f++)
            if (ops[f].Ordered(fields[f].Type) && !fast && InLanes(fields[f].Type))
                throw new Unsupported($"the float {ops[f]} {name}.{Symbols.MemberName(fields[f])} would {(ops[f] == ReduceOp.Sum ? "add" : "multiply")} its rows in another order (one {ops[f]} per lane): set FloatMode = FloatMode.Fast to accept a {ops[f]} that is not bit for bit the method's");

        string t = type.ToDisplayString(Symbols.Fqn);
        _setup.Append($"var __id{index} = {t}.Identity;\n");
        for (int f = 0; f < fields.Length; f++)
            foreach (var h in AccHalves(fields[f].Type))
                _setup.Append($"var __a{index}_{f}{h} = {V}.Create<{LaneOf(fields[f].Type)}>({(IsBool(fields[f].Type) ? $"({LaneOf(fields[f].Type)})(__id{index}.{Symbols.MemberName(fields[f])} ? -1 : 0)" : $"__id{index}.{Symbols.MemberName(fields[f])}")});\n");
        return new Reduction(index, name, fields.Select(LaneField.Of).ToArray(), ops, partial, type);
    }

    /// <summary>A reduction's property whose accessor computes is not the value its lanes would fold into.</summary>
    private static void NotComputed(IFieldSymbol field, string reduction)
    {
        if (Symbols.Associated(field) is IPropertySymbol property && Symbols.Computes(property))
            throw new Unsupported($"property {reduction}.{property.Name} of the reduction has an accessor with code of its own: the lanes fold into plain fields and auto-properties");
    }

    /// <summary>
    /// A reduction that keeps the row with the lowest (<c>[MinBy]</c>) or highest (<c>[MaxBy]</c>) key: the key and the
    /// row per lane (<see cref="KeptRow"/>), the key a lane of 4 bytes like the row's index, and besides the key one field
    /// of the row's <c>Entity</c> or <c>EntityId</c>, which the fold reads from the run's entities at the row it keeps.
    /// </summary>
    private Reduction KeptReduction(int index, string partial, INamedTypeSymbol type, Parts.KeptPart kept)
    {
        string name = type.Name, which = kept.Lowest ? "lowest" : "highest";
        foreach (var field in type.GetMembers().OfType<IFieldSymbol>().Where(f => !f.IsStatic)) NotComputed(field, name);
        // fields as the code names them: a positional record's properties through their backing fields
        var fields = type.GetMembers().OfType<IFieldSymbol>().Where(f => !f.IsStatic)
            .Select(f => (Field: f, Name: Generator.Code.Escape(Symbols.Associated(f)?.Name ?? f.Name))).ToArray();
        var key = fields.First(f => f.Name == kept.Key);
        var others = fields.Where(f => f.Name != key.Name).ToArray();
        if (others.Length != 1 || !(Symbols.Named(others[0].Field.Type, Symbols.Entity) || others[0].Field.Type.ToDisplayString(Symbols.Fqn) == "global::EasyEcs.EntityId"))
            throw new Unsupported($"it reduces into {name}, which keeps the row with the {which} {key.Name}: a vector loop keeps the key and the row's entity, and {name} holds {(others.Length == 0 ? "no Entity or EntityId" : $"{string.Join(", ", others.Select(o => o.Name))} besides its key")}");
        var keyType = key.Field.Type;
        if (!IsLane(keyType) || SizeOf(keyType) != 4)
            throw new Unsupported($"it reduces into {name}, which keeps the row with the {which} {key.Name}, a {keyType.ToDisplayString()}: a vector loop keeps a key of 4 bytes (int, uint, float) beside the row's index");
        string t = type.ToDisplayString(Symbols.Fqn);
        _setup.Append($"var __a{index}_0 = {V}.Create<{Elem(keyType)}>({t}.Identity.{key.Name});\n");
        _setup.Append($"var __a{index}_1 = {V}.Create<int>(-1);\n");
        return new Reduction(index, name, [LaneField.Of(key.Field)], [kept.Lowest ? ReduceOp.Min : ReduceOp.Max], partial, type,
            Kept: new KeptRow(key.Name, others[0].Name, Symbols.Named(others[0].Field.Type, Symbols.Entity), kept.Lowest));
    }

    /// <summary>
    /// <c>if (key &lt; r.Value.Key) r.Value = new T { Key = key, Holder = e.Id };</c> (or <c>new T(e.Id, key)</c>, a
    /// positional record's constructor; <c>&gt;</c> for <c>[MaxBy]</c>, the comparison either way round) of a kept
    /// reduction: the lanes where the key beats the lane's best take the key and the row's index. Strictly better only,
    /// so each lane keeps its earliest row of a tie, as the method keeps the earlier row; the fold breaks ties between
    /// lanes by the row. False when <paramref name="branch"/> reads no kept reduction; a branch that reads one in another
    /// form throws the form the loop takes.
    /// </summary>
    private bool KeptRowWrite(IConditionalOperation branch, string? mask)
    {
        static IOperation Bare(IOperation x) { while (x is IConversionOperation { IsImplicit: true } c) x = c.Operand; return x; }
        // r.Value of a kept reduction, and r.Value.Key
        Reduction? ValueOf(IOperation x) =>
            Bare(x) is IFieldReferenceOperation { Field.Name: "Value", Instance: IParameterReferenceOperation { Parameter: var q } } && _reductions.TryGetValue(q, out var r) && r.Kept != null ? r : null;
        Reduction? KeyOf(IOperation x) =>
            Bare(x) is IMemberReferenceOperation { Member: IFieldSymbol or IPropertySymbol, Instance: { } of } member && ValueOf(of) is { Kept: { } k } r && Generator.Code.Escape(member.Member.Name) == k.Key ? r : null;
        Reduction? kept = null;
        foreach (var d in branch.DescendantsAndSelf())
            if (ValueOf(d) is { } r) kept = r;
        if (kept is not { Kept: { } row }) return false;
        string form = $"it keeps a row of {kept.Name} in a form a vector loop does not read: write 'if (key {(row.Lowest ? "<" : ">")} r.Value.{row.Key}) r.Value = new {kept.Name} {{ {row.Key} = key, {row.Holder} = entity{(row.IsEntity ? "" : ".Id")} }};' with nothing else in the branch";
        Unsupported Form() => new(form, true);
        if (branch.WhenFalse != null || Bare(branch.Condition) is not IBinaryOperation { OperatorKind: BinaryOperatorKind.LessThan or BinaryOperatorKind.GreaterThan } compare)
            throw Form();
        bool accLeft = KeyOf(compare.LeftOperand) == kept, accRight = KeyOf(compare.RightOperand) == kept;
        if (accLeft == accRight) throw Form();
        var key = Bare(accLeft ? compare.RightOperand : compare.LeftOperand);
        bool less = compare.OperatorKind == BinaryOperatorKind.LessThan ^ accLeft; // key < best
        if (less != row.Lowest || key.Descendants().Any(d => ValueOf(d) != null)) throw Form();
        var write = branch.WhenTrue is IBlockOperation { Operations: [var only] } ? only : branch.WhenTrue;
        if (write is not IExpressionStatementOperation { Operation: ISimpleAssignmentOperation { Target: var target, Value: var made } }
            || ValueOf(target) != kept || Bare(made) is not IObjectCreationOperation creation)
            throw Form();
        var given = new List<(string Member, IOperation Value)>();
        if (creation.Initializer is { } initializer)
            foreach (var init in initializer.Initializers)
                if (init is ISimpleAssignmentOperation { Target: IMemberReferenceOperation { Member: var member }, Value: var value }) given.Add((Generator.Code.Escape(member.Name), value));
                else throw Form();
        foreach (var argument in creation.Arguments) // a positional record: its parameters are its properties
            given.Add((Generator.Code.Escape(argument.Parameter?.Name ?? ""), argument.Value));
        bool keySet = false, holderSet = false;
        foreach (var (member, value) in given)
        {
            if (member == row.Key && !keySet && Text(Bare(value)) == Text(key)) keySet = true;
            else if (member == row.Holder && !holderSet && (row.IsEntity ? IsEntity(Bare(value)) : EntityId(Bare(value)))) holderSet = true;
            else throw Form();
        }
        if (!keySet || !holderSet) throw Form();
        _active = And(mask, _alive);
        var type = kept.Fields[0].Type;
        string lane = Hold(Expr(key), type), best = $"__a{kept.Index}_0", at = $"__a{kept.Index}_1";
        string comparison = Compare(row.Lowest ? "LessThan" : "GreaterThan", lane, best, type), better = Hold(comparison, type);
        string lanes = And(mask, better)!, rows = $"({V}.Create<int>({Row}) + {Vec("int")}.Indices)";
        if (mask != null || _alive != null || _half >= 0 || _size != 4)
        {
            Write(best, lane, type, lanes);
            Write(at, rows, _compilation!.GetSpecialType(SpecialType.System_Int32), lanes);
            return true;
        }
        // A masked word's 512-bit loop selects under the comparison and the passing rows written in each select (the
        // row's first, against the key before its write): x64's JIT keeps an AVX-512 compare in a mask register only in
        // the expression that consumes it, and CSEs the two, so the loop is vpcmpltd k, kandw, vpblendmd. Through the
        // locals (__t0 & __pass) both masks were vectors, vpmovm2d (latency 3 on Ice Lake) and vpandd before a
        // vpternlogd on the loop's chain (lane-kernel.md, "Shape 24"). The other widths keep the locals: there the
        // compare is a vector already (AVX2's vpcmpgtd, latency 1), and in a mask register it would lengthen the chain.
        string passing = $"({comparison} & global::EasyEcs.Interleaved.Lanes32{LanesForm}({Visited}, {Row}))";
        string Select(string name, string value, string by, ITypeSymbol of) => $"{name} = {V}.ConditionalSelect({MaskAs(by, of)}, {value}, {name});\n";
        var ints = _compilation!.GetSpecialType(SpecialType.System_Int32);
        _body.Append(Select(best, lane, lanes, type) + Select(at, rows, lanes, ints),
            MarkNarrow + Select(best, lane, And(lanes, "__pass")!, type) + MarkNarrow + Select(at, rows, And(lanes, "__pass")!, ints)
            + Mark512 + Select(at, rows, passing, ints) + Mark512 + Select(best, lane, passing, type));
        _lastWrite = null;
        return true;
    }

    /// <summary>
    /// A variable written only by operation <paramref name="op"/> (<see cref="ReduceOp.Of(IOperation, System.Func{IOperation, bool})"/>):
    /// one of the method that an element loop reduces into (Kernel.Loops.cs), or the caller's taken by <c>ref</c>. Its
    /// lanes start at the operation's identity and fold into <paramref name="variable"/> after the loop.
    /// <paramref name="whose"/>: "loop" or "method", for a reason.
    /// </summary>
    private Reduction Summed(IParameterSymbol p, int index, ReduceOp op, string variable, bool fast, string whose)
    {
        var type = p.Type;
        string name = p.Name;
        if (!InLanes(type) && (op != ReduceOp.Sum || IsFloat(type) || !IsLaneType(type)))
            throw new Unsupported($"it reduces into '{name}', a {type.ToDisplayString()}, not a lane type of {LaneSizes} bytes");
        if (IsDoubled(type)) _pairs = true;
        if (op.Ordered(type) && !fast)
            throw new Unsupported($"it {(op == ReduceOp.Sum ? "sums floats into" : "multiplies floats into")} '{name}' in the order of the {(whose == "loop" ? "elements" : "rows")}, which one {op} per lane does not keep: set FloatMode = FloatMode.Fast to accept a {op} that is not bit for bit the {whose}'s");
        Accumulators(index, 0, type, op);
        return new Reduction(index, name, [new LaneField(type, "", type)], [op], variable, null);
    }

    /// <summary>The setup of field <paramref name="f"/>'s lanes, each at the operation's identity (<see cref="ReduceOp.Identity"/>).</summary>
    private void Accumulators(int index, int f, ITypeSymbol type, ReduceOp op)
    {
        foreach (var h in AccHalves(type))
            _setup.Append($"var __a{index}_{f}{h} = {V}.Create<{LaneOf(type)}>({op.Identity(type, LaneOf(type))});\n");
    }

    /// <summary>
    /// The fields of <paramref name="p"/> (a singleton, or a struct of the caller's), taken by ref, that the method writes
    /// only as running totals: each by one operation of the table (<see cref="ReduceOp.Of(IOperation, System.Func{IOperation, bool})"/>)
    /// and read nowhere else. Their lanes start at the identity and fold into <paramref name="source"/>'s field after each run
    /// (or at a bail, set back first), so the value ends as the method leaves it; a float sum or product only under
    /// FloatMode.Fast. Null when no field is one (the fields read stay values read once per run, a field written otherwise
    /// keeps its reason). One thread only: in parallel the threads would share the value (EECS010).
    /// </summary>
    private Reduction? RunningTotals(IParameterSymbol p, int index, string source, IOperation body, bool fast)
    {
        if (p.Type is not INamedTypeSymbol type) return null;
        var fields = new HashSet<IFieldSymbol>(SymbolEqualityComparer.Default);
        foreach (var use in body.DescendantsAndSelf().Where(x => IsParameter(x, p)))
        {
            if (use.Parent is not IMemberReferenceOperation { Member: var member } || Stored(member) is not { } field) return null; // the whole value: not field by field
            if (!_compilation!.IsSymbolAccessibleWithin(member, _compilation.Assembly)) return null; // the fold names it from another type
            fields.Add(field);
        }
        var totals = fields.Select(f => (Field: f, Op: ReduceOp.Of(body, x => x is IMemberReferenceOperation { Member: var m, Instance: { } of } && IsParameter(of, p)
                && SymbolEqualityComparer.Default.Equals(Stored(m), f))!))
            .Where(t => t.Op != null).OrderBy(t => t.Field.Name, System.StringComparer.Ordinal).ToArray();
        if (totals.Length == 0) return null;
        foreach (var (field, op) in totals)
        {
            if (!InLanes(field.Type) && (op != ReduceOp.Sum || !IsLaneType(field.Type) || IsFloat(field.Type))) return null;
            if (op.Ordered(field.Type) && !fast)
                throw new Unsupported($"it {(op == ReduceOp.Sum ? "adds to" : "multiplies")} '{p.Name}.{Symbols.MemberName(field)}', a float {op} the lanes of a vector loop would {(op == ReduceOp.Sum ? "add" : "multiply")} in another order: set FloatMode = FloatMode.Fast to accept a {op} that is not bit for bit the method's");
        }
        if (totals.Any(t => IsDoubled(t.Field.Type))) _pairs = true;
        for (int f = 0; f < totals.Length; f++) Accumulators(index, f, totals[f].Field.Type, totals[f].Op);
        return new Reduction(index, type.Name, totals.Select(t => LaneField.Of(t.Field)).ToArray(), totals.Select(t => t.Op).ToArray(), source, type, Running: true);
    }

    private static bool IsParameter(IOperation op, IParameterSymbol p) =>
        op is IParameterReferenceOperation { Parameter: var q } && SymbolEqualityComparer.Default.Equals(p, q);

    /// <summary>
    /// How the Combine that PartGenerator writes from T's <c>[Sum]</c> .. <c>[Any]</c> fields combines each
    /// field of T, or null when T declares no reduction by attributes (its Combine is written by hand). The generators of
    /// a compilation do not see that part, so its declaration is read from the attributes (<see cref="Parts"/>), the same
    /// way for the generator and the analyzer.
    /// </summary>
    private static ReduceOp[]? AttributeOps(INamedTypeSymbol type, IFieldSymbol[] fields)
    {
        if (!Parts.Declares(type, Parts.Sum) && !Parts.Declares(type, Parts.Product) && !Parts.Declares(type, Parts.Min)
            && !Parts.Declares(type, Parts.Max) && !Parts.Declares(type, Parts.All) && !Parts.Declares(type, Parts.Any)) return null;
        string name = type.Name;
        if (Parts.Of(type) is not { WritesReduction: true } parts)
            throw new Unsupported($"the generator writes no Combine for {name}: its reduction attributes are reported");
        var ops = new ReduceOp[fields.Length];
        for (int f = 0; f < fields.Length; f++)
        {
            string member = Symbols.MemberName(fields[f]), field = global::EasyEcs.Generator.Code.Escape(member);
            int at = parts.Fields.FindIndex(x => x.Name == field);
            if (at < 0) throw new Unsupported($"field {name}.{member} carries no reduction attribute");
            ops[f] = ReduceOp.Of(parts.Fields[at].Op);
        }

        return ops;
    }

    /// <summary>
    /// How T.Combine combines each field of T: its body returns <c>new T { F = a.F + b.F, G = Math.Min(a.G, b.G) }</c>
    /// (an operation of the table of both sides' field, every field set once), otherwise the reason it does not.
    /// </summary>
    private static ReduceOp[] CombineOps(INamedTypeSymbol type, IFieldSymbol[] fields, Compilation compilation, System.Threading.CancellationToken ct)
    {
        string name = type.Name;
        var combine = type.GetMembers("Combine").OfType<IMethodSymbol>()
            .FirstOrDefault(m => m.IsStatic && m.Parameters.Length == 2 && m.Parameters.All(q => SymbolEqualityComparer.Default.Equals(q.Type, type)));
        if (combine?.DeclaringSyntaxReferences.FirstOrDefault()?.GetSyntax(ct) is not MethodDeclarationSyntax syntax)
            throw new Unsupported($"{name}.Combine is not declared in this compilation, so its lanes cannot be combined field by field");
        if (ModelOf(compilation, syntax.SyntaxTree).GetOperation(syntax, ct) is not IMethodBodyOperation body)
            throw new Unsupported($"{name}.Combine has no body");
        var block = body.ExpressionBody ?? body.BlockBody;
        IOperation? returned = block is { Operations.Length: 1 } && block.Operations[0] is IReturnOperation { ReturnedValue: var e } ? e : null;
        // new() { ... } is a target-typed creation: an implicit conversion of kind ObjectCreation around it.
        while (returned is IConversionOperation { IsImplicit: true } c && (c.Conversion.IsIdentity || c.Operand is IObjectCreationOperation)) returned = c.Operand;
        if (returned is not IObjectCreationOperation created || !SymbolEqualityComparer.Default.Equals(created.Type, type)
            || Given(created, constructor =>
            {
                var assigned = Recorded.Assignments(constructor, compilation, ct);
                return assigned.Members ?? throw new Unsupported(assigned.Reason!);
            }) is not { } set)
            throw new Unsupported($"{name}.Combine does not return new {name} {{ ... }} with each field set from both sides");

        var ops = new ReduceOp?[fields.Length];
        foreach (var (member, value, init) in set)
        {
            if (member == null || System.Array.FindIndex(fields, f => SymbolEqualityComparer.Default.Equals(f, Stored(member))) is not (>= 0 and var f) || ops[f] != null)
                throw new Unsupported($"{name}.Combine sets '{Text(init)}', which is not one of {name}'s fields set once");
            bool Sides(IOperation x, IOperation y) => Side(x, f, out int i) && Side(y, f, out int j) && i != j;
            bool Side(IOperation x, int field, out int parameter)
            {
                parameter = -1;
                while (x is IConversionOperation { IsImplicit: true } or IConversionOperation { Conversion.IsIdentity: true }) x = ((IConversionOperation)x).Operand;
                if (x is not IMemberReferenceOperation { Instance: IParameterReferenceOperation { Parameter: var q } } r
                    || !SymbolEqualityComparer.Default.Equals(Stored(r.Member), fields[field])) return false;
                parameter = q.Ordinal;
                return true;
            }
            // (byte)(a.F + b.F): the operation on ints, its low bits the field's
            var combined = value is IConversionOperation { IsChecked: false, OperatorMethod: null } cast && SymbolEqualityComparer.Default.Equals(cast.Type, fields[f].Type) ? cast.Operand : value;
            ops[f] = ReduceOp.Combination(combined) is var (op, left, right) && Sides(left, right) ? op
                : throw new Unsupported($"{name}.Combine sets {member.Name} to '{Text(value)}', not one operation (+, *, &, |, ^, Min, Max) of both sides' {member.Name}");
        }
        for (int f = 0; f < fields.Length; f++)
            if (ops[f] == null) throw new Unsupported($"{name}.Combine does not set {Symbols.MemberName(fields[f])}");
        return ops!;
    }

    /// <summary>
    /// What <c>new T(x) { F = y }</c> sets: each member with its value, a constructor's by what its parameters set
    /// (<paramref name="assigns"/>); null for one that sets none, or whose initializer is no list of members.
    /// </summary>
    private static List<(ISymbol? Member, IOperation Value, IOperation Written)>? Given(IObjectCreationOperation creation, System.Func<IMethodSymbol, ISymbol?[]> assigns)
    {
        if (creation.Arguments.Length == 0 && creation.Initializer == null) return null;
        var given = new List<(ISymbol?, IOperation, IOperation)>();
        if (creation.Arguments.Length > 0)
        {
            var members = assigns(creation.Constructor!);
            foreach (var argument in creation.Arguments) given.Add((members[argument.Parameter!.Ordinal], argument.Value, argument));
        }
        foreach (var init in creation.Initializer?.Initializers ?? [])
            given.Add(init is ISimpleAssignmentOperation { Target: IMemberReferenceOperation { Member: var member }, Value: var value } ? (member, value, init) : (null, init, init));
        return given;
    }

    /// <summary>The field that holds <paramref name="member"/>: itself, or an auto-property's backing field; null when it has none.</summary>
    private static IFieldSymbol? Stored(ISymbol member) => member as IFieldSymbol ?? (member is IPropertySymbol property ? Symbols.BackingField(property) : null);

    /// <summary>The reduction and field <paramref name="op"/> names: <c>r.Value.F</c> of a Reduce&lt;T&gt; parameter r.</summary>
    private (Reduction Reduction, int Field)? Accumulator(IOperation op)
    {
        if (op is IParameterReferenceOperation { Parameter: var variable } && _reductions.TryGetValue(variable, out var summed) && summed.Type == null)
            return (summed, 0); // a variable an element loop sums into
        if (op is IMemberReferenceOperation { Member: var total and (IFieldSymbol or IPropertySymbol), Instance: IParameterReferenceOperation { Parameter: var singleton } }
            && _reductions.TryGetValue(singleton, out var running) && running.Running)
        {
            int at = System.Array.FindIndex(running.Fields, x => x.Name == total.Name && SymbolEqualityComparer.Default.Equals(x.Owner, total.ContainingType));
            return at < 0 ? null : (running, at); // a running total of a singleton taken by ref
        }
        if (op is not IMemberReferenceOperation { Member: var field and (IFieldSymbol or IPropertySymbol), Instance: IFieldReferenceOperation { Field.Name: "Value", Instance: IParameterReferenceOperation { Parameter: var p } } }
            || !_reductions.TryGetValue(p, out var r) || r.Type == null) return null;
        int f = System.Array.FindIndex(r.Fields, x => x.Name == field.Name && SymbolEqualityComparer.Default.Equals(x.Owner, field.ContainingType));
        return f < 0 ? null : (r, f);
    }

    /// <summary>
    /// A write of a partial result, translated into its lanes: <c>r.Value.F += e</c> and the table's other forms
    /// (<see cref="ReduceOp.Read"/>) where T.Combine takes that operation of F, or <c>r.Combine(new T { ... })</c> with every
    /// field. False when <paramref name="op"/> writes no partial result.
    /// </summary>
    private bool Reduces(IOperation op, string? mask)
    {
        (Reduction Reduction, int Field)? target = op switch
        {
            ICompoundAssignmentOperation a => Accumulator(a.Target),
            IIncrementOrDecrementOperation a => Accumulator(a.Target),
            ISimpleAssignmentOperation a => Accumulator(a.Target),
            _ => null,
        };
        if (op is IInvocationOperation { Instance: IParameterReferenceOperation { Parameter: var p }, TargetMethod.Name: "Combine", Arguments.Length: 1 } call
            && _reductions.TryGetValue(p, out var reduction) && reduction.Type != null)
        {
            var row = call.Arguments[0].Value;
            while (row is IConversionOperation { Conversion.IsIdentity: true } c) row = c.Operand;
            if (row is not IObjectCreationOperation creation || Given(creation, Assigns) is not { } set)
                throw new Unsupported($"it combines '{Text(row)}', not new {reduction.Name} {{ ... }} with every field set");
            var values = new IOperation?[reduction.Fields.Length];
            foreach (var (member, to, written) in set)
                if (member != null && System.Array.FindIndex(reduction.Fields, f => f.Name == member.Name && SymbolEqualityComparer.Default.Equals(f.Owner, member.ContainingType)) is >= 0 and var f)
                    values[f] = to;
                else throw new Unsupported($"it combines '{Text(written)}', which sets no field of {reduction.Name}");
            for (int f = 0; f < values.Length; f++)
            {
                if (values[f] == null) throw new Unsupported($"it combines a {reduction.Name} without {reduction.Fields[f].Name}, which then is not its identity");
                var given = values[f]!;
                if (IsDoubled(reduction.Fields[f].Type)) EachHalf(() => Fold(reduction, f, Expr(given), mask));
                else Fold(reduction, f, Expr(given), mask);
            }
            return true;
        }
        if (target is not var (r, field)) return false;

        var type = r.Fields[field].Type;
        // b += x is b = (byte)(b + x): lanes that wrap, combined with the low bits of x
        bool exact = op is not ICompoundAssignmentOperation compound || compound.InConversion.IsIdentity && compound.OutConversion.IsIdentity;
        if (ReduceOp.Read(op, x => Accumulator(x) is var (of, f) && of == r && f == field) is not { Guarded: false } write || write.Op != r.Ops[field]
            || !exact && !(_narrow && IsLane(type)))
            throw new Unsupported($"it writes '{Text(op)}', where " + (r.Type == null || r.Running ? $"the {(r.Type == null ? "loop" : "method")} takes the {r.Ops[field]} of '{r.Name}'"
                : $"{r.Name}.Combine takes the {r.Ops[field]} of {r.Fields[field].Name}"));
        Acc(r, field); // the reason a field has no lanes, before the value's
        if (write.Value is not { } value) // ++, --
            Fold(r, field, $"{Vec(Elem(type))}.One", mask, write.Negated);
        else if (IsBool(type) && value.ConstantValue.HasValue) Fold(r, field, null, mask); // found = true
        else Fold(r, field, exact ? Expr(value) : Truncate(WideOf(value), type, op), mask, write.Negated);
        return true;
    }

    /// <summary>
    /// A sum of a partial result (or of a variable an element loop sums into) that <paramref name="op"/> adds 1 to on the
    /// lanes of a condition. A field of the lanes' width subtracts the condition's mask (-1 on its lanes) from its
    /// accumulator: one operation, where adding 1 under the mask is two. A field of any other size (an int count of bool or
    /// double rows, a ushort count of byte cells) adds the popcount of the mask to a scalar counter, where a sum would
    /// widen the mask and add each part; one that has no lanes to add in (<see cref="InLanes"/>) also counts the rows of
    /// every vector (<c>s++</c> under no condition). Exact: an integer sum wraps, so either equals the ones added lane by
    /// lane; the counter, an int, holds at most the rows of a run or a tile. False when <paramref name="op"/> is no such
    /// write.
    /// </summary>
    private bool Counts(IOperation op, string? mask)
    {
        var target = op switch
        {
            ICompoundAssignmentOperation a => Accumulator(a.Target),
            IIncrementOrDecrementOperation a => Accumulator(a.Target),
            _ => null,
        };
        if (target is not var (r, field) || r.Ops[field] != ReduceOp.Sum) return false;
        var type = r.Fields[field].Type;
        if (IsFloat(type)) return false;
        string? counted = Counted(op, mask);
        if (counted == null && (InLanes(type) || mask != null || !AddsOne(op))) return false;
        string? active = And(counted, _alive);
        if (IsLane(type))
        {
            string acc = Acc(r, field);
            string Less(string lanes) => $"{acc} = ({acc} - {MaskAs(lanes, type)});\n";
            _body.Append(Less(active!), Less(And(active, "__pass")!));
            return true;
        }
        string counter = $"__a{r.Index}_{field}c";
        if (!_counters.ContainsKey(counter))
        {
            _counters[counter] = (r, field);
            _setup.Append($"var {counter} = 0;\n");
        }
        string Add(string lanes) => $"{counter} += {V}.CountWhereAllBitsSet({lanes});\n";
        _body.Append(active == null ? $"{counter} += {Vec(_mask)}.Count;\n" : Add(active), Add(And(active, "__pass")!));
        return true;
    }

    /// <summary>Whether <paramref name="op"/> adds the constant 1: <c>s++</c>, <c>s += 1</c>.</summary>
    private static bool AddsOne(IOperation op) => op switch
    {
        IIncrementOrDecrementOperation { Kind: OperationKind.Increment, IsChecked: false, OperatorMethod: null } => true,
        ICompoundAssignmentOperation { OperatorKind: BinaryOperatorKind.Add, IsChecked: false, OperatorMethod: null, Value: var value } => Constant(value) == 1,
        _ => false,
    };

    /// <summary>The integer constant <paramref name="op"/> is, through its implicit conversions, or null.</summary>
    private static long? Constant(IOperation op)
    {
        while (!op.ConstantValue.HasValue && op is IConversionOperation { IsImplicit: true } conversion) op = conversion.Operand;
        return op.ConstantValue is { HasValue: true, Value: var v and (sbyte or byte or short or ushort or int or uint or long) } ? System.Convert.ToInt64(v) : null;
    }

    /// <summary>
    /// The lanes on which <paramref name="op"/> adds 1 to a sum, as a mask, or null: <c>s += c ? 1 : 0</c> (<c>c ? 0 : 1</c>
    /// on the lanes where c fails), or <c>s++</c> / <c>s += 1</c> under a condition (<paramref name="mask"/>, the lanes of
    /// an if).
    /// </summary>
    private string? Counted(IOperation op, string? mask)
    {
        if (AddsOne(op)) return mask;
        switch (op)
        {
            case ICompoundAssignmentOperation { OperatorKind: BinaryOperatorKind.Add, IsChecked: false, OperatorMethod: null, Value: var value }:
                while (!value.ConstantValue.HasValue && value is IConversionOperation { IsImplicit: true } conversion) value = conversion.Operand;
                if (value is not IConditionalOperation { IsRef: false, WhenFalse: { } whenFalse } choice || !IsBool(choice.Condition.Type)) return null;
                var (yes, no) = (Constant(choice.WhenTrue), Constant(whenFalse));
                if (!(yes == 1 && no == 0 || yes == 0 && no == 1)) return null;
                string condition = Hold(Expr(choice.Condition), choice.Condition.Type!);
                return And(mask, yes == 1 ? condition : $"~{condition}");
            default:
                return null;
        }
    }

    /// <summary>
    /// <c>if (x &gt; r.Value.F) r.Value.F = x;</c> (the comparison either way round, <c>&gt;=</c> too; <c>&lt;</c> for a
    /// minimum) of a field T.Combine takes the Max (Min) of: <c>r.Value.F = Math.Max(r.Value.F, x)</c>, equal for every
    /// integer. Not for a float: the comparison skips a NaN and keeps the first of 0 and -0, where Math.Max takes the NaN
    /// and 0. False when <paramref name="branch"/> is no such statement.
    /// </summary>
    private bool GuardedExtremum(IConditionalOperation branch, string? mask)
    {
        var write = branch.WhenTrue is IBlockOperation { Operations: [var only] } ? only : branch.WhenTrue;
        if (write is not IExpressionStatementOperation { Operation: ISimpleAssignmentOperation { IsRef: false } assignment }
            || Accumulator(assignment.Target) is not var (r, field)
            || ReduceOp.Read(branch, x => Accumulator(x) is var (of, f) && of == r && f == field) is not { Op: var op } || op != r.Ops[field]
            || assignment.Value.DescendantsAndSelf().Any(d => Accumulator(d) != null)) return false;
        var type = r.Fields[field].Type;
        if (IsFloat(type))
            throw new Unsupported($"'{Text(branch.Condition)}' skips a NaN and keeps the first of 0 and -0, which the lanes cannot follow: write {Text(assignment.Target)} = Math.{op}({Text(assignment.Target)}, {Text(assignment.Value)})", true);
        _active = And(mask, _alive);
        if (IsDoubled(type)) EachHalf(() => Fold(r, field, Expr(assignment.Value), mask));
        else Fold(r, field, Expr(assignment.Value), mask);
        return true;
    }

    /// <summary>
    /// Field <paramref name="field"/> of <paramref name="r"/>'s lanes combined with <paramref name="value"/> as T.Combine
    /// does (null: a bool's constant, true for an or, false for an and), subtracted where <paramref name="negated"/>.
    /// </summary>
    private void Fold(Reduction r, int field, string? value, string? mask, bool negated = false)
    {
        string acc = Acc(r, field);
        var (op, type) = (r.Ops[field], r.Fields[field].Type);
        if (_half < 0 && And(mask, _alive) is var active && op.StepWhere(acc, value, "") != null)
        {
            // a bitwise operation under a condition, or in the passing rows of a masked word: the other lanes' bits of the
            // value cleared (an and's set), no select
            string Where(string? lanes) => $"{acc} = {(lanes != null ? op.StepWhere(acc, value, MaskAs(lanes, type))! : op.Term(V, acc, value ?? $"{VecOf(type)}.{(op == ReduceOp.And ? "Zero" : "AllBitsSet")}"))};\n";
            _body.Append(Where(active), Where(And(active, "__pass")));
            return;
        }
        Write(acc, negated ? $"({acc} - {value})" : op.Term(V, acc, value!), type, mask);
    }

    /// <summary>
    /// The component and field whose lane <paramref name="op"/> is: its field, or the auto-property backed by it (a
    /// record struct's positional member), through the fields of nested structs (<c>position.Value.X</c>).
    /// </summary>
    private (int Index, int Field, bool Ref)? LaneOf(IOperation op)
    {
        // members is empty only for an element stream of numbers, whose one path is empty (Kernel.Loops.cs)
        if (LaneChain(op) is not ({ } root, var members, var element) || root is not IParameterReferenceOperation { Parameter: var parameter }
            || !_components.TryGetValue(parameter, out var c))
            return null;
        int f = Leaf(_paths[parameter], members, element);
        if (f < 0) return null;
        if (_flat < 0 || _spread?.Contains(c.Index) == true) return (c.Index, f, c.Ref); // (a row's value spread over its lanes is lane 0)
        if (f != _flat) throw new Unsupported("a statement mixes fields"); // Flat checked this; never reported
        return (c.Index, 0, c.Ref);
    }

    /// <summary>The root of a chain of field and property reads (<c>p.Value.X</c>: p) and the members read, root first.</summary>
    private static (IOperation? Root, ISymbol[] Members) Chain(IOperation op)
    {
        var members = new List<ISymbol>();
        while (MemberRead(op) is var (instance, member))
        {
            members.Add(member);
            op = instance;
        }
        members.Reverse();
        return (op, members.ToArray());
    }

    /// <summary>
    /// A read of one member of a value: a field, a property without arguments, or a field the generated code cannot name
    /// (another assembly's, a type's own) through its placeholder (Recorded.cs); null for anything else.
    /// </summary>
    private static (IOperation Instance, ISymbol Member)? MemberRead(IOperation op) => op switch
    {
        IFieldReferenceOperation { Field.IsStatic: false, Instance: { } instance } f => (instance, f.Field),
        IPropertyReferenceOperation { Property.IsStatic: false, Arguments.Length: 0, Instance: { } instance } p => (instance, p.Property),
        IInvocationOperation { Arguments.Length: 1 } call when Recorded.FieldOf(call) is { } hidden => (call.Arguments[0].Value, hidden),
        _ => null,
    };

    /// <summary>Whether a member read is <paramref name="field"/>: the field, or the auto-property backed by it.</summary>
    private static bool Is(ISymbol member, IFieldSymbol field) =>
        SymbolEqualityComparer.Default.Equals(member, field)
        || member is IFieldSymbol { CorrespondingTupleField: { } a } && field.CorrespondingTupleField is { } b && a.Name == b.Name // X of a tuple, its Item1
        || member is IPropertySymbol property && SymbolEqualityComparer.Default.Equals(property, Symbols.Associated(field)) && !Symbols.Computes(property);

    /// <summary>
    /// The lane whose path <paramref name="members"/> is, or -1: of an inline array's elements, which share one path per
    /// element (<see cref="ElementPaths"/>), the <paramref name="element"/>-th (the first when it is -1: element 0).
    /// </summary>
    private static int Leaf(IFieldSymbol[][] paths, ISymbol[] members, int element = -1)
    {
        for (int f = 0, seen = 0; f < paths.Length; f++)
            if (paths[f].Length == members.Length && Enumerable.Range(0, members.Length).All(k => Is(members[k], paths[f][k])) && seen++ == System.Math.Max(element, 0)) return f;
        return -1;
    }

    // ---------------- optional components ----------------

    /// <summary>The optional and field whose lane <paramref name="op"/> is: <c>m.Value.X</c> of a Maybe&lt;T&gt; m.</summary>
    private (int Index, int Field)? OptionalLane(IOperation op)
    {
        if (LaneChain(op) is not ({ } root, { Length: > 1 } members, var element) || members[0].Name != "Value" || root is not IParameterReferenceOperation { Parameter: var parameter }
            || !_optionals.TryGetValue(parameter, out var o))
            return null;
        int f = Leaf(_paths[parameter], members.Skip(1).ToArray(), element);
        return f < 0 ? null : (o.Index, f);
    }

    /// <summary>
    /// A read or write of optional <paramref name="index"/>'s Value for the lanes of <see cref="_active"/>: Value throws
    /// for a row without the component, so where the lanes are not proven to have it, a lane without it sends the
    /// vector's rows to the method itself (which throws as written).
    /// </summary>
    private void Guard(int index)
    {
        if (Implied(_active).Contains(index) || !_guarded.Add($"{index} {_active}")) return;
        _bails = true;
        Live(_active, $"__bail |= ({LiveLanes} & ~__has{index}) != {Vec(_mask)}.Zero;\n");
    }

    /// <summary>Record what mask <paramref name="name"/>, the value of <paramref name="condition"/>, and its negation prove.</summary>
    private void Prove(string name, IOperation condition)
    {
        if (!TracksPresence || !name.StartsWith("__", System.StringComparison.Ordinal) || _implied.ContainsKey(name)) return;
        _implied[name] = Has(condition, true);
        _implied["~" + name] = Has(condition, false);
    }

    /// <summary>The optionals whose component every lane has where <paramref name="condition"/> is <paramref name="holds"/>.</summary>
    private HashSet<int> Has(IOperation condition, bool holds)
    {
        while (condition is IConversionOperation { Conversion.IsIdentity: true } c) condition = c.Operand;
        switch (condition)
        {
            case IPropertyReferenceOperation { Property.Name: "HasValue", Instance: IParameterReferenceOperation { Parameter: var p } } when holds && _optionals.TryGetValue(p, out var o):
                return [o.Index];
            case IPropertyReferenceOperation or IInvocationOperation when holds && LookupHas(condition, false) is { } has: // resolved by the condition itself
                return [int.Parse(has.Substring("__has".Length), System.Globalization.CultureInfo.InvariantCulture)];
            case IUnaryOperation { OperatorKind: UnaryOperatorKind.Not, Operand: var operand }:
                return Has(operand, !holds);
            case IBinaryOperation { OperatorKind: BinaryOperatorKind.ConditionalAnd or BinaryOperatorKind.And or BinaryOperatorKind.ConditionalOr or BinaryOperatorKind.Or } b
                when IsBool(b.Type):
                var (left, right) = (Has(b.LeftOperand, holds), Has(b.RightOperand, holds));
                // a && b holds: both do; a || b fails: both do. Otherwise either may: what both prove.
                if ((b.OperatorKind is BinaryOperatorKind.ConditionalAnd or BinaryOperatorKind.And) == holds) left.UnionWith(right);
                else left.IntersectWith(right);
                return left;
            default:
                return [];
        }
    }

    /// <summary>What a mask (atoms joined by <c>&amp;</c>, as <see cref="And"/> joins them) proves: what any of its atoms does.</summary>
    private HashSet<int> Implied(string? mask)
    {
        var set = new HashSet<int>();
        if (mask == null) return set;
        foreach (var atom in Atoms(mask))
            if (_implied.TryGetValue(atom, out var proven)) set.UnionWith(proven);
        return set;
    }

    /// <summary>What the lanes outside a mask prove: what the negation of every one of its atoms does.</summary>
    private HashSet<int> ImpliedNot(string mask)
    {
        HashSet<int>? set = null;
        foreach (var atom in Atoms(mask))
        {
            var proven = _implied.TryGetValue(atom.StartsWith("~", System.StringComparison.Ordinal) ? atom.Substring(1) : "~" + atom, out var p) ? p : [];
            if (set == null) set = new HashSet<int>(proven);
            else set.IntersectWith(proven);
        }
        return set ?? [];
    }

    private static string[] Atoms(string mask) => mask.Replace("(", "").Replace(")", "").Split([" & "], System.StringSplitOptions.RemoveEmptyEntries);

    // ---------------- expressions ----------------

    /// <summary>
    /// <paramref name="op"/> as a vector of its type's lanes, or as a mask (the mask type, all bits set where true) for
    /// a bool.
    /// </summary>
    private string Expr(IOperation op)
    {
        if (IsUniform(op))
        {
            var (scalar, lanes) = Uniform(op); // Kernel.Arrays.cs
            if (IsBool(op.Type)) return $"({scalar} ? {Vec(_mask)}.AllBitsSet : {Vec(_mask)}.Zero)";
            if (!IsLane(op.Type)) throw new Unsupported($"'{Text(op)}' is a {op.Type?.ToDisplayString()}, not a lane type of {LaneSizes} bytes");
            return lanes(scalar, op.Type!);
        }
        if (PairExpr(op) is { } pair) return pair;
        if (op is IInvocationOperation invocation && RandomDraw(invocation) is { } draw) return draw; // Kernel.Random.cs
        if (TableLane(op) is { } picked) return picked; // Kernel.Tables.cs
        if (UsesEntity(op)) throw EntityUse(op);

        switch (op)
        {
            case IConversionOperation { Conversion.IsNumeric: true, IsChecked: false, OperatorMethod: null } c when _narrow && IsLane(c.Type) && IsInt(c.Operand.Type):
                return Truncate(WideOf(c.Operand), c.Type!, c); // (byte)(a + b): the low bits, as C# truncates
            case IConversionOperation { IsChecked: false, OperatorMethod: null } c when _narrow && IsEnumConversion(c) && IsLane(c.Type) && IsInt(c.Operand.Type):
                return Truncate(WideOf(c.Operand), Under(c.Type!), c); // (E)(a + b) of a narrow enum: the same low bits
            case IConversionOperation c when Keeps(c) && (IsLane(c.Type) || IsBool(c.Type)):
                return Expr(c.Operand);
            case IConversionOperation { Conversion.IsNumeric: true, OperatorMethod: null, IsChecked: false } c
                when _index != null && IsLane(c.Type) && !IsFloat(c.Type) && SizeOf(c.Type!) == 8 && IsInt(c.Operand.Type) && WideIndex(c.Operand, Elem(c.Type!)) is { } wide:
                // an int of the index widened (d[i] += i * 5 over longs): computed in lanes of the elements' size, its low
                // 32 bits the int's (a sum, difference, product or bitwise operation keeps them), sign-extended as the
                // conversion does (an int that wraps wraps the same)
                return wide.Exact ? wide.Text : $"{V}.ShiftRightArithmetic({V}.ShiftLeft({wide.Text}, 32), 32)";
            case IConversionOperation { Conversion.IsNumeric: true, IsChecked: false, OperatorMethod: null } c when IsLane(c.Type) && IsLane(c.Operand.Type):
                return Convert(Expr(c.Operand), c.Operand.Type!, c.Type!) ?? throw Not(c);
            // An enum to its integer or back (or another enum, or another integer of its size): the bits, as C# converts them unchecked.
            case IConversionOperation { IsChecked: false, OperatorMethod: null } c when IsEnumConversion(c) && IsLane(c.Type) && IsLane(c.Operand.Type):
                return Convert(Expr(c.Operand), Under(c.Operand.Type!), Under(c.Type!)) ?? throw Not(c);
            case IParameterReferenceOperation { Parameter: var index } when SymbolEqualityComparer.Default.Equals(index, _index):
                // lane j holds the index of the vector's element j; an int, so only lanes of its size hold it
                if (!IsLane(op.Type)) throw new Unsupported($"it reads its index '{index.Name}' as a value, an int, in a loop over elements of {_size} bytes: the index's lanes would be 4 bytes");
                return $"({V}.Create<int>({Row}) + {Vec("int")}.Indices)";
            case IFieldReferenceOperation or IPropertyReferenceOperation or IInvocationOperation or IParameterReferenceOperation when LaneOf(op) is { } c:
                return ComponentLane(c.Index, c.Field, op); // a parameter itself: an element of a span of numbers (Kernel.Loops.cs)
            case IPropertyReferenceOperation { Property.Name: "HasValue", Instance: IParameterReferenceOperation { Parameter: var p } } when _optionals.TryGetValue(p, out var o):
                return $"__has{o.Index}";
            case IFieldReferenceOperation or IPropertyReferenceOperation when OptionalLane(op) is { } q:
                Guard(q.Index);
                return $"__q{q.Index}_{q.Field}";
            case IPropertyReferenceOperation or IInvocationOperation when LookupHas(op) is { } has: // x.HasValue, lookup.Has(id)
                return has;
            case IFieldReferenceOperation or IPropertyReferenceOperation when LookupLane(op) is { } gathered: // x.Value.F, lookup.Read(id).F
                return gathered;
            case IFieldReferenceOperation or IPropertyReferenceOperation or IInvocationOperation when IsLane(op.Type) && MemberRead(op) is ({ } instance, _)
                && StructPaths(instance.Type) != null && Accumulator(op) == null:
                return Member(op) is { Length: 1 } one && one[0] is { } lane ? lane : throw new Unsupported("a statement mixes fields"); // p.X of a struct value
            case IFieldReferenceOperation or IPropertyReferenceOperation when Accumulator(op) != null:
                throw new Unsupported($"it reads '{Text(op)}', a partial result the lanes of a vector loop hold in parts");
            case IInlineArrayAccessOperation or ILocalReferenceOperation when LaneOf(op) is { } element: // s.Gain[3], a foreach's element (Kernel.Unrolled.cs)
                return ComponentLane(element.Index, element.Field, op);
            case ILocalReferenceOperation { Local: var local } when _locals.TryGetValue(local, out var name):
                return Local(local, name, op);
            case IBinaryOperation { OperatorMethod: null, IsChecked: false } b:
                return Binary(b.OperatorKind, b.LeftOperand, b.RightOperand, b.Type);
            case IBinaryOperation { OperatorMethod: { } method, OperatorKind: BinaryOperatorKind.Equals or BinaryOperatorKind.NotEquals } b
                when KnownVector(method.ContainingType) || method.IsImplicitlyDeclared && FieldwiseEquality(method.ContainingType):
                return VectorEquality(b);
            case IIncrementOrDecrementOperation { IsChecked: false, OperatorMethod: null } a when IsLane(a.Type) && _half < 0:
                return Step(a);
            case IUnaryOperation { OperatorMethod: null, IsChecked: false } u:
                string operand = Expr(u.Operand);
                return u.OperatorKind switch
                {
                    UnaryOperatorKind.Plus when IsLane(u.Type) => operand,
                    UnaryOperatorKind.Minus when IsLane(u.Type) && IsSigned(u.Type) => $"(-{operand})",
                    UnaryOperatorKind.BitwiseNegation when IsLane(u.Type) && !IsFloat(u.Type) => $"(~{operand})",
                    UnaryOperatorKind.Not when IsBool(u.Type) => $"(~{operand})",
                    _ => throw Not(u),
                };
            case IConditionalOperation { IsRef: false, WhenFalse: { } whenFalse } t when IsLane(t.Type) || IsBool(t.Type):
            {
                string condition = Expr(t.Condition);
                if (!TracksPresence && !Steps(t.WhenTrue) && !Steps(whenFalse) || _half >= 0) // a half's masks are not the lanes' (an optional's reads are, Narrowed)
                    return $"{V}.ConditionalSelect({MaskAs(condition, t.Type!)}, {Expr(t.WhenTrue)}, {Expr(whenFalse)})";
                // Each arm reads under its lanes (m.HasValue ? m.Value.X : 0 reads only rows that have it).
                condition = Hold(condition, t.Condition.Type!);
                Prove(condition, t.Condition);
                string? active = _active;
                _active = And(active, condition);
                string whenTrue = Expr(t.WhenTrue);
                _active = And(active, $"~{condition}");
                string otherwise = Expr(whenFalse);
                _active = active;
                return $"{V}.ConditionalSelect({MaskAs(condition, t.Type!)}, {whenTrue}, {otherwise})";
            }
            case IIsPatternOperation { Value: var value } pattern: // Kernel.Switches.cs
                return Match(Of(value, false, pattern), pattern.Pattern) ?? $"{Vec(_mask)}.AllBitsSet";
            case ISwitchExpressionOperation select when IsLane(select.Type) || IsBool(select.Type):
                return Switch(select, Expr, (lanes, chosen, otherwise) => $"{V}.ConditionalSelect({MaskAs(lanes, select.Type!)}, {chosen}, {otherwise})");
            case IInvocationOperation { Instance: null } call when IsMath(call.TargetMethod):
                return Call(call);
            default:
                throw Not(op);
        }
    }

    /// <summary>A uniform scalar of <paramref name="type"/>, broadcast once per run (before the loop); an enum's as its integer.</summary>
    private string Broadcast(string scalar, ITypeSymbol type) =>
        Broadcast(IsEnum(type) && !IsCastLiteral(scalar, Elem(type)) ? $"(({Elem(type)})({scalar}))" : scalar, Elem(type));

    /// <summary>Whether <paramref name="scalar"/> is a literal cast to <paramref name="element"/> already (<c>((byte)(2))</c>, <see cref="Literal"/>).</summary>
    private static bool IsCastLiteral(string scalar, string element) =>
        scalar.StartsWith("((" + element + ")(", System.StringComparison.Ordinal) && scalar.EndsWith("))", System.StringComparison.Ordinal)
        && scalar.IndexOfAny(['(', ')'], element.Length + 4) == scalar.Length - 2;

    /// <summary>A uniform scalar broadcast to lanes of <paramref name="element"/> (a fully qualified C# type).</summary>
    private string Broadcast(string scalar, string element)
    {
        string key = element + " " + scalar;
        if (!_broadcasts.TryGetValue(key, out var name))
        {
            name = Temp("u");
            _broadcasts[key] = name;
            _setup.Append($"var {name} = {V}.Create<{element}>({scalar});\n"); // once per run, not per vector
        }
        return name;
    }

    /// <summary>
    /// The conversion of a vector between lane types of one size, as C# converts each lane, or null: between signed and
    /// unsigned integers the bits stay (unchecked), an integer to a float rounds to nearest, and a float to an integer
    /// truncates and saturates (NaN to 0), what <c>Vector.ConvertToInt32</c> and its kin do since .NET 9.
    /// </summary>
    private static string? Convert(string value, ITypeSymbol from, ITypeSymbol to)
    {
        if (!IsFloat(from) && !IsFloat(to)) return As(Elem(from), Elem(to), value);
        if (IsFloat(from) && IsFloat(to)) return null; // float and double: not one size
        string? convert = to.SpecialType switch
        {
            SpecialType.System_Single => "ConvertToSingle",
            SpecialType.System_Double => "ConvertToDouble",
            SpecialType.System_Int32 => "ConvertToInt32",
            SpecialType.System_UInt32 => "ConvertToUInt32",
            SpecialType.System_Int64 => "ConvertToInt64",
            SpecialType.System_UInt64 => "ConvertToUInt64",
            _ => null,
        };
        return convert == null ? null : $"{V}.{convert}({value})";
    }

    /// <summary>A comparison of two vectors of <paramref name="type"/> as a mask.</summary>
    private string Compare(string compare, string left, string right, ITypeSymbol type) =>
        As(Elem(type), _mask, $"{V}.{compare}<{Elem(type)}>({left}, {right})");

    private string Binary(BinaryOperatorKind kind, IOperation leftOp, IOperation right, ITypeSymbol? type)
    {
        type ??= leftOp.Type;
        var leftType = leftOp.Type;
        if (kind is BinaryOperatorKind.LeftShift or BinaryOperatorKind.RightShift or BinaryOperatorKind.UnsignedRightShift)
        {
            if (!IsLane(type) || IsFloat(type)) throw new Unsupported($"shifts of a {type?.ToDisplayString()} are not supported");
            if (!IsUniform(right)) throw new Unsupported("a shift by a count that differs per row is not supported");
            string count = $"(int)({Scalar(right)})"; // C# masks the count (& 31 / & 63), and so do the vector shifts
            string shifted = Expr(leftOp);
            return kind == BinaryOperatorKind.LeftShift ? $"{V}.ShiftLeft({shifted}, {count})"
                : $"{V}.{(kind == BinaryOperatorKind.RightShift && IsSigned(type) ? "ShiftRightArithmetic" : "ShiftRightLogical")}({shifted}, {count})";
        }

        if (_narrow && (IsInt(leftType) || IsInt(right.Type)))
            return WideCompare(kind, WideOf(leftOp), WideOf(right), leftOp, right);
        bool lanes = IsLane(leftType) && IsLane(right.Type) && SymbolEqualityComparer.Default.Equals(leftType, right.Type);
        bool masks = IsBool(leftType) && IsBool(right.Type);
        if (masks && (TracksPresence || MayThrow(right) || Steps(right)) && _half < 0 && kind is BinaryOperatorKind.ConditionalAnd or BinaryOperatorKind.ConditionalOr)
        {
            // The right side reads under the lanes the left lets through (m.HasValue && m.Value.X > 0, d != 0 && n / d > 1),
            // and changes only those (ready && --t.Ticks <= 0).
            string left = Hold(Expr(leftOp), leftType!);
            Prove(left, leftOp);
            string? active = _active;
            _active = And(active, kind == BinaryOperatorKind.ConditionalAnd ? left : $"~{left}");
            string other = Expr(right);
            _active = active;
            return $"({left} {(kind == BinaryOperatorKind.ConditionalAnd ? "&" : "|")} {other})";
        }
        if (kind is BinaryOperatorKind.Divide or BinaryOperatorKind.Remainder && lanes && !IsFloat(type))
            return IntegerDivision(kind == BinaryOperatorKind.Remainder, leftOp, right, type!);
        if (kind == BinaryOperatorKind.Remainder) throw new Unsupported("'%' of floats is not supported (no vector remainder)");
        if (kind == BinaryOperatorKind.Divide && lanes && IsFloat(type) && Reciprocal(right, type!) is { } reciprocal)
            return $"({Expr(leftOp)} * {reciprocal})";
        if (!lanes && !masks) throw new Unsupported($"operator {Operator(kind)} on {leftType?.ToDisplayString()} and {right.Type?.ToDisplayString()} is not supported");
        string l = Expr(leftOp), r = Expr(right);
        return kind switch
        {
            BinaryOperatorKind.Add or BinaryOperatorKind.Subtract when lanes && _fast && IsFloat(type) && Fused(l, r, kind == BinaryOperatorKind.Subtract) is { } fused => fused,
            BinaryOperatorKind.Add or BinaryOperatorKind.Subtract or BinaryOperatorKind.Multiply when lanes && IsLane(type)
                => $"({l} {Operator(kind)} {r})",
            BinaryOperatorKind.Divide when lanes && IsFloat(type) => $"({l} / {r})",
            BinaryOperatorKind.And or BinaryOperatorKind.Or or BinaryOperatorKind.ExclusiveOr when lanes && !IsFloat(type) || masks
                => $"({l} {Operator(kind)} {r})",
            BinaryOperatorKind.ConditionalAnd when masks => $"({l} & {r})",  // no side effects: both sides are evaluated
            BinaryOperatorKind.ConditionalOr when masks => $"({l} | {r})",
            BinaryOperatorKind.Equals when masks => $"(~({l} ^ {r}))",
            BinaryOperatorKind.NotEquals when masks => $"({l} ^ {r})",
            BinaryOperatorKind.Equals when lanes => Compare("Equals", l, r, leftType!),
            BinaryOperatorKind.NotEquals when lanes => $"(~{Compare("Equals", l, r, leftType!)})", // NaN != NaN: true, as in C#
            BinaryOperatorKind.LessThan when lanes => Compare("LessThan", l, r, leftType!),
            BinaryOperatorKind.LessThanOrEqual when lanes => Compare("LessThanOrEqual", l, r, leftType!),
            BinaryOperatorKind.GreaterThan when lanes => Compare("GreaterThan", l, r, leftType!),
            BinaryOperatorKind.GreaterThanOrEqual when lanes => Compare("GreaterThanOrEqual", l, r, leftType!),
            _ => throw new Unsupported($"operator {Operator(kind)} on {leftType?.ToDisplayString()} is not supported"),
        };
    }

    /// <summary>
    /// A sum or difference with a product on a side as one multiply-add (FloatMode.Fast, D198): rounded once where the hardware
    /// fuses them, a product and a sum elsewhere (<c>MultiplyAddEstimate</c>). Null where neither side is a product.
    /// </summary>
    private static string? Fused(string left, string right, bool subtract) =>
        Product(right) is var (c, d) ? $"{V}.MultiplyAddEstimate({(subtract ? $"(-{c})" : c)}, {d}, {left})"
        : Product(left) is var (a, b) ? $"{V}.MultiplyAddEstimate({a}, {b}, {(subtract ? $"(-{right})" : right)})" : null;

    /// <summary>The factors of <c>(a * b)</c>, a text <see cref="Binary"/> wrote; null for anything else.</summary>
    private static (string, string)? Product(string text)
    {
        if (text.Length < 2 || text[0] != '(' || text[^1] != ')') return null;
        int depth = 0;
        for (int k = 1; k < text.Length - 1; k++)
        {
            if (text[k] == '(') depth++;
            else if (text[k] == ')' && --depth < 0) return null;
            else if (depth == 0 && string.CompareOrdinal(text, k, " * ", 0, 3) == 0) return (text.Substring(1, k - 1), text.Substring(k + 3, text.Length - k - 4));
        }
        return null;
    }

    /// <summary>
    /// x / y or x % y of integer lanes, as C# computes them: the quotient truncated toward zero, the remainder with the
    /// sign of x. By a constant power of two, shifts: a negative x first adds 2^k - 1, so the shift rounds toward zero,
    /// and the remainder is x less its rounded-down multiple of 2^k. By any other constant, lanes of 4 bytes are
    /// multiplied by its reciprocal as doubles, by a divisor per row divided as doubles, both exact (<c>EasyEcs.LaneMath</c>); a lane that would throw (a divisor of 0, int.MinValue / -1)
    /// sends its vector's rows to the method itself (which throws as written) and divides by 1 in the meantime.
    /// </summary>
    private string IntegerDivision(bool remainder, IOperation leftOp, IOperation right, ITypeSymbol type)
    {
        string what = remainder ? "'%'" : "integer division";
        if (_half >= 0) throw new Unsupported($"{what} of lanes of two sizes is not supported");
        int bits = SizeOf(type) * 8;
        bool signed = IsSigned(type);
        string zero = $"{VecOf(type)}.Zero";
        string MinValue() => Broadcast(bits == 32 ? "int.MinValue" : "long.MinValue", type);
        string Quotient(string x, string y) => $"global::EasyEcs.LaneMath.Quotient({x}, {y})";
        string x = Hold(Expr(leftOp), type);
        if (right.ConstantValue is { HasValue: true, Value: { } constant })
        {
            long d = signed ? System.Convert.ToInt64(constant, CultureInfo.InvariantCulture) : unchecked((long)System.Convert.ToUInt64(constant, CultureInfo.InvariantCulture));
            ulong magnitude = signed && d < 0 ? unchecked((ulong)-(d + 1) + 1) : unchecked((ulong)d);
            if ((magnitude & (magnitude - 1)) == 0)
            {
                int k = 0;
                while (magnitude >> k != 1) k++;
                if (k == 0 && d == 1) return remainder ? zero : x;
                if (k == 0) // -1: int.MinValue / -1 throws, and so does int.MinValue % -1
                {
                    Bail(Compare("Equals", x, MinValue(), type));
                    return remainder ? zero : $"({zero} - {x})";
                }
                if (!signed)
                    return remainder ? $"({x} & {Broadcast(Literal(System.Convert.ChangeType(magnitude - 1, ClrType(type), CultureInfo.InvariantCulture), type), type)})"
                        : $"{V}.ShiftRightLogical({x}, {k})";
                // x + (2^k - 1) where x is negative: the sign spread over the low k bits
                string rounded = Hold($"({x} + {V}.ShiftRightLogical({V}.ShiftRightArithmetic({x}, {bits - 1}), {bits - k}))", type);
                if (remainder)
                {
                    object multiples = bits == 32 ? unchecked((int)-(1L << k)) : (object)unchecked(-(1L << k));
                    return $"({x} - ({rounded} & {Broadcast(Literal(multiples, type), type)}))";
                }
                string quotient = $"{V}.ShiftRightArithmetic({rounded}, {k})";
                return d < 0 ? $"({zero} - {quotient})" : quotient;
            }
            if (bits != 32) throw new Unsupported($"{what} of {type.ToDisplayString()} lanes by {Text(right)}, not a power of two, is not supported (no exact vector form for lanes of 8 bytes)");
            string q = $"global::EasyEcs.LaneMath.QuotientBy({x}, {ReciprocalPast(signed ? d : (double)magnitude)})";
            return remainder ? $"({x} - ({Hold(q, type)} * {Expr(right)}))" : q;
        }
        if (bits != 32) throw new Unsupported($"{what} of {type.ToDisplayString()} lanes by a value that is not a constant power of two is not supported (no exact vector form for lanes of 8 bytes)");
        string y = Hold(Expr(right), type);
        string bad = Compare("Equals", y, zero, type);
        if (signed) bad = $"({bad} | ({Compare("Equals", x, MinValue(), type)} & {Compare("Equals", y, Broadcast("-1", type), type)}))";
        bad = Hold(bad, type);
        Bail(bad);
        string safe = Hold($"{V}.ConditionalSelect({MaskAs(bad, type)}, {VecOf(type)}.One, {y})", type);
        if (!remainder) return Quotient(x, safe);
        string quotientOfSafe = Hold(Quotient(x, safe), type);
        return $"({x} - ({quotientOfSafe} * {safe}))";
    }

    /// <summary>The double after 1 / <paramref name="d"/>, away from zero (<c>LaneMath.QuotientBy</c>'s argument), 17 digits: read back as the same double.</summary>
    private static string ReciprocalPast(double d) =>
        System.BitConverter.Int64BitsToDouble(System.BitConverter.DoubleToInt64Bits(1 / d) + 1).ToString("G17", CultureInfo.InvariantCulture) + "d";

    /// <summary>The lanes of <paramref name="mask"/> that are evaluated (<see cref="_active"/>) send their vector's rows to the method itself.</summary>
    private void Bail(string mask)
    {
        _bails = true;
        Live(_active, $"__bail |= ({LiveLanes} & {mask}) != {Vec(_mask)}.Zero;\n");
    }

    /// <summary>
    /// The reciprocal of a constant float divisor, broadcast, where x * (1 / d) is x / d in every lane: d a power of two
    /// whose reciprocal is a float (double) too, so both are the one rounding of the same real number. Under
    /// FloatMode.Fast, any finite constant other than 0 (within an ulp). Otherwise null: the lanes divide.
    /// </summary>
    private string? Reciprocal(IOperation divisor, ITypeSymbol type)
    {
        if (divisor.ConstantValue is not { HasValue: true, Value: { } constant }) return null;
        double d = System.Convert.ToDouble(constant, CultureInfo.InvariantCulture);
        if (double.IsNaN(d) || double.IsInfinity(d) || d == 0) return null;
        bool single = type.SpecialType == SpecialType.System_Single;
        long bits = System.BitConverter.DoubleToInt64Bits(d);
        double r = 1 / d;
        bool power = (bits & 0xFFFFFFFFFFFFFL) == 0 && ((bits >> 52) & 0x7FF) != 0; // a normal double with no fraction bits
        bool exact = power && !double.IsInfinity(r) && r != 0 && (!single || (double)(float)r == r);
        if (!exact && !_fast) return null;
        return Broadcast(Literal(single ? (float)r : (object)r, type), type);
    }

    /// <summary>
    /// A relational (<c>&gt; 0</c>) or constant (<c>0</c>, <c>float.NaN</c>) pattern over a lane as a mask, as C# tests
    /// each (a constant NaN matches NaN); <see cref="Match"/> combines them (Kernel.Switches.cs).
    /// </summary>
    private string Pattern(string value, ITypeSymbol type, IPatternOperation pattern)
    {
        switch (pattern)
        {
            case IRelationalPatternOperation relational:
                string compare = relational.OperatorKind switch
                {
                    BinaryOperatorKind.LessThan => "LessThan", BinaryOperatorKind.LessThanOrEqual => "LessThanOrEqual",
                    BinaryOperatorKind.GreaterThan => "GreaterThan", BinaryOperatorKind.GreaterThanOrEqual => "GreaterThanOrEqual",
                    _ => throw Not(pattern),
                };
                return Compare(compare, value, Operand(relational.Value, type), type);
            case IConstantPatternOperation { Value: var constant }:
                return Equal(value, type, constant);
            default:
                throw Not(pattern);
        }
    }

    /// <summary>A constant pattern (or case label) as a mask: equal to <paramref name="constant"/>, NaN matching NaN as C# tests it.</summary>
    private string Equal(string value, ITypeSymbol type, IOperation constant) =>
        constant.ConstantValue is { HasValue: true, Value: float.NaN or double.NaN }
            ? $"(~{Compare("Equals", value, value, type)})"
            : Compare("Equals", value, Operand(constant, type), type);

    /// <summary>A pattern's operand as a vector of the tested value's type (a constant converted to it).</summary>
    private string Operand(IOperation op, ITypeSymbol type) =>
        op.ConstantValue is { HasValue: true, Value: { } constant } && !SymbolEqualityComparer.Default.Equals(op.Type, type)
            ? Broadcast(Literal(System.Convert.ChangeType(constant, ClrType(type), CultureInfo.InvariantCulture), type), type)
            : Expr(op);

    private static System.Type ClrType(ITypeSymbol type) => Under(type).SpecialType switch
    {
        SpecialType.System_Single => typeof(float), SpecialType.System_Double => typeof(double), SpecialType.System_Int32 => typeof(int),
        SpecialType.System_UInt32 => typeof(uint), SpecialType.System_Int64 => typeof(long),
        SpecialType.System_Byte => typeof(byte), SpecialType.System_SByte => typeof(sbyte), SpecialType.System_Int16 => typeof(short),
        SpecialType.System_UInt16 => typeof(ushort), _ => typeof(ulong),
    };

    /// <summary>
    /// A call of <c>Math</c>, <c>MathF</c> or a lane type's own static (<c>float.Clamp</c>) with an exact vector form.
    /// Each form computes what the scalar function returns for every lane, NaN and -0 included.
    /// </summary>
    private string Call(IInvocationOperation call)
    {
        var m = call.TargetMethod;
        var type = m.ReturnType;
        if (m.Name == "IsNaN" && IsBool(type) && m.Parameters.Length == 1 && IsFloat(m.Parameters[0].Type) && IsLane(m.Parameters[0].Type))
        {
            string x = Hold(Expr(call.Arguments[0].Value), m.Parameters[0].Type);
            return $"(~{Compare("Equals", x, x, m.Parameters[0].Type)})"; // NaN is the one value unequal to itself
        }
        if (!IsLane(type) || !m.Parameters.All(p => IsLane(p.Type))) throw Not(call);
        string Arg(int i) => Expr(call.Arguments.First(a => a.Parameter?.Ordinal == i).Value);
        if (PerLaneCall(call) is { } perLane) return perLane; // Kernel.PerLane.cs
        bool single = m.Parameters.Length == 1, isFloat = IsFloat(type);
        switch (m.Name)
        {
            case "Min" or "Max" when m.Parameters.Length == 2:     // IEEE 754:2019 like Math.Min / Max (NaN, -0)
                return $"{V}.{m.Name}({Arg(0)}, {Arg(1)})";
            case "Abs" when single && isFloat:
                return $"{V}.Abs({Arg(0)})";
            case "Abs" when single && type.SpecialType is SpecialType.System_Int32 or SpecialType.System_Int64:
            {
                // Math.Abs(int.MinValue) throws: that lane sends its rows to the method
                string x = Hold(Arg(0), type);
                Bail(Compare("Equals", x, Broadcast(type.SpecialType == SpecialType.System_Int32 ? "int.MinValue" : "long.MinValue", type), type));
                return $"{V}.Abs({x})";
            }
            case "CopySign" when m.Parameters.Length == 2 && type.SpecialType is SpecialType.System_Int32 or SpecialType.System_Int64:
            {
                // |value| with sign's sign; MinValue made positive throws (its own magnitude with a negative sign is itself)
                string x = Hold(Arg(0), type), negative = Hold(Compare("LessThan", Arg(1), $"{VecOf(type)}.Zero", type), m.Parameters[0].Type);
                Bail($"({Compare("Equals", x, Broadcast(type.SpecialType == SpecialType.System_Int32 ? "int.MinValue" : "long.MinValue", type), type)} & ~{negative})");
                string magnitude = Hold($"{V}.Abs({x})", type);
                return $"{V}.ConditionalSelect({MaskAs(negative, type)}, {VecOf(type)}.Zero - {magnitude}, {magnitude})";
            }
            case "Sign" when single && type.SpecialType == SpecialType.System_Int32 && m.Parameters[0].Type.SpecialType is SpecialType.System_Int32 or SpecialType.System_Single:
            {
                // -1, 0 or 1: the masks are all bits set (-1) where true, so (x < 0) - (x > 0) as integers; Sign(NaN) throws
                var of = m.Parameters[0].Type;
                string x = Hold(Arg(0), of), zero = $"{VecOf(of)}.Zero";
                if (IsFloat(of)) Bail($"(~{Compare("Equals", x, x, of)})");
                return $"({As(_mask, Elem(type), Compare("LessThan", x, zero, of))} - {As(_mask, Elem(type), Compare("GreaterThan", x, zero, of))})";
            }
            case "Pow" when m.Parameters.Length == 2 && isFloat:
                return Pow(call, type);
            case "Log10" when single && type.SpecialType == SpecialType.System_Single && _fast:
                return $"global::EasyEcs.LaneMath.Log10({Arg(0)})"; // ln x * log10(e) in doubles: within an ulp
            case "Log10" when single && isFloat && _fast:                // ln x * log10(e): within a few ulps
                return $"({V}.Log({Arg(0)}) * {Broadcast("0.43429448190325182765d", type)})";
            case "Tan" when single && isFloat && _fast:
            {
                string x = Hold(Arg(0), type);
                return $"({V}.Sin({x}) / {V}.Cos({x}))";
            }
            case "Sinh" or "Cosh" or "Tanh" when single && type.SpecialType == SpecialType.System_Single && _fast:
                return $"global::EasyEcs.LaneMath.{m.Name}({Arg(0)})"; // through double Exp
            case "Tan" or "Log10" or "Sinh" or "Cosh" or "Tanh" when single && isFloat && !_fast && (m.Name is "Tan" or "Log10" || type.SpecialType == SpecialType.System_Single):
                throw new Unsupported($"{m.ContainingType.Name}.{m.Name} is not bit-exact in vector form: set FloatMode = FloatMode.Fast");
            case "Sqrt" when single && isFloat:
                return $"{SquareRoot}{Arg(0)})";
            case "Floor" or "Ceiling" or "Truncate" when single && isFloat:
                return $"{V}.{m.Name}({Arg(0)})";
            case "Round" when single && isFloat:                   // to even, like Math.Round(x)
                return $"{V}.Round({Arg(0)})";
            case "CopySign" when m.Parameters.Length == 2 && isFloat: // of integers it throws for MinValue
                return $"{V}.CopySign({Arg(0)}, {Arg(1)})";
            case "FusedMultiplyAdd" when m.Parameters.Length == 3 && isFloat:
                return $"{V}.FusedMultiplyAdd({Arg(0)}, {Arg(1)}, {Arg(2)})";
            case "Lerp" when m.Parameters.Length == 3 && isFloat:
            {
                // float.Lerp is MultiplyAddEstimate(value1, 1 - amount, value2 * amount): fused exactly where the vector
                // form fuses (FMA), so the lanes round as the scalar call does
                string amount = Hold(Arg(2), type);
                return $"{V}.MultiplyAddEstimate({Arg(0)}, {VecOf(type)}.One - {amount}, {Arg(1)} * {amount})";
            }
            case "Clamp" when m.Parameters.Length == 3:
                return Clamp(call, type);
            case "DegreesToRadians" or "RadiansToDegrees" when single && isFloat:
                // the vector form of the runtime the code runs on, which rounds as its scalar call does: .NET 10's is
                // (x * Pi) / 180, .NET 11's float form x * (Pi / 180) in double and its double form a three-limb
                // product (correctly rounded), so the formula is the runtime's to write, not ours
                return $"{V}.{m.Name}({Arg(0)})";
            case "Sin" or "Cos" or "Exp" or "Log" or "Log2" when single && isFloat:
            case "Hypot" when m.Parameters.Length == 2 && isFloat:
                // .NET's vector forms approximate within a few ulps (Vector.Exp(0) is 1 + 1 ulp): not the scalar
                // function's bits, so only where the method accepts approximate floats
                if (!_fast) throw new Unsupported($"{m.ContainingType.Name}.{m.Name} is not bit-exact in vector form: set FloatMode = FloatMode.Fast");
                return m.Parameters.Length == 1 ? $"{V}.{m.Name}({Arg(0)})" : $"{V}.{m.Name}({Arg(0)}, {Arg(1)})";
            default:
                throw Not(call);
        }
    }

    /// <summary>
    /// Math.Pow by a constant exponent: Pow(x, 1) is x and Pow(x, 0) is 1 for every number (a NaN runs the method);
    /// under FloatMode.Fast, 2, 3 and 4 are products, -1 and -2 a division, and 0.5 a square
    /// root with pow's two exceptions (Pow(-0, 0.5) is +0, Pow(-Infinity, 0.5) is +Infinity).
    /// </summary>
    private string Pow(IInvocationOperation call, ITypeSymbol type)
    {
        var m = call.TargetMethod;
        string X() => Expr(call.Arguments.First(a => a.Parameter?.Ordinal == 0).Value);
        var exponent = call.Arguments.First(a => a.Parameter?.Ordinal == 1).Value;
        double? e = exponent.ConstantValue is { HasValue: true, Value: { } c } ? System.Convert.ToDouble(c, CultureInfo.InvariantCulture) : null;
        string one = $"{VecOf(type)}.One";
        if (e is 0 or 1)
        {
            // pow(x, 1) is x and pow(x, 0) is 1 for every number; a NaN's result (its sign, its payload, a signaling
            // NaN's) is the C library's, so a NaN lane sends its rows to the method
            string x0 = Hold(X(), type);
            Bail($"(~{Compare("Equals", x0, x0, type)})");
            return e == 1 ? x0 : one;
        }
        bool single = type.SpecialType == SpecialType.System_Single;
        if (!_fast)
            throw new Unsupported(e is 2 or 3 or 4 or -1 or -2 or 0.5 || single
                ? $"{m.ContainingType.Name}.{m.Name} is not bit-exact in vector form except by 0 and 1: set FloatMode = FloatMode.Fast"
                : $"{m.ContainingType.Name}.{m.Name} has no vector form in .NET 10 but by a constant 0, 1 (and under FloatMode.Fast 2, 3, 4, -1, -2 or 0.5)");
        if (e is not (2 or 3 or 4 or -1 or -2 or 0.5))
        {
            if (!single)
                throw new Unsupported($"{m.ContainingType.Name}.{m.Name} of doubles has no vector form in .NET 10 but by a constant 0, 1, 2, 3, 4, -1, -2 or 0.5");
            // Any other exponent of floats: e^(y ln x) in doubles (LaneMath.Pow), for a finite x > 0 and a finite y; a lane
            // outside (0, a negative base, infinities, NaN: pow's special cases) sends its vector's rows to the method.
            string b = Hold(X(), type), y = Hold(Expr(exponent), type);
            string infinity = Broadcast("float.PositiveInfinity", type);
            Bail($"(~({Compare("GreaterThan", b, $"{VecOf(type)}.Zero", type)} & {Compare("LessThan", b, infinity, type)} & {Compare("LessThan", $"{V}.Abs({y})", infinity, type)}))");
            return $"global::EasyEcs.LaneMath.Pow({b}, {y})";
        }
        string x = Hold(X(), type);
        switch (e)
        {
            case 2: return $"({x} * {x})";
            case 3: return $"(({x} * {x}) * {x})";
            case 4:
            {
                string square = Hold($"({x} * {x})", type);
                return $"({square} * {square})";
            }
            case -1: return $"({one} / {x})";
            case -2:
            {
                // (1 / x)^2, not 1 / x^2: x^2 of a small x is subnormal (bits lost) where 1 / x is not
                string reciprocal = Hold($"({one} / {x})", type);
                return $"({reciprocal} * {reciprocal})";
            }
            default:
                string infinity = Broadcast(type.SpecialType == SpecialType.System_Single ? "float.PositiveInfinity" : "double.PositiveInfinity", type);
                return $"{V}.ConditionalSelect({MaskAs(Compare("Equals", x, $"(-{infinity})", type), type)}, {infinity}, {SquareRoot}{x} + {VecOf(type)}.Zero))";
        }
    }

    /// <summary>
    /// Math.Clamp: the min when the value is below it, else the max when above it, else the value (NaN stays NaN). It
    /// throws when min is above max: bounds known to be in order need nothing, bounds that may not be make a lane where
    /// they are not send its vector's rows to the method itself (which throws as written).
    /// </summary>
    private string Clamp(IInvocationOperation call, ITypeSymbol type)
    {
        IOperation Arg(int i) => call.Arguments.First(a => a.Parameter?.Ordinal == i).Value;
        IOperation min = Arg(1), max = Arg(2);
        string value = Hold(Expr(Arg(0)), type), lo = Hold(Expr(min), type), hi = Hold(Expr(max), type);
        if (min.ConstantValue is { HasValue: true, Value: { } a } && max.ConstantValue is { HasValue: true, Value: { } b })
        {
            if (System.Convert.ToDouble(a, CultureInfo.InvariantCulture) > System.Convert.ToDouble(b, CultureInfo.InvariantCulture)
                && !(IsFloat(type) && (double.IsNaN(System.Convert.ToDouble(a, CultureInfo.InvariantCulture)) || double.IsNaN(System.Convert.ToDouble(b, CultureInfo.InvariantCulture)))))
                throw new Unsupported($"{call.TargetMethod.ContainingType.Name}.Clamp's min is above its max, so the call throws");
        }
        else
        {
            _bails = true;
            string bail = $"__bail |= {V}.GreaterThanAny({lo}, {hi});\n";
            // a side of the comparison: arithmetic binds tighter, so it goes without Scalar's parentheses
            string Side(IOperation bound) => Scalar(bound) is var text && bound is IBinaryOperation
                { OperatorKind: BinaryOperatorKind.Add or BinaryOperatorKind.Subtract or BinaryOperatorKind.Multiply or BinaryOperatorKind.Divide } ? text.Substring(1, text.Length - 2) : text;
            if (IsUniform(min) && IsUniform(max)) _inOrder[bail] = $"{Side(min)} <= {Side(max)}";
            _body.Append(bail);
        }
        string below = MaskAs(Compare("LessThan", value, lo, type), type), above = MaskAs(Compare("GreaterThan", value, hi, type), type);
        return $"{V}.ConditionalSelect({below}, {lo}, {V}.ConditionalSelect({above}, {hi}, {value}))";
    }

    /// <summary>
    /// The bails of clamps whose bounds are the same for every row, each with the bounds' test: <see cref="FinishChanges"/>
    /// takes it once per pass where no vector may go to the method.
    /// </summary>
    private readonly Dictionary<string, string> _inOrder = new(System.StringComparer.Ordinal);

    /// <summary>A value used twice, in a local of the loop body (a uniform or a lane is already one).</summary>
    private string Hold(string value, ITypeSymbol type)
    {
        if (value.StartsWith("__", System.StringComparison.Ordinal) && value.All(c => char.IsLetterOrDigit(c) || c == '_')) return value;
        string name = Temp("t");
        _body.Append($"var {name} = {value};\n");
        Alias(name, value);
        return name;
    }

    /// <summary>
    /// <c>++x</c> / <c>x--</c> used as a value (<c>if (--t.Ticks &lt;= 0)</c>): the target written in the lanes the
    /// expression is evaluated for (<see cref="_active"/>: under an <c>&amp;&amp;</c>, a branch of <c>?:</c>, the lanes
    /// still running), its new value for a prefix, the one held before the write for a postfix.
    /// </summary>
    private string Step(IIncrementOrDecrementOperation a)
    {
        StepPlace(a);
        Writable(a.Target);
        string before = Expr(a.Target);
        if (a.IsPostfix)
        {
            string held = Temp("t");
            _body.Append($"var {held} = {before};\n"); // the target's vector changes below
            before = held;
        }
        string after = Temp("t");
        _body.Append($"var {after} = ({before} {(a.Kind == OperationKind.Increment ? "+" : "-")} {VecOf(a.Type)}.One);\n");
        WriteIn(Target(a.Target), after, a.Type!, _active);
        return a.IsPostfix ? before : after;
    }

    /// <summary>
    /// Refuses a <see cref="Step"/> the loop cannot place: one evaluated in some lanes only where the loop evaluates every
    /// lane (a switch expression's arm, the right of <c>??</c>), or one whose target the statement reads before it (the
    /// loop's text reads lanes where it is written, after the write).
    /// </summary>
    private void StepPlace(IIncrementOrDecrementOperation a)
    {
        var top = (IOperation)a;
        for (var up = a.Parent; up != null && up.Syntax is not StatementSyntax; up = up.Parent)
        {
            if (up is ISwitchExpressionArmOperation or ICoalesceOperation or IConditionalAccessOperation)
                throw new Unsupported($"'{Text(a)}' changes '{Text(a.Target)}' inside '{Text(up)}', which runs it for some rows only: write the change in a statement of its own", true);
            top = up;
        }
        // A read inside an earlier step is held already (Step writes its values into locals where it runs).
        string target = Text(a.Target);
        static bool InStep(IOperation o, IOperation top)
        {
            for (var up = o.Parent; up != null && up != top.Parent; up = up.Parent)
                if (up is IIncrementOrDecrementOperation) return true;
            return false;
        }
        foreach (var o in top.DescendantsAndSelf())
            if (o.Syntax.SpanStart < a.Syntax.SpanStart && !a.Syntax.Span.Contains(o.Syntax.Span)
                && o is IFieldReferenceOperation or IPropertyReferenceOperation or ILocalReferenceOperation or IParameterReferenceOperation
                && !(o.Parent is IAssignmentOperation assignment && assignment.Target == o) && Text(o) == target && !InStep(o, top))
                throw new Unsupported($"it reads '{target}' before '{Text(a)}' changes it in one statement: write the change in a statement of its own", true);
    }

    /// <summary>Whether <paramref name="op"/> holds <c>++</c> / <c>--</c> used as a value (<see cref="Step"/>): a write where it is evaluated.</summary>
    private static bool Steps(IOperation op) =>
        op.DescendantsAndSelf().Any(o => o is IIncrementOrDecrementOperation && o.Parent is not IExpressionStatementOperation);

    /// <summary>Whether <paramref name="op"/> holds an operation that throws for some lanes (they send their rows to the method).</summary>
    private static bool MayThrow(IOperation op) => op.DescendantsAndSelf().Any(o =>
        o is IBinaryOperation { OperatorKind: BinaryOperatorKind.Divide or BinaryOperatorKind.Remainder } b && !IsFloat(b.Type)
        || o is IInvocationOperation { TargetMethod: { Name: "Clamp" or "Abs" or "CopySign" or "Sign" } m } && IsMath(m));

    internal static bool IsMath(IMethodSymbol m) =>
        m.IsStatic && m.ContainingType is { ContainingNamespace: { Name: "System", ContainingNamespace.IsGlobalNamespace: true } } t
        && (t.Name is "Math" or "MathF" || IsLaneType(t));

    // ---------------- uniform values ----------------

    /// <summary>
    /// The same in every lane: it reads no component and no kernel local (constants, statics, singletons, context). What
    /// may throw is not (Math.Clamp, integer division, Math.Abs / CopySign / Sign of an integer or a float's sign): it
    /// runs per lane, where a bad lane sends its rows to the method, so a run without rows throws nothing.
    /// </summary>
    private bool IsUniform(IOperation op) => op switch
    {
        ILocalReferenceOperation { Local: var local } when _constants.ContainsKey(local) => true, // an unrolled loop's counter
        ILocalReferenceOperation { Local: var local } when _elements.TryGetValue(local, out var bound) => IsUniform(bound.Array),
        ILocalReferenceOperation or IInstanceReferenceOperation => false,
        IParameterReferenceOperation { Parameter: var p } => _uniformParams.ContainsKey(p),
        IIsPatternOperation or ISwitchExpressionOperation => false, // tested per lane (Kernel.Switches.cs), its value broadcast
        IInvocationOperation { TargetMethod.Name: "Clamp" } => false,
        IBinaryOperation { OperatorKind: BinaryOperatorKind.Divide or BinaryOperatorKind.Remainder } b when !IsFloat(b.Type) => false,
        IInvocationOperation { TargetMethod: { Name: "Abs" or "CopySign" or "Sign" } m } when !IsFloat(m.ReturnType) => false,
        _ => op.ChildOperations.All(IsUniform),
    };

    /// <summary>The job's static <c>ColdRows</c>: how many rows the method runs at a bail, and at the start of a run.</summary>
    internal const string Cold = "__cold";

    /// <summary>
    /// The setup's values (<c>__u0</c>, a table's column) as assignments, for a loop whose vectors may go to the method
    /// (<see cref="RunRows"/>, a bail): the method that ran them may have written what they come from (a cold branch's
    /// <c>sink.Value++</c>; a singleton taken by <c>in</c> too, as it may take the same one by <c>ref</c>). All of them, as
    /// one kept over the call lives in the frame, and the JIT then loads it from there every vector. A table's column is loaded
    /// at the head of such a loop, once in the text (<see cref="TableColumn"/>).
    /// </summary>
    private string Reread()
    {
        if (!_bails && _lookups.Count == 0) return "";
        var text = new StringBuilder();
        foreach (Match line in SetupValue.Matches(_setup.ToString())) text.Append($"{line.Groups[1].Value} = {line.Groups[2].Value};\n");
        foreach (Match line in ArrayStart.Matches(_setup.ToString())) text.Append($"{line.Groups[1].Value} = {line.Groups[2].Value};\n"); // the same ref, not kept over the call
        return text.ToString();
    }

    /// <summary>A line of the setup declaring a value the loop reads (<see cref="Broadcast(string, string)"/>, a table's column).</summary>
    private static readonly Regex SetupValue = new(@"(?m)^var (__(?:u|col)\d+) = (.+?);(?: //.*)?$");

    /// <summary>
    /// A line of the setup loading a table's column (Kernel.Tables.cs). A loop that starts again after the method's rows has it
    /// at its head: written before the loop and again after those rows, two columns took a pass past what the JIT inlines, and
    /// the loop kept calls for its loads and picks.
    /// </summary>
    internal static readonly Regex TableColumn = new(@"(?m)^var __col\d+ = .+\n");

    /// <summary>A line of the setup taking a ref to a static array's first element (<see cref="ArrayElement(IOperation, int)"/>).</summary>
    private static readonly Regex ArrayStart = new(@"(?m)^ref .+? (__arr\d+) = (ref .+?);$");

    /// <summary>A uniform value as scalar C# the generated file can compile (fully qualified, constants folded).</summary>
    private string Scalar(IOperation op)
    {
        if (op.ConstantValue is { HasValue: true, Value: var constant }) return Literal(constant, op.Type);
        switch (op)
        {
            case IParameterReferenceOperation { Parameter: var p }:
                return _uniformParams[p];
            case ILocalReferenceOperation { Local: var local } when _constants.TryGetValue(local, out int step):
                return Literal(step, local.Type);
            case ILocalReferenceOperation { Local: var local } when _elements.TryGetValue(local, out var bound):
                return bound.Array.Type is IArrayTypeSymbol ? ArrayElement(bound.Array, bound.Element) : ScalarElement(bound.Array, bound.Element);
            case IInlineArrayAccessOperation { Instance: var array, Argument: var index } access when array.Type != null:
                return ScalarElement(array, ElementIndex(index, array.Type, access));
            case IArrayElementReferenceOperation access: // Kernel.Arrays.cs
                return ArrayElement(access);
            case IPropertyReferenceOperation { Property.Name: "Length", Instance: { } array } when StaticArray(array) != null:
                return StepConstant(op) is { } length ? Literal(length, op.Type) : $"{ArrayOf(array, 0)}.Length";
            case IFieldReferenceOperation { Field: { IsStatic: true, IsReadOnly: true } f }:
                return StaticText(op, f);
            case IInvocationOperation { TargetMethod: var placeholder } call when Recorded.AccessOf(placeholder) is { } access:
                if (StaticField(call) is (_, { } known, _)) Initializes(call, known.ContainingType, known.Name);
                return Hidden(call, access);
            case IFieldReferenceOperation { Field: { IsStatic: false } f, Instance: { } instance }:
                return $"{Scalar(instance)}.{f.Name}";
            case IPropertyReferenceOperation { Property: { IsStatic: false, Parameters.Length: 0 } p, Instance: { } instance }
                when Symbols.BackingField(p) != null:
                return $"{Scalar(instance)}.{p.Name}"; // an auto-property: a field read, no code of its own
            // (a case's 'when' guards each of its patterns: the enum conversions are a case of their own)
            case IConversionOperation { OperatorMethod: null, IsTryCast: false, IsChecked: false, Conversion.IsNumeric: true } or IConversionOperation { Conversion.IsIdentity: true }:
                var c = (IConversionOperation)op;
                return $"(({c.Type!.ToDisplayString(Symbols.Fqn)})({Scalar(c.Operand)}))";
            case IConversionOperation { OperatorMethod: null, IsTryCast: false } e when IsEnumConversion(e):
                return $"(({e.Type!.ToDisplayString(Symbols.Fqn)})({Scalar(e.Operand)}))";
            case IBinaryOperation { OperatorMethod: null, IsChecked: false } b when b.OperatorKind is not (BinaryOperatorKind.Divide or BinaryOperatorKind.Remainder) || IsFloat(b.Type):
                return $"({Scalar(b.LeftOperand)} {BinaryText(b.OperatorKind)} {Scalar(b.RightOperand)})";
            case IUnaryOperation { OperatorMethod: null, IsChecked: false } u:
                return $"({UnaryText(u.OperatorKind)}{Scalar(u.Operand)})";
            case IInvocationOperation { Instance: null, TargetMethod: var m } call when IsMath(m)
                && (m.Name is "Min" or "Max" or "Sqrt" or "Floor" or "Ceiling" or "Truncate" or "Round" or "FusedMultiplyAdd" or "Lerp"
                    || m.Name is "Abs" or "CopySign" && IsFloat(m.ReturnType)
                    // pure functions of floats: the scalar call once per run gives every lane its bits
                    || IsFloat(m.ReturnType) && m.Parameters.All(q => IsFloat(q.Type)) && m.Name is "Sin" or "Cos" or "Tan" or "Asin" or "Acos"
                        or "Atan" or "Atan2" or "Sinh" or "Cosh" or "Tanh" or "Exp" or "Log" or "Log2" or "Log10" or "Pow" or "Cbrt"
                        or "Hypot" or "DegreesToRadians" or "RadiansToDegrees"):
                return $"{m.ContainingType.ToDisplayString(Symbols.Fqn)}.{m.Name}({string.Join(", ", call.Arguments.Select(a => Scalar(a.Value)))})";
            default:
                // a call or a property could do anything: not hoisted out of the rows
                throw new Unsupported($"'{Text(op)}' is not a value the loop can compute once per run (a call or a property could do anything)");
        }
    }

    /// <summary>The accessors of the fields another assembly hides that the uniform values read, by name: the job's statics.</summary>
    private readonly SortedDictionary<string, string> _accessors = new(System.StringComparer.Ordinal);

    /// <summary>
    /// A uniform read of a field another assembly hides (a placeholder of an inlined recorded body): through an
    /// <c>[UnsafeAccessor]</c> extern of the job, which the JIT turns into the field's load (no call). A static readonly
    /// field is read once per run as any other; a mutable static is not uniform for the same reason a visible one is not.
    /// </summary>
    private string Hidden(IInvocationOperation call, Recorded.Access access)
    {
        const string Unsafe = "global::System.Runtime.CompilerServices.";
        if (access.IsStatic) return Hidden(access, call.TargetMethod.ReturnType);
        var type = call.TargetMethod.ReturnType.ToDisplayString(Symbols.Fqn);
        if (call.Arguments.Length != 1 || call.TargetMethod.Parameters.Length != 1) throw Not(call);
        var (instance, owner) = (call.Arguments[0].Value, call.TargetMethod.Parameters[0].Type);
        string name = AccessorName(access) + "_of";
        _accessors[name] = $"[{Unsafe}UnsafeAccessor({Unsafe}UnsafeAccessorKind.Field, Name = \"{access.Name}\")]\n"
            + $"private static extern ref {type} {name}(ref {owner.ToDisplayString(Symbols.Fqn)} o);\n\n";
        return $"{name}(ref {Unsafe}Unsafe.AsRef(in {Scalar(instance)}))";
    }

    /// <summary>A static readonly field the job cannot name, through its accessor.</summary>
    private string Hidden(Recorded.Access access, ITypeSymbol type)
    {
        if (!access.IsReadOnly) throw new Unsupported($"static field {access.Name} of {access.Type} may change during the run");
        string name = AccessorName(access);
        _accessors[name] = StaticAccessor(name, access, type);
        return $"{name}(null)";
    }

    internal static string AccessorName(Recorded.Access access) =>
        $"__hidden_{access.Type.Replace('.', '_').Replace('+', '_')}_{access.Name.Replace('<', '_').Replace('>', '_')}";

    /// <summary>The extern a job declares to read a static field it cannot name (<c>name(null)</c>).</summary>
    internal static string StaticAccessor(string name, Recorded.Access access, ITypeSymbol type)
    {
        const string Unsafe = "global::System.Runtime.CompilerServices.";
        return $"[{Unsafe}UnsafeAccessor({Unsafe}UnsafeAccessorKind.StaticField, Name = \"{access.Name}\")]\n"
            + $"private static extern ref {type.ToDisplayString(Symbols.Fqn)} {name}([{Unsafe}UnsafeAccessorType(\"{access.Type}, {access.Assembly}\")] object o);\n\n";
    }

    /// <summary>The C# operator of <paramref name="kind"/> in a uniform value (string concatenation and the like are not).</summary>
    private static string BinaryText(BinaryOperatorKind kind) =>
        Operator(kind) is var text && !char.IsLetter(text[0]) ? text : throw new Unsupported($"operator {text} is not supported");

    private static string UnaryText(UnaryOperatorKind kind) => kind switch
    {
        UnaryOperatorKind.Plus => "+", UnaryOperatorKind.Minus => "-", UnaryOperatorKind.BitwiseNegation => "~", UnaryOperatorKind.Not => "!",
        _ => throw new Unsupported($"operator {kind} is not supported"),
    };

    private static string Literal(object? value, ITypeSymbol? type) => value switch
    {
        float f when float.IsNaN(f) => "float.NaN",
        float f when float.IsPositiveInfinity(f) => "float.PositiveInfinity",
        float f when float.IsNegativeInfinity(f) => "float.NegativeInfinity",
        float f => f.ToString("R", CultureInfo.InvariantCulture) + "f",
        double d when double.IsNaN(d) => "double.NaN",
        double d when double.IsPositiveInfinity(d) => "double.PositiveInfinity",
        double d when double.IsNegativeInfinity(d) => "double.NegativeInfinity",
        double d => d.ToString("R", CultureInfo.InvariantCulture) + "d",
        bool b => b ? "true" : "false",
        // A negative literal in parentheses (it may follow a unary or binary operator); the others bare.
        int i => i == int.MinValue ? "int.MinValue" : i < 0 ? $"({i.ToString(CultureInfo.InvariantCulture)})" : i.ToString(CultureInfo.InvariantCulture),
        uint u => u.ToString(CultureInfo.InvariantCulture) + "u",
        long l => l == long.MinValue ? "long.MinValue" : l < 0 ? $"({l.ToString(CultureInfo.InvariantCulture)}L)" : l.ToString(CultureInfo.InvariantCulture) + "L",
        ulong u => u.ToString(CultureInfo.InvariantCulture) + "UL",
        _ when type != null && Under(type) is { SpecialType: not SpecialType.None } lane => $"(({lane.ToDisplayString(Symbols.Fqn)})({System.Convert.ToString(value, CultureInfo.InvariantCulture)}))",
        _ => throw new Unsupported($"the constant {value} is not supported"),
    };

    // ---------------- reasons ----------------

    /// <summary>The reason <paramref name="op"/> keeps the method scalar, named the way the method writes it.</summary>
    private Unsupported Not(IOperation op)
    {
        if (op is IInvocationOperation { TargetMethod: var placeholder } && Recorded.AccessOf(placeholder) is { } hidden)
            return new Unsupported($"field {hidden.Name} of {hidden.Type}, which the generated code cannot name, is used in a way the vector loop cannot follow (not a lane of a component, nor a value of the run)");
        // !lookup.TryFind(key, out var id) || ...: the condition is refused whole, the probe in it is the reason.
        while (op is IConversionOperation { Conversion.IsIdentity: true, Operand: var same }) op = same;
        if (op is IUnaryOperation { OperatorKind: UnaryOperatorKind.Not } or IBinaryOperation { OperatorKind: BinaryOperatorKind.ConditionalAnd or BinaryOperatorKind.ConditionalOr }
            && op.Descendants().OfType<IInvocationOperation>().FirstOrDefault(c => Chases.IsKeyLookup(c.TargetMethod)) is { } probe)
            op = probe;
        // e.Read<T>(), e.Has<T>(): a use of the Entity, whatever the path that reached it (a condition, a field of the result).
        if (UsesEntity(op))
            return EntityUse(op);
        // A call of the user's own code the inliner left (Kernel.Inlining.cs), or one it cannot see into.
        if (op is IInvocationOperation { TargetMethod: var target } && !IsMath(target) && !KnownVector(target.ContainingType)
            || op is IPropertyReferenceOperation { Property.GetMethod: not null } && op.Syntax.GetAnnotations(CallReason).Any())
        {
            var (text, fixable) = ReasonForCall(op, op is IInvocationOperation invocation ? invocation.TargetMethod : ((IPropertyReferenceOperation)op).Property.GetMethod!);
            return new Unsupported(text, fixable);
        }

        return NotSupported(op);
    }

    private Unsupported NotSupported(IOperation op) => new(op switch
    {
        ISwitchExpressionOperation select => $"its switch expression ('{Text(select)}') gives a {select.Type?.ToDisplayString()}, not a lane type of {LaneSizes} bytes or a struct of them",
        IBranchOperation { BranchKind: BranchKind.Break } => $"it leaves a switch section before its end ('{Text(op)}'): a vector loop runs a section's statements to its end",
        IBranchOperation { Syntax: GotoStatementSyntax { CaseOrDefaultKeyword.RawKind: not 0 } } => $"it jumps from one switch section to another ('{Text(op)}'): a vector loop runs each section on its own lanes",
        IInvocationOperation { TargetMethod: var m } when IsMath(m) => IsFloat(m.ReturnType) && m.Name is "Asin" or "Acos" or "Atan" or "Atan2" or "Cbrt"
            || m.ReturnType.SpecialType == SpecialType.System_Double && m.Name is "Sinh" or "Cosh" or "Tanh"
            ? $"{m.ContainingType.Name}.{m.Name} has no vector form in .NET 10"
            : $"{m.ContainingType.Name}.{m.Name}{(m.Parameters.Length > 0 && !m.Parameters.All(p => IsLane(p.Type)) ? $" of {string.Join(", ", m.Parameters.Select(p => p.Type.ToDisplayString()))}" : "")} is not supported",
        IInvocationOperation { TargetMethod: var m } when KnownVector(m.ContainingType) && m.Name is "Dot" or "Length" or "LengthSquared" or "Distance"
            or "DistanceSquared" or "Normalize" or "Normalized" or "Cross" or "Sum"
            => $"{m.ContainingType.Name}.{m.Name} adds the fields of a vector together, in an order not proven to be the scalar code's",
        IInvocationOperation { TargetMethod: var m } => $"it calls {m.ContainingType.Name}.{m.Name}",
        IConversionOperation c => $"the conversion of '{Text(c.Operand)}' from {c.Operand.Type?.ToDisplayString()} to {c.Type?.ToDisplayString()} is not supported",
        IBinaryOperation { IsChecked: true } or IUnaryOperation { IsChecked: true } or ICompoundAssignmentOperation { IsChecked: true }
            => $"checked arithmetic ('{Text(op)}') is not supported",
        IBinaryOperation { OperatorMethod: not null } or IUnaryOperation { OperatorMethod: not null } or ICompoundAssignmentOperation { OperatorMethod: not null }
            => $"it calls a user-defined operator ('{Text(op)}')",
        _ => $"'{Text(op)}' is not supported",
    });

    /// <summary>The source of <paramref name="op"/> on one line, cut short.</summary>
    internal static string Text(IOperation op)
    {
        string text = string.Join(" ", op.Syntax.ToString().Split(['\r', '\n', '\t', ' '], System.StringSplitOptions.RemoveEmptyEntries));
        return text.Length <= 60 ? text : text.Substring(0, 57) + "...";
    }

    private static string Operator(BinaryOperatorKind kind) => kind switch
    {
        BinaryOperatorKind.Add => "+", BinaryOperatorKind.Subtract => "-", BinaryOperatorKind.Multiply => "*", BinaryOperatorKind.Divide => "/",
        BinaryOperatorKind.Remainder => "%", BinaryOperatorKind.And => "&", BinaryOperatorKind.Or => "|", BinaryOperatorKind.ExclusiveOr => "^",
        BinaryOperatorKind.ConditionalAnd => "&&", BinaryOperatorKind.ConditionalOr => "||",
        BinaryOperatorKind.LeftShift => "<<", BinaryOperatorKind.RightShift => ">>", BinaryOperatorKind.UnsignedRightShift => ">>>",
        BinaryOperatorKind.Equals => "==", BinaryOperatorKind.NotEquals => "!=", BinaryOperatorKind.LessThan => "<",
        BinaryOperatorKind.LessThanOrEqual => "<=", BinaryOperatorKind.GreaterThan => ">", BinaryOperatorKind.GreaterThanOrEqual => ">=",
        _ => kind.ToString(),
    };
}
