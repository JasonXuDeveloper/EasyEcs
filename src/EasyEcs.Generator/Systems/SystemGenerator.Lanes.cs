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
    internal sealed record LaneStep(string Text, int Fields, bool Masked, IReadOnlyList<Uniform> Uniforms, IReadOnlyList<string> Constants,
        string Prologue = "", string Fold = "", IReadOnlyList<string>? Targets = null);

    /// <summary>A uniform scalar of the run: the step's name for its broadcast, its lane type (float or int), its C# in Execute.</summary>
    internal readonly record struct Uniform(string Name, string Type, string Value);

    /// <summary>
    /// The lane kernel's step of <paramref name="simd"/>, or null when the job is not flat. Flat is the shape the kernel
    /// measured level on (KernelBenchmark's Integrate, two rounds, 0 B):
    /// <list type="bullet">
    /// <item>lanes of 4 bytes, float or int, of components of one field (or a flat loop over several, each alike);</item>
    /// <item>straight-line lane arithmetic (<c>+ - * / &amp; | ^ ~</c>, unary <c>-</c>) of the row's loads and constants
    /// (the ones a <c>++</c> or <c>--</c> adds among them):
    /// no condition (a mask kept across statements), no other call;</item>
    /// <item>no structural change, record, bail, gather, draw, lookup prefetch, streamed column, wide or interleaved
    /// component;</item>
    /// <item>a reduction of a whole run's rows into int (or widened long) accumulators: sums, Min / Max, a sum under one
    /// equality (<c>AddWhereEqual</c>); its accumulators declared before the walk's loop, folded after it into the
    /// partial results the walk holds by reference. A float reduction (its chains paired, <c>Code.Chains</c>), a kept row
    /// and a masked word's reduction keep the loops;</item>
    /// <item>constants and uniform scalars of float or int (a singleton's dt, a parameter's value) as its only setup, each
    /// broadcast before the walk's loop.</item>
    /// </list>
    /// Masked words take the step when their text is the whole run's with each write kept by the passing lanes.
    /// </summary>
    internal static LaneStep? LaneStepOf(Kernel.Code? simd)
    {
        if (simd is not { Size: 4, Bails: false, VectorTail: false, Gathers: false, Draws: false,
                Wide: null, Statics.Length: 0, Pairs: false, IndexTop: 0, Cold: null, Streams: false }
            || simd.StructuralChanges.Length > 0 || simd.Chains.Length > 0 || simd.Prefetched.Length > 0) return null;
        var uniforms = new List<Uniform>();
        var constants = new List<string>();
        bool reduces = simd.Fold.Length > 0; // (its Restore runs only at a bail, which a lane job has not)
        if (simd.Flat is { } flat)
            return !reduces && StepText(flat.Setup, flat.Body + flat.Stores, simd.Columns, uniforms, constants, null) is { } text
                ? Fits(new(text, flat.Fields, false, uniforms, constants)) : null;
        if (simd.Interleaves || simd.FlatOnly) return null;
        var accumulators = reduces ? new Dictionary<string, string>() : null;
        if (StepText(simd.Setup, simd.Body + simd.Stores, simd.Columns, uniforms, constants, accumulators) is not { } whole) return null;
        // a masked word's reduction keeps its loops: its accumulators keep the lanes that do not pass, another text
        if (accumulators != null)
            return Reduction(simd.Setup, simd.Fold, accumulators) is var (prologue, fold, targets)
                ? Fits(new(whole, 1, false, uniforms, constants, prologue, fold, targets)) : null;
        var maskedConstants = new List<string>();
        if (!simd.MaskedScalar && StepText(simd.Setup, simd.MaskedBody + simd.MaskedStores, simd.Columns, [], maskedConstants, null) is { } masked
            && Unkept(masked) == whole && Fits(new(masked, 1, true, uniforms, maskedConstants)) is { } maskedStep) return maskedStep;
        return Fits(new(whole, 1, false, uniforms, constants));
    }

    /// <summary><paramref name="step"/> when its walk stays within the IL locals the JIT inlines (into each width's Walk), else null.</summary>
    private static LaneStep? Fits(LaneStep step) => Locals(WalkText(step)) <= InlinedLocals ? step : null;

    /// <summary>
    /// A reduction's walk around its loop: the setup's identity and accumulator lines as the prologue (each accumulator a
    /// broadcast of its lanes), the fold over the lane types, and the partial results it writes; null when the fold
    /// names anything but its accumulators, their lanes and the run's partial results (<c>l1</c>) or singletons
    /// (<c>s1</c>): a kept row's fold reads the run's entities, a variable's sum is a local of the method.
    /// </summary>
    private static (string Prologue, string Fold, IReadOnlyList<string> Targets)? Reduction(string setup, string fold, Dictionary<string, string> accumulators)
    {
        var prologue = new StringBuilder();
        foreach (var line in setup.Split('\n'))
        {
            if (Identity.IsMatch(line)) prologue.Append(line).Append('\n');
            else if (AccumulatorLine.Match(line) is { Success: true } acc)
                prologue.Append($"var {acc.Groups[1].Value} = {LaneOf(acc.Groups[2].Value)}.Create({acc.Groups[3].Value});\n");
        }
        // each accumulator's lanes: their horizontal sum, lane j (a Min / Max folded lane by lane), their count
        fold = LaneSum.Replace(fold, m => accumulators.TryGetValue(m.Groups[1].Value, out var lane) ? $"{lane}.Sum({m.Groups[1].Value})" : m.Value);
        fold = LaneElement.Replace(fold, m => accumulators.TryGetValue(m.Groups[1].Value, out var lane) ? $"{lane}.Element({m.Groups[1].Value}, {m.Groups[2].Value})" : m.Value);
        fold = LaneCount.Replace(fold, m => LaneOf(m.Groups[1].Value) is { Length: > 0 } lane ? lane + ".Count" : m.Value);
        if (fold.IndexOf('\u0001') >= 0 || FoldTokens.Replace(fold, " ").Trim().Length > 0
            || ReductionTokens.Replace(prologue.ToString(), " ").Trim().Length > 0) return null;
        return (prologue.ToString(), fold, Target.Matches(fold).Cast<Match>().Select(m => m.Value).Distinct().ToList());
    }

    /// <summary>The lane type of a reduction's accumulator, a broadcast or a ++'s ones: LF, LI, LL (int lanes widened); else none.</summary>
    private static string LaneOf(string type) => type switch { "float" => "LF", "int" => "LI", "long" => "LL", _ => "" };

    /// <summary>A reduction's identity in its setup (<c>var __id1 = global::Tally.Identity;</c>).</summary>
    private static readonly Regex Identity = new(@"^var __id\d+ = [^\u0001;]+;$");

    /// <summary>A reduction's accumulator in its setup: its name, its lanes (int, or long: int lanes widened), its first value.</summary>
    private static readonly Regex AccumulatorLine = new(@"^var (__a\d+_\d+(?:_\d+)?) = " + Regex.Escape(Kernel.V) + @"\.Create<(int|long)>\(([^\u0001]+)\);$");

    private static readonly Regex LaneSum = new(Regex.Escape(Kernel.V) + @"\.Sum\((__a\d+_\d+(?:_\d+)?)\)");
    private static readonly Regex LaneElement = new(@"\b(__a\d+_\d+(?:_\d+)?)\[([^\[\]]+)\]");
    private static readonly Regex LaneCount = new(Regex.Escape(Kernel.V) + @"<(\w+)>\.Count");

    /// <summary>The partial results a fold writes: a run's <c>Reduce&lt;T&gt;</c> local, a singleton's running total.</summary>
    private static readonly Regex Target = new(@"(?<![\w.])[ls]\d+\b");

    /// <summary>
    /// What a reduction's identity and accumulators may name: types, the identity and its fields, literals; nothing of
    /// the run (the walk's scope is its struct): no column, row or field of the job.
    /// </summary>
    private static readonly Regex ReductionTokens = new(
        @"\bglobal::[\w.:]+(?:<[\w.:<>, ]+>)?|\bL[FIL]\.Create\b|\b__(?:id|a)\d+(?:_\d+)*\b|\.\w+|\b(?:var|int|long|uint|ulong|float|double)\b|(?<![\w.])\d+[lLuU]*|[\s()=;,\-]");

    /// <summary>What a fold may name: types, the lane folds and their loop, the accumulators, the partial results and their fields.</summary>
    private static readonly Regex FoldTokens = new(
        @"\bglobal::[\w.:]+(?:<[\w.:<>, ]+>)?|\bL[FIL]\.(?:Sum|Element|Count)\b|\b__(?:a\d+(?:_\d+)*|j|v)\b|(?<![\w.])[ls]\d+\b|\.\w+|\b(?:for|var|int|long|uint|ulong|float|double|unchecked|default)\b|(?<![\w.])\d+[lLuU]*|[\s(){}=;,\-+<>?:]");

    /// <summary>
    /// <paramref name="text"/>, a loop's statements over <c>Kernel.V</c>, as a step's over the lane types, its setup's
    /// uniform scalars added to <paramref name="uniforms"/> and its constant vectors to <paramref name="constants"/> (each
    /// named <c>__k</c> and its index in the text); null when it reads anything else. With <paramref name="accumulators"/>
    /// a reduction's accumulators are its setup's too (each by its lane type, filled in): the step writes them as sums,
    /// Min / Max and a sum under one equality.
    /// </summary>
    private static string? StepText(string setup, string text, EquatableArray<string> columns, List<Uniform> uniforms, List<string> constants,
        Dictionary<string, string>? accumulators)
    {
        var aliases = new Dictionary<string, string>();
        foreach (var line in setup.Split('\n'))
        {
            if (line.Length == 0) continue;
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
        bool lanes = true; // every lane float or int (LF, LI), and long only for a reduction's widened accumulators (LL)
        string Lane(string type)
        {
            if (type is "float" or "int" || type == "long" && accumulators != null) return LaneOf(type);
            lanes = false;
            return "";
        }
        if (accumulators is { Count: > 0 }) text = Accumulated(text, accumulators);
        string Column(string k) => int.Parse(k) is var c && c >= 1 && c <= columns.Length ? Lane(columns[c - 1]) : Lane("");
        text = PassSelect.Replace(text, m => m.Groups[1].Value is "float" ? "LF.Keep<M>(passF, " : "LI.Keep<M>(pass, ");
        text = LaneLoad.Replace(text, m => $"{Column(m.Groups[1].Value)}.Load(ref e{m.Groups[1].Value}, i)");
        text = LaneStore.Replace(text, m => $"{m.Groups[1].Value}{Column(m.Groups[3].Value)}.Store({m.Groups[2].Value}, ref e{m.Groups[3].Value}, i);");
        text = LaneCreate.Replace(text, m => $"{Lane(m.Groups[1].Value)}.Create(");
        // ++ and -- add a vector of ones: a constant of the step like a literal's broadcast (below)
        text = LaneOne.Replace(text, m => $"{Lane(m.Groups[1].Value)}.Create({(m.Groups[1].Value == "float" ? "1f" : m.Groups[1].Value == "long" ? "1L" : "1")})");
        if (!lanes || text.IndexOf('\u0001') >= 0 || Code.Word(text, "__pass") >= 0) return null;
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
                case ',' when depth == 1: args.Add(text.Substring(start, k - start).Trim()); start = k + 1; break;
                case ')' when --depth == 0: args.Add(text.Substring(start, k - start).Trim()); return args;
            }
        return null;
    }

    private static readonly Regex Widen = new(Regex.Escape(Kernel.V) + @"\.Widen(Lower|Upper)\(");
    private static readonly Regex AccumulatorMinMax = new(Regex.Escape(Kernel.V) + @"\.(Min|Max)\((__a\d+_\d+(?:_\d+)?), ");
    private static readonly Regex EqualsMask = new(@"(?m)^[ \t]*var (__m\d+) = " + Regex.Escape(Kernel.V) + @"\.Equals<int>\(");
    private static readonly Regex SumSelect = new(@"^[ \t]*(__a\d+_\d+) = " + Regex.Escape(Kernel.V) + @"\.ConditionalSelect\((__m\d+), .*\);$");

    /// <summary>A sum's operand that is one term: a local, or a parenthesized or called expression.</summary>
    private static readonly Regex Operand = new(@"^(?:__\w+|\(.*\)|[\w.<>]+\(.*\))$");

    private static readonly Regex UniformLine = new(@"^var (__u\d+) = " + Regex.Escape(Kernel.V) + @"\.Create<(float|int)>\((.+)\);$");

    /// <summary>
    /// A local of Execute's scope the uniforms read through, a field path: a reference (<c>ref readonly T __p3 = ref s3.Value;</c>)
    /// or a parameter's value (<c>var __p2 = x2;</c>).
    /// </summary>
    private static readonly Regex AliasLine = new(@"^(?:ref readonly [\w.:<>, ]+ (__p\d+) = ref|var (__p\d+) =) ([\w.]+);$");

    /// <summary>What a uniform's value may not name: another line of the setup, the row, a column.</summary>
    private static readonly Regex UniformNames = new(@"\b(?:__\w+|i|e\d+)\b");

    private static readonly Regex PassSelect = new(Regex.Escape(Kernel.V) + @"\.ConditionalSelect\((?:" + Regex.Escape(Kernel.V) + @"\.As<int, (float|int)>\(__pass\)|__pass), ");
    private static readonly Regex LaneLoad = new(Regex.Escape(Kernel.V) + @"\.LoadUnsafe\(ref e(\d+), \(nuint\)i\)");
    private static readonly Regex LaneStore = new(@"(?m)^([ \t]*)" + Regex.Escape(Kernel.V) + @"\.StoreUnsafe\((.*), ref e(\d+), \(nuint\)i\);$");
    private static readonly Regex LaneCreate = new(Regex.Escape(Kernel.V) + @"\.Create<(\w+)>\(");

    /// <summary>The vector of ones a <c>++</c> or <c>--</c> adds (<c>Vector&lt;int&gt;.One</c>).</summary>
    private static readonly Regex LaneOne = new(Regex.Escape(Kernel.V) + @"<(\w+)>\.One\b");

    /// <summary>A constant vector of a step: a literal's broadcast or a named constant's (<c>float.Epsilon</c>).</summary>
    private static readonly Regex LaneConstant = new(@"\bL[FIL]\.Create\((?<p>\()?-?(?:\d+\.?\d*|\.\d+)(?:[eE][+-]?\d+)?[fFdDmMuUlL]*(?(p)\))\)|\bL[FIL]\.Create\((?:float|int|long)\.[A-Za-z]\w*\)");

    /// <summary>What a step may name: the lane operations, its locals, columns and passing lanes, literals.</summary>
    private static readonly Regex StepTokens = new(
        @"\bL[FI]\.(?:Load|Store|Create|Keep<M>)|\bLL\.Create|\bL[IL]\.(?:Min|Max|AddWhereEqual|Widen(?:Lower|Upper)<LL>)|\b(?:var|ref|i|pass|passF|e\d+|__\w+)\b|\b(?:float|int)\.[A-Za-z]\w*|(?<![\w.])(?:\d+\.?\d*|\.\d+)(?:[eE][+-]?\d+)?[fFdDmMuUlL]*");

    /// <summary>A masked step's text with each <c>Keep&lt;M&gt;(pass, value, old)</c> as its value: the whole run's.</summary>
    private static string Unkept(string text)
    {
        const string keep = ".Keep<M>(";
        for (int at = text.IndexOf(keep, System.StringComparison.Ordinal); at >= 2; at = text.IndexOf(keep, System.StringComparison.Ordinal))
        {
            int start = at - 2, open = at + keep.Length - 1;
            var commas = new List<int>();
            int depth = 0, close = -1;
            for (int k = open; k < text.Length && close < 0; k++)
                switch (text[k])
                {
                    case '(': depth++; break;
                    case ')': if (--depth == 0) close = k; break;
                    case ',' when depth == 1: commas.Add(k); break;
                }
            if (close < 0 || commas.Count != 2) return "";
            text = text.Substring(0, start) + text.Substring(commas[0] + 2, commas[1] - commas[0] - 2) + text.Substring(close + 1);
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
        foreach (var u in uniforms) walk.Append($"var {u.Name} = {(u.Type == "float" ? "LF" : "LI")}.Create(this.{u.Name});\n");
        for (int k = 0; k < constants.Count; k++) walk.Append($"var __k{k} = {constants[k]};\n");
        walk.Append("for (; i < end; i += LF.Count)\n{\n");
        if (masked)
        {
            walk.Append("    if (!global::EasyEcs.LaneKernel.Lanes<LI, M>(word, i, out var pass)) continue;\n");
            if (Names(text, "passF")) walk.Append("    var passF = LI.As<LF, float>(pass);\n");
        }
        foreach (var line in text.Split('\n')) if (line.Length > 0) walk.Append("    ").Append(line).Append('\n');
        walk.Append("}\n").Append(step.Fold);
        return walk.ToString();
    }

    /// <summary>
    /// The lane operations of a step's walk: each lane member it names (a load, a store, a kept write), each operator,
    /// each constant and uniform it broadcasts. The JIT imports each as an inlinee, with temporaries of its own, at each
    /// width and each call site of the runner the walk is inlined into, so they measure what the walk takes of the
    /// runner's locals.
    /// </summary>
    internal static int LaneOperations(LaneStep step) =>
        LaneOperation.Matches(step.Text + step.Prologue + step.Fold).Count + step.Constants.Count + step.Uniforms.Count;

    private static readonly Regex LaneOperation = new(@"\bL[FIL]\.\w+|[+\-*/&|^~]");

    /// <summary>
    /// The most lane operations (<see cref="LaneOperations"/>) of a whole run's walk the runner inlines (Core's
    /// <c>LaneKernel.RunInlined</c>) instead of calling it once per run (<c>LaneKernel.Run</c>, a <c>NoInlining</c> walk), with
    /// at most <see cref="InlinedWalkComponents"/> components. The call costs about 20 cycles a run where the job is over
    /// 16 bytes (passed on the stack: Haul, 2-5 % of a 1,000-row run). A walk inlined lands at each of the runner's three
    /// call sites of Execute, three widths each, and every inlined lane operation brings temporaries: past the edge the
    /// runner reaches the 512 locals the JIT inlines into one method ("too many locals") or its time budget, and lane
    /// operations, the walk itself or the scalar tail stay calls. Measured over a sweep of flat methods of 1 to 9
    /// components (lane-kernel.md, package F, "The call per run"): with AVX-512 the first call appears at 21 operations
    /// for 5 and 6 components (23-25 for 1 to 4), at 17 for 7 to 9; with 256 bits at 26 and more; under SSE4.1 none.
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
        IReadOnlyList<Scoped> targets)
    {
        var named = Enumerable.Range(1, components.Length).Where(k => Names(step.Text, $"e{k}")).ToList();
        const string unsafeType = "global::System.Runtime.CompilerServices.Unsafe";
        var held = (step.Targets ?? []).Select(t => targets.First(s => s.Name == t)).ToList();
        var fields = named.Select(k => $"e{k} = ref {unsafeType}.As<{components[k - 1]}, {simd.Columns[k - 1]}>(ref r{k})")
            .Concat(step.Uniforms.Select(u => $"{u.Name} = {u.Value}")).Concat(held.Select(t => $"{t.Name} = {t.Argument}"));
        sb.Append($"{indent}var __lanes = new __Lanes {{ {string.Join(", ", fields)} }};\n");
        string inlined = InlinesWalk(step, components.Length) ? "Inlined" : "";
        string run = masked ? "RunMasked(ref __lanes, pass, rows)"
            : step.Fields > 1 ? $"RunFlat{inlined}(ref __lanes, rows * {step.Fields}, {step.Fields}) / {step.Fields}" // lanes, back to whole rows
            : $"Run{inlined}(ref __lanes, rows)";
        sb.Append($"{indent}nint i = global::EasyEcs.LaneKernel.{run};\n");
        if (masked) return;
        members.Append("\n        private ref struct __Lanes : global::EasyEcs.ILaneWalk4\n        {\n");
        foreach (int k in named) members.Append($"            public ref {simd.Columns[k - 1]} e{k};\n");
        foreach (var u in step.Uniforms) members.Append($"            public {u.Type} {u.Name};\n");
        foreach (var t in held) members.Append($"            public {t.Parameter};\n"); // a partial result the fold writes, by reference
        members.Append("\n            [global::System.Runtime.CompilerServices.MethodImpl(global::System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]\n");
        members.Append("            void global::EasyEcs.ILaneWalk4.Walk<LF, LI, LL, M>(nint i, nint end, ulong word)\n            {\n");
        Indented(members, "                ", WalkText(step));
        members.Append("            }\n        }\n");
    }
}
