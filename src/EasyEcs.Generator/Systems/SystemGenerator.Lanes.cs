using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace EasyEcs.Generator;

// The lane kernel's form of a flat job (docs/plans/designs/lane-kernel.md, owner L33): the job's vector body written once
// as a walk over Core's lane types (ILane: Lane512 / Lane256 / Lane128), its uniforms and constants broadcast before its loop, the
// widths, the masked words and the stopping row Core's LaneKernel's; every other shape keeps the loops
// SystemGenerator.Loops.cs writes per width.
public sealed partial class SystemGenerator
{
    /// <summary>
    /// A flat job's step: its body over the lane types <c>LF</c> (float) and <c>LI</c> (int), unindented.
    /// </summary>
    /// <param name="Text">The step's statements: loads, the method's arithmetic, stores; a masked word's writes through <c>Keep&lt;M&gt;</c>.</param>
    /// <param name="Fields">Lanes per row: a flat loop's fields (each alike), else 1.</param>
    /// <param name="Masked">Masked words take the step too (its writes kept by the passing lanes); else they keep their loops.</param>
    /// <param name="Uniforms">The run's uniform scalars: read in Execute into the walk's struct, broadcast before its loop.</param>
    /// <param name="Constants">The step's constant vectors (<c>LF.Create(0.5f)</c>), named <c>__k0</c>, <c>__k1</c>, ... in
    /// <paramref name="Text"/>: broadcast before the walk's loop too.</param>
    /// <param name="Prologue">A reduction's identity and accumulators, declared before the walk's loop (once per width).</param>
    /// <param name="Fold">A reduction's fold after the walk's loop: its accumulators into the partial results.</param>
    /// <param name="Targets">The partial results the fold writes (<c>l1</c>, a run's <c>Reduce&lt;T&gt;</c>; <c>s1</c>, a
    /// singleton's running total): the walk's struct holds each by reference.</param>
    /// <param name="Chains">The accumulators the paired loop keeps two sets of (<c>Code.Chains</c>): a float sum's rows
    /// run on the emitted loops' widths (<see cref="SumsFloats"/>).</param>
    /// <param name="Paired">The walk runs two vectors per iteration into two sets of the chains' accumulators, as the
    /// emitted loops do where they pair (<c>PairedText</c>): exactly there, so a float sum adds in their order.</param>
    /// <param name="Optionals">The <c>Maybe&lt;T&gt;</c> parameters the step reads: their lanes and columns are fields of the walk's struct.</param>
    /// <param name="Vectors">For a step whose selects under masks combined are trees (<see cref="SelectTrees"/>, the
    /// 512-bit width's form), the same step with those masks combined as vectors: the form of the other widths.</param>
    /// <param name="Kept">A kept row's holders (<c>[MinBy]</c> / <c>[MaxBy]</c>): the fold writes the key into its partial
    /// result and the row into <c>wN</c>, a local of Execute the walk holds by reference, which Execute reads the
    /// holder's entity at once the vectors are done (the walk has no entities).</param>
    /// <param name="Passing">The search for the next vector that writes (<see cref="PassingText"/>), for a step whose every
    /// write is under one comparison: a long whole run tunes itself between it and the walk (Core's
    /// <c>LaneKernel.RunSkipping</c>); else null.</param>
    internal sealed record LaneStep(string Text, int Fields, bool Masked, IReadOnlyList<Uniform> Uniforms, IReadOnlyList<string> Constants,
        string Prologue = "", string Fold = "", IReadOnlyList<string>? Targets = null, IReadOnlyList<Chain>? Chains = null, bool Paired = false,
        IReadOnlyList<Optional>? Optionals = null, LaneStep? Vectors = null, bool Interleaves = false, int Size = 4, IReadOnlyList<KeptHolder>? Kept = null,
        string? Passing = null)
    {
        /// <summary>
        /// A float sum among the chains: its rows run on the widths of the emitted loops, 512 bits then
        /// <c>Vector&lt;T&gt;</c>'s (<c>LaneKernel.RunVectorT</c>). FloatMode.Fast allows the lanes' order, and the emitted
        /// loops' is the one kept: a 128-bit width after 256 would add rows the method adds one by one there. Min and Max
        /// give the same bits in any order and run on every width (512, 256, 128).
        /// </summary>
        public bool SumsFloats => Chains?.Any(c => c.Ordered) == true;
    }

    /// <summary>
    /// A kept row's holder (<see cref="LaneStep.Kept"/>): <paramref name="Name"/> (<c>w2</c>) the walk's reference to the
    /// row Execute's local <c>__w2</c> holds, -1 while no row beat the partial result; <paramref name="Write"/> the holder's
    /// write Execute runs at that row (<c>l2.Value.Holder = entities[__w2].Id;</c>).
    /// </summary>
    internal readonly record struct KeptHolder(string Name, string Write);

    /// <summary>A uniform scalar of the run: the step's name for its broadcast, its lane type (float or int), its C# in Execute.</summary>
    internal readonly record struct Uniform(string Name, string Type, string Value);

    /// <summary>
    /// A <c>Maybe&lt;T&gt;</c> parameter the step reads (shape 6): its index (<c>mN</c>, Execute's <c>MaybeColumn</c>), its
    /// component type and its lanes' type. The walk's struct holds the column (its presence bits per vector,
    /// <c>mN.Present(i)</c>), its lanes (<c>__rN</c>) and the mask of their rows (<c>__zN</c>: 0 for a table without it).
    /// </summary>
    internal readonly record struct Optional(int Index, string Component, string Lane);

    /// <summary>
    /// The lane kernel's step of <paramref name="simd"/>, or null when the job is not flat. Flat is the shape the kernel
    /// measured level on (KernelBenchmark's Integrate, two rounds, 0 B):
    /// <list type="bullet">
    /// <item>lanes of 4 bytes, float or int, of components of one field (or a flat loop over several, each alike), or of
    /// several fields used apart (shape 7: Interleaved's loads and stores as the lanes' <c>Load2</c>-<c>4</c> /
    /// <c>Store2</c>-<c>4</c>, on the widths Interleaved has a form for, <c>LaneKernel.RunInterleaved</c>; a field of
    /// another type than its column keeps the loops);</item>
    /// <item>straight-line lane arithmetic (<c>+ - * / &amp; | ^ ~</c>, unary <c>-</c>) of the row's loads and constants
    /// (the ones a <c>++</c> or <c>--</c> adds among them):
    /// selects under one comparison, Min / Max, square roots and a comparison's count (<see cref="Compared"/>), masks
    /// combined as trees of those selects at 512 bits and as vectors at the other widths (<see cref="SelectTrees"/>,
    /// <see cref="WithVectors"/>), a <c>Maybe&lt;T&gt;</c>'s presence, no other call;</item>
    /// <item>no structural change, record, bail, gather, draw, lookup prefetch, streamed column or wide
    /// component;</item>
    /// <item>a reduction of a whole run's rows into int (or widened long) or float accumulators: sums, Min / Max, a sum
    /// under one equality (<c>AddWhereEqual</c>); its accumulators declared before the walk's loop, folded after it into
    /// the partial results the walk holds by reference; a float one's chains paired where the emitted loops pair them, a
    /// float sum on their widths (<see cref="LaneStep.SumsFloats"/>); a kept row (<c>[MinBy]</c> / <c>[MaxBy]</c>) as its
    /// best key and row per lane, folded by key then lowest row into the partial result, its row into a local of Execute
    /// (<see cref="LaneStep.Kept"/>). A masked word's reduction keeps the loops;</item>
    /// <item>constants and uniform scalars of float or int (a singleton's dt, a parameter's value) as its only setup, each
    /// broadcast before the walk's loop.</item>
    /// </list>
    /// Masked words take the step when their text is the whole run's with each write kept by the passing lanes.
    /// </summary>
    internal static LaneStep? LaneStepOf(Kernel.Code? simd)
    {
        // a component of several fields (shape 7): its loads and stores Interleaved's at each width the kernel runs it on
        // (LaneKernel.RunInterleaved). Two forms keep the loops: a float sum (its order is the emitted loops' widths:
        // RunVectorT has no interleaved form, and no job sums floats of such a component), and selects under masks
        // combined (SelectTrees): the permutes of the loads and stores bind the loop to the port the trees' blends run on,
        // one blend a leaf where the emitted loop combines the masks on another port (korw) and selects once
        // (ParallelSystemsBenchmark's MoveBodies: 49 instructions against 55, llvm-mca 25.1 cycles a vector against 21.2)
        if (simd is { LoopsKept: true }) return null; // a fused group's walks past the runner's budget (WithSharedWalks)
        if (simd is { Whole512: true }) return null; // whole runs at 512 bits alone: the emitted loops' widths (Kernel.Code.Whole512)
        if (simd is not { Interleaves: true, Flat: null }) return Unused(LaneStepOfRows(simd)) is { } rows ? rows with { Passing = PassingText(simd!, rows) } : null;
        if (simd.Size is not (4 or 8)) return null; // 8-byte fields (shape 9): Tables64's index vectors as the walk's constants
        return Unused(LaneStepOfRows(simd)) is { SumsFloats: false, Vectors: null } step ? step with { Interleaves = true } : null;
    }

    /// <summary>
    /// The body of <c>ILaneSkips4.Passing</c> for a <paramref name="step"/> whose every write is under one comparison
    /// (<see cref="Kernel.Code.Skip"/>; lane-kernel.md, "Shape 34"): the comparison's operands loaded as the step loads them,
    /// and nothing else, vector by vector until a lane passes. The step itself tests nothing: Core's
    /// <c>LaneKernel.RunSkipping</c> runs it on the blocks this search finds. Null for a step of other lanes than 4 bytes, a
    /// reduction, and a condition other than one comparison of operands the step declares before its first write or reads as
    /// uniforms and constants.
    /// </summary>
    private static string? PassingText(Kernel.Code simd, LaneStep step)
    {
        if (simd.Skip is not { } skip || step.Size != 4 || step.Interleaves || step.Fold.Length > 0 || step.Kept != null) return null;
        var mask = Regex.Match(simd.Body, $@"(?m)^var {Regex.Escape(skip)} = (.+);$"); // a flat step names the same columns' lanes
        if (!mask.Success || Comparison(mask.Groups[1].Value) is not { } comparison) return null;
        var (op, type, x, y, negated, _) = comparison;
        if (op is "LessThan" or "LessThanOrEqual") (op, x, y) = (op == "LessThan" ? "GreaterThan" : "GreaterThanOrEqual", y, x);
        string member = op == "Equals" ? "Equal" : op, lane = LaneOf(type);
        // what the walk broadcasts before its loop, and the step's leading declarations (nothing written yet)
        var before = step.Uniforms.Select(u => (u.Name, Line: $"var {u.Name} = {LaneOf(u.Type)}.Create(this.{u.Name});"))
            .Concat(step.Constants.Select((c, k) => (Name: $"__k{k}", Line: $"var __k{k} = {c};"))).ToList();
        var lines = step.Text.Split('\n').TakeWhile(l => l.StartsWith("var ", System.StringComparison.Ordinal) || l.Contains("out var ")).ToList();
        // an operand of the setup's constants (var __u2 = V.Create<int>(0)), or written in place, is the step's constant of its value
        var setup = new Dictionary<string, string>();
        foreach (Match constant in Constant.Matches(simd.Setup + simd.Flat?.Setup)) setup[constant.Groups[1].Value] = constant.Groups[2].Value;
        string Operand(string operand)
        {
            string bare = Bare(operand.Trim());
            if (setup.TryGetValue(bare, out var value)) bare = value;
            if (!bare.StartsWith(V + ".Create<", System.StringComparison.Ordinal)) return bare;
            string created = LaneCreate.Replace(bare, m => $"{LaneOf(m.Groups[1].Value)}.Create(");
            return before.FirstOrDefault(b => b.Line.EndsWith($"= {created};", System.StringComparison.Ordinal)).Name ?? "";
        }
        string a = Operand(x), b = Operand(y);
        // the declarations the two operands need, back from them
        var needed = new HashSet<string> { a, b };
        var loads = new List<string>();
        for (int k = lines.Count - 1; k >= 0; k--)
        {
            var declared = DeclaredName.Matches(lines[k]).Cast<Match>().Select(m => m.Groups[1].Value).ToList();
            if (!declared.Any(needed.Contains)) continue;
            loads.Insert(0, lines[k]);
            foreach (var name in declared) needed.Remove(name);
            foreach (Match name in StepName.Matches(lines[k])) if (!declared.Contains(name.Value)) needed.Add(name.Value);
        }
        var hoisted = before.Where(h => needed.Contains(h.Name)).ToList();
        if (needed.Except(hoisted.Select(h => h.Name)).Any() || loads.Count == 0) return null;
        var text = new StringBuilder();
        foreach (var (_, line) in hoisted) text.Append(line).Append('\n');
        text.Append("for (; i < end; i += LF.Count)\n{\n");
        foreach (var line in loads) text.Append("    ").Append(line).Append('\n');
        text.Append(negated ? $"    if (!{lane}.All{member}({a}, {b})) break;\n" : $"    if ({lane}.Any{member}({a}, {b})) break;\n");
        return ColumnLocals(text.Append("}\nreturn i;\n").ToString());
    }

    /// <summary>A local a step's line declares (<c>var __c1_0 = ...</c>, <c>out var __c1_1</c>).</summary>
    private static readonly Regex DeclaredName = new(@"\bvar (\w+)\b");

    /// <summary>A local, uniform or constant a step's line names.</summary>
    private static readonly Regex StepName = new(@"\b__\w+\b");

    /// <summary>
    /// <paramref name="step"/> without the uniforms of a zero literal that no form of its walk names any more: a select's
    /// zero arm (<see cref="Compared"/>) is an and, an and-not or the constant's broadcast, so the uniform Kernel.Narrow
    /// hoisted for it (Calm's <c>__u1 = (byte)0</c>) would be a field read in Execute and broadcast for nothing; and of
    /// all bits set that no form names (Brighten's 255, its chain dropped by Kernel.Narrow's Body.Prune), which, kept a
    /// uniform (<see cref="NarrowUniformLiteral"/>), is not dropped with the step's unused constants.
    /// </summary>
    private static LaneStep? Unused(LaneStep? step)
    {
        if (step == null) return null;
        var kept = step.Uniforms.Where(u => !IsZeroLiteral(u.Value) && !IsAllBitsSet(u) || Code.Word(step.Text, u.Name) >= 0
            || step.Vectors != null && Code.Word(step.Vectors.Text, u.Name) >= 0).ToList();
        return kept.Count == step.Uniforms.Count ? step
            : step with { Uniforms = kept, Vectors = step.Vectors == null ? null : step.Vectors with { Uniforms = kept } };
    }

    private static LaneStep? LaneStepOfRows(Kernel.Code? simd)
    {
        if (simd is not { Size: 1 or 2 or 4 or 8, Bails: false, VectorTail: false, Gathers: false, Draws: false,
                Wide: null, Statics.Length: 0, Pairs: false, IndexTop: 0, Cold: null, Streams: false }
            || simd.StructuralChanges.Length > 0 || simd.Prefetched.Length > 0) return null;
        var uniforms = new List<Uniform>();
        var constants = new List<string>();
        var optionals = new List<Optional>();
        bool reduces = simd.Fold.Length > 0; // (its Restore runs only at a bail, which a lane job has not)
        int size = simd.Size;
        // lanes of 1, 2 or 8 bytes (shape 8): the row loop of components of one field, no reduction
        if (size != 4 && (reduces || simd.Flat != null)) return null;
        if (simd.Flat is { Selected512: true }) return null; // AVX-512's masked stores: the emitted Vector512 loop alone
        if (simd.Flat is { Partial: true }) return null; // its lanes of some fields differ by the vector's place: the emitted loop
        if (simd.Flat is { } flat)
            return !reduces && StepText(flat.Setup, flat.Body + flat.Stores, simd.Columns, uniforms, constants, null, optionals, true, 4, out bool trees) is { } text
                && optionals.Count == 0 && WithVectors(new(text, flat.Fields, false, uniforms, constants), trees, flat.Setup, flat.Body + flat.Stores, simd) is { } flatStep ? Fits(flatStep) : null;
        if (simd.FlatOnly) return null;
        var accumulators = reduces ? new Dictionary<string, string>() : null;
        if (StepText(simd.Setup, simd.Body + simd.Stores, simd.Columns, uniforms, constants, accumulators, optionals, true, size, out bool combined) is not { } whole
            || combined && accumulators != null) return null; // (a reduction's masks combined keep the loops: its vector form is unwritten)
        // a masked word's reduction keeps its loops: its accumulators keep the lanes that do not pass, another text
        if (accumulators != null)
        {
            if (Reduction(simd.Setup, simd.Fold, accumulators) is not var (prologue, fold, targets, kept)) return null;
            // the chains pair where the emitted loops pair them (their setup, then the paired loop: PairedText)
            bool paired = simd.Chains.Length > 0 && PairedText(string.Concat(simd.Setup.Split('\n').Where(l => l.Length > 0).Select(l => l + "\n")),
                simd, $"{Kernel.V}<{simd.Lane}>", simd.Columns.Length) != null;
            var chains = simd.Chains.Length > 0 ? simd.Chains.ToList() : null;
            var reduction = new LaneStep(whole, 1, false, uniforms, constants, prologue, fold, targets, chains, paired, optionals,
                Kept: kept.Count > 0 ? kept : null);
            // a kept row's key and row are one chain of a comparison and its blend (6 cycles a vector by
            // llvm-mca at 512 bits, twice the loop's ports): two sets of them over the run's two halves halve it
            // (PairedLoop, TwoSets); a walk the second set takes past InlinedLocals keeps one
            var keys = KeptAccumulator.Matches(prologue).Cast<Match>().Select(m => new Chain(m.Groups[1].Value, null)).ToList();
            return kept.Count > 0 && TwoSets(fold, keys) != null && Fits(reduction with { Chains = keys, Paired = true }) is { } twoSets
                ? twoSets : Fits(reduction);
        }
        var maskedConstants = new List<string>();
        var wholeStep = WithVectors(new(whole, 1, false, uniforms, constants, Optionals: optionals, Size: size), combined, simd.Setup, simd.Body + simd.Stores, simd);
        // a mask negated over lanes of another size than 4 that AndNots left (a not that no and takes) keeps the loops
        // (shape 8): through the lane structs' temporaries the JIT forms no and-not, so `m & ~n` was a compare of all
        // ones, a xor and an and under SSE where the emitted loop has one pandn (Wake 1.1-1.2x, Rage's vectors 1.2x under
        // DOTNET_EnableAVX2=0); each `m & ~n` is the lane member AndNot since shape 11
        if (size != 4 && wholeStep is { } negated && (negated.Text.IndexOf('~') >= 0 || negated.Vectors?.Text.IndexOf('~') >= 0)) return null;
        if (!simd.MaskedScalar && StepText(simd.Setup, simd.MaskedBody + simd.MaskedStores, simd.Columns, [], maskedConstants, null, [], true, size, out bool maskedTrees) is { } masked
            && Unkept(masked, size != 4) == whole && maskedTrees == combined
            && WithVectors(new(masked, 1, true, uniforms, maskedConstants, Optionals: optionals, Size: size), maskedTrees, simd.Setup, simd.MaskedBody + simd.MaskedStores, simd) is { } maskedStep
            && (maskedStep.Vectors == null || wholeStep?.Vectors != null && Unkept(maskedStep.Vectors.Text, size != 4) == wholeStep.Vectors.Text)
            && KeptSelects(maskedStep) is var keptSelects
            // the whole run walks the masked step too (Keep<EveryRow> a value): its Keep operations must not cost the
            // runner the whole run's inlined walk (Cool: 16 lane operations, 17 with its Keep, a call per run, 1.06x at
            // 1,000 rows), so then the masked words keep their loops
            && (wholeStep == null || LaneOperations(keptSelects) <= InlinedWalkOperations || LaneOperations(wholeStep) > InlinedWalkOperations)
            && Fits(keptSelects) is { } fitting) return fitting;
        return wholeStep == null ? null : Fits(wholeStep);
    }

    /// <summary>
    /// <paramref name="step"/> with each kept select of its vectors' form over narrow lanes,
    /// <c>Keep&lt;M&gt;(pass, word, i, Select(m, a, old), old)</c>, as the select under the mask kept by the passing lanes,
    /// <c>Select(LaneKernel.Passing&lt;L, T, M&gt;(pass, m), a, old)</c>: one and where the kept select blended twice, as the
    /// emitted loops fold the word's lanes into the mask (Rage's masked words without mask registers, three instructions a
    /// write more than the emitted loop, 1.05-1.11x under AVX2; lane-kernel.md, "Shape 26"). A whole run's Passing is the
    /// mask, so its select is unchanged. At 512 bits a kept select is a mask register's merge and the trees are left as they
    /// are.
    /// </summary>
    private static LaneStep KeptSelects(LaneStep step)
    {
        if (step.Vectors is not { } vectors || step.Size is not (1 or 2)) return step;
        string text = vectors.Text;
        const string keep = ".Keep<M>(";
        var sb = new StringBuilder();
        int from = 0;
        for (int at = text.IndexOf(keep, System.StringComparison.Ordinal); at >= 0; at = text.IndexOf(keep, at + keep.Length, System.StringComparison.Ordinal))
        {
            int start = at;
            while (start > 0 && char.IsLetter(text[start - 1])) start--;
            if (start < from) continue; // inside a kept select already rewritten
            string lane = text.Substring(start, at - start);
            int open = at + keep.Length - 1, close = open;
            for (int depth = 0; close < text.Length; close++)
                if (text[close] == '(') depth++;
                else if (text[close] == ')' && --depth == 0) break;
            string select = lane + ".Select(";
            if (close == text.Length || Arguments(text, open) is not [var pass, var word, var row, var value, var old]
                || !value.StartsWith(select, System.StringComparison.Ordinal) || Arguments(value, select.Length - 1) is not [var mask, var a, var b]
                || b != old || value.Length != select.Length + mask.Length + a.Length + b.Length + 5) continue;
            string type = lane switch { "LB" => "byte", "LSB" => "sbyte", "LUS" => "ushort", "LS" => "short", _ => "" };
            if (type.Length == 0) continue;
            sb.Append(text, from, start - from).Append($"{lane}.Select(global::EasyEcs.LaneKernel.Passing<{lane}, {type}, M>({pass}, {mask}), {a}, {old})");
            from = close + 1;
        }
        if (from == 0) return step;
        sb.Append(text, from, text.Length - from);
        return step with { Vectors = vectors with { Text = sb.ToString() } };
    }

    /// <summary>
    /// <paramref name="step"/>, whose selects under masks combined are trees when <paramref name="trees"/>, with the form
    /// of the widths other than 512 bits: the kernel's text again with each such mask combined as a vector (mask locals
    /// kept, the comparisons computed once, as the emitted loops do: a tree pays a blend per comparison, one instruction
    /// under a mask register and up to three without, where a mask combined as a vector costs one instruction per
    /// operator: Grade under DOTNET_EnableAVX2=0, 1.3x the emitted loop as trees); null when that form cannot be written.
    /// </summary>
    private static LaneStep? WithVectors(LaneStep step, bool trees, string setup, string text, Kernel.Code simd, bool inLanes = true)
    {
        if (!trees) return step;
        var constants = new List<string>();
        return StepText(setup, text, simd.Columns, [], constants, null, [], false, step.Size, out _, inLanes) is { } vectors
            ? step with { Vectors = step with { Text = vectors, Constants = constants } }
            : null;
    }

    /// <summary><paramref name="step"/> when its walk stays within the IL locals the JIT inlines (into each width's Walk), else null.</summary>
    private static LaneStep? Fits(LaneStep step) =>
        Locals(WalkText(step)) <= InlinedLocals && (step.Vectors == null || Locals(WalkText(step.Vectors)) <= InlinedLocals) ? step : null;

    /// <summary>
    /// A reduction's walk around its loop: the setup's identity and accumulator lines as the prologue (each accumulator a
    /// broadcast of its lanes), the fold over the lane types, and the partial results it writes; null when the fold
    /// names anything but its accumulators, their lanes and the run's partial results (<c>l1</c>) or singletons
    /// (<c>s1</c>): a variable's sum is a local of the method. A kept row's fold (Kernel's: the best lane by key, a tie to
    /// the lower row, the partial result replaced by a strictly better key) reads the run's entities at the row it keeps:
    /// over the lanes it keeps that row in <c>wN</c> (<see cref="KeptHolder"/>), whose holder Execute writes once the
    /// vectors are done, before the method's rows (which compare against the key alone and replace both).
    /// </summary>
    private static (string Prologue, string Fold, IReadOnlyList<string> Targets, IReadOnlyList<KeptHolder> Kept)? Reduction(string setup, string fold,
        Dictionary<string, string> accumulators)
    {
        var kept = new List<KeptHolder>();
        fold = HolderWrite.Replace(fold, m =>
        {
            string name = "w" + m.Groups[1].Value;
            kept.Add(new(name, m.Value.Replace("__best", "__" + name)));
            return $"{name} = __best;";
        });
        var prologue = new StringBuilder();
        foreach (var line in setup.Split('\n'))
        {
            if (Identity.IsMatch(line)) prologue.Append(line).Append('\n');
            else if (AccumulatorLine.Match(line) is { Success: true } acc)
                prologue.Append($"var {acc.Groups[1].Value} = {LaneOf(acc.Groups[2].Value)}.Create({acc.Groups[3].Value});\n");
        }
        // each accumulator's lanes: their horizontal sum, their lowest or highest (a Min / Max, by a tree of halves)
        fold = LaneSum.Replace(fold, m => accumulators.TryGetValue(m.Groups[2].Value, out var lane) ? $"{lane}.Sum({m.Groups[1].Value})" : m.Value);
        // a product or a bitwise operation by its ILaneFold (the halves of widened lanes combined first), a bool's mask tested
        fold = LaneAcross.Replace(fold, m => accumulators.TryGetValue(m.Groups[4].Value, out var lane)
            ? $"{lane}.{m.Groups[1].Value}Across{(m.Groups[2].Success ? $"<{m.Groups[2].Value}>" : "")}({m.Groups[3].Value})" : m.Value);
        // a kept row's best lane: the member of its key's lanes, the rows' int lanes as those lanes' bits
        fold = KeptFold.Replace(fold, m => accumulators.TryGetValue(m.Groups[1].Value, out var lane)
            ? $"{lane}.KeptRow({m.Groups[1].Value}, {(lane == "LI" ? m.Groups[2].Value : $"LI.As<{lane}, {TypeOfLane(lane)}>({m.Groups[2].Value})")}, "
            : m.Value);
        if (fold.IndexOf('\u0001') >= 0 || fold.Contains("LaneKernel.") || FoldTokens.Replace(fold, " ").Trim().Length > 0
            || ReductionTokens.Replace(prologue.ToString(), " ").Trim().Length > 0) return null;
        return (prologue.ToString(), fold, Target.Matches(fold).Cast<Match>().Select(m => m.Value).Distinct().ToList(), kept);
    }

    /// <summary>The lane type of a reduction's accumulator, a broadcast or a ++'s ones: LF, LI, LL (int lanes widened); else none.</summary>
    private static string LaneOf(string type) => type switch
    {
        "float" => "LF", "int" => "LI", "long" => "LL", "double" => "LD", "byte" => "LB", "sbyte" => "LSB", "ushort" => "LUS", "short" => "LS", _ => "",
    };

    /// <summary>The element type of a lane type's name (<see cref="LaneOf"/>'s inverse).</summary>
    private static string TypeOfLane(string lane) => lane switch
    {
        "LF" => "float", "LI" => "int", "LL" => "long", "LD" => "double", "LB" => "byte", "LSB" => "sbyte", "LUS" => "ushort", _ => "short",
    };

    /// <summary>A lane type's name in a step (<see cref="LaneOf"/>), as a pattern.</summary>
    private const string LaneName = @"L(?:SB|US|[FILDBS])";

    /// <summary>The element types of lanes, as a pattern.</summary>
    private const string LaneTypes = "float|int|long|double|byte|sbyte|ushort|short";

    /// <summary>The lanes of a walk's masks and passing rows by its lanes' size: int, sbyte, short, long.</summary>
    private static string MaskType(int size) => size switch { 1 => "sbyte", 2 => "short", 8 => "long", _ => "int" };

    /// <summary>The lanes a walk steps by (their <c>Count</c> rows a vector): float, byte, ushort, double.</summary>
    private static string Driving(int size) => size switch { 1 => "LB", 2 => "LUS", 8 => "LD", _ => "LF" };

    /// <summary>Whether lanes of <paramref name="type"/> compare exactly (an integer: <c>x &gt;= y</c> is <c>!(y &gt; x)</c>).</summary>
    private static bool Integral(string type) => type is not ("float" or "double");

    /// <summary>
    /// The passing lanes of a masked word as lanes of <paramref name="values"/> in a walk whose masks are of
    /// <paramref name="mask"/> (<c>__pass</c>, or its cast: <c>As&lt;int, float&gt;(__pass)</c>).
    /// </summary>
    private static string PassOf(string values, string mask) => values == mask ? "__pass" : $"{V}.As<{mask}, {values}>(__pass)";

    /// <summary>A reduction's identity in its setup (<c>var __id1 = global::Tally.Identity;</c>).</summary>
    private static readonly Regex Identity = new(@"^var __id\d+ = [^\u0001;]+;$");

    /// <summary>A reduction's accumulator in its setup: its name, its lanes (int, float, or long: int lanes widened), its first value.</summary>
    private static readonly Regex AccumulatorLine = new(@"^var (__a\d+_\d+(?:_\d+)?) = " + Regex.Escape(Kernel.V) + @"\.Create<(int|long|float)>\(([^\u0001]+)\);$");

    private static readonly Regex LaneSum = new(Regex.Escape(Kernel.V) + @"\.Sum\(((__a\d+_\d+(?:_\d+)?)(?: \+ __a\d+_\d+_\d+)?)\)"); // of both halves' sum, for integers
    /// <summary>
    /// A reduction's fold of its lanes (<see cref="ReduceOp.Fold"/>: <c>LaneKernel.MinAcross(__a1_0)</c>,
    /// <c>LaneKernel.Across&lt;int, OrFold&gt;(__a1_0)</c>): which, and the accumulator (two, combined: a pair's halves).
    /// </summary>
    private static readonly Regex LaneAcross = new(@"\bglobal::EasyEcs\.LaneKernel\.(Min|Max|Any|All|)Across(?:<\w+, ([\w.:]+)>)?\(((__a\d+_\d+(?:_\d+)?)(?: [*&|^] __a\d+_\d+_\d+)?)\)");
    /// <summary>A kept row's fold (Kernel's: <c>LaneKernel.KeptRow(__a2_0, __a2_1, true, out float __key)</c>): its key's and rows' accumulators.</summary>
    private static readonly Regex KeptFold = new(@"\bglobal::EasyEcs\.LaneKernel\.KeptRow\((__a\d+_\d+), (__a\d+_\d+), ");


    /// <summary>The partial results a fold writes: a run's <c>Reduce&lt;T&gt;</c> local, a singleton's running total.</summary>
    private static readonly Regex Target = new(@"(?<![\w.])[ls]\d+\b");

    /// <summary>
    /// What a reduction's identity and accumulators may name: types, the identity and its fields, literals; nothing of
    /// the run (the walk's scope is its struct): no column, row or field of the job.
    /// </summary>
    private static readonly Regex ReductionTokens = new(
        @"\bglobal::[\w.:]+(?:<[\w.:<>, ]+>)?|\bL[FIL]\.Create\b|\b__(?:id|a)\d+(?:_\d+)*\b|\.\w+|\b(?:var|int|long|uint|ulong|float|double|unchecked)\b|(?<![\w.])\d+[lLuU]*|[\s()=;,\-?:]");

    /// <summary>What a fold may name: types, the lane folds and their loop, the accumulators, the partial results and their fields.</summary>
    private static readonly Regex FoldTokens = new(
        @"\bglobal::[\w.:]+(?:<[\w.:<>, ]+>)?|\bL[FIL]\.(?:Sum|\w*Across|KeptRow)\b|\bLI\.As<LF, float>|\b__(?:a\d+(?:_\d+)*|best|key)\b|(?<![\w.])[lsw]\d+\b|\.\w+|\b(?:if|var|int|long|uint|ulong|float|double|unchecked|default|out|true|false)\b|(?<![\w.])\d+[lLuU]*|[\s(){}=!;,\-+*^<>?:&|]");

    /// <summary>A kept row's holder written at the row it keeps (Kernel's fold: <c>l2.Value.Holder = entities[__best].Id;</c>).</summary>
    /// <summary>A comparison of narrow lanes in a step's text, fused or not: its lane type and kind (shape 26).</summary>
    private static readonly Regex NarrowComparison = new(@"\b(LB|LSB|LUS|LS)\.(?:Select|AddWhere|SubtractWhere|IncrementWhere|DecrementWhere)?(GreaterThan|Equal)\(");

    /// <summary>
    /// Whether a narrow step's trees compare unsigned lanes in order more often than otherwise (each comparison once, by its
    /// operands): with AVX512VL an unsigned ordered comparison has no VEX form and is a mask register at every width, a
    /// vector only through <c>vpmovm2b</c>, where a signed or equality comparison is VEX's into a vector, which a tree
    /// blends by <c>vpblendvb</c>. Calm, Echo and Wake (more unsigned) gain the trees at 256 bits; Steady (signed and an
    /// equality, 1.09-1.14x) and Rage (one of each, 1.05-1.08x) lose them (lane-kernel.md, "Shape 26").
    /// </summary>
    private static bool MostlyUnsigned(string trees)
    {
        var seen = new HashSet<string>();
        int unsigned = 0, other = 0;
        foreach (Match m in NarrowComparison.Matches(trees))
            if (Arguments(trees, m.Index + m.Length - 1) is [var x, var y, ..] && seen.Add($"{m.Groups[1].Value}.{m.Groups[2].Value}({x}, {y})"))
            {
                if (m.Groups[2].Value == "GreaterThan" && m.Groups[1].Value is "LB" or "LUS") unsigned++;
                else other++;
            }
        return unsigned > other;
    }
    private static readonly Regex HolderWrite = new(@"(?<![\w.])l(\d+)\.Value\.\w+ = entities\[__best\](?:\.Id)?;");

    /// <summary>
    /// <paramref name="text"/>, a loop's statements over <c>Kernel.V</c>, as a step's over the lane types, its setup's
    /// uniform scalars added to <paramref name="uniforms"/> and its constant vectors to <paramref name="constants"/> (each
    /// named <c>__k</c> and its index in the text); null when it reads anything else. With <paramref name="accumulators"/>
    /// a reduction's accumulators are its setup's too (each by its lane type, filled in): the step writes them as sums,
    /// Min / Max and a sum under one equality.
    /// </summary>
    private static string? StepText(string setup, string text, EquatableArray<string> columns, List<Uniform> uniforms, List<string> constants,
        Dictionary<string, string>? accumulators, List<Optional> optionals, bool trees, int size, out bool combined, bool inLanes = true)
    {
        combined = false;
        string maskType = MaskType(size);
        var aliases = new Dictionary<string, string>();
        var rowMasks = new HashSet<int>();
        foreach (var line in setup.Split('\n'))
        {
            if (line.Length == 0) continue;
            // a Maybe<T>'s lanes and the mask of their rows: fields of the walk's struct, read in Execute (EmitLanes)
            if (OptionalLine.Match(line) is { Success: true } optional)
            {
                optionals.Add(new(int.Parse(optional.Groups[2].Value), optional.Groups[3].Value, optional.Groups[1].Value));
                continue;
            }
            if (RowMaskLine.Match(line) is { Success: true } rowMask)
            {
                rowMasks.Add(int.Parse(rowMask.Groups[1].Value));
                continue;
            }
            // a reduction's identity and accumulators: the walk's prologue (Reduction)
            if (accumulators != null && Identity.IsMatch(line)) continue;
            if (accumulators != null && AccumulatorLine.Match(line) is { Success: true } accumulator)
            {
                accumulators[accumulator.Groups[1].Value] = LaneOf(accumulator.Groups[2].Value);
                continue;
            }
            var constant = Constant.Match(line + "\n");
            if (constant.Success && constant.Length == line.Length + 1)
            {
                text = Regex.Replace(text, $@"\b{constant.Groups[1].Value}\b", constant.Groups[2].Value.Replace("$", "$$"));
                continue;
            }
            // a local a uniform reads through (a singleton's value by reference, a parameter's by value): written into
            // the uniforms that name it, so each reads the job's field in Execute as the emitted loop's broadcast does
            var alias = AliasLine.Match(line);
            if (alias.Success)
            {
                aliases[alias.Groups[1].Success ? alias.Groups[1].Value : alias.Groups[2].Value] = alias.Groups[3].Value;
                continue;
            }
            // a uniform of the run: a scalar of Execute's scope that names no other line of the setup
            var uniform = UniformLine.Match(line);
            if (!uniform.Success) return null;
            string value = uniform.Groups[3].Value;
            foreach (var pair in aliases) value = Regex.Replace(value, $@"\b{pair.Key}\b", pair.Value.Replace("$", "$$"));
            if (value.Contains(Kernel.V) || UniformNames.IsMatch(value)) return null;
            uniforms.Add(new(uniform.Groups[1].Value, uniform.Groups[2].Value, value));
        }
        // the step reads the run's values only through its uniforms' broadcasts: a setup local named in it has no walk's value
        foreach (var name in aliases.Keys) if (Code.Word(text, name) >= 0) return null;
        if (optionals.Any(o => !rowMasks.Contains(o.Index)) || rowMasks.Any(k => optionals.All(o => o.Index != k))) return null;
        // a Maybe<T>'s presence: each mask line gone, its one use the fused member over the vector's presence bits (Compared)
        var presence = new Dictionary<string, string>();
        foreach (Match has in PresenceLine.Matches(text)) presence[has.Groups[1].Value] = has.Groups[2].Value;
        if (presence.Count > 0) text = PresenceLine.Replace(text, "");
        // every lane of the walk's size: float or int (LF, LI), and long for a reduction's widened accumulators or a
        // column of 8-byte lanes beside 4-byte ones (LL: int lanes widened, Kernel.Pairs); byte and sbyte (LB, LSB),
        // ushort and short (LUS, LS), double and long (LD, LL) for lanes of 1, 2 and 8 bytes (shape 8)
        bool lanes = true;
        bool longs = accumulators != null || columns.Any(c => c == "long");
        string Lane(string type)
        {
            if (size switch
                {
                    1 => type is "byte" or "sbyte",
                    2 => type is "ushort" or "short",
                    8 => type is "double" or "long",
                    _ => type is "float" or "int" || type == "long" && longs,
                }) return LaneOf(type);
            lanes = false;
            return "";
        }
        if (accumulators is { Count: > 0 }) text = Accumulated(text, accumulators);
        // a component of several fields: Interleaved's deinterleaving load and interleaving store as the lane members of
        // its column's lanes (Load2-4, Store2-4: the same shuffles at each width); a field of another type than its column
        // is loaded as the column's lanes (__s) and reinterpreted by As, as the emitted loops do (shape 10)
        string Column(string k) => int.Parse(k) is var c && c >= 1 && c <= columns.Length ? Lane(columns[c - 1]) : Lane("");
        // its permutes' index vectors are constants of the walk (LaneShuffle, below as __kN): read inside the members, the
        // walk's loop loaded each from memory every vector where the emitted loop holds them in registers
        text = InterleavedLoad.Replace(text, m => $"{Column(m.Groups[2].Value)}.Load{m.Groups[1].Value}(ref e{m.Groups[2].Value}, i, " +
            $"{Shuffles(Column(m.Groups[2].Value), "Load", m.Groups[1].Value)}, {InterleavedOut.Replace(m.Groups[3].Value, "out var ")})");
        text = InterleavedStore.Replace(text, m => $"{m.Groups[1].Value}{Column(m.Groups[4].Value)}.Store{m.Groups[2].Value}({m.Groups[3].Value}, " +
            $"{Shuffles(Column(m.Groups[4].Value), "Store", m.Groups[2].Value)}, ref e{m.Groups[4].Value}, i);");
        // a column of 8-byte lanes beside int lanes: its two vectors a vector of rows, the second Count lanes on (Accrue)
        if (size == 4 && longs)
        {
            text = Widen.Replace(text, m => $"LI.Widen{m.Groups[1].Value}<LL>(");
            text = LaneLoadAfter.Replace(text, m => $"{Column(m.Groups[1].Value)}.Load(ref e{m.Groups[1].Value}, i + {Lane(m.Groups[2].Value)}.Count)");
            text = LaneStoreAfter.Replace(text, m => $"{m.Groups[1].Value}{Column(m.Groups[3].Value)}.Store({m.Groups[2].Value}, ref e{m.Groups[3].Value}, i + {Lane(m.Groups[4].Value)}.Count);");
        }
        // a bool column the step writes from masks combined: its bytes at 512 bits, the masks a tree of selects (shape 21)
        if (trees && size == 1) text = BoolBytes(text);
        text = Compared(text, columns, uniforms, optionals, presence, trees, maskType, out combined);
        if (Regex.IsMatch(text, @"\b__has\d+\b")) return null; // a presence mask the fused members did not take (used twice, combined)
        text = OptionalLoad.Replace(text, m => $"{Lane(optionals.FirstOrDefault(o => o.Index == int.Parse(m.Groups[1].Value)).Lane ?? "")}.Load(ref __r{m.Groups[1].Value}, i & __z{m.Groups[1].Value})");
        // a masked word's write: kept by the passing lanes, the walk's pass (its masks' lanes) or its cast (passF, passB, ...),
        // and the word's rows from i, from which 512 bits build the lane mask in the call (a mask register: ILane.Keep, shape 20)
        text = PassSelect.Replace(text, m => m.Groups[1].Success
            ? $"{LaneOf(m.Groups[2].Value)}.Keep<M>(pass{LaneOf(m.Groups[2].Value).Substring(1)}, word, i, " : $"{LaneOf(maskType)}.Keep<M>(pass, word, i, ");
        text = LaneLoad.Replace(text, m => $"{Column(m.Groups[1].Value)}.Load(ref e{m.Groups[1].Value}, i)");
        // a row's value spread over its n lanes beside whole values (shape 12): LoadRows, its index vector a constant of the walk
        text = RowsLoad.Replace(text, m => $"{Column(m.Groups[1].Value)}.LoadRows(ref e{m.Groups[1].Value}, i, {m.Groups[2].Value}, {Column(m.Groups[1].Value)}.Spread({m.Groups[2].Value}))");
        text = LaneStore.Replace(text, m => $"{m.Groups[1].Value}{Column(m.Groups[3].Value)}.Store({m.Groups[2].Value}, ref e{m.Groups[3].Value}, i);");
        text = LaneCreate.Replace(text, m => $"{Lane(m.Groups[1].Value)}.Create(");
        // ++ and -- add a vector of ones, a bool's bytes select one (BoolBytes): a constant of the step like a literal's
        // broadcast (below), a narrow one spelled `(byte)1` as a literal's is, so one value is one constant (Echo's
        // `LB.Create(1)` beside `LB.Create((byte)1)` were two registers of 01h: lane-kernel.md "Shape 27")
        text = LaneOne.Replace(text, m => $"{Lane(m.Groups[1].Value)}.Create({m.Groups[1].Value switch { "float" => "1f", "long" => "1L", "byte" or "sbyte" or "ushort" or "short" => $"({m.Groups[1].Value})1", _ => "1" }})");
        // a kept row's index (KeptRowWrite: the row of each lane, `Create<int>(row) + Indices`): the walk's i is the run's row,
        // and the lanes' indices a constant of the walk like a literal's broadcast (below)
        text = LaneIndices.Replace(text, m => $"{Lane(m.Groups[1].Value)}.Indices").Replace(Kernel.Row, "(int)i");
        // narrow lanes' zeros (a bool field's test against false: GreaterThan(x, Zero)) as a constant like a literal's
        if (size != 4) text = LaneZero.Replace(text, m => $"{Lane(m.Groups[1].Value)}.Create(({m.Groups[1].Value})0)");
        // a narrow literal hoisted as a uniform is a constant of the walk like the emitted loop's broadcast in place, however
        // it is spelled: Kernel.Narrow's `unchecked((byte)(0))` (`nerve.Value != 0`) or a constant's cast `(byte)0` (an
        // enum's member, a switch arm's value: Rage's Moods, SwitchRules' Tint; shape 16), negative ones too (Kernel.Narrow's
        // `unchecked((byte)(-3))` of `t.Value < -3`, a constant's `(sbyte)-3`; shape 19). Read from the job's field, the
        // JIT could not fold a compare against zero (Wake: an equality, a not and an and where the emitted loop has one
        // ternary logic, 1.1x), and each such uniform costs a field read in Execute and a broadcast before the loop; written
        // as the narrow zero above is, `(byte)0`, so one value is one constant
        if (size != 4)
            for (int u = uniforms.Count - 1; u >= 0; u--)
                if (NarrowUniformLiteral(uniforms[u]) is { } literal)
                {
                    string name = uniforms[u].Name, broadcast = $"{Lane(uniforms[u].Type)}.Create({literal})";
                    text = Regex.Replace(text, $@"\b{name}\b", broadcast.Replace("$", "$$"));
                    uniforms.RemoveAt(u);
                }
        if (!lanes || text.IndexOf('\u0001') >= 0 || Code.Word(text, "__pass") >= 0) return null;
        text = AndNots(text, columns);
        if (inLanes) text = MasksInTheirLanes(text);
        if (!Regex.IsMatch(StepTokens.Replace(text, " "), @"^[\s+\-*/&|^~()=,;]*$")) return null;
        // each constant a local of the walk, broadcast before its loop: written in place, the JIT keeps it in a register
        // only when its CSE takes it, and where it does not (Haul's walk under SSE) each vector reloads it from memory, a
        // fourth load a vector where the emitted loop's three bound it (lane-kernel.md, package F, "Constants")
        text = LaneConstant.Replace(text, m =>
        {
            int k = constants.IndexOf(m.Value);
            if (k < 0) constants.Add(m.Value);
            return $"__k{(k < 0 ? constants.Count - 1 : k)}";
        });
        // the step inlines into each width's walk: within the IL locals the JIT inlines
        return Locals(text) <= InlinedLocals ? text : null;
    }

    /// <summary>
    /// A bool column the step writes once from masks combined (<c>alert = fear &gt; nerve || alert &amp;&amp; nerve != 0</c>)
    /// held as its bytes in the 512-bit form, the masks the select of 1 or 0 under them (<c>Select(m, One, 0)</c>, which
    /// <see cref="SelectTrees"/> writes as a tree of fused selects): the kernel holds a bool as a mask (its load a
    /// comparison, its store the mask's negation), and a mask in a lane struct is a vector, so each comparison of the
    /// combination left its mask register (<c>vpmovm2b</c>) to be combined by <c>vpandnd</c> / <c>vpord</c>, the old value
    /// kept a vector and the store negated it. As bytes the column's read in the masks is a comparison of its load like
    /// any other leaf, the write kept against the loaded bytes, the store the bytes (Wake's 512-bit walk 29 instructions
    /// to 22, lane-kernel.md "Shape 21"). Only a column read before its one write in that write's masks alone and after its
    /// store nowhere; a read after the write is the written bytes' comparison (shape 26: Echo); the other widths keep the
    /// masks as vectors (<see cref="WithVectors"/>), where a tree costs a blend a leaf.
    /// </summary>
    private static string BoolBytes(string text)
    {
        foreach (Match load in BoolLoadLine.Matches(text))
        {
            string name = load.Groups[2].Value, column = load.Groups[3].Value, indent = load.Groups[1].Value;
            var store = Regex.Match(text, $@"(?m)^[ \t]*{Regex.Escape(V)}\.StoreUnsafe\({Regex.Escape(V)}\.As<sbyte, byte>\(-{name}\), ref e{column}, \(nuint\)i\);$");
            var writes = Regex.Matches(text, $@"(?m)^([ \t]*){name} = (.+);$");
            if (!store.Success || writes.Count != 1 || writes[0].Index < load.Index || store.Index < writes[0].Index) continue;
            string value = writes[0].Groups[2].Value, kept = "";
            // a masked word's write: the masks under the passing lanes, the old bytes kept (Keep<M>)
            if (value.StartsWith(SelectCall + "__pass, ", System.StringComparison.Ordinal) && Arguments(value, SelectCall.Length - 1) is [_, var passed, var old]
                && old == name && CloseOf(value, SelectCall.Length - 1) == value.Length - 1)
            {
                value = passed;
                kept = $"{SelectCall}{V}.As<sbyte, byte>(__pass), ";
            }
            // the column read before its write only in that write, and after the store nowhere; a read after the write
            // (Echo's `if (f.Value) h.Value++`) is the written bytes' comparison, a mask register at 512 bits like any leaf
            // (shape 26: as a mask, the select under it took the combination as a vector, vpmovm2b)
            int written0 = writes[0].Index, written1 = written0 + writes[0].Length;
            int first = Code.Word(text, name, load.Index + load.Length), after = Code.Word(text, name, store.Index + store.Length);
            if (first < written0 || after >= 0) continue;
            string asMask = $"{V}.As<byte, sbyte>({V}.GreaterThan({name}, {V}<byte>.Zero))";
            string mask = Regex.Replace(value, $@"\b{name}\b", asMask);
            string between = Regex.Replace(text.Substring(written1, store.Index - written1), $@"\b{name}\b", asMask.Replace("$", "$$"));
            string bytes = $"{SelectCall}{V}.As<sbyte, byte>({mask}), {V}<byte>.One, {V}.Create<byte>((byte)0))";
            string written = kept.Length > 0 ? $"{kept}{bytes}, {name})" : bytes;
            // last first: the earlier positions stand
            text = text.Substring(0, written1) + between + $"{store.Value.Substring(0, store.Value.Length - store.Value.TrimStart().Length)}{V}.StoreUnsafe({name}, ref e{column}, (nuint)i);" + text.Substring(store.Index + store.Length);
            text = text.Substring(0, writes[0].Index) + $"{writes[0].Groups[1].Value}{name} = {written};" + text.Substring(writes[0].Index + writes[0].Length);
            text = text.Substring(0, load.Index) + $"{indent}var {name} = {V}.LoadUnsafe(ref e{column}, (nuint)i);" + text.Substring(load.Index + load.Length);
            return BoolBytes(text);
        }
        return text;
    }

    /// <summary>A bool column's load as a mask (Kernel's <c>BoolLoad</c>): <c>var __c1_0 = As&lt;byte, sbyte&gt;(GreaterThan(load, Zero));</c>.</summary>
    private static readonly Regex BoolLoadLine = new(@"(?m)^([ \t]*)var (__c\d+_0) = " + Regex.Escape(V) + @"\.As<byte, sbyte>\(" + Regex.Escape(V)
        + @"\.GreaterThan\(" + Regex.Escape(V) + @"\.LoadUnsafe\(ref e(\d+), \(nuint\)i\), " + Regex.Escape(V) + @"<byte>\.Zero\)\);$");

    /// <summary>
    /// A reduction's step over its accumulators: <c>WidenLower</c> / <c>WidenUpper</c> of int lanes into long ones, Min /
    /// Max into an accumulator by its lanes, and a sum under one equality, <c>var __m0 = Equals(x, y);</c> then
    /// <c>__a = ConditionalSelect(__m0, __a + v, __a)</c> with the mask used there only, as <c>AddWhereEqual(__a, v, x, y)</c>:
    /// the comparison, the add and the select in one member, which AVX-512 makes one masked add (through a mask local
    /// or <c>SelectEqual</c> the sum reaches the select as an argument's temporary and is blended: lane-kernel.md,
    /// "Reductions"). An integer add commutes, so <c>v + __a</c> is <c>__a + v</c> bit for bit.
    /// </summary>
    private static string Accumulated(string text, Dictionary<string, string> accumulators)
    {
        text = Widen.Replace(text, m => $"LI.Widen{m.Groups[1].Value}<LL>(");
        text = AccumulatorMinMax.Replace(text, m => accumulators.TryGetValue(m.Groups[2].Value, out var lane) ? $"{lane}.{m.Groups[1].Value}({m.Groups[2].Value}, " : m.Value);
        foreach (Match mask in EqualsMask.Matches(text))
        {
            string name = mask.Groups[1].Value;
            var args = Arguments(text, mask.Index + mask.Length - 1);
            int use = Code.Word(text, name, mask.Index + mask.Length);
            if (args is not [var x, var y] || use < 0 || Code.Word(text, name, use + name.Length) >= 0) continue;
            int line = text.LastIndexOf('\n', use) + 1, end = text.IndexOf('\n', use);
            var select = SumSelect.Match(text.Substring(line, (end < 0 ? text.Length : end) - line));
            if (!select.Success || select.Groups[2].Value != name || !accumulators.TryGetValue(select.Groups[1].Value, out var lane) || lane != "LI"
                || Arguments(select.Value, select.Value.IndexOf('(')) is not [_, var written, var old] || old != select.Groups[1].Value
                || Bare(written) is not { } sum
                || !sum.StartsWith(old + " + ", System.StringComparison.Ordinal) || !Operand.IsMatch(sum.Substring(old.Length + 3))) continue;
            string indent = select.Value.Substring(0, select.Value.Length - select.Value.TrimStart().Length);
            text = text.Substring(0, line) + $"{indent}{old} = LI.AddWhereEqual({old}, {sum.Substring(old.Length + 3)}, {x}, {y});" + text.Substring(end < 0 ? text.Length : end);
            int next = text.IndexOf('\n', mask.Index); // the mask's line, before the select's: gone, then the next mask
            return Accumulated(text.Remove(mask.Index, (next < 0 ? text.Length : next + 1) - mask.Index), accumulators);
        }
        return text;
    }

    /// <summary>
    /// A step's comparisons over the lane types (shape 4, lane-kernel.md): each select under one comparison as the fused
    /// member (<c>SelectGreaterThan(x, y, a, b)</c>, <c>SelectEqual</c>), which keeps the comparison's mask in a mask
    /// register at AVX-512 (a mask kept in a local through a lane struct becomes a vector: <c>vpmovm2d</c> and a
    /// <c>vpternlogd</c> blend), and a sum where it holds as the masked add (<c>AddWhereGreaterThan</c>); a float Min /
    /// Max against a literal neither NaN nor zero as <c>MinConstant(x, __kN)</c>, x86's <c>minps</c> with the constant's
    /// broadcast first (the JIT gives <c>vminps</c> only where it sees the constant: written in the call it stays a load in
    /// the loop, and a broadcast local reaches <c>Min</c> as a lane struct's field, the IEEE sequence of <c>vrangeps</c>
    /// and two <c>vfixupimmps</c>); Min / Max of two vectors or of ints, a square root, and a comparison used as a value
    /// (a count's <c>acc - mask</c>) as their lane members. A mask local of one comparison (<c>var __m0 = GreaterThan(x, y)</c>, its negations and casts) is written
    /// into each of its uses, the comparison computed again there, when its operands keep their values until its last
    /// use; an operand local written before then is copied first. Masks combined are trees of those selects
    /// (<see cref="SelectTrees"/>), a <c>Maybe&lt;T&gt;</c>'s presence the fused members over the vector's presence bits
    /// (<c>SelectPassing</c>, <c>AddWherePassing</c>). What is left (a mask combined that no tree takes, a float
    /// <c>&lt;=</c> or <c>&gt;=</c>) stays the kernel's text, which the step refuses: those jobs keep their loops.
    /// </summary>
    private static string Compared(string text, EquatableArray<string> columns, IReadOnlyList<Uniform> uniforms, IReadOnlyList<Optional> optionals,
        Dictionary<string, string> presence, bool trees, string maskType, out bool combined)
    {
        combined = false;
        if (text.IndexOf(V + ".", System.StringComparison.Ordinal) < 0) return text;
        bool otherSizes = maskType != "int"; // lanes of 1, 2 or 8 bytes (shape 8)
        // a comparison of narrow lanes written without its type (a bool field's test: GreaterThan(load, Zero)) with it,
        // the type its first operand's lanes tell
        if (otherSizes)
            foreach (var name in new[] { "GreaterThan", "LessThan", "GreaterThanOrEqual", "LessThanOrEqual", "Equals" })
                text = Rewritten(text, $"{V}.{name}(", (args, _) => args is [var x, var y] && TypeOf(x, columns, []) is { } t ? $"{V}.{name}<{t}>({x}, {y})" : null);
        // the trees' form inlines a mask of one comparison into its uses (each a fused member); the vectors' form keeps
        // every mask local as it is, computed once
        if (trees) text = MasksInlined(text);
        var locals = new Dictionary<string, string>();
        foreach (var u in uniforms) locals[u.Name] = u.Type;
        foreach (var o in optionals) locals[$"__r{o.Index}"] = o.Lane;
        foreach (Match local in LocalLine.Matches(text))
            if (TypeOf(local.Groups[2].Value, columns, locals) is { } t) locals[local.Groups[1].Value] = t;
        if (trees) text = SelectTrees(text, columns, locals, maskType, out combined);
        // the vectors' form keeps its mask locals: one of nots alone that only selects read is written without them, the
        // arms of those selects swapped (shape 13: Calm's var __m0 = ~__c2_0 & ~__c3_0 as __c2_0 | __c3_0)
        var flipped = trees ? new HashSet<string>() : FlippedMasks(ref text);
        // a local a fused member took whole (a difference SubtractWhere computes itself)
        var fused = new List<string>();
        string? Fused(string local) =>
            Regex.IsMatch(local, @"^__w\d+$") && Regex.Match(text, $@"(?m)^[ \t]*var {local} = (.+);$") is { Success: true } line
            && Regex.Matches(text, $@"\b{local}\b").Count == 2 ? Bare(line.Groups[1].Value) : null;
        // a select's arm of +0 bits the generator proves (shape 14): a broadcast of a zero literal of its lanes, their Zero,
        // or a uniform whose value is such a literal (Kernel.Narrow hoists Calm's enum constant as __u1 = (byte)0, a field
        // the JIT reads in Execute and cannot fold); never -0f, whose sign bit an and would not give
        var zeros = new Dictionary<string, string>();
        foreach (var u in uniforms) if (IsZeroLiteral(u.Value)) zeros[u.Name] = u.Type;
        string? ZeroOf(string arm) => zeros.TryGetValue(Bare(arm), out var type) ? type
            : ZeroBroadcast.Match(Bare(arm)) is { Success: true } zero
                ? zero.Groups[3].Success ? zero.Groups[3].Value : IsZeroLiteral(zero.Groups[2].Value) ? zero.Groups[1].Value : null
                : null;
        // a zero uniform in a fused member as the constant's broadcast (a __kN of the walk): the JIT folds a select of a
        // constant zero, a vpand at 256 and 128 bits and a zero-masked move under a mask register at 512, where a mask register
        // makes the and of a comparison's mask a vector first (vpmovm2d), so the member stays
        string Constant(string arm) => zeros.TryGetValue(Bare(arm), out var type) ? $"{V}.Create<{type}>({ZeroOfType(type)})" : arm;
        // each select, the last first: its arguments hold no later select, so each is rewritten whole and the text
        // before it keeps its positions; a select of the passing lanes (a masked word's Keep) is left to PassSelect
        text = Rewritten(text, SelectCall, (args, _) => args is [var mask, var a, var b] ? Selected(mask, a, b) : null);
        foreach (var local in fused) text = Regex.Replace(text, $@"(?m)^[ \t]*var {Regex.Escape(local)} = .*;\n", "");
        string? Selected(string mask, string a, string b)
        {
            // a Maybe<T>'s presence (its mask line gone): the fused member over the vector's presence bits, a mask register
            // at AVX-512; a sum where it holds the masked add
            if (Presence(mask) is var (has, cast, passing) && presence.TryGetValue(has, out var bits))
            {
                string on = LaneOf(cast ?? "int");
                string selected = Simple.IsMatch(b) && Bare(a) is var added
                    && added.StartsWith(b + " + ", System.StringComparison.Ordinal) && Addend.IsMatch(added.Substring(b.Length + 3))
                    ? $"{on}.AddWherePassing({b}, {added.Substring(b.Length + 3)}, {bits})"
                    : $"{on}.SelectPassing({bits}, {a}, {b})";
                // a masked word's rows that have it (__has1 & __pass): the select kept by the passing lanes, Keep<M> (PassSelect)
                return passing ? $"{V}.ConditionalSelect({PassOf(cast ?? "int", maskType)}, {selected}, {b})" : selected;
            }
            // either of two equalities (Tree: Select(f | g, x, y) of two leaves) as its fused member, one blend
            if (trees && EitherSides(mask) is ({ } f, { } g) && Comparison(f) is ("Equals", var ft, var x1, var y1, false, var fv) && ft == fv
                && Comparison(g) is ("Equals", var gt, var x2, var y2, false, var gv) && gt == ft && gv == ft)
                return $"{LaneOf(ft)}.SelectEqualEither({x1}, {y1}, {x2}, {y2}, {Constant(a)}, {Constant(b)})";
            if (Comparison(mask) is not { } comparison)
            {
                // masks combined that SelectTrees left (as a vector through a lane struct: lane-kernel.md, shape 6) keep the
                // loops; the vectors' form selects under the mask as written, a masked word's passing lanes around it (Keep)
                if (trees) return null;
                string m = Bare(mask);
                var outer = MaskCast.Match(m);
                bool wrapped = outer.Success && outer.Index == 0 && CloseOf(m, outer.Length - 1) == m.Length - 1;
                if (wrapped) m = Bare(m.Substring(outer.Length, m.Length - outer.Length - 1));
                string? of = TypeOf(mask, columns, locals); // the select's lanes: a mask's outer cast tells them
                if (of == null || LaneOf(of) == "") return null;
                if (m.EndsWith(" & __pass", System.StringComparison.Ordinal))
                {
                    m = m.Substring(0, m.Length - " & __pass".Length);
                    if (wrapped) m = $"{V}.As<{outer.Groups[1].Value}, {outer.Groups[2].Value}>({m})";
                    return Code.Word(m, "__pass") < 0 && Selected(m, a, b) is { } kept
                        ? $"{SelectCall}{PassOf(of, maskType)}, {kept}, {b})" : null;
                }
                // a negation the select's arms take (shape 13): ~c ? x : y is c ? y : x, and by De Morgan an and of nots
                // (~f & ~g, the tests' Calm) an or under the swapped arms, an or of nots an and; through the lane structs
                // the JIT forms no and-not with a not no and takes (shape 11), so the swap leaves no not to compute
                if (flipped.Contains(m)) (a, b) = (b, a);
                else if (Unnegated(m) is { } plain)
                {
                    mask = wrapped ? $"{V}.As<{outer.Groups[1].Value}, {outer.Groups[2].Value}>({plain})" : plain;
                    (a, b) = (b, a);
                }
                if (Code.Word(mask, "__pass") >= 0) return null;
                // a mask as a vector selecting against +0 bits (shape 14): Select(m, x, 0) is x & m, Select(m, 0, x) is
                // AndNot(x, m), bit for bit, one instruction where the blend against a zero the JIT cannot see is up to three
                // (Calm: vpand, vpandn of the zero, vpor); the mask's lanes are all ones or none (comparisons and their
                // combinations), so float lanes, which Select blends by their sign bits, keep the same bits too
                if (ZeroOf(b) != null) return $"({mask} & {a})";
                if (ZeroOf(a) != null) return $"{LaneOf(of)}.AndNot({b}, {mask})";
                return $"{LaneOf(of)}.Select({mask}, {a}, {b})";
            }
            var (op, type, x, y, negated, valueType) = comparison;
            // int lanes: x < y is y > x, x >= y is not y > x, x <= y is not x > y (exact); float lanes: < swaps the
            // operands (NaN fails both), but >= and <= are not the negation of a > (NaN fails both) and stay the kernel's
            if (op is "GreaterThanOrEqual" or "LessThanOrEqual")
            {
                if (!Integral(type)) return null;
                negated = !negated;
            }
            if (op is "LessThan" or "GreaterThanOrEqual") (x, y) = (y, x);
            if (negated) (a, b) = (b, a);
            string lane = LaneOf(type), values = LaneOf(valueType), member = op == "Equals" ? "SelectEqual" : "SelectGreaterThan";
            // one more or one less under the comparison: its mask subtracted or added below AVX-512 (D197, MaskedNumbers)
            if (values == lane && Integral(type) && Operand.IsMatch(b) && b.StartsWith("__", System.StringComparison.Ordinal) && Bare(a) is var stepped
                && (stepped.StartsWith(b + " + ", System.StringComparison.Ordinal) || stepped.StartsWith(b + " - ", System.StringComparison.Ordinal))
                && IntegerOne.IsMatch(stepped.Substring(b.Length + 3)))
                return $"{lane}.{(stepped[b.Length + 1] == '+' ? "Increment" : "Decrement")}Where{(op == "Equals" ? "Equal" : "GreaterThan")}({b}, {stepped.Substring(b.Length + 3)}, {x}, {y})";
            // a sum under the comparison (old + v where it holds, old where not) is the masked add's member: through a
            // select the sum reaches it as an argument's temporary and is blended, one more operation on a reduction's
            // loop-carried chain (lane-kernel.md, "Reductions"); an add commutes bit for bit for ints and floats alike
            if (values == lane && Operand.IsMatch(b) && b.StartsWith("__", System.StringComparison.Ordinal)
                && Bare(a) is var sum && sum.StartsWith(b + " + ", System.StringComparison.Ordinal) && Operand.IsMatch(sum.Substring(b.Length + 3)))
                return $"{lane}.AddWhere{(op == "Equals" ? "Equal" : "GreaterThan")}({b}, {sum.Substring(b.Length + 3)}, {x}, {y})";
            // a difference likewise (old - v; 4-byte lanes too since shape 9: Cycle, Vitals' Decay), the value also a local of the step read here
            // alone (Kernel.Narrow writes it on its own line: Brighten's var __w8 = __c1_0 - __c2_0), its line then gone
            if (values == lane && Operand.IsMatch(b) && b.StartsWith("__", System.StringComparison.Ordinal)
                && (Fused(a) ?? Bare(a)) is var difference && difference.StartsWith(b + " - ", System.StringComparison.Ordinal)
                && Operand.IsMatch(difference.Substring(b.Length + 3)))
            {
                if (Fused(a) != null) fused.Add(a);
                return $"{lane}.SubtractWhere{(op == "Equals" ? "Equal" : "GreaterThan")}({b}, {difference.Substring(b.Length + 3)}, {x}, {y})";
            }
            (a, b) = (Constant(a), Constant(b));
            return values == lane
                ? $"{lane}.{member}({x}, {y}, {a}, {b})"
                : $"{lane}.As<{values}, {valueType}>({lane}.{member}({x}, {y}, {values}.As<{lane}, {type}>({a}), {values}.As<{lane}, {type}>({b})))";
        }
        foreach (Match local in LocalLine.Matches(text))
            if (TypeOf(local.Groups[2].Value, columns, locals) is { } t) locals[local.Groups[1].Value] = t;
        // narrow lanes' saturating sums and shifts (Kernel.Narrow) as their lane members, of the lanes of their first
        // operand; the shifts of int lanes too (shape 10: a quotient or remainder by a power of two, Ratio's x % 8)
        foreach (var name in new[] { "AddSaturate", "SubtractSaturate", "ShiftLeft", "ShiftRightLogical", "ShiftRightArithmetic" })
            if (otherSizes || name.StartsWith("Shift", System.StringComparison.Ordinal))
                text = Rewritten(text, $"{V}.{name}(", (args, _) =>
                    args is [var x, var y] && TypeOf(x, columns, locals) is { } t && LaneOf(t) != "" ? $"{LaneOf(t)}.{name}({x}, {y})" : null);
        // conversions between float and int lanes of a width (shape 10: Quantize, HuntWalk), each the vector operation the
        // emitted loops call; an int quotient by a divisor that is no power of two (LaneMath.Quotient through doubles)
        if (!otherSizes)
        {
            // the float conversion's constants (NaN's fixup table, 2^31, int.MaxValue) as arguments, so the walk
            // broadcasts them before its loop as __kN: in the member they stayed three loads a vector (Quantize)
            text = Rewritten(text, $"{V}.ConvertToInt32(", (args, _) => args is [var f] && TypeOf(f, columns, locals) == "float"
                ? $"LF.ConvertToInt32<LI>({f}, LI.Create(136), LF.Create(2147483648f), LI.Create(int.MaxValue))" : null);
            text = Rewritten(text, $"{V}.ConvertToSingle(", (args, _) => args is [var n] && TypeOf(n, columns, locals) == "int" ? $"LI.ConvertToSingle<LF>({n})" : null);
            text = Quotient.Replace(text, "LI.Quotient$1(");
        }
        // a fused multiply-add of float or double lanes (Math.FusedMultiplyAdd: shape 9's Travel), of its first operand's lanes
        foreach (var name in new[] { "FusedMultiplyAdd", "MultiplyAddEstimate" }) // (the second FloatMode.Fast's)
            text = Rewritten(text, $"{V}.{name}(", (args, _) =>
                args is [var fa, var fb, var fc] && TypeOf(fa, columns, locals) is "float" or "double" && (otherSizes || TypeOf(fa, columns, locals) == "float")
                    ? $"{LaneOf(TypeOf(fa, columns, locals)!)}.{name}({fa}, {fb}, {fc})" : null);
        // Min / Max and the square root, an inner one first: once rewritten it names its lanes for the outer one's type
        foreach (var name in new[] { "Min", "Max", "SquareRoot" })
            text = Rewritten(text, $"{V}.{name}(", (args, _) =>
            {
                if (TypeOf(args[0], columns, locals) is not { } type || LaneOf(type) == "" || !otherSizes && LaneOf(type) is not ("LF" or "LI")) return null;
                string lane = LaneOf(type);
                if (name == "SquareRoot") return args is [var r] && type == "float" ? $"LF.Sqrt({r})" : null;
                if (args is not [var p, var q]) return null;
                // a float constant neither NaN nor zero: x86's minps / maxps with it first (MinConstant), its broadcast a __kN before the loop
                // (and a double constant alike: maxpd)
                return type is "float" or "double" && LiteralBroadcast.Match(q) is { Success: true } literal && literal.Groups[1].Value == type
                    && double.TryParse(literal.Groups[2].Value.TrimEnd('f', 'F', 'd', 'D'),
                        System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out double value) && value != 0 && !double.IsNaN(value)
                    ? $"{lane}.{name}Constant({p}, {q})"
                    : $"{lane}.{name}({p}, {q})";
            });
        // a comparison left as a value (a count of the lanes it holds: acc - mask) and the casts of its mask
        text = Rewritten(text, $"{V}.", (args, call) =>
        {
            var cast = MaskCast.Match(call);
            if (cast.Success && args is [var e] && e != "__pass") return $"{LaneOf(cast.Groups[1].Value)}.As<{LaneOf(cast.Groups[2].Value)}, {cast.Groups[2].Value}>({e})";
            var compare = Compare.Match(call);
            if (!compare.Success || args is not [var x, var y] || LaneOf(compare.Groups[2].Value) == "" || !otherSizes && LaneOf(compare.Groups[2].Value) is not ("LF" or "LI")
                || compare.Groups[1].Value is "GreaterThanOrEqual" or "LessThanOrEqual") return null;
            string lane = LaneOf(compare.Groups[2].Value);
            return compare.Groups[1].Value switch
            {
                "Equals" => $"{lane}.Equal({x}, {y})",
                "LessThan" => $"{lane}.GreaterThan({y}, {x})",
                _ => $"{lane}.GreaterThan({x}, {y})",
            };
        });
        return text;
    }

    /// <summary>
    /// Each select under masks combined (<c>&amp; | ~</c> of comparisons, of mask locals and of a <c>Maybe&lt;T&gt;</c>'s
    /// presence) as a tree of selects under one comparison each, which <see cref="Compared"/> writes as the fused members:
    /// <c>Select(f &amp; g, x, y)</c> is <c>Select(f, Select(g, x, y), y)</c>, <c>Select(f | g, x, y)</c> is
    /// <c>Select(f, x, Select(g, x, y))</c>, <c>Select(~f, x, y)</c> is <c>Select(f, y, x)</c>: the same lanes, bit for bit.
    /// Through a lane struct a mask kept in a local, or combined from members' results, is a vector (each comparison's
    /// mask register converted, <c>vpmovm2d</c>, then <c>vpord</c> / <c>vpandd</c> and a <c>vpternlogd</c> blend); the tree
    /// keeps each comparison in a mask register and blends under it, one blend where the emitted loop combines two masks
    /// (<c>korw</c>) and blends once (lane-kernel.md, shape 6). A value the tree names twice that is not a local or a
    /// constant is computed once first, a local of its own (<c>var __s0 = ...;</c>); a mask local the trees took is gone.
    /// A mask of anything else (an xor, a float <c>&lt;=</c>, a mask local whose operands are written before its use, a
    /// comparison at two leaves) is left as it was. <paramref name="combined"/>: a tree of two comparisons or more was
    /// written, the 512-bit width's form only (<see cref="WithVectors"/> writes the other widths').
    /// </summary>
    private static string SelectTrees(string text, EquatableArray<string> columns, Dictionary<string, string> locals, string maskType, out bool combined)
    {
        combined = false;
        var lines = text.Split('\n').ToList();
        int spilled = 0;
        while (spilled < 64 && Regex.IsMatch(string.Join("\n", lines), @"\b__s" + spilled + @"\b")) spilled++;
        bool changed = false;
        for (int k = 0; k < lines.Count; k++)
        {
            for (int at = lines[k].LastIndexOf(SelectCall, System.StringComparison.Ordinal); at >= 0;
                 at = at == 0 ? -1 : lines[k].LastIndexOf(SelectCall, at - 1, System.StringComparison.Ordinal))
            {
                string line = lines[k];
                int open = at + SelectCall.Length - 1;
                if (Arguments(line, open) is not [var mask, var a, var b] || Comparison(mask) != null || Presence(mask) != null) continue;
                string? values = TypeOf(mask, columns, locals); // the select's lanes: a mask's outer cast tells them
                if (values == null || LaneOf(values) == "") continue;
                // a comparison at two leaves is a blend more than the emitted loop's one mask, combined once and kept (Gate:
                // a bool local in two conditions, 1.2x the loop); those keep the loops
                if (MaskTree(mask, lines, k, 0) is not { } tree || Leaves(tree).GroupBy(l => l).Any(g => g.Count() > 1)) continue;
                // a masked word's passing lanes (mask & __pass): the tree's select kept by them (Keep<M>, PassSelect), its
                // text the whole run's (LaneStepOf compares them); anywhere else in the tree they keep the loops
                var passing = tree is Both { Right: Leaf { Text: "__pass" } } p1 ? p1.Left : tree is Both { Left: Leaf { Text: "__pass" } } p2 ? p2.Right : null;
                if (Leaves(passing ?? tree).Contains("__pass")) continue;
                // the values named more than once by the tree, each computed once first
                var spills = new StringBuilder();
                string indent = line.Substring(0, line.Length - line.TrimStart().Length);
                string Once(string v)
                {
                    if (Simple.IsMatch(v)) return v;
                    string name = $"__s{spilled++}";
                    spills.Append($"{indent}var {name} = {v};\n");
                    return name;
                }
                // a tree of two comparisons or more is the 512-bit width's form only (LaneStep.Vectors, WithVectors)
                var formula = passing ?? tree;
                string selected = Tree(formula, a, b, values, columns, locals, Once);
                combined |= Leaves(formula).Count() > 1;
                string written = passing == null ? selected
                    : $"{SelectCall}{PassOf(values, maskType)}, {selected}, {b})";
                lines[k] = line.Substring(0, at) + written + line.Substring(CloseOf(line, open) + 1);
                if (spills.Length > 0)
                {
                    lines.Insert(k, spills.ToString().TrimEnd('\n'));
                    k++;
                }
                changed = true; // the line changed from at on only: the selects before it stand
            }
        }
        if (!changed) return text;
        // the mask locals no select names any more: gone (pure lanes, recomputed in the trees)
        for (bool removed = true; removed;)
        {
            removed = false;
            for (int k = lines.Count - 1; k >= 0; k--)
                if (MaskLine.Match(lines[k]) is { Success: true } def && !lines.Where((l, j) => j != k).Any(l => Code.Word(l, def.Groups[2].Value) >= 0))
                {
                    lines.RemoveAt(k);
                    removed = true;
                }
        }
        return string.Join("\n", lines);
    }

    /// <summary>A value a select tree may name twice as it is: a local (negated or not), a broadcast of a literal, the ones of a <c>++</c>.</summary>
    private static readonly Regex Simple = new(@"^(?:-?__\w+|" + Regex.Escape(V) + @"\.Create<\w+>\((?:[^()]|\([^()]*\))*\)|" + Regex.Escape(V) + @"<\w+>\.One)$");

    /// <summary>A mask formula: a comparison (with its casts) or a presence at a leaf, ~, &amp; and | above.</summary>
    private abstract record Mask;
    private sealed record Leaf(string Text) : Mask;
    private sealed record Not(Mask Of) : Mask;
    private sealed record Both(Mask Left, Mask Right) : Mask;
    private sealed record Either(Mask Left, Mask Right) : Mask;

    /// <summary>
    /// <paramref name="mask"/>, used on line <paramref name="use"/>, as a formula over single comparisons (mask locals
    /// written into it from their definitions, when nothing they read is written between there and the use); null when
    /// it holds anything else.
    /// </summary>
    private static Mask? MaskTree(string mask, List<string> lines, int use, int depth)
    {
        if (depth > 8) return null;
        int at = 0;
        var tree = Disjunction();
        return tree != null && Skip() == mask.Length ? tree : null;

        int Skip()
        {
            while (at < mask.Length && mask[at] == ' ') at++;
            return at;
        }
        Mask? Disjunction()
        {
            var left = Conjunction();
            while (left != null && Skip() < mask.Length && mask[at] == '|')
            {
                at++;
                left = Conjunction() is { } right ? new Either(left, right) : null;
            }
            return left;
        }
        Mask? Conjunction()
        {
            var left = Unary();
            while (left != null && Skip() < mask.Length && mask[at] == '&')
            {
                at++;
                left = Unary() is { } right ? new Both(left, right) : null;
            }
            return left;
        }
        Mask? Unary()
        {
            if (Skip() >= mask.Length) return null;
            if (mask[at] == '~')
            {
                at++;
                return Unary() is { } of ? new Not(of) : null;
            }
            if (mask[at] == '(')
            {
                int close = CloseOf(mask, at);
                if (close < 0) return null;
                var inner = MaskTree(mask.Substring(at + 1, close - at - 1), lines, use, depth + 1);
                at = close + 1;
                return inner;
            }
            var name = Regex.Match(mask.Substring(at), @"^__\w+\b");
            if (name.Success)
            {
                at += name.Length;
                if (Regex.IsMatch(name.Value, @"^__has\d+$") || name.Value == "__pass") return new Leaf(name.Value);
                // a mask local: its definition, when its operands keep their values until this use
                int def = lines.FindLastIndex(use - 1, l => MaskLine.Match(l) is { Success: true } m && m.Groups[2].Value == name.Value);
                if (def < 0 || Enumerable.Range(def + 1, lines.Count - def - 1).Any(j => Assigns(lines[j], name.Value))) return null;
                string expr = MaskLine.Match(lines[def]).Groups[3].Value;
                foreach (Match operand in Operands.Matches(expr))
                    if (Enumerable.Range(def + 1, use - def - 1).Any(j => Assigns(lines[j], operand.Value))) return null;
                return MaskTree(expr, lines, use, depth + 1);
            }
            if (string.CompareOrdinal(mask, at, V, 0, V.Length) != 0) return null;
            int open = mask.IndexOf('(', at);
            int end = open < 0 ? -1 : CloseOf(mask, open);
            if (end < 0) return null;
            string call = mask.Substring(at, end + 1 - at);
            at = end + 1;
            // a cast of a formula between int and float lanes: its bits, the leaves' casts written at the tree's selects
            var cast = MaskCast.Match(call);
            if (cast.Success && cast.Index == 0 && CloseOf(call, cast.Length - 1) == call.Length - 1 && Comparison(call) == null)
                return MaskTree(call.Substring(cast.Length, call.Length - cast.Length - 1), lines, use, depth + 1);
            return Comparison(call) != null ? new Leaf(call) : null;
        }
    }

    /// <summary>The leaves of <paramref name="mask"/>, in order.</summary>
    private static IEnumerable<string> Leaves(Mask mask) => mask switch
    {
        Not not => Leaves(not.Of),
        Both both => Leaves(both.Left).Concat(Leaves(both.Right)),
        Either either => Leaves(either.Left).Concat(Leaves(either.Right)),
        Leaf leaf => [leaf.Text],
        _ => [],
    };

    /// <summary>
    /// The selects of <paramref name="mask"/>'s tree between <paramref name="x"/> and <paramref name="y"/>, of
    /// <paramref name="values"/> lanes; a value an <c>&amp;</c> or <c>|</c> names on both sides goes through
    /// <paramref name="once"/> (a local computed before the statement, unless it is one already).
    /// </summary>
    private static string Tree(Mask mask, string x, string y, string values, EquatableArray<string> columns, Dictionary<string, string> locals,
        System.Func<string, string> once)
    {
        switch (mask)
        {
            case Not not:
                return Tree(not.Of, y, x, values, columns, locals, once);
            case Both both: // f & g: g's select where f holds, y elsewhere
                y = once(y);
                return Tree(both.Left, Tree(both.Right, x, y, values, columns, locals, once), y, values, columns, locals, once);
            // two equalities of one lane type, each a leaf: one select under both (SelectEqualEither: korw and a blend at 512
            // bits, where the tree blended twice; lane-kernel.md, "Shape 29")
            case Either { Left: Leaf left, Right: Leaf right } when Comparison(left.Text) is ("Equals", var lt, _, _, false, var lv) && lt == lv && lv == values
                && Comparison(right.Text) is ("Equals", var rt, _, _, false, var rv) && rt == lt && rv == lt:
                return $"{SelectCall}{left.Text} | {right.Text}, {x}, {y})";
            case Either either: // f | g: x where f holds, g's select elsewhere
                x = once(x);
                return Tree(either.Left, x, Tree(either.Right, x, y, values, columns, locals, once), values, columns, locals, once);
            default: // a comparison or a presence, cast to the select's lanes
                string leaf = ((Leaf)mask).Text;
                string type = Regex.IsMatch(leaf, @"^__has\d+$") ? "int" : TypeOf(leaf, columns, locals) ?? values;
                return $"{SelectCall}{(type == values ? leaf : $"{V}.As<{type}, {values}>({leaf})")}, {x}, {y})";
        }
    }

    /// <summary>
    /// <paramref name="text"/> with each call starting with <paramref name="prefix"/> (up to its open parenthesis) replaced
    /// by what <paramref name="write"/> makes of its arguments and its name (null: kept), the last call first: its
    /// arguments hold no call after it, so each is rewritten whole and the text before it keeps its positions.
    /// </summary>
    private static string Rewritten(string text, string prefix, System.Func<List<string>, string, string?> write)
    {
        for (int at = text.LastIndexOf(prefix, System.StringComparison.Ordinal); at >= 0;
             at = at == 0 ? -1 : text.LastIndexOf(prefix, at - 1, System.StringComparison.Ordinal))
        {
            int open = text.IndexOf('(', at);
            if (open < 0 || !CallName.IsMatch(text.Substring(at, open - at + 1))) continue; // a member, not a call
            if (Arguments(text, open) is { } args && write(args, text.Substring(at, open - at + 1)) is { } written)
                text = text.Substring(0, at) + written + text.Substring(CloseOf(text, open) + 1);
        }
        return text;
    }

    /// <summary>
    /// The mask locals of one comparison (<see cref="Comparison"/>) written into their uses, in order (a mask of masks,
    /// <c>var __alive2 = ~__m0;</c>, is one once its own is written in); a local an operand names that is written
    /// before the mask's last use is copied at the mask's line (<c>var __m0o0 = __c1_0;</c>) and the copy compared.
    /// </summary>
    private static string MasksInlined(string text)
    {
        var lines = text.Split('\n').ToList();
        for (int k = 0; k < lines.Count; k++)
        {
            var def = MaskLine.Match(lines[k]);
            if (!def.Success || Comparison(def.Groups[3].Value) == null) continue;
            string name = def.Groups[2].Value, expr = def.Groups[3].Value;
            int last = -1;
            for (int j = k + 1; j < lines.Count; j++)
                if (Code.Word(lines[j], name) >= 0) last = j;
            if (last < 0 || Enumerable.Range(k + 1, lines.Count - k - 1).Any(j => Assigns(lines[j], name))) continue;
            var copies = new StringBuilder();
            int n = 0;
            foreach (var operand in Operands.Matches(expr).Cast<Match>().Select(m => m.Value).Distinct().ToList())
            {
                if (!Enumerable.Range(k + 1, last - k - 1).Any(j => Assigns(lines[j], operand))) continue;
                string copy = $"{name}o{n++}";
                copies.Append($"{def.Groups[1].Value}var {copy} = {operand};\n");
                expr = Regex.Replace(expr, $@"\b{operand}\b", copy);
            }
            for (int j = k + 1; j <= last; j++) lines[j] = Regex.Replace(lines[j], $@"\b{name}\b", $"({expr})".Replace("$", "$$"));
            lines[k] = copies.ToString().TrimEnd('\n');
            if (lines[k].Length == 0) lines.RemoveAt(k--);
        }
        return string.Join("\n", lines);
    }

    /// <summary>Whether <paramref name="line"/> writes the local <paramref name="name"/> (<c>name = ...</c>, <c>var name = ...</c>).</summary>
    private static bool Assigns(string line, string name) => Regex.IsMatch(line, $@"^\s*(?:var\s+)?{Regex.Escape(name)}\s*=[^=]");

    /// <summary>
    /// <paramref name="mask"/> as one comparison of the kernel's text: its operator, its lanes' type, its operands, whether
    /// it is negated (<c>~</c>, an odd number of times) and the lanes' type of the select it masks (the outer cast's,
    /// <c>As&lt;int, float&gt;</c>); null for anything else (masks combined, a mask local, the passing lanes).
    /// </summary>
    /// <summary><paramref name="mask"/>'s two sides when it is <c>f | g</c> at its top level (parentheses around it dropped), else nulls.</summary>
    private static (string?, string?) EitherSides(string mask)
    {
        string m = mask.Trim();
        while (m.Length > 1 && m[0] == '(' && CloseOf(m, 0) == m.Length - 1) m = m.Substring(1, m.Length - 2).Trim();
        int depth = 0, at = -1;
        for (int i = 0; i < m.Length; i++)
        {
            char c = m[i];
            if (c is '(' or '<') depth++;
            else if (c is ')' or '>') depth--;
            else if (depth == 0 && c == '|' && (i + 1 >= m.Length || m[i + 1] != '|'))
            {
                if (at >= 0) return (null, null); // three or more: the tree's selects
                at = i;
            }
        }
        return at < 0 ? (null, null) : (m.Substring(0, at).Trim(), m.Substring(at + 1).Trim());
    }

    private static (string Op, string Type, string X, string Y, bool Negated, string Values)? Comparison(string mask)
    {
        bool negated = false;
        string? values = null;
        for (string m = mask.Trim(); ;)
        {
            if (m.StartsWith("~", System.StringComparison.Ordinal)) { negated = !negated; m = m.Substring(1).TrimStart(); continue; }
            if (m.Length > 1 && m[0] == '(' && CloseOf(m, 0) == m.Length - 1) { m = m.Substring(1, m.Length - 2).Trim(); continue; }
            var cast = MaskCast.Match(m);
            if (cast.Success && cast.Index == 0 && CloseOf(m, cast.Length - 1) == m.Length - 1)
            {
                values ??= cast.Groups[2].Value;
                m = m.Substring(cast.Length, m.Length - cast.Length - 1);
                continue;
            }
            var compare = Compare.Match(m);
            if (!compare.Success || compare.Index != 0 || CloseOf(m, compare.Length - 1) != m.Length - 1
                || Arguments(m, compare.Length - 1) is not [var x, var y]) return null;
            string type = compare.Groups[2].Value;
            if (LaneOf(type) == "") return null;
            return (compare.Groups[1].Value, type, x, y, negated, values ?? type);
        }
    }

    /// <summary>
    /// <paramref name="mask"/> as a <c>Maybe&lt;T&gt;</c>'s presence mask (<c>__has2</c>, or its cast to float lanes,
    /// <c>As&lt;int, float&gt;(__has2)</c>): its name and the lanes' type of the cast; null for anything else.
    /// </summary>
    private static (string Has, string? Cast, bool Passing)? Presence(string mask)
    {
        string m = Bare(mask.Trim());
        var cast = MaskCast.Match(m);
        string? to = null;
        if (cast.Success && cast.Index == 0 && CloseOf(m, cast.Length - 1) == m.Length - 1 && cast.Groups[1].Value == "int")
        {
            to = cast.Groups[2].Value;
            m = Bare(m.Substring(cast.Length, m.Length - cast.Length - 1).Trim());
        }
        var has = PresenceMask.Match(m);
        return has.Success ? (has.Groups["has"].Value, to, has.Groups["pass"].Success) : null;
    }

    /// <summary>A <c>Maybe&lt;T&gt;</c>'s presence mask, alone or with a masked word's passing lanes (<c>__has1 &amp; __pass</c>).</summary>
    private static readonly Regex PresenceMask = new(@"^(?:(?<has>__has\d+)(?<pass> & __pass)?|(?<pass>__pass) & (?<has>__has\d+))$");

    /// <summary>What a masked add adds: a local, a parenthesized or called expression, a broadcast or the ones of a <c>++</c>.</summary>
    private static readonly Regex Addend = new(@"^(?:__\w+|\(.*\)|[\w.<>]+\(.*\)|" + Regex.Escape(V) + @"<\w+>\.One|" + Regex.Escape(V) + @"\.Create<\w+>\([^()]*\))$");

    /// <summary>
    /// The mask locals of <paramref name="text"/> defined as nots alone (<see cref="Unnegated"/>) whose every use is the whole
    /// mask of a select (through its casts and a masked word's <c>&amp; __pass</c>), each definition rewritten without the
    /// nots; the selects under them swap their arms (<see cref="Compared"/>).
    /// </summary>
    private static HashSet<string> FlippedMasks(ref string text)
    {
        var flipped = new HashSet<string>();
        var lines = text.Split('\n');
        // each select's mask as the name it is: its parentheses, outer cast and the passing lanes taken off
        var masks = new List<string>();
        for (int at = text.IndexOf(SelectCall, System.StringComparison.Ordinal); at >= 0; at = text.IndexOf(SelectCall, at + 1, System.StringComparison.Ordinal))
            if (Arguments(text, at + SelectCall.Length - 1) is [var mask, _, _])
            {
                string m = Bare(mask.Trim());
                for (int pass = 0; pass < 2; pass++)
                {
                    var cast = MaskCast.Match(m);
                    if (cast.Success && cast.Index == 0 && CloseOf(m, cast.Length - 1) == m.Length - 1) m = Bare(m.Substring(cast.Length, m.Length - cast.Length - 1));
                    if (m.EndsWith(" & __pass", System.StringComparison.Ordinal)) m = Bare(m.Substring(0, m.Length - " & __pass".Length));
                }
                masks.Add(m);
            }
        for (int k = 0; k < lines.Length; k++)
        {
            var def = MaskLine.Match(lines[k]);
            if (!def.Success || Unnegated(def.Groups[3].Value) is not { } plain) continue;
            string name = def.Groups[2].Value;
            int uses = 0;
            for (int j = 0; j < lines.Length; j++)
                if (j != k) uses += Regex.Matches(lines[j], $@"\b{name}\b").Count;
            if (uses == 0 || masks.Count(m => m == name) != uses || lines.Where((l, j) => j != k).Any(l => Assigns(l, name))) continue;
            lines[k] = $"{def.Groups[1].Value}var {name} = {plain};";
            flipped.Add(name);
        }
        if (flipped.Count > 0) text = string.Join("\n", lines);
        return flipped;
    }

    /// <summary>
    /// The negation of <paramref name="mask"/> without a not, when every operand at its top level is negated and they are
    /// joined by one operator: <c>~c</c> is <c>c</c>, <c>~f &amp; ~g</c> is <c>f | g</c>, <c>~f | ~g</c> is
    /// <c>f &amp; g</c> (De Morgan); null for anything else (an operand not negated: an and-not, <see cref="AndNots"/>).
    /// A select under the mask is the select of the result with its arms swapped, the same lanes bit for bit.
    /// </summary>
    private static string? Unnegated(string mask)
    {
        // the kernel's text writes ((~a) & (~b)): the parentheses around the mask and around each operand go
        mask = Unwrapped(mask);
        var operands = new List<string>();
        char op = '\0';
        int start = 0;
        for (int k = 0, depth = 0; k <= mask.Length; k++)
        {
            char c = k < mask.Length ? mask[k] : '\0';
            if (c == '(') depth++;
            else if (c == ')') depth--;
            else if (depth == 0 && (c is '&' or '|' or '\0'))
            {
                if (c != '\0' && op != '\0' && c != op) return null;
                if (c != '\0') op = c;
                string operand = Unwrapped(mask.Substring(start, k - start));
                // a call is marked (\u0001) until Compared writes it over the lane types: ~\u0001V.As<byte, sbyte>(...)
                if (operand.Length < 2 || operand[0] != '~' || OperandEnd(operand, operand[1] == '\u0001' ? 2 : 1) != operand.Length) return null;
                operands.Add(operand.Substring(1));
                start = k + 1;
            }
        }
        return string.Join(op == '&' ? " | " : " & ", operands);
    }

    /// <summary><paramref name="text"/> trimmed, without the parentheses around all of it (a cast's type arguments
    /// inside, <c>(~V.As&lt;byte, sbyte&gt;(x))</c>, are no list of arguments).</summary>
    private static string Unwrapped(string text)
    {
        for (text = text.Trim(); text.Length > 1 && text[0] == '(' && CloseOf(text, 0) == text.Length - 1;) text = text.Substring(1, text.Length - 2).Trim();
        return text;
    }

    /// <summary>
    /// The mask locals of a step held in the lanes they select (shape 26): the kernel types a comparison's mask by its
    /// integer lanes (<c>var __m0 = LB.As&lt;LSB, sbyte&gt;(LB.GreaterThan(x, y));</c>) and casts it back at each select
    /// (<c>LB.Select(LSB.As&lt;LB, byte&gt;(LSB.AndNot(__m2, __m0)), a, b)</c>). Where every use of a set of such locals is an
    /// expression of them alone (<c>&amp; | ~</c>, <c>AndNot</c>) cast back to the lanes they came from, the casts go: the
    /// locals keep those lanes, the and-nots are that lane type's. A cast is a reinterpretation, so the bits are the
    /// same; each was an inlinee of the walk and a lane operation of its count (<see cref="LaneOperations"/>). Rage's masked
    /// words take the kernel since a whole word walks the widest width alone (lane-kernel.md, "Shape 28").
    /// </summary>
    private static string MasksInTheirLanes(string text)
    {
        // the definitions: casts of one lane type to its integer lanes, combined by & | ~ and nothing else
        var defs = new Dictionary<string, (Match Def, string Lane, string Mask, List<(int Start, int Open, int Close)> Casts)>();
        foreach (Match def in MaskLocal.Matches(text))
        {
            var e = def.Groups[3];
            var spans = new List<(int Start, int Open, int Close)>();
            string lane = "", mask = "", rest = "";
            int from = e.Index, end = e.Index + e.Length;
            for (var cast = CastBack.Match(text, from); cast.Success && cast.Index < end; cast = CastBack.Match(text, from))
            {
                int open = cast.Index + cast.Length - 1, close = CloseOf(text, open);
                if (close < 0 || close >= end || (lane.Length > 0 && (lane != cast.Groups[1].Value || mask != cast.Groups[2].Value))) { rest = "?"; break; }
                lane = cast.Groups[1].Value; mask = cast.Groups[2].Value;
                rest += text.Substring(from, cast.Index - from);
                spans.Add((cast.Index, open, close));
                from = close + 1;
            }
            rest += text.Substring(from, end - from);
            if (spans.Count > 0 && Regex.IsMatch(rest, @"^[\s&|~()]*$")) defs[def.Groups[2].Value] = (def, lane, mask, spans);
        }
        if (defs.Count == 0) return text;
        // the wrappers: a cast back (B.As<A, t>(expr)) whose expression is the set's locals combined, nothing else
        var heads = new HashSet<int>(defs.Values.SelectMany(d => d.Casts.Select(c => c.Start)));
        var casts = new List<(int Start, int Open, int Close, string Mask, string Lane)>();
        foreach (Match cast in CastBack.Matches(text))
        {
            int open = cast.Index + cast.Length - 1, close = CloseOf(text, open);
            if (close < 0 || heads.Contains(cast.Index)) continue;
            casts.Add((cast.Index, open, close, cast.Groups[1].Value, cast.Groups[2].Value));
        }
        for (bool changed = true; changed;)
        {
            changed = false;
            foreach (var name in defs.Keys.ToList())
            {
                var (def, lane, mask, _) = defs[name];
                // each use inside a cast back to the def's lanes whose expression names only the set's locals of those lanes
                bool kept = true;
                for (int at = Code.Word(text, name, def.Index + def.Length); at >= 0 && kept; at = Code.Word(text, name, at + name.Length))
                    kept = casts.Any(c => c.Open < at && at < c.Close && c.Mask == mask && c.Lane == lane
                        && Combination(text.Substring(c.Open + 1, c.Close - c.Open - 1), mask, n => defs.TryGetValue(n, out var d) && d.Mask == mask && d.Lane == lane));
                if (!kept) { defs.Remove(name); changed = true; }
            }
        }
        if (defs.Count == 0) return text;
        // the casts whose expression names a local of the set and the definitions' casts, last first: earlier positions stand
        var edits = new List<(int Start, int End, string Text)>();
        foreach (var c in casts)
        {
            string inner = text.Substring(c.Open + 1, c.Close - c.Open - 1);
            if (Regex.Matches(inner, @"\b__\w+\b").Cast<Match>().Any(m => defs.ContainsKey(m.Value)))
                edits.Add((c.Start, c.Close + 1, inner.Replace(c.Mask + ".AndNot(", c.Lane + ".AndNot(")));
        }
        // a definition's casts dropped around their expressions (which may hold casts of their own, edited apart)
        foreach (var d in defs.Values)
            foreach (var (start, open, close) in d.Casts)
            {
                edits.Add((start, open + 1, ""));
                edits.Add((close, close + 1, ""));
            }
        foreach (var (start, end, edit) in edits.OrderByDescending(e => e.Start)) text = text.Substring(0, start) + edit + text.Substring(end);
        return text;
    }

    /// <summary>An expression of mask locals alone (<paramref name="local"/>), combined by <c>&amp; | ~</c> and <paramref name="mask"/>'s AndNot.</summary>
    private static bool Combination(string expression, string mask, System.Func<string, bool> local) =>
        Regex.Replace(expression.Replace(mask + ".AndNot(", "("), @"\b__\w+\b", m => local(m.Value) ? " " : "?") is var rest
        && Regex.IsMatch(rest, @"^[\s&|~(),]*$");

    /// <summary>A mask local: <c>var __m0 = LB.As&lt;LSB, sbyte&gt;(...) | ...;</c> (groups: indent, name, expression).</summary>
    private static readonly Regex MaskLocal = new(@"(?m)^([ \t]*)var (__m\w+) = (.*);$");

    /// <summary>A cast between a lane type and its integer lanes: <c>LSB.As&lt;LB, byte&gt;(</c> (groups: from, to).</summary>
    private static readonly Regex CastBack = new(@"\b(" + LaneName + @")\.As<(" + LaneName + @"), (?:" + LaneTypes + @")>\(");

    /// <summary>
    /// Each and of a mask with the negation of another (<c>m &amp; ~n</c>, <c>~n &amp; m</c>) in a step's
    /// <paramref name="text"/> as the lane member <c>L.AndNot(m, n)</c> (shape 11, lane-kernel.md). Through the lane
    /// structs the operator <c>~</c> returns a temporary the operator <c>&amp;</c> takes, and the JIT forms and-not only
    /// within one tree: the not was a compare of all ones and a xor before the and (SSE's <c>pcmpeqd; pxor; pand</c>),
    /// where the emitted loop has one <c>pandn</c> (Wake and Rage 1.1-1.2x, which kept their loops for it). The lanes are
    /// the negated operand's (a cast's, a local's), else the other's; an and of nots and a mask (<c>~a &amp; ~b &amp; m</c>)
    /// is two of them, an and in parentheses joining the and around it; a <c>~</c> of anything else (a not that no and
    /// takes, an and of something that binds tighter) stays as written.
    /// </summary>
    private static string AndNots(string text, EquatableArray<string> columns)
    {
        if (text.IndexOf('~') < 0) return text;
        // a negation in parentheses of its own (the kernel's text writes (~x)): the operand alone, ~ binding tighter than &
        for (int at = text.IndexOf("(~", System.StringComparison.Ordinal); at >= 0; at = text.IndexOf("(~", at + 1, System.StringComparison.Ordinal))
            if ((at == 0 || !(char.IsLetterOrDigit(text[at - 1]) || text[at - 1] is '_' or '>'))
                && OperandEnd(text, at + 2) is var close and >= 0 && close < text.Length && text[close] == ')')
                text = text.Substring(0, at) + text.Substring(at + 1, close - at - 1) + text.Substring(close + 1);
        // an and of operands in parentheses where nothing around binds tighter than &: its operands join the and around
        // it (the vectors' form writes (~a & ~b) & m, whose m must reach both nots)
        for (int at = text.IndexOf('('); at >= 0; at = text.IndexOf('(', at + 1))
            if ((at == 0 || !(char.IsLetterOrDigit(text[at - 1]) || text[at - 1] is '_' or '>')) && Starts(text, at)
                && CloseOf(text, at) is var close and >= 0 && Ends(text, close + 1) && OnlyAnds(text.Substring(at + 1, close - at - 1)))
            {
                text = text.Substring(0, at) + text.Substring(at + 1, close - at - 1) + text.Substring(close + 1);
                at--; // a parenthesis right inside it now stands at at
            }
        var locals = new Dictionary<string, string>();
        foreach (Match local in LocalLine.Matches(text))
            if (TypeOf(local.Groups[2].Value, columns, locals) is { } t) locals[local.Groups[1].Value] = t;
        for (bool changed = true; changed;)
        {
            changed = false;
            for (int at = text.IndexOf('~'); at >= 0 && !changed; at = text.IndexOf('~', at + 1))
            {
                int end = OperandEnd(text, at + 1); // ~n: n from at + 1 to end
                if (end < 0) continue;
                string negated = text.Substring(at + 1, end - at - 1);
                string? Lanes(string other) =>
                    (TypeOf(negated, columns, locals) ?? TypeOf(other, columns, locals)) is { } type && LaneOf(type) is { Length: > 0 } lane ? lane : null;
                // ~n & m, m no negation, first: ~a & ~b & m is AndNot(AndNot(m, b), a), two and-nots, where the and of the
                // two nots first (m & ~n below) would leave the not of ~a standing
                if (Starts(text, at) && end + 4 <= text.Length && text.Substring(end, 3) == " & " && text[end + 3] != '~'
                    && OperandEnd(text, end + 3) is var after and >= 0 && Ends(text, after)
                    && Lanes(text.Substring(end + 3, after - end - 3)) is { } right)
                {
                    text = text.Substring(0, at) + $"{right}.AndNot({text.Substring(end + 3, after - end - 3)}, {negated})" + text.Substring(after);
                    changed = true;
                }
                // m & ~n: nothing that binds tighter than & on m's left or on ~n's right
                else if (at >= 4 && text.Substring(at - 3, 3) == " & " && Ends(text, end)
                    && OperandStart(text, at - 4) is var start and >= 0 && Starts(text, start)
                    && Lanes(text.Substring(start, at - 3 - start)) is { } left)
                {
                    text = text.Substring(0, start) + $"{left}.AndNot({text.Substring(start, at - 3 - start)}, {negated})" + text.Substring(end);
                    changed = true;
                }
            }
        }
        return text;

        // nothing that binds tighter than & before the operand starting at k: an open parenthesis, a comma, =, |, ^, &
        static bool Starts(string text, int k)
        {
            while (k > 0 && text[k - 1] == ' ') k--;
            return k == 0 || text[k - 1] is '(' or ',' or '=' or '|' or '^' or '&' or '\n';
        }
        // nothing that binds tighter than & after the operand ending at k
        static bool Ends(string text, int k)
        {
            while (k < text.Length && text[k] == ' ') k++;
            return k == text.Length || text[k] is ')' or ',' or ';' or '|' or '^' or '&';
        }
        // operands (names, calls, negations, parentheses) joined by & alone
        static bool OnlyAnds(string inner)
        {
            for (int k = 0, depth = 0; k < inner.Length; k++)
                if (inner[k] == '(') depth++;
                else if (inner[k] == ')') depth--;
                else if (depth > 0) continue;
                else if (inner[k] == '<' && inner.IndexOf('>', k) is var close and > 0 && TypeArgumentList.IsMatch(inner.Substring(k, close - k + 1))) k = close;
                else if (!(char.IsLetterOrDigit(inner[k]) || inner[k] is '_' or '.' or '~' or '&' or ' ')) return false;
            return inner.Length > 0;
        }
    }

    /// <summary>
    /// The end (exclusive) of the operand of a step's text starting at <paramref name="k"/>: a parenthesized expression, or
    /// a name with its type arguments and call (<c>LB.As&lt;LSB, sbyte&gt;(x)</c>, <c>__m0</c>); -1 for anything else.
    /// </summary>
    private static int OperandEnd(string text, int k)
    {
        if (k >= text.Length) return -1;
        if (text[k] == '(') return CloseOf(text, k) is var close and >= 0 ? close + 1 : -1;
        int at = k;
        while (at < text.Length && (char.IsLetterOrDigit(text[at]) || text[at] is '_' or '.')) at++;
        if (at == k) return -1;
        if (at < text.Length && text[at] == '<')
        {
            int close = text.IndexOf('>', at);
            if (close < 0 || !TypeArgumentList.IsMatch(text.Substring(at, close - at + 1))) return -1;
            at = close + 1;
        }
        if (at < text.Length && text[at] == '(') return CloseOf(text, at) is var call and >= 0 ? call + 1 : -1;
        return at;
    }

    /// <summary>
    /// The start of the operand of a step's text ending at <paramref name="k"/> (its last character), as
    /// <see cref="OperandEnd"/> reads one, a negation before it included; -1 for anything else.
    /// </summary>
    private static int OperandStart(string text, int k)
    {
        if (k < 0) return -1;
        int at = k;
        if (text[at] == ')')
        {
            for (int depth = 0; at >= 0; at--)
                if (text[at] == ')') depth++;
                else if (text[at] == '(' && --depth == 0) break;
            if (at < 0) return -1;
            at--; // before the parenthesis: a call's name, or nothing
            if (at >= 0 && text[at] == '>')
            {
                int open = text.LastIndexOf('<', at);
                if (open < 0 || !TypeArgumentList.IsMatch(text.Substring(open, at - open + 1))) return -1;
                at = open - 1;
            }
        }
        while (at >= 0 && (char.IsLetterOrDigit(text[at]) || text[at] is '_' or '.')) at--;
        if (at >= 0 && text[at] == '~') at--;
        return at == k ? -1 : at + 1;
    }

    /// <summary>A type argument list of a step's text: <c>&lt;LSB, sbyte&gt;</c>.</summary>
    private static readonly Regex TypeArgumentList = new(@"^<[\w, ]+>$");

    /// <summary>The index of the parenthesis closing the one at <paramref name="open"/>, or -1.</summary>
    private static int CloseOf(string text, int open)
    {
        int depth = 0;
        for (int k = open; k < text.Length; k++)
            if (text[k] == '(') depth++;
            else if (text[k] == ')' && --depth == 0) return k;
        return -1;
    }

    /// <summary>
    /// The lanes' type (float, int, long) of an expression of the kernel's text or the lane types, by the first token that
    /// tells it: a lane member, a broadcast, a cast, a comparison, a column, a uniform or a local of the step.
    /// </summary>
    private static string? TypeOf(string expr, EquatableArray<string> columns, Dictionary<string, string> locals)
    {
        var token = TypeToken.Match(expr);
        if (!token.Success) return null;
        if (token.Groups["to"].Success) return token.Groups["to"].Value;
        if (token.Groups["convert"].Success) return token.Groups["convert"].Value == "Int32" ? "int" : "float";
        if (token.Groups["lane"].Success) return TypeOfLane(token.Groups["lane"].Value);
        // a field of another type than its column (shape 10): its local reinterprets the column's lanes (var __c1_1 = As<int, float>(__s1_1))
        if (token.Groups["column"].Success && locals.TryGetValue(token.Value, out var field)) return field;
        if (token.Groups["column"].Success)
            return int.Parse(token.Groups["column"].Value) is var c && c >= 1 && c <= columns.Length ? columns[c - 1] : null;
        if (token.Groups["local"].Success) return locals.TryGetValue(token.Groups["local"].Value, out var t) ? t : null;
        return token.Groups["type"].Value;
    }

    private const string V = Kernel.V;
    private const string SelectCall = V + ".ConditionalSelect(";

    private static readonly Regex TypeToken = new(
        @"(?:\b" + LaneName + @"|" + Regex.Escape(V) + @")\.ConvertTo(?<convert>Int32|Single)\b|\b" + LaneName + @"\.As<" + LaneName + @", (?<to>\w+)>|\b(?<lane>" + LaneName + @")\." +
        "|" + Regex.Escape(V) + @"\.As<\w+, (?<type>\w+)>|" + Regex.Escape(V) + @"\.(?:Create|GreaterThan|LessThan|GreaterThanOrEqual|LessThanOrEqual|Equals)<(?<type>\w+)>" +
        "|" + Regex.Escape(V) + @"<(?<type>\w+)>\.|" + Regex.Escape(V) + @"\.LoadUnsafe\(ref e(?<column>\d+)|\b__c(?<column>\d+)_\d+\b|\b(?<local>__\w+)\b");

    /// <summary>A comparison of the kernel's text: its operator and its lanes' type.</summary>
    private static readonly Regex Compare = new(Regex.Escape(V) + @"\.(GreaterThan|LessThan|GreaterThanOrEqual|LessThanOrEqual|Equals)<(\w+)>\(");

    /// <summary>A mask's cast between float and int lanes: from, to.</summary>
    private static readonly Regex MaskCast = new(Regex.Escape(V) + @"\.As<(" + LaneTypes + "), (" + LaneTypes + @")>\(");

    /// <summary>A local of a step's statements and its value (a mask of one comparison when <see cref="Comparison"/> reads it).</summary>
    private static readonly Regex MaskLine = new(@"^([ \t]*)var (__\w+) = (.+);$");
    private static readonly Regex LocalLine = new(@"(?m)^[ \t]*var (__\w+) = (.+);$");
    private static readonly Regex Operands = new(@"\b__\w+\b");

    /// <summary>A call's name up to its open parenthesis: a member of the kernel's vector type, its type arguments.</summary>
    private static readonly Regex CallName = new(@"^\u0001[\w.]+(?:<[\w, ]+>)?\($");

    /// <summary>A broadcast of a literal of the kernel's text: its type and the literal (Min / Max take it in the call).</summary>
    private static readonly Regex LiteralBroadcast = new(@"^" + Regex.Escape(V) + @"\.Create<(float|int|double)>\((-?(?:\d+\.?\d*|\.\d+)(?:[eE][+-]?\d+)?[fFdD]?)\)$");

    /// <summary><paramref name="x"/> without the parentheses around all of it (the kernel's <c>(__a1_1 + __c1_0)</c>).</summary>
    private static string Bare(string x) => x.Length > 1 && x[0] == '(' && Arguments(x, 0) is [var inner] && inner.Length == x.Length - 2 ? inner : x;

    /// <summary>The arguments of the call whose open parenthesis is at <paramref name="open"/>, split at its own commas.</summary>
    private static List<string>? Arguments(string text, int open)
    {
        var args = new List<string>();
        int depth = 0, start = open + 1;
        for (int k = open; k < text.Length; k++)
            switch (text[k])
            {
                case '(': depth++; break;
                // a type's arguments (As<int, float>): their comma is not the call's
                case '<' when k > 0 && char.IsLetterOrDigit(text[k - 1]) && TypeArguments.Match(text, k) is { Success: true } types: k += types.Length - 1; break;
                case ',' when depth == 1: args.Add(text.Substring(start, k - start).Trim()); start = k + 1; break;
                case ')' when --depth == 0: args.Add(text.Substring(start, k - start).Trim()); return args;
            }
        return null;
    }

    private static readonly Regex TypeArguments = new(@"\G<[\w.:, ]+>");

    /// <summary>Kernel's quotient of int lanes by a divisor that is no power of two (<c>LaneMath.Quotient</c>, by a constant <c>QuotientBy</c>, through doubles).</summary>
    private static readonly Regex Quotient = new(@"global::EasyEcs\.LaneMath\.Quotient(By)?\(");

    private static readonly Regex Widen = new(Regex.Escape(Kernel.V) + @"\.Widen(Lower|Upper)\(");
    private static readonly Regex AccumulatorMinMax = new(Regex.Escape(Kernel.V) + @"\.(Min|Max)\((__a\d+_\d+(?:_\d+)?), ");
    private static readonly Regex EqualsMask = new(@"(?m)^[ \t]*var (__m\d+) = " + Regex.Escape(Kernel.V) + @"\.Equals<int>\(");
    private static readonly Regex SumSelect = new(@"^[ \t]*(__a\d+_\d+) = " + Regex.Escape(Kernel.V) + @"\.ConditionalSelect\((__m\d+), .*\);$");

    /// <summary>A sum's operand that is one term: a local, or a parenthesized or called expression.</summary>
    private static readonly Regex Operand = new(@"^(?:__\w+|\(.*\)|[\w.<>]+\(.*\))$");

    /// <summary>A <c>Maybe&lt;T&gt;</c>'s lanes in the setup (<c>ref int __r1 = ref ...Unsafe.As&lt;Shield, int&gt;(ref m1.Lanes);</c>): its index, lanes' type, component.</summary>
    private static readonly Regex OptionalLine = new(@"^ref (int|float) __r(\d+) = ref global::System\.Runtime\.CompilerServices\.Unsafe\.As<([\w.:<>, ]+), \1>\(ref m\2\.Lanes\);$");

    /// <summary>The mask of a <c>Maybe&lt;T&gt;</c>'s rows in the setup (<c>var __z1 = m1.RowMask;</c>).</summary>
    private static readonly Regex RowMaskLine = new(@"^var __z(\d+) = m\1\.RowMask;$");

    /// <summary>A <c>Maybe&lt;T&gt;</c>'s presence of a vector's rows as a lane mask: its name and the bits.</summary>
    private static readonly Regex PresenceLine = new(@"(?m)^[ \t]*var (__has\d+) = global::EasyEcs\.Interleaved\.Lanes32" + Regex.Escape(Kernel.LanesForm) + @"\((m\d+\.Present\(i\)), 0\);\r?\n?");

    /// <summary>A load of a <c>Maybe&lt;T&gt;</c>'s lanes (row 0 of zeros for a table without it).</summary>
    private static readonly Regex OptionalLoad = new(Regex.Escape(Kernel.V) + @"\.LoadUnsafe\(ref __r(\d+), \(nuint\)i & __z\1\)");

    private static readonly Regex UniformLine = new(@"^var (__u\d+) = " + Regex.Escape(Kernel.V) + @"\.Create<(" + LaneTypes + @")>\((.+)\);$");

    /// <summary>
    /// A local of Execute's scope the uniforms read through, a field path: a reference (<c>ref readonly T __p3 = ref s3.Value;</c>)
    /// or a parameter's value (<c>var __p2 = x2;</c>).
    /// </summary>
    private static readonly Regex AliasLine = new(@"^(?:ref readonly [\w.:<>, ]+ (__p\d+) = ref|var (__p\d+) =) ([\w.]+);$");

    /// <summary>What a uniform's value may not name: another line of the setup, the row, a column.</summary>
    private static readonly Regex UniformNames = new(@"\b(?:__\w+|i|e\d+)\b");

    private static readonly Regex PassSelect = new(Regex.Escape(Kernel.V) + @"\.ConditionalSelect\((?:" + Regex.Escape(Kernel.V) + @"\.As<(\w+), (" + LaneTypes + @")>\(__pass\)|__pass), ");
    private static readonly Regex RowsLoad = new(@"global::EasyEcs\.Interleaved\.Rows" + Regex.Escape(Kernel.LanesForm) + @"\(ref e(\d+), i, (\d+)\)");
    private static readonly Regex LaneLoad = new(Regex.Escape(Kernel.V) + @"\.LoadUnsafe\(ref e(\d+), \(nuint\)i\)");
    private static readonly Regex LaneStore = new(@"(?m)^([ \t]*)" + Regex.Escape(Kernel.V) + @"\.StoreUnsafe\((.*), ref e(\d+), \(nuint\)i\);$");

    /// <summary>A load of a column's second vector of a row vector's 8-byte lanes beside 4-byte ones (<c>(nuint)i + (nuint)V&lt;long&gt;.Count</c>): its column, its lanes.</summary>
    private static readonly Regex LaneLoadAfter = new(Regex.Escape(Kernel.V) + @"\.LoadUnsafe\(ref e(\d+), \(nuint\)i \+ \(nuint\)" + Regex.Escape(Kernel.V) + @"<(\w+)>\.Count\)");

    /// <summary>The store of that second vector: indent, value, column, lanes.</summary>
    private static readonly Regex LaneStoreAfter = new(@"(?m)^([ \t]*)" + Regex.Escape(Kernel.V) + @"\.StoreUnsafe\((.*), ref e(\d+), \(nuint\)i \+ \(nuint\)" + Regex.Escape(Kernel.V) + @"<(\w+)>\.Count\);$");

    /// <summary>Lanes of zeros (<c>V&lt;byte&gt;.Zero</c>): their type.</summary>
    private static readonly Regex LaneZero = new(Regex.Escape(Kernel.V) + @"<(\w+)>\.Zero\b");

    /// <summary>
    /// A value of +0 bits (shape 14): a zero literal of no sign, cast or not, in parentheses or unchecked or not
    /// (<c>(byte)0</c>, <c>unchecked((byte)(0))</c>, <c>((byte)(0))</c>, <c>0f</c>, <c>(float)0</c>), <c>default</c>,
    /// <c>false</c>; never <c>-0f</c>.
    /// </summary>
    private static bool IsZeroLiteral(string value) => ZeroLiteral.IsMatch(Peeled(value, null, out _));

    /// <summary>
    /// A uniform of narrow lanes whose value is an integer literal (shapes 16 and 19), however it is spelled (Kernel.Narrow's
    /// <c>unchecked((byte)(0))</c> and <c>unchecked((byte)(-3))</c>, a constant's <c>(byte)0</c> or <c>(sbyte)-3</c>,
    /// <c>((short)(-32768))</c>, a minus over a cast <c>-(sbyte)3</c>), in the one spelling of a narrow constant: the value
    /// in the lanes' own range, <c>(byte)0</c> as <see cref="LaneZero"/> and <see cref="ZeroOfType"/> write it, a negative
    /// one <c>(sbyte)(-3)</c> (its sign in parentheses: Tidy reads <c>(sbyte)-3</c> as a parenthesized name minus 3), so a
    /// value the step names twice is one constant <c>__kN</c> (Tint's zero, Wake's) and no constant needs
    /// <c>unchecked</c>. Every cast peeled is to the uniform's own type and each minus an integer negation, and wrapping
    /// to the type commutes with negation, so the value is the digits negated as often as peeled, wrapped once. Null for
    /// all bits set (-1, <c>(byte)255</c>: kept a uniform), any other value and lanes of 4 or 8 bytes.
    /// </summary>
    private static string? NarrowUniformLiteral(Uniform u)
    {
        // All bits set (-1, (byte)255) stays a uniform: the JIT rematerializes an all-ones constant in the loop
        // (vpcmpeqd ymm, ymm, ymm a vector under AVX2 and SSE) where it keeps the uniform's broadcast in a register
        // (FlagLanes' SignedVector, Steady's lean == -1: 3.5-6.2 % slower under AVX2, lane-kernel.md "Shape 19").
        if (NarrowValue(u, out int bits) is not { } value || value == (1L << bits) - 1) return null;
        if (u.Type is "sbyte" or "short" && value >= 1L << (bits - 1)) value -= 1L << bits;
        return value < 0 ? $"({u.Type})({value})" : $"({u.Type}){value}";
    }

    /// <summary>A narrow uniform of all bits set (-1, <c>(byte)255</c>), which <see cref="NarrowUniformLiteral"/> keeps.</summary>
    private static bool IsAllBitsSet(Uniform u) => NarrowValue(u, out int bits) is { } value && value == (1L << bits) - 1;

    /// <summary>
    /// The value of a uniform of narrow lanes that is an integer literal, wrapped to its bits (0 to 2^bits - 1), whatever
    /// its spelling (<see cref="Peeled"/>); null for any other value and for lanes of 4 or 8 bytes.
    /// </summary>
    private static long? NarrowValue(Uniform u, out int bits)
    {
        bits = u.Type switch { "byte" or "sbyte" => 8, "ushort" or "short" => 16, _ => 0 };
        if (bits == 0) return null;
        string v = Peeled(u.Value, u.Type, out bool negated);
        if (!Digits.IsMatch(v) || !uint.TryParse(v, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out uint n))
            return null;
        return (negated ? -(long)n : n) & ((1L << bits) - 1);
    }

    /// <summary>
    /// <paramref name="value"/> with its parentheses, <c>unchecked</c> and casts peeled: casts to any lane type when
    /// <paramref name="castTo"/> is null (a zero stays zero through each), else only casts to that type and unary minuses
    /// too, <paramref name="negated"/> whether an odd number of them was (a zero test peels none: <c>-0f</c> is no +0).
    /// The one reading of a literal's spellings, for <see cref="IsZeroLiteral"/> and <see cref="NarrowUniformLiteral"/>.
    /// </summary>
    private static string Peeled(string value, string? castTo, out bool negated)
    {
        string v = value.Trim();
        negated = false;
        while (true)
        {
            if (v.StartsWith("unchecked(", System.StringComparison.Ordinal) && CloseOf(v, "unchecked".Length) == v.Length - 1)
                v = v.Substring("unchecked(".Length, v.Length - "unchecked(".Length - 1);
            else if (Bare(v) is var inner && inner != v) v = inner;
            else if (castTo == null && ZeroCast.Match(v) is { Success: true } cast) v = v.Substring(cast.Length);
            else if (castTo != null && v.StartsWith($"({castTo})", System.StringComparison.Ordinal) && v.Length > castTo.Length + 2)
                v = v.Substring(castTo.Length + 2).TrimStart();
            else if (castTo != null && v.Length > 1 && v[0] == '-' && v[1] != '-')
            {
                v = v.Substring(1).TrimStart();
                negated = !negated;
            }
            else return v;
        }
    }

    /// <summary>A literal of no sign and no suffix (<see cref="NarrowUniformLiteral"/>).</summary>
    private static readonly Regex Digits = new(@"^\d+$");

    /// <summary>A zero literal once its parentheses, unchecked and casts are peeled (<see cref="IsZeroLiteral"/>).</summary>
    private static readonly Regex ZeroLiteral = new(@"^(?:0+(?:\.0*)?|\.0+)(?:[eE][+-]?\d+)?[fFdDmMlLuU]*$|^default(?:\(\w+\))?$|^false$");

    /// <summary>A cast to a lane type in front of a value (<see cref="IsZeroLiteral"/>).</summary>
    private static readonly Regex ZeroCast = new(@"^\((?:" + LaneTypes + @"|uint|ulong|bool)\)(?=[\w(.])");

    /// <summary>A broadcast of the kernel's text, its value a zero when <see cref="IsZeroLiteral"/>, or its lanes' <c>Zero</c>: their type.</summary>
    private static readonly Regex ZeroBroadcast = new(
        "^" + Regex.Escape(V) + @"\.Create<(" + LaneTypes + @")>\((.+)\)$|^" + Regex.Escape(V) + @"<(" + LaneTypes + @")>\.Zero$");

    /// <summary>The zero literal a broadcast of <paramref name="type"/>'s lanes takes (a constant <c>__kN</c> of the walk).</summary>
    private static string ZeroOfType(string type) => type switch
    {
        "float" => "0f", "double" => "0d", "long" => "0L", "int" => "0", _ => $"({type})0",
    };

    /// <summary>A literal of narrow lanes: cast to their type, in unchecked where it wraps.</summary>
    private const string NarrowLiteral = @"(?:unchecked\(\((?:byte|sbyte|ushort|short)\)-?\d+\)|\((?:byte|sbyte|ushort|short)\)(?:-?\d+|\(-\d+\)))";
    /// <summary>
    /// The index vectors an interleaved load or store of <paramref name="fields"/> fields takes (<c>LaneShuffle</c>: two
    /// for two fields, six for three, four for four), each a constant of the walk's lanes <paramref name="lane"/>.
    /// </summary>
    private static string Shuffles(string lane, string op, string fields) => string.Join(", ",
        "ABCDEF".Substring(0, fields switch { "2" => 2, "3" => 6, _ => 4 }).Select(k => $"{lane}.Shuffle(global::EasyEcs.LaneShuffle.{op}{fields}{k})"));

    /// <summary>
    /// Whether <c>LaneKernel.RunInterleaved</c> runs a width: 512 bits, 256 with AVX2, 128 on ARM64 (its
    /// <c>InterleavedWidths</c>), as intrinsics the JIT's importer reads as constants.
    /// </summary>
    private const string InterleavedWidths = "global::System.Runtime.Intrinsics.Vector512.IsHardwareAccelerated || global::System.Runtime.Intrinsics.Vector256.IsHardwareAccelerated && "
        + "global::System.Runtime.Intrinsics.X86.Avx2.IsSupported || global::System.Runtime.Intrinsics.Arm.AdvSimd.Arm64.IsSupported";

    /// <summary>Interleaved's load of a component of several fields: its fields' count, its column, its out arguments.</summary>
    private static readonly Regex InterleavedLoad = new(@"global::EasyEcs\.Interleaved\.Load([234])\(ref e(\d+), \(nuint\)i, ((?:out " + Regex.Escape(Kernel.V) + @"<\w+> __[cs]\d+_\d+(?:, )?)+)\)");
    private static readonly Regex InterleavedOut = new(@"out " + Regex.Escape(Kernel.V) + @"<\w+> ");


    /// <summary>Interleaved's store of a component of several fields: its indent, fields' count, values, column.</summary>
    private static readonly Regex InterleavedStore = new(@"(?m)^([ \t]*)global::EasyEcs\.Interleaved\.Store([234])\((.*), ref e(\d+), \(nuint\)i\);$");
    private static readonly Regex LaneCreate = new(Regex.Escape(Kernel.V) + @"\.Create<(\w+)>\(");

    /// <summary>The vector of ones a <c>++</c> or <c>--</c> adds (<c>Vector&lt;int&gt;.One</c>).</summary>
    private static readonly Regex LaneOne = new(Regex.Escape(Kernel.V) + @"<(\w+)>\.One\b");

    /// <summary>The lanes' indices a kept row adds to its row (<c>Vector&lt;int&gt;.Indices</c>).</summary>
    private static readonly Regex LaneIndices = new(Regex.Escape(Kernel.V) + @"<(\w+)>\.Indices\b");

    /// <summary>A constant vector of a step: a literal's broadcast or a named constant's (<c>float.Epsilon</c>).</summary>
    private static readonly Regex LaneConstant = new(@"\b" + LaneName + @"\.Create\((?<p>\()?-?(?:\d+\.?\d*|\.\d+)(?:[eE][+-]?\d+)?[fFdDmMuUlL]*(?(p)\))\)|\b" + LaneName
        + @"\.Create\((?:float|int|long|double)\.[A-Za-z]\w*\)|\b" + LaneName + @"\.Create\(" + NarrowLiteral + @"\)|\bL[FIDL]\.Shuffle\(global::EasyEcs\.LaneShuffle\.\w+\)|\bL[FI]\.Spread\(\d+\)|\bLI\.Indices\b");

    /// <summary>What a step may name: the lane operations, its locals, columns and passing lanes, literals.</summary>
    private static readonly Regex StepTokens = new(
        @"\bL[FIDL]\.Shuffle\(global::EasyEcs\.LaneShuffle\.\w+\)|\bL[FI]\.Spread\(\d+\)|\b" + LaneName + @"\.(?:(?:Load|Store)[234]?\b|LoadRows\b|Create|Keep<M>|Select(?:GreaterThan|EqualEither|Equal|Passing)?|AddWherePassing|GreaterThan|Equal|AndNot|As<"
        + LaneName + @", (?:" + LaneTypes + @")>|AddSaturate|SubtractSaturate|Shift(?:Left|RightLogical|RightArithmetic)|Count\b)|\bm\d+\.Present\b|\bLF\.Sqrt|\bLL\.Create|\bL[FD]\.(?:Min|Max)Constant|\bL[FD]\.(?:FusedMultiplyAdd|MultiplyAddEstimate)|\b"
        + LaneName + @"\.(?:Min|Max)|\bL[FI]\.AddWhere(?:Equal|GreaterThan)|\b" + LaneName + @"\.(?:Subtract|Increment|Decrement)Where(?:Equal|GreaterThan)|\bL[IL]\.Widen(?:Lower|Upper)<LL>|\bLF\.ConvertToInt32<LI>|\bLI\.ConvertToSingle<LF>|\bLI\.Quotient(?:By)?\b|\bLI\.Indices\b|\(int\)i\b|\b(?:var|ref|out|i|word|pass\w*|e\d+|__\w+|unchecked)\b|\((?:byte|sbyte|ushort|short)\)|\b(?:float|int)\.[A-Za-z]\w*|(?<![\w.])(?:\d+\.?\d*|\.\d+)(?:[eE][+-]?\d+)?[fFdDmMuUlL]*");

    /// <summary>
    /// A masked step's text with each <c>Keep&lt;M&gt;(pass, word, i, value, old)</c> as its value: the whole run's. With
    /// <paramref name="typeArguments"/> (lanes of another size than 4) a type argument list's commas
    /// (<c>LUS.As&lt;LS, short&gt;(x)</c>) are not Keep's; over 4-byte lanes they still are, so a masked word whose kept
    /// value is a cast keeps its loops there (Grade's: its masked walk spilled its constants under SSE and its Widths
    /// stayed a call per word, 1.14-1.18x the emitted loops: lane-kernel.md, "Shape 8").
    /// </summary>
    private static string Unkept(string text, bool typeArguments)
    {
        const string keep = ".Keep<M>(";
        for (int at = text.IndexOf(keep, System.StringComparison.Ordinal); at >= 2; at = text.IndexOf(keep, System.StringComparison.Ordinal))
        {
            int start = at - 1, open = at + keep.Length - 1; // the lane type's name before it (LF, LSB, ...)
            while (start > 0 && char.IsLetter(text[start - 1])) start--;
            var commas = new List<int>();
            int depth = 0, angles = 0, close = -1; // angles: a type argument list's (As<LS, short>), whose commas are not Keep's
            for (int k = open; k < text.Length && close < 0; k++)
                switch (text[k])
                {
                    case '(': depth++; break;
                    case ')': if (--depth == 0) close = k; break;
                    case '<' when typeArguments && char.IsLetterOrDigit(text[k - 1]): angles++; break;
                    case '>' when angles > 0: angles--; break;
                    case ',' when depth == 1 && angles == 0: commas.Add(k); break;
                }
            if (close < 0 || commas.Count != 4) return "";
            text = text.Substring(0, start) + text.Substring(commas[2] + 2, commas[3] - commas[2] - 2) + text.Substring(close + 1);
        }
        return text;
    }

    /// <summary>
    /// The walk of a step's <paramref name="text"/> over one width (<c>ILaneWalk4.Walk</c>'s body): the uniforms and
    /// constants broadcast before its loop (the JIT leaves a broadcast written in the loop there once the loop holds many
    /// vector locals, and a constant in memory where its CSE declines it: lane-kernel.md, package F), then the vectors
    /// from <c>i</c> to <c>end</c>, a masked word's vectors with no passing row skipped.
    /// </summary>
    private static string WalkText(LaneStep step)
    {
        var (text, uniforms, constants, masked) = (step.Text, step.Uniforms, step.Constants, step.Masked);
        var walk = new StringBuilder();
        // a reduction folds a width's accumulators only when its loop ran (the emitted loops' guard): no identity folded more
        if (step.Fold.Length > 0) walk.Append("if (i >= end) return;\n").Append(step.Prologue);
        foreach (var u in uniforms) walk.Append($"var {u.Name} = {LaneOf(u.Type)}.Create(this.{u.Name});\n");
        for (int k = 0; k < constants.Count; k++) walk.Append($"var __k{k} = {constants[k]};\n");
        // a kept row's row: a running vector of each lane's row, stepped by the lanes' count after each vector, where a
        // broadcast of i plus the lanes' indices cost each vector a broadcast from a register (lane-kernel.md, "Shape 23")
        string? rowStart = step.Kept != null && KeptRow.Match(text) is { Success: true } row ? row.Value : null;
        if (rowStart != null)
        {
            text = text.Replace(rowStart, "__row");
            walk.Append($"var __rowStep = LI.Create({Driving(step.Size)}.Count);\n");
        }
        string paired = PairedLoop(step with { Text = text }, rowStart);
        walk.Append(paired.Length > 0 || rowStart == null ? paired : $"var __row = {rowStart};\n");
        // a kept row's paired loop takes every vector, its odd one first (the runners' ends are whole vectors of the
        // width): no loop after it (PairedLoop)
        if (rowStart != null && paired.Length > 0 && !masked) return ColumnLocals(walk.Append(FoldText(step)).ToString());
        walk.Append($"for (; i < end; i += {Driving(step.Size)}.Count)\n{{\n");
        if (masked && step.Size == 4)
        {
            walk.Append("    if (!global::EasyEcs.LaneKernel.Lanes<LI, M>(word, i, out var pass)) continue;\n");
            if (Names(text, "passF")) walk.Append("    var passF = LI.As<LF, float>(pass);\n");
        }
        else if (masked)
        {
            // lanes of another size (shape 8): the passing lanes as the mask's lanes, cast to each other lane type the step names
            string mask = MaskType(step.Size), lane = LaneOf(mask);
            walk.Append($"    if (!global::EasyEcs.LaneKernel.LanesOf<{lane}, {mask}, M>(word, i, out var pass)) continue;\n");
            foreach (var type in LaneTypes.Split('|'))
            {
                string other = LaneOf(type);
                if (type != mask && Names(text, "pass" + other.Substring(1)))
                    walk.Append($"    var pass{other.Substring(1)} = {lane}.As<{other}, {type}>(pass);\n");
            }
        }
        foreach (var line in text.Split('\n')) if (line.Length > 0) walk.Append("    ").Append(line).Append('\n');
        if (rowStart != null) walk.Append("    __row += __rowStep;\n");
        walk.Append("}\n").Append(FoldText(step));
        return ColumnLocals(walk.ToString());
    }

    /// <summary>
    /// The walk's column refs read once into ref locals before its loop (<c>ref var e1 = ref this.e1;</c>), while the
    /// walk stays within <see cref="InlinedLocals"/>. Read through <c>this</c> in the loop, each was a load a vector: the
    /// walk's struct lives in memory (the runner passes it by reference) and a store through a column may write it, so
    /// the JIT reloads every field after each store (Rage's masked words at 256 bits, lane-kernel.md "Shape 26").
    /// </summary>
    private static string ColumnLocals(string walk)
    {
        var columns = new SortedSet<string>(System.StringComparer.Ordinal);
        foreach (Match m in ColumnRef.Matches(walk)) columns.Add(m.Groups[1].Value);
        if (columns.Count == 0 || Locals(walk) + columns.Count > InlinedLocals) return walk;
        var refs = new StringBuilder();
        foreach (var e in columns) refs.Append($"ref var {e} = ref this.{e};\n");
        return refs.Append(walk).ToString();
    }

    /// <summary>A column of the walk's struct a load or store names (<c>ref e1</c>).</summary>
    private static readonly Regex ColumnRef = new(@"\bref (e\d+)\b");

    /// <summary>
    /// The walk's fold: <see cref="LaneStep.Fold"/>, a paired kept row's two sets folded together (<see cref="TwoSets"/>).
    /// </summary>
    private static string FoldText(LaneStep step) =>
        step.Kept != null && step.Paired && step.Chains is { } chains && TwoSets(step.Fold, chains) is { } twoSets ? twoSets : step.Fold;

    /// <summary>
    /// A kept row's fold (<c>LF.KeptRow(__a2_0, LI.As&lt;LF, float&gt;(__a2_1), true, out float __key)</c>) of the two
    /// sets of its key and row (<c>__a2_0b</c>, <c>__a2_1b</c>: the second set walked the run's odd vector and first half,
    /// the first its second half, <see cref="PairedLoop"/>): <c>KeptRow</c> of both sets, which combines them lane by lane
    /// by the tree's own step (the better key, a tie to the lower row, as the method keeps the earlier row) before the one
    /// fold, the code the emitted loops' fold runs too (lane-kernel.md, "Shape 24"). Null when the fold is not one KeptRow
    /// of <paramref name="chains"/>' key and row.
    /// </summary>
    private static string? TwoSets(string fold, IReadOnlyList<Chain> chains)
    {
        if (chains.Count != 2) return null;
        string key = chains[0].Name, row = chains[1].Name;
        var call = new Regex($@"\b(L[FIL]\.KeptRow\()({key}), ((?:LI\.As<L[FIL], \w+>\()?)({row})(\)?), ");
        return call.Matches(fold).Count == 1 ? call.Replace(fold, "$1$2, $3$4$5, $2b, $3$4b$5, ") : null;
    }

    /// <summary>A kept row's row in the step: the walk's row plus the lanes' indices (<c>LI.Create((int)i) + __k0</c>).</summary>
    private static readonly Regex KeptRow = new(@"LI\.Create\(\(int\)i\) \+ __k\d+");

    /// <summary>A kept row's accumulators in its prologue (<c>var __a2_0 = LI.Create(...)</c>: the key, then the row).</summary>
    private static readonly Regex KeptAccumulator = new(@"\bvar (__a\d+_\d+) = ");

    /// <summary>
    /// A float reduction's loop of two vectors per iteration (<see cref="LaneStep.Paired"/>), before the walk's loop of
    /// one: the step, then the step again into a second set of the chains' accumulators (<c>__a1_0b</c>, each started at
    /// its first's value), the two sets combined after it (a sum added, a Min / Max of the two). It is the emitted
    /// loops' paired loop over the lane types (<c>SystemGenerator.Paired</c>): the same vectors into the same sets, so
    /// a float sum's lanes add in the same order. The chain of a float add (3-4 cycles a vector) halves; the vector left
    /// runs the loop of one.
    /// </summary>
    private static string PairedLoop(LaneStep step, string? rowStart = null)
    {
        static string Indented(string text, string indent) => string.Concat(text.Split('\n').Where(l => l.Length > 0).Select(l => indent + l + "\n"));
        if (!step.Paired || step.Chains is not { Count: > 0 } chains) return "";
        var paired = new StringBuilder();
        if (step.Kept != null && rowStart != null)
        {
            // a kept row: the second set walks the run's odd vector, if it has one, then its first half at i, the first set
            // its second half at __h (TwoSets folds them by key, then row); each set's running row (__rowb, __row) starts
            // at its half. The pairs take every vector, so the walk has no loop after them: the vector left after the
            // pairs was a loop whose selects, each with its own compare (the JIT shares none in a block so cold), it
            // lowered to pblendvb under SSE4.1, which takes XMM0, the running row's register in the paired loop, so the loop stored and reloaded
            // it each pair (lane-kernel.md, "Shape 24"). The second half assigns the first half's locals instead of
            // declaring its own: Roslyn gives every local of disjoint scopes a slot of its own (FindNearest's two sets
            // declared past InlinedLocals; lane-kernel.md, "Shape 23")
            string earlier = Regex.Replace(step.Text, @"\b__row\b", "__rowb"), later = Regex.Replace(step.Text, @"\bi\b", "__h");
            later = Regex.Replace(Regex.Replace(later, @"\bout var (\w+)", "out $1"), @"(?<![\w.])var (\w+) = ", "$1 = ");
            foreach (var chain in chains)
            {
                string name = chain.Name;
                earlier = Regex.Replace(earlier, $@"\b{name}\b", name + "b");
                paired.Append($"var {name}b = {name};\n");
            }
            paired.Append($"var __rowb = {rowStart};\n");
            paired.Append("if (((end - i) / LF.Count & 1) != 0)\n{\n").Append(Indented(earlier, "    ")).Append("    __rowb += __rowStep;\n    i += LF.Count;\n}\n");
            paired.Append("nint __h = i + (end - i) / 2;\n");
            paired.Append($"var __row = {Regex.Replace(rowStart, @"\bi\b", "__h")};\n");
            paired.Append("for (nint __half = __h; i < __half; i += LF.Count, __h += LF.Count)\n{\n");
            paired.Append(Indented(earlier, "    ")).Append(Indented(later, "    "));
            paired.Append("    __rowb += __rowStep;\n    __row += __rowStep;\n}\n");
            return paired.ToString();
        }
        string one = Indented(step.Text, "        "), two = one;
        foreach (var chain in chains)
        {
            string name = chain.Name;
            two = Regex.Replace(two, $@"\b{name}\b", name + "b");
            paired.Append($"var {name}b = {name};\n");
        }
        string loop = "for (nint last = end - 2 * LF.Count; i <= last; i += LF.Count)\n{\n"
            + "    {\n" + one + "    }\n" + "    i += LF.Count;\n" + "    {\n" + two + "    }\n}\n", combines = "";
        foreach (var chain in chains)
        {
            if (chain.Op is not { } op) continue; // a kept row's second set is folded with the first (FoldText)
            combines += $"{chain.Name} = {op.Step("LF", chain.Name, chain.Name + "b")};\n"; // (a chained Min / Max is of floats)
        }
        return paired + ReduceOp.PairOf(chains, "end", "LF.Count", loop, combines);
    }

    /// <summary>
    /// The lane operations of a step's walk: each lane member it names (a load, a store, a kept write), each operator,
    /// each constant and uniform it broadcasts; a paired loop's step again and its combines (<see cref="PairedLoop"/>; a
    /// loop's own counting is not a lane operation). The JIT imports each as an inlinee, with temporaries of its own, at
    /// each width and each call site of the runner the walk is inlined into, so they measure what the walk takes of the
    /// runner's locals.
    /// </summary>
    internal static int LaneOperations(LaneStep step)
    {
        if (step.Vectors is { } vectors) return System.Math.Max(LaneOperations(step with { Vectors = null }), LaneOperations(vectors)); // one form a width
        int step1 = LaneOperation.Matches(step.Text).Count;
        int paired = step.Paired && step.Chains is { } chains ? step1 + chains.Count : 0;
        string fold = FoldText(step);
        return step1 + paired + LaneOperation.Matches(step.Prologue + fold).Count + (FoldWeight - 1) * Across.Matches(fold).Count
            + step.Constants.Count + step.Uniforms.Count;
    }

    private static readonly Regex LaneOperation = new(@"\b" + LaneName + @"\.\w+|[+\-*/&|^~]");

    // A Min / Max fold (LF.MinAcross) is one lane member and four inlinees: the lane type's, then LaneKernel's at 512,
    // 256 and 128 bits, each with temporaries of its own. Counted as one, KernelBenchmark's Spread (a float Min and Max
    // into a Reduce<T>) took the inlined walk and its parallel runner reached the JIT's 512 locals at the 128-bit width
    // (lane-kernel.md, "Shape 24").
    private const int FoldWeight = 4;
    private static readonly Regex Across = new(@"\b" + LaneName + @"\.(?:MinAcross\(|MaxAcross\(|Across<)");



    /// <summary>
    /// The most lane operations (<see cref="LaneOperations"/>) of a whole run's walk the runner inlines (Core's
    /// <c>LaneKernel.RunInlined</c>) instead of calling it once per run (<c>LaneKernel.Run</c>, a <c>NoInlining</c> walk), with
    /// at most <see cref="InlinedWalkComponents"/> components. The call costs about 20 cycles a run where the job is over
    /// 16 bytes (passed on the stack: Haul, 2-5 % of a 1,000-row run). A walk inlined lands in the runner at three
    /// widths, and every inlined lane operation brings temporaries: past the edge the runner reaches the 512 locals the JIT inlines into one method ("too many locals") or its time budget, and lane
    /// operations, the walk itself or the scalar tail stay calls. Measured over a sweep of flat methods of 1 to 9
    /// components (lane-kernel.md, package F, "The call per run"): with AVX-512 the first call appears at 21 operations
    /// for 5 and 6 components (23-25 for 1 to 4), at 17 for 7 to 9; with 256 bits at 26 and more; under SSE4.1 none.
    /// The sweep ran with three call sites of Execute in the runner, which has one now: the edge lies further out.
    /// </summary>
    internal const int InlinedWalkOperations = 16;

    /// <summary>
    /// The most components of a job whose walk the runner inlines (<see cref="InlinedWalkOperations"/>): each adds its
    /// column's refs, span and stamp at each call site, and from 7 the runner leaves its scalar tail or lane operations as
    /// calls with the smallest walk.
    /// </summary>
    internal const int InlinedWalkComponents = 6;

    /// <summary>Whether the runner inlines the whole run's walk of <paramref name="step"/> over <paramref name="components"/> components.</summary>
    internal static bool InlinesWalk(LaneStep step, int components) =>
        components <= InlinedWalkComponents && LaneOperations(step) <= InlinedWalkOperations;

    /// <summary>
    /// The run of a flat job in Execute: its column refs and uniforms in the walk's struct (<c>__Lanes</c>, a member of
    /// the job written with the whole run's Execute), Core's LaneKernel over it, and <c>i</c> where its vectors stopped
    /// (whole rows), from which Execute runs the method.
    /// </summary>
    private static void EmitLanes(StringBuilder sb, StringBuilder members, LaneStep step, Kernel.Code simd, string[] components, string indent, bool masked,
        IReadOnlyList<Scoped> targets, string type = "__Lanes")
    {
        var named = Enumerable.Range(1, components.Length).Where(k => Names(step.Text, $"e{k}")).ToList();
        const string unsafeType = "global::System.Runtime.CompilerServices.Unsafe";
        var held = (step.Targets ?? []).Select(t => targets.First(s => s.Name == t)).ToList();
        // a caller's number or bool: an inlined walk holds its value and hands it back (LaneKernel.RunFlatFolding); a walk
        // that is a call takes a copy by reference, or the rows after its last vector updated the run's local in memory
        var copied = held.Where(t => t.Name[0] == 'l' && !t.Parameter.Contains("global::")).Select(t => t.Name).ToList();
        bool inlines = InlinesWalk(step, components.Length), folding = copied.Count > 0 && inlines && !masked && step is { Size: 4, Interleaves: false, Passing: null };
        // a Maybe<T>'s lanes and the mask of their rows, and its column (Execute's MaybeColumn: the presence bits a vector
        // reads, a tag's too), each as the step names it
        var optionals = (step.Optionals ?? []).Where(o => Names(step.Text, $"__r{o.Index}")).ToList();
        var columns = targets.Where(s => s.Name.StartsWith("m", System.StringComparison.Ordinal) && Names(step.Text, s.Name + ".Present")).ToList();
        var fields = named.Select(k => $"e{k} = ref {unsafeType}.As<{components[k - 1]}, {simd.Columns[k - 1]}>(ref r{k})")
            .Concat(step.Uniforms.Select(u => $"{u.Name} = {u.Value}")).Concat(held.Select(t => $"{t.Name} = {(!copied.Contains(t.Name) ? t.Argument : folding ? t.Name : $"ref __{t.Name}")}"))
            .Concat(optionals.Select(o => $"__r{o.Index} = ref {unsafeType}.As<{o.Component}, {o.Lane}>(ref m{o.Index}.Lanes), __z{o.Index} = (nint)m{o.Index}.RowMask"))
            .Concat(columns.Select(c => $"{c.Name} = {c.Name}")).Concat((step.Kept ?? []).Select(k => $"{k.Name} = ref __{k.Name}"));
        string lanes = $"{string.Concat((folding ? [] : copied).Select(l => $"var __{l} = {l}; "))}var __lanes = new {type} {{ {string.Join(", ", fields)} }};\n";
        string back = string.Concat(copied.Select(l => folding ? $" {l} = __lanes.{l};" : $" {l} = __{l};"));
        // a kept row: the row the walk keeps (-1 for none), its holder read from the run's entities once the vectors are done
        foreach (var k in step.Kept ?? []) sb.Append($"{indent}int __{k.Name} = -1;\n");
        string inlined = inlines ? "Inlined" : "";
        string sized = step.Size == 4 ? "" : step.Size.ToString(System.Globalization.CultureInfo.InvariantCulture);
        string run = step.Interleaves ? (masked ? $"RunInterleavedMasked{sized}(ref __lanes, pass, rows)" : $"RunInterleaved{inlined}{sized}(ref __lanes, rows)")
            : masked ? $"RunMasked{sized}(ref __lanes, pass, rows)"
            : step.Size != 4 ? $"Run{inlined}{sized}(ref __lanes, rows)"
            : step.Fields > 1 ? $"RunFlat{(folding ? "Folding" : inlined)}(ref __lanes, rows * {step.Fields}, {step.Fields}) / {step.Fields}" // lanes, back to whole rows
            : step.SumsFloats ? $"RunVectorT{(folding ? "Folding" : inlined)}(ref __lanes, rows)" // a float sum: the emitted loops' widths, their order
            : folding ? "RunFlatFolding(ref __lanes, rows, 1)"
            : $"Run{inlined}(ref __lanes, rows)";
        // a long run whose vectors may write nothing: LaneKernel.RunSkipping, a call, beside the walk of every vector
        if (step.Passing != null && !masked)
            run = step.Fields > 1 ? $"Skips(rows * {step.Fields}) ? global::EasyEcs.LaneKernel.RunSkipping(ref __lanes, rows * {step.Fields}, {step.Fields}) / {step.Fields} : global::EasyEcs.LaneKernel.{run}"
                : $"Skips(rows) ? global::EasyEcs.LaneKernel.RunSkipping(ref __lanes, rows, 1) : global::EasyEcs.LaneKernel.{run}";
        if (step.Interleaves)
            // only where a width runs: the walk's struct takes the run's partial results by reference, and where no width
            // runs (x64 without AVX2) every row is the method's, which then updated a result in memory every row
            // (ReduceBenchmark's Bounds 1.1-1.5x under DOTNET_EnableAVX2=0) where the emitted loops' rows keep it in
            // registers. The condition is the intrinsics themselves, constants the importer folds, so the branch is never
            // imported there: behind a property (a call, inlined only later) the local was address-exposed all the same
            sb.Append($"{indent}nint i = 0;\n{indent}if ({InterleavedWidths})\n{indent}{{\n{indent}    {lanes}{indent}    i = global::EasyEcs.LaneKernel.{run};{back}\n{indent}}}\n");
        else sb.Append($"{indent}{lanes}{indent}nint i = global::EasyEcs.LaneKernel.{run};{back}\n");
        foreach (var k in step.Kept ?? []) sb.Append($"{indent}if (__{k.Name} >= 0) {k.Write}\n");
        if (masked && type == "__Lanes") return; // the whole run's walk, which Execute's first form declared
        // the walk's lane types: float, int and long lanes; or those of one other size (shape 8) and its mask's
        string walkSize = step.Size.ToString(System.Globalization.CultureInfo.InvariantCulture);
        string types = step.Size switch { 1 => "LB, LSB, M", 2 => "LUS, LS, M", 8 => "LD, LL, M", _ => "LF, LI, LL, M" };
        members.Append($"\n        private ref struct {type} : global::EasyEcs.ILaneWalk{walkSize}{(step.Passing == null ? "" : ", global::EasyEcs.ILaneSkips4")}{(step.Vectors == null ? "" : $", global::EasyEcs.ILaneForms{walkSize}")}\n        {{\n");
        foreach (int k in named) members.Append($"            public ref {simd.Columns[k - 1]} e{k};\n");
        foreach (var u in step.Uniforms) members.Append($"            public {u.Type} {u.Name};\n");
        foreach (var t in held) members.Append($"            public {(folding && copied.Contains(t.Name) ? t.Parameter.Substring(4) : t.Parameter)};\n"); // a partial result the fold writes, by reference (folding: itself)
        foreach (var o in optionals) members.Append($"            public ref {o.Lane} __r{o.Index};\n            public nint __z{o.Index};\n");
        foreach (var c in columns) members.Append($"            public {c.Parameter.Substring(3)};\n"); // "in global::EasyEcs.MaybeColumn<T> m1"
        foreach (var k in step.Kept ?? []) members.Append($"            public ref int {k.Name};\n"); // a kept row's row, by reference
        const string inline = "\n            [global::System.Runtime.CompilerServices.MethodImpl(global::System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]\n";
        if (step.Passing != null)
        {
            members.Append(inline).Append("            nint global::EasyEcs.ILaneSkips4.Passing<LF, LI, LL>(nint i, nint end)\n            {\n");
            Indented(members, "                ", step.Passing);
            members.Append("            }\n");
        }
        members.Append(inline).Append($"            void global::EasyEcs.ILaneWalk{walkSize}.Walk<{types}>(nint i, nint end, ulong word)");
        if (step.Vectors == null)
        {
            members.Append("\n            {\n");
            Indented(members, "                ", WalkText(step));
            members.Append("            }\n        }\n");
            return;
        }
        // a select under masks combined: the tree of selects at 512 bits (mask registers), the masks as vectors at the
        // other widths (WithVectors); a method per form (ILaneForms4), the width's chosen by Core's LaneKernel.Forms. A
        // narrow step comparing unsigned lanes in order more than otherwise takes the trees wherever AVX512VL gives those
        // compares a mask register at every width (UnsignedForms: no VEX form, so as vectors each was a vpmovm2b; shape 26)
        string treesText = WalkText(step);
        string forms = step.Size is 1 or 2 && MostlyUnsigned(treesText) ? "UnsignedForms" : "Forms";
        members.Append($" =>\n                global::EasyEcs.LaneKernel.{forms}{sized}<{type}, {types}>(ref this, i, end, word);\n");
        foreach (var (name, trees) in new[] { ("Trees", true), ("Vectors", false) })
        {
            members.Append(inline).Append($"            void global::EasyEcs.ILaneForms{walkSize}.{name}<{types}>(nint i, nint end, ulong word)\n            {{\n");
            Indented(members, "                ", trees ? treesText : WalkText(step.Vectors!));
            members.Append("            }\n");
        }
        members.Append("        }\n");
    }
}
