using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace EasyEcs.Generator;

// The loops of a job's Execute that Kernel translated (vector loops, flat loops, the vector tail), and where they go:
// into Execute itself while it stays within what the JIT inlines, else each into a method of the job of its own.
public sealed partial class SystemGenerator
{
    /// <summary>
    /// The most IL locals a method the runner inlines may declare: the JIT inlines no method that declares more
    /// (<c>MAX_INL_LCLS</c>, "too many locals"), <c>AggressiveInlining</c> or not, and then calls it for every row of
    /// runs and every 64-row word of a masked table. One number for every target: it is RyuJIT's implementation limit
    /// (<c>inline.h</c>, no target condition, the same in .NET 10 and main), and RyuJIT compiles x64 and ARM64, the
    /// JIT, ReadyToRun and Native AOT alike. It counts IL locals, which no SIMD width changes (a width's dead branch
    /// still declares its locals, so each width's loop is a method of its own). What the width changes is register
    /// pressure (16 ymm on AVX2, 32 zmm on AVX-512, 32 NEON registers): tuned per form, not here.
    /// </summary>
    internal const int InlinedLocals = 32;

    /// <summary>
    /// One loop of a job's Execute: it runs while <paramref name="Guard"/> holds and moves <c>i</c> (a vector form's
    /// rows, or the tail's last rows).
    /// </summary>
    /// <param name="Name">The name of its method when Execute is split (<see cref="EmitLoops"/>).</param>
    /// <param name="Guard">The condition it runs under (the width the hardware has, rows left for a vector).</param>
    /// <param name="Body">Its statements, unindented; they read and write <c>i</c>.</param>
    /// <param name="Tail">The vector tail: it declares its own column refs and leaves no rows (no <c>i</c> returned).</param>
    private sealed record Loop(string Name, string Guard, string Body, bool Tail = false);

    /// <summary>
    /// A name of Execute's scope a loop's method may need, as the parameter that takes it and the argument that passes
    /// it: the run's locals (a reduction's partial result <c>l2</c>, a Maybe's column <c>m3</c>, a Mut's <c>u1</c>...);
    /// <see cref="EmitLoops"/> adds the run itself (<c>entities</c>, <c>pass</c>, the column refs, <c>rows</c>, <c>i</c>).
    /// </summary>
    internal readonly record struct Scoped(string Name, string Parameter, string Argument);

    /// <summary>
    /// The loops of <paramref name="simd"/> in a job's Execute (from <c>sb</c>'s offset <paramref name="start"/>, its body
    /// so far). They stay in Execute while it declares at most <see cref="InlinedLocals"/> IL locals; past that, each
    /// loop moves into an <c>AggressiveInlining</c> method of the job (<paramref name="members"/>), which Execute calls
    /// where it ran the loop. The width the hardware lacks is removed when the JIT imports Execute, before it imports
    /// that width's method: each width's locals then count apart, the runner inlines Execute and Execute its loops,
    /// and no call is left in the code. Declared names that would push a loop's own method past the limit stay
    /// counted (<see cref="Locals"/>) but are not split further: no form of the generator's has one. The statements the
    /// caller appends for the rows left count too: <paramref name="left"/> when they declare locals of their own (a row
    /// test's and the stepped rows' 8 left PassRateBenchmark's Differ a call), else <paramref name="call"/> alone.
    /// </summary>
    /// <returns>Whether the masked words carry a reduction's lanes from word to word: the job gets <c>__FoldWords</c>
    /// (<see cref="FoldWordsText"/>), which its <c>FoldWords</c> calls; <paramref name="field"/> names the job's field
    /// of a parameter's partial result.</returns>
    private static bool EmitLoops(StringBuilder sb, StringBuilder members, Kernel.Code simd, string[] components, string indent, string call,
        bool masked, string? rows, IReadOnlyList<Scoped> scope, int start, IReadOnlyList<Scoped>? singletons = null, System.Func<int, string>? field = null, string? left = null)
    {
        // A flat job: one step over Core's lane types, the widths and masked words Core's (SystemGenerator.Lanes.cs); a
        // reduction's walk holds the partial results it folds into by reference: the run's locals, the job's singletons.
        var targets = singletons == null ? scope : scope.Concat(singletons).ToList();
        if (LaneStepOf(simd) is { } step && (!masked || step.Masked) && (step.Targets ?? []).All(t => targets.Any(s => s.Name == t)))
        {
            if (masked && FoldsWords(simd)) throw new System.InvalidOperationException("a masked word's reduction takes the emitted loops");
            EmitLanes(sb, members, step, simd, components, indent, masked, targets);
            return false;
        }
        // A flat loop of 2 or 4 fields beside a row's value spread over the row's lanes (shape 32: Wholes' Turn) walks the
        // flat step in whole runs; its masked words deinterleave (the flat loop's masked form is a whole value's), and
        // take the row loop's interleaved step, a walk of their own: through the emitted loops TurnHoles ran 8-18 %
        // slower at 1,000 rows than on the kernel. So do those of a flat loop with statements of some fields only.
        if (masked && simd is { Flat: { } spread, FlatOnly: false } && (spread.Partial || spread.Body.Contains(".Rows" + Kernel.LanesForm + "(") && LaneStepOf(simd) is { Masked: false })
            && LaneStepOf(simd with { Flat = null }) is { Masked: true, Interleaves: true } rowStep && (rowStep.Targets ?? []).All(t => targets.Any(s => s.Name == t)))
        {
            EmitLanes(sb, members, rowStep, simd, components, indent, masked, targets, "__MaskedLanes");
            return false;
        }
        var flat = masked && !MaskedFlat(simd) ? null : simd.Flat;
        string head = flat != null ? $"nint i = 0, lanes = rows * {flat.Fields}; // i counts lanes: {flat.Fields} per row\n" : "nint i = 0;\n";
        string after = flat != null ? $"i /= {flat.Fields}; // whole rows: the row the rows left start at\n" : "";
        var columns = new StringBuilder();
        for (int k = 1; k <= components.Length; k++)
            columns.Append($"ref {simd.Columns[k - 1]} e{k} = ref global::System.Runtime.CompilerServices.Unsafe.As<{components[k - 1]}, {simd.Columns[k - 1]}>(ref r{k});\n");
        var loops = flat != null ? FlatLoops(flat, simd, masked) : VectorLoops(simd, components, call, masked, rows, split: false);
        bool passMasks = masked && flat == null;
        // a masked word's reductions carried from word to word: their fields and the fold the runner calls once per table
        bool folds = masked && flat == null && FoldsWords(simd);
        var carriedWidths = loops.Where(l => !l.Tail && Names(l.Body, l.Name == "Loop512" ? "__wordsIn512" : "__words")).Select(l => l.Name == "Loop512").ToList();
        if (folds != carriedWidths.Count > 0 || folds && field == null) throw new System.InvalidOperationException("a masked word's carried lanes without their fold");
        if (folds) members.Append(FoldWordsText(simd, Carried(simd), carriedWidths, field!));
        var names = new List<Scoped> { new("entities", "in global::EasyEcs.EntitySpan entities", "in entities") };
        if (masked) names.Add(new("pass", "ulong pass", "pass"));
        for (int k = 1; k <= components.Length; k++) names.Add(new($"r{k}", $"ref {components[k - 1]} r{k}", $"ref r{k}"));
        names.Add(new("rows", "nint rows", "rows"));
        if (flat != null) names.Add(new("lanes", "nint lanes", "lanes"));
        names.Add(new("i", "nint i", "i"));
        names.AddRange(scope);
        // A run past the last-level cache streams the columns the method only writes (StreamingStores): a method of its
        // own, called once per run, so the loops below and what the runner inlines stay as they are.
        string streams = masked ? "" : StreamLoop(simd, flat, components, call, columns.ToString(), names, members);
        bool rests = simd.Bails && flat == null;
        head += streams + (rests ? Resting(call, masked, rows) : "");
        bool fromZero = streams.Length == 0 && (!rests || rows != null);
        loops = Tidied(loops, fromZero);
        if (!masked && flat == null) loops = PassMasks(loops, out _); // the vector tail's, which it always names
        // + the rows left (left, or the call alone), which Execute appends after the loops (a default owner is a temporary)
        string before = sb.ToString(start, sb.Length - start);
        string inline = Inline(loops);
        int locals = Locals(before + inline + (left ?? call));
        if (locals <= InlinedLocals)
        {
            // a masked loop's named pass masks (PassMasks) are one local each: written in place where they would split it
            if (passMasks && PassMasks(loops, out int added) is var named && added > 0 && locals + added <= InlinedLocals) inline = Inline(named);
            sb.Append(inline);
            return folds;
        }

        // Split: Execute keeps the run's setup and the rows left; each loop is a method of its own.
        if (flat == null)
        {
            loops = Tidied(VectorLoops(simd, components, call, masked, rows, split: true), fromZero);
            if (!masked) loops = PassMasks(loops, out _);
            else
                for (int k = 0; k < loops.Count; k++)
                    if (PassMasks(loops[k], out int added) is var named && added > 0
                        && Locals(columns.ToString() + loops[k].Body) + added <= InlinedLocals) loops[k] = named;
        }
        Indented(sb, indent, head);
        string prefix = masked ? "__Masked" : "__";
        foreach (var loop in loops)
        {
            string name = prefix + loop.Name;
            var used = Used(loop.Body, names);
            string arguments = string.Join(", ", used.Select(u => u.Argument));
            sb.Append(loop.Tail ? $"{indent}if ({loop.Guard}) {name}({arguments});\n" : $"{indent}if ({loop.Guard}) i = {name}({arguments});\n");
            members.Append("\n        [global::System.Runtime.CompilerServices.MethodImpl(global::System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]\n");
            members.Append($"        private {(loop.Tail ? "void" : "nint")} {name}({string.Join(", ", used.Select(u => u.Parameter))})\n        {{\n");
            const string inner = "            ";
            if (!loop.Tail)
                for (int k = 1; k <= components.Length; k++)
                    if (Names(loop.Body, $"e{k}")) members.Append(inner).Append(columns.ToString().Split('\n')[k - 1]).Append('\n');
            Indented(members, inner, loop.Body);
            if (!loop.Tail) members.Append($"{inner}return i;\n");
            members.Append("        }\n");
        }
        Indented(sb, indent, after);
        return folds;

        // The loops in Execute itself: the column refs, the run's head, each loop under its guard.
        string Inline(List<Loop> written)
        {
            var text = new StringBuilder();
            Indented(text, indent, columns.ToString() + head);
            foreach (var loop in written)
            {
                text.Append($"{indent}if ({loop.Guard})\n{indent}{{\n");
                Indented(text, indent + "    ", rests && !masked ? $"nint {OwnIndex} = i;\n{Regex.Replace(loop.Body, @"(?<![\w.])i\b", OwnIndex)}i = {OwnIndex};\n" : loop.Body);
                text.Append($"{indent}}}\n");
            }
            Indented(text, indent, after);
            return text.ToString();
        }
    }

    /// <summary>
    /// A masked loop's passing rows as a mask of each lane type its writes select by (<c>Vector.As&lt;int, float&gt;(__pass)</c>),
    /// named once per vector of rows (<c>__passF</c>) when two or more writes use it: the reinterpretation is free, the
    /// text repeated at every write is not. The local goes after the vector's test of <c>__pass</c> (a vector of rows that
    /// pass none skips it), or after the line declaring it where nothing tests it (the tail). The loops come written
    /// without them, so a loop past the locals the runner inlines keeps that text with no second translation, and each
    /// name adds one to <see cref="Locals"/> (<paramref name="added"/>), counted without counting the text again.
    /// </summary>
    private static List<Loop> PassMasks(List<Loop> loops, out int added)
    {
        var named = new List<Loop>(loops.Count);
        added = 0;
        foreach (var loop in loops)
        {
            named.Add(PassMasks(loop, out int one));
            added += one;
        }
        return named;
    }

    private static Loop PassMasks(Loop loop, out int added) => loop with { Body = PassMasks(loop.Body, out added) };

    /// <summary><paramref name="text"/>, one loop's body, with its pass masks named, indented as the line they follow.</summary>
    private static string PassMasks(string text, out int added)
    {
        added = 0;
        int at = text.IndexOf("if (__pass == ", System.StringComparison.Ordinal);
        if (at < 0) at = text.IndexOf("var __pass = ", System.StringComparison.Ordinal);
        if (at < 0) return text;
        int line = at == 0 ? 0 : text.LastIndexOf('\n', at - 1) + 1;
        string indent = text.Substring(line, at - line);
        at = text.IndexOf('\n', at) + 1; // nothing before names the mask
        var declared = new StringBuilder();
        foreach (var group in PassAs.Matches(text).Cast<Match>().GroupBy(m => m.Value).Where(g => g.Count() >= 2))
        {
            string name = "__pass" + LaneSuffix(group.First().Groups[1].Value);
            if (Code.Word(text, name) >= 0) continue;
            declared.Append($"{indent}var {name} = {group.Key};\n");
            text = text.Replace(group.Key, name);
            added++;
        }
        return declared.Length == 0 ? text : text.Substring(0, at) + declared + text.Substring(at);
    }

    private static readonly Regex PassAs = new(@"global::System\.(?:Numerics\.Vector|Runtime\.Intrinsics\.Vector(?:128|256|512))\.As<\w+, (\w+)>\(__pass\)");

    private static string LaneSuffix(string lane) => lane switch
    {
        "float" => "F", "double" => "D", "int" => "I", "uint" => "U", "long" => "L", "ulong" => "UL",
        "short" => "S", "ushort" => "US", "byte" => "B", "sbyte" => "SB", var other => "_" + other.Replace(".", "_"),
    };

    /// <summary>
    /// <paramref name="loops"/> as written once their text is settled: each loop without the locals of its setup a single
    /// line reads (<see cref="Unheld"/>), and, when nothing before them moves <c>i</c> (<paramref name="fromZero"/>: no
    /// streaming loop, no rows of a run that rests), the first one's rows counted from 0 (<c>rows &gt;= Count</c>, not <c>rows - i &gt;= Count</c>).
    /// </summary>
    private static List<Loop> Tidied(List<Loop> loops, bool fromZero)
    {
        for (int k = 0; k < loops.Count; k++) loops[k] = loops[k] with { Body = Unheld(loops[k].Body) };
        if (!fromZero || loops.Count == 0 || loops[0].Tail) return loops;
        var first = loops[0];
        loops[0] = first with
        {
            Guard = first.Guard.Replace("rows - i >= ", "rows >= ").Replace("lanes - i >= ", "lanes >= "),
            Body = first.Body.Replace("lanes - (lanes - i) % ", "lanes - lanes % "),
        };
        return loops;
    }

    /// <summary>
    /// <paramref name="body"/> without a setup local of a value of the run (<c>ref readonly Pull __p3 = ref s3;</c>,
    /// <c>var __p2 = x2;</c>) that one line of the setup reads (<c>Create&lt;float&gt;(__p3.Value)</c>): that line reads the
    /// job's field itself. A local the loop reads stays: the field would be read through the job at every vector.
    /// </summary>
    private static string Unheld(string body)
    {
        foreach (var held in Held.Matches(body).Cast<Match>().Reverse())
        {
            string name = held.Groups[1].Value;
            // the declaration, then its one use before the loop, and none after
            int declared = Code.Word(body, name, held.Index), use = Code.Word(body, name, declared + name.Length);
            int loop = body.IndexOf("for (", held.Index, System.StringComparison.Ordinal);
            if (use < 0 || Code.Word(body, name, use + name.Length) >= 0 || loop >= 0 && use > loop) continue;
            body = body.Remove(use, name.Length).Insert(use, held.Groups[2].Value).Remove(held.Index, held.Length);
        }
        return body;
    }

    /// <summary><paramref name="reread"/> reading the job's fields where <paramref name="setup"/> has a local of one: the setup's local stays read once (<see cref="Unheld"/>).</summary>
    private static string FromJob(string setup, string reread)
    {
        foreach (Match held in Held.Matches(setup)) reread = Regex.Replace(reread, $@"\b{held.Groups[1].Value}\b", held.Groups[2].Value);
        return reread;
    }

    private static readonly Regex Held = new(@"(?m)^(?:ref readonly \S+|var) (__p\d+) = (?:ref )?([\w.]+);\n");

    /// <summary>
    /// The names of Execute's scope (<paramref name="scope"/>, in the order a loop's method takes them) that
    /// <paramref name="body"/> reads, comments aside: a column's ref <c>r1</c> where it loads or stores <c>e1</c>, and
    /// <c>i</c> always.
    /// </summary>
    private static List<Scoped> Used(string body, IReadOnlyList<Scoped> scope)
    {
        string code = Regex.Replace(body, "//[^\n]*", "");
        return scope.Where(s => s.Name == "i" || Names(code, s.Name) || s.Name.Length > 1 && s.Name[0] == 'r' && char.IsDigit(s.Name[1]) && Names(code, "e" + s.Name.Substring(1))).ToList();
    }

    private static string ColdEnd(string count) => $"{Kernel.Cold}.End(ref r1, i, {count}, rows)";

    /// <summary>
    /// The row index of one width's loop with a cold branch, where the loops stay in Execute (in a method of its own it is the
    /// parameter). One index for every width, passed to the rows' method in each, had a place in the frame, stored and
    /// loaded at every vector (KernelBenchmark's Hurt at 1,000 rows, 1.04 to 1.12 times).
    /// </summary>
    private const string OwnIndex = "__at";

    /// <summary>The rows from <c>i</c> to <paramref name="end"/> by the method, in a job without <c>__Rows</c>.</summary>
    private static string RowsInPlace(string call, bool masked, string end = "__end") => $"for (; i < {end}; i++)\n    {(masked ? "if (((pass >> (int)i) & 1) != 0) " : "")}{call}\n";

    /// <summary>
    /// A run whose rows took the cold branch in the passes before (<c>ColdRows.Rests</c>), all of it by the method: before the loops,
    /// whose setup makes a vector already. It ends there: were the loops to go on from the row the call returns, their index
    /// would live over that call, in the frame, and go through it every vector (<see cref="OwnIndex"/>): 1.15 times on words of 64
    /// rows, in a pass where no rows rest.
    /// </summary>
    private static string Resting(string call, bool masked, string? rows) =>
        $"if ({Kernel.Cold}.Rests(ref r1, rows)) // its rows took the cold branch in the passes before: the method runs them\n{{\n" + Indent(rows != null
            ? $"{string.Format(rows, masked ? "pass, " : "").Replace("__end", "rows")}\nreturn;\n"
            : $"{RowsInPlace(call, masked, "rows")}") + "}\n";

    /// <summary>
    /// The vector loops of a method <see cref="Kernel"/> translated: each component's lane field as a ref of the lane
    /// type, the uniform values broadcast once per run, then one vector of rows per iteration: Vector512 where the
    /// hardware runs it (AVX-512), then Vector&lt;T&gt; for the rows left (or all of them); the rows left after that
    /// run the method. Without hardware acceleration (the JIT would emulate the vectors), every row runs the method.
    /// The two loops are one text: the Vector512 one names Vector512 where the other names Vector. A job whose every
    /// row takes the vector form ends with the tail (<see cref="TailLoop"/>); <paramref name="split"/>: it is a method
    /// of its own, which declares the column refs it moves.
    /// </summary>
    private static List<Loop> VectorLoops(Kernel.Code simd, string[] components, string call, bool masked, string? rows, bool split)
    {
        var loop = new StringBuilder();
        // Kernel.V stands for the vector type in both loops' text, and the tokens below for what their forms name apart.
        string vector = $"{Kernel.V}<{simd.Lane}>"; // the narrowest lanes: a column of lanes twice as wide takes two vectors
        string guard = $"{Hardware(simd)} && rows - i >= {vector}.Count";
        if (simd.Gathers) guard += " && rows >= global::EasyEcs.LookupLanes.FewestRows"; // a shorter run is the method's
        const string body = "    ";
        foreach (var line in simd.Setup.Split('\n')) if (line.Length > 0) loop.Append(line).Append('\n');
        if (!masked) Paired(loop, simd, vector, components.Length);
        bool skips = !masked && simd.Skip != null && !SkipsWide(simd); // the loop below is one block of a walk that tests between them
        if (skips) loop.Append($"nint last = rows - {vector}.Count;\nnint __tested = i;\nnint __block = global::EasyEcs.LaneKernel.SkipStart;\nwhile (true)\n{{\n");
        int walk = loop.Length;
        if (skips) loop.Append(SkipTest(simd, vector));
        loop.Append(skips ? $"for (; i <= __stop; i += {vector}.Count)\n{{\n" : $"for (nint last = rows - {vector}.Count; i <= last; i += {vector}.Count)\n{{\n");
        if (masked)
        {
            // The rows of this vector that pass, one lane each: a vector with none is skipped. (Testing the word's bits
            // before the mask instead saves uops by llvm-mca but measured 4-11 % slower on BattleServer, microarch.md.)
            loop.Append($"{body}var __pass = global::EasyEcs.Interleaved.Lanes{simd.Size * 8}{Kernel.LanesForm}(pass, (int)i);\n");
            loop.Append($"{body}if (__pass == {Kernel.V}<{simd.Mask}>.Zero) continue;\n");
        }
        // A vector whose rows go to the method leaves the loop: one a lookup cannot resolve (up to __end, with those its
        // backoff skips: Kernel.RunRows), one with a lane that would throw (Math.Clamp with min above max) or takes a cold
        // branch (__end below 0: the lanes of the vector, for ColdRows to say how many rows). Nothing of it is stored yet, and the reductions' lanes go back to before it (the method adds
        // those rows itself).
        string leave = string.Concat(simd.Restore.Split('\n').Where(l => l.Length > 0).Select(l => l + "\n")) + "goto __rows;";
        string steps = masked ? simd.MaskedBody : simd.Body;
        bool testEach = SkipsWide(simd); // every vector tested, whole runs and masked words
        if (testEach) steps = TestFirst(steps, simd.Skip!);
        foreach (var line in steps.Replace(Kernel.RunRows, leave.Replace("\n", "\n    ")).Split('\n'))
        {
            if (line.Length == 0) continue;
            loop.Append(body).Append(line).Append('\n');
            // Every write is under this mask (Kernel.Code.Skip): a vector whose rows none passes stores nothing, as the
            // method writes no row it skips. A method writing several lanes a row tests every vector (SkipsWide); of one
            // that writes one lane a whole run tests between blocks (SkipTest) and a masked word tests none.
            if (!testEach || !line.StartsWith($"var {simd.Skip} = ", System.StringComparison.Ordinal)) continue;
            loop.Append(body).Append($"if ({(masked ? $"({simd.Skip} & __pass)" : simd.Skip)} == {Kernel.V}<{simd.Mask}>.Zero) continue;\n");
        }
        if (simd.Bails)
            loop.Append(Indent($"if (__bail)\n{{\n    __end = -{vector}.Count;\n{Indent(leave + "\n")}}}\n"));
        foreach (var line in (masked ? simd.MaskedStores : simd.Stores).Split('\n')) if (line.Length > 0) loop.Append(body).Append(line).Append('\n');
        loop.Append("}\n");
        if (simd.Bails || simd.Gathers)
        {
            // Its rows run here, then the loop goes on after them. The call is out of the loop over vectors, and nothing the
            // loop reads is kept over it but the columns' refs and the row count: i starts at what it returns, and the
            // setup's values are read again (Kernel.Reread). The JIT gave a value that lives over a call a place in the
            // frame and loaded and stored it there every vector, called or not: i alone, a chain through memory, had
            // KernelBenchmark's Clamp over 100,000 rows take 1.27 times. The way here is a jump of its own, so the loop's last
            // vector does not meet the call's block (there its values had places in the frame too: Hurt at 1,000 rows, 1.12
            // times). Through __Rows when the job has it, in place otherwise.
            string left = (rows != null ? "i = " + string.Format(rows, masked ? "pass, " : "") + "\n"
                : (simd.Bails ? $"if (__end < 0) __end = {ColdEnd($"{vector}.Count")};\n" : "") + RowsInPlace(call, masked)) + FromJob(simd.Setup, simd.Reread);
            string vectors = loop.ToString(walk, loop.Length - walk);
            loop.Length = walk;
            string columns = "";
            if (!skips)
            {
                string setup = loop.ToString();
                columns = FromJob(simd.Setup, string.Concat(Kernel.TableColumn.Matches(setup).Cast<Match>().Select(m => m.Value)));
                loop.Clear().Append(Kernel.TableColumn.Replace(setup, ""));
                left = Regex.Replace(left, @"(?m)^__col\d+ = .+\n", "");
            }
            loop.Append(skips ? "nint __end;\n" : "while (true)\n{\n")
                .Append(skips ? vectors + "__tested = i;\ncontinue;\n" : Indent(columns + "nint __end; // where the rows the method runs next end\n" + vectors + "break;\n"))
                .Append(Indent("__rows:\n" + left)).Append(skips ? "" : "}\n");
        }
        if (skips)
        {
            string block = loop.ToString(walk, loop.Length - walk) + "__tested = i;\n";
            loop.Length = walk;
            Indented(loop, body, block);
            loop.Append("}\n");
        }
        foreach (var line in simd.Fold.Split('\n')) if (line.Length > 0) loop.Append(line).Append('\n');
        if (!masked && !simd.Gathers) Constants(loop);
        // Only the tokens are replaced: setup lines name user types (in Vector3 wind, in Vector<float> bias) as written.
        // Vector512 names the same operations alike, except the square root (Vector.SquareRoot, Vector512.Sqrt).
        string text = CallsLast(MarkBits(loop.Replace(Kernel.Visited, masked ? "pass" : "ulong.MaxValue").Replace(Kernel.Row, "(int)i").ToString(),
            masked ? "(pass >> (int)i)" : null), masked ? "" : simd.Fold);
        if (masked) text = SkipByBits(text, $"{vector}.Count");
        if (masked && FoldsWords(simd)) text = CarriedWords(text, simd.Fold, Carried(simd));
        var loops = new List<Loop>();
        if (simd.Wide == null || simd.Wide512) loops.Add(new("Loop512", Wide(guard, simd.Wide), Wide(text, simd.Wide)));
        if (simd.Wide == null && !masked && !simd.Gathers && !simd.Whole512 && HeldSteps(text) is { } held)
            loops.Add(new("LoopHeld", Narrow($"{Arm64} && {Hardware(simd)} && rows - i >= {HeldRows}", null), Narrow(held, null)));
        if ((simd.Wide == null || simd.Wide128) && !(simd.Whole512 && !masked)) loops.Add(new("Loop", Narrow(guard, simd.Wide), Narrow(text, simd.Wide)));
        if (simd.Wide != null && simd.Wide256) loops.Add(new("Loop256", Narrow256(guard, simd.Wide, simd.Wide512), Narrow256(text, simd.Wide, simd.Wide512)));
        if (simd.VectorTail) loops.Add(TailLoop(simd, components, masked, split));
        return loops;
    }

    private const string Arm64 = "global::System.Runtime.Intrinsics.Arm.AdvSimd.Arm64.IsSupported";

    /// <summary>Fewest rows a run holds its steps' constants for: 16 vectors of 4-byte lanes, their broadcasts a small part.</summary>
    private const int HeldRows = 64;

    /// <summary>
    /// ARM64's whole-run loop of a method with unrolled steps that read an array each (<see cref="Kernel"/>'s ReadsSteps: the
    /// nearest of sixteen beacons), its vectors of those elements made once and kept in the frame (<c>StepConstants</c>,
    /// D199), or null where there are fewer than four. A step's element is broadcast where it is used: x64 folds that
    /// into the operation (<c>vsubps zmm, zmm, [mem]{1to16}</c>) or a load; NEON's <c>ld1r</c> is a load and a vector
    /// operation, one more per element and vector than loading the vector whole. One IL local for all of them: a local
    /// each would take the job past what a runner inlines (<see cref="InlinedLocals"/>).
    /// </summary>
    private static string? HeldSteps(string text)
    {
        int walk = Regex.Match(text, @"(?m)^(?:for|while) \(|^nint last = ") is { Success: true } start ? start.Index : -1;
        if (walk < 0) return null;
        var held = new Dictionary<string, List<string>>();
        string setup = text.Substring(0, walk);
        string loop = Rewritten(text.Substring(walk), Kernel.V + ".Create<", (args, call) =>
        {
            if (args is not [var value] || value.IndexOf('[') < 0) return null;
            string type = call.Substring(Kernel.V.Length + ".Create<".Length).TrimEnd('(', '>');
            if (!held.TryGetValue(type, out var values)) held[type] = values = [];
            int at = values.IndexOf(value);
            if (at < 0)
            {
                if (values.Count == StepConstants) return null;
                at = values.Count;
                values.Add(value);
            }
            return $"__steps_{type}[{at}]";
        });
        if (held.Values.Sum(v => v.Count) < 4) return null;
        var before = new StringBuilder(setup);
        foreach (var of in held)
        {
            of.Value.Reverse(); // found from the last step back
            loop = Regex.Replace(loop, $@"(__steps_{of.Key}\[)(\d+)\]", m => $"{m.Groups[1].Value}{of.Value.Count - 1 - int.Parse(m.Groups[2].Value)}]");
            before.Append($"global::EasyEcs.StepConstants<{of.Key}> __steps_{of.Key};\nglobal::System.Runtime.CompilerServices.Unsafe.SkipInit(out __steps_{of.Key});\n");
            for (int k = 0; k < of.Value.Count; k++) before.Append($"__steps_{of.Key}[{k}] = {Kernel.V}.Create<{of.Key}>({of.Value[k]});\n");
        }
        return before + loop;
    }

    /// <summary>The vectors a Core <c>StepConstants</c> holds.</summary>
    private const int StepConstants = 32;

    /// <summary>
    /// The start of a block of a whole run's walk whose every write is under one mask (<see cref="Kernel.Code.Skip"/>; lane-kernel.md,
    /// "Shape 34"): vectors are tested until one has a row that passes, then a block of vectors (up to <c>__stop</c>) runs
    /// the step untested, and again from there (<c>LaneKernel.NextBlock</c>). So rows that pass at random mispredict a
    /// handful of tests a run, not one every few vectors, and both loops stay tight: with the test in the step's loop
    /// behind a compare of <c>i</c>, the loop took a second jump per vector and ran 6-17 % slower than without a skip.
    /// The test loads only what the mask reads.
    /// </summary>
    private static string SkipTest(Kernel.Code simd, string vector)
    {
        var test = Test(simd.Body.Split('\n').Where(l => l.Length > 0).ToList(), simd.Skip!, out _);
        return $"for (; i <= last; i += {vector}.Count) // the next vector with a row that passes\n{{\n"
            + string.Concat(test.Select(l => $"    {l}\n"))
            + $"    if ({simd.Skip} != {Kernel.V}<{simd.Mask}>.Zero) break;\n}}\n"
            + "if (i > last) break;\n"
            + $"__block = global::EasyEcs.LaneKernel.NextBlock(__block, (i - __tested) / {vector}.Count);\n"
            + $"nint __stop = global::System.Math.Min(last, i + (__block - 1) * {vector}.Count);\n";
    }

    /// <summary>
    /// Whether a vector <paramref name="simd"/>'s loop skips (<see cref="Kernel.Code.Skip"/>) saves more than one lane's
    /// load, select and store a row: the method writes several lanes a row, and whole runs and masked words test every
    /// vector, after the loads the mask reads alone (<see cref="TestFirst"/>). Untested blocks (<see cref="SkipTest"/>)
    /// ran 8-12 % slower there on 10,000 rows of which a tenth pass (PassRateBenchmark's Take with AVX2), whose branches
    /// the predictor learns. Of one lane the test saves about a cycle a vector: a whole run takes the blocks, and a masked
    /// word, of 4 vectors at 512 bits, tests none (lane-kernel.md, "Shape 34").
    /// </summary>
    private static bool SkipsWide(Kernel.Code simd) =>
        simd.Skip != null && StoredLanes.Matches(simd.MaskedStores).Cast<Match>().Sum(m => m.Groups[1].Length > 0 ? int.Parse(m.Groups[1].Value) : 1) > 1;

    /// <summary>A loop's store of a column: of <c>n</c> lanes a row (<c>Interleaved.Store4</c>), or of one.</summary>
    private static readonly Regex StoredLanes = new(@"\.Store(\d*)(?:Unsafe|Selected)?\w*\(");

    /// <summary>
    /// <paramref name="steps"/> with the lines the mask <paramref name="skip"/> does not read moved after it: a vector whose
    /// rows none passes loads no column it would only have written or copied from (Take's four lanes of each).
    /// </summary>
    private static string TestFirst(string steps, string skip)
    {
        var lines = steps.Split('\n').Where(l => l.Length > 0).ToList();
        var test = Test(lines, skip, out int at);
        return string.Join("\n", test.Concat(lines.Take(at).Except(test)).Concat(lines.Skip(at + 1))) + "\n";
    }

    /// <summary>
    /// The lines of a loop's body that compute its mask <paramref name="skip"/>, the mask's own last (at
    /// <paramref name="at"/>): declarations alone come before it (<see cref="Kernel.Code.Skip"/>), so the others can go.
    /// </summary>
    private static List<string> Test(List<string> lines, string skip, out int at)
    {
        at = lines.FindIndex(l => l.StartsWith($"var {skip} = ", System.StringComparison.Ordinal));
        var test = new List<string> { lines[at] };
        for (int k = at - 1; k >= 0; k--)
            if (Declared.Matches(lines[k]) is { Count: > 0 } names ? names.Cast<Match>().Any(n => test.Any(l => Names(l, n.Groups[1].Value))) : true) test.Insert(0, lines[k]);
        return test;
    }

    /// <summary>A local a loop's body declares on a line of its own (<see cref="SkipTest"/>).</summary>
    private static readonly Regex Declared = new(@"(?:^|\bout )(?:var|" + Regex.Escape(Kernel.V) + @"<[\w.:]+>) (\w+)(?= = |[,)])");

    /// <summary>
    /// The rows a change marks (<c>d0.Mark(in entities, row, Lanes.Ballot(m))</c>) with their mask in the ballot's own
    /// expression: a mask local read only there (<c>var __m0 = a &amp; b;</c>) written into it, and a masked word's
    /// passing lanes (<c>__pass &amp; m</c>) anded as bits after it, <paramref name="passBits"/> (the word's rows from the
    /// vector's first, or the copied rows of a run's last vector), which are those lanes' bits: Ballot's bits above its
    /// lanes are zero. Through a local the mask was a vector, so with AVX-512 the compares and their <c>kandq</c> left their
    /// mask register (<c>vpmovm2b</c>) to be read back (<c>vpmovb2m</c>) for the ballot, and a masked word anded its
    /// passing lanes' vector first; in the ballot's expression the mask register is the bits (<c>kmovq</c>), and anded
    /// with the word's bits in a general register (MarkNarrow, lane-kernel.md "Shape 27"). A local is written in only when
    /// nothing between its line and the mark writes what it reads. <paramref name="passBits"/> null: a whole vector.
    /// </summary>
    private static string MarkBits(string text, string? passBits)
    {
        var mark = MarkCall.Match(text);
        if (!mark.Success) return text;
        // the ballot's argument as it stands, written back into the text after each step
        string Put(string arg) => text.Substring(0, mark.Groups[2].Index) + arg + text.Substring(mark.Groups[2].Index + mark.Groups[2].Length);
        bool anded = false;
        while (true)
        {
            string arg = Bare(mark.Groups[2].Value);
            if (passBits != null && !anded && arg == "__pass")
                return text.Substring(0, mark.Groups[1].Index) + passBits + text.Substring(mark.Groups[1].Index + mark.Groups[1].Length);
            // `__pass & a | b` is `(__pass & a) | b`: the pass is taken off only when it ands the whole rest
            if (passBits != null && !anded && arg.StartsWith("__pass & ", System.StringComparison.Ordinal) && !OrsAtTop(arg))
            {
                text = Put(arg.Substring("__pass & ".Length));
                anded = true;
            }
            else
            {
                if (!MarkedLocal.IsMatch(arg)) break;
                var declared = new Regex($@"(?m)^[ \t]*var {arg} = ([^\n]*);\n").Match(text);
                if (!declared.Success || declared.Index > mark.Index || Regex.Matches(text, $@"\b{arg}\b").Count != 2) break;
                string value = declared.Groups[1].Value, between = text.Substring(declared.Index + declared.Length, mark.Index - declared.Index - declared.Length);
                if (Regex.Matches(value, @"\b__\w+\b").Cast<Match>().Any(n => Regex.IsMatch(between, $@"\b{n.Value}\s*[|&^+\-*/]?=(?!=)"))) break;
                text = Put(value).Remove(declared.Index, declared.Length);
            }
            mark = MarkCall.Match(text);
            if (!mark.Success) return text; // not reached: each step keeps the ballot's parentheses balanced
        }
        return anded ? text.Insert(mark.Groups[1].Index + mark.Groups[1].Length, $" & {passBits}") : text;
    }

    /// <summary>
    /// The loop's rare calls (<c>MarkedRows.Add</c> for a vector with a row to mark, <c>Emit.AddLast</c> for a list
    /// without room) where no vector lives over them. No vector register survives a call, so a value the loop needs after
    /// one was written to the frame each time it was computed and read back every vector, called or not. Where the frame
    /// lies differs from process to process, and a vector read back over a cache line's end waits for its store:
    /// StructuralChangeComparison took 14 or 49 us on Zen 4, 15 or 20 on Sapphire Rapids, by process. So the marks and
    /// the records go after the stores that follow them (neither reads what the stores write), and a whole run's
    /// accumulators of integers (<paramref name="fold"/>, "" where they are not folded here) are folded into their
    /// variable and started again before the call: a few operations beside it, and what is added in which order changes no
    /// integer. Those of floats stay in the frame: their sum would depend on when a list grew.
    /// </summary>
    private static string CallsLast(string text, string fold)
    {
        text = MarkThenStores.Replace(text, "$2$1");
        var records = RecordBlock.Matches(text);
        for (int k = records.Count - 1; k >= 0; k--) // from the last, so the places of those before it stay
        {
            var block = records[k];
            var after = ToStores.Match(text, block.Index + block.Length);
            if (!after.Success || Rewrites(after.Groups[1].Value, block.Value)) continue;
            text = text.Substring(0, block.Index) + after.Value + block.Value + text.Substring(after.Index + after.Length);
        }

        // a mark after the records: its bits, a scalar, are taken before their call, not its mask read after it
        text = RecordsThenMark.Replace(text, m => $"{m.Groups["indent"].Value}ulong __bits = {m.Groups["ballot"].Value};\n{m.Groups["records"].Value}{m.Groups["indent"].Value}{m.Groups["mark"].Value}__bits);\n");
        var calls = RareCall.Matches(text);
        if (fold.Length == 0 || calls.Count == 0 || RunsLoop.Matches(text).Count != 1) return text;
        var lanes = AccumulatorStart.Matches(text).Cast<Match>().ToArray();
        // every accumulator the fold reads (a counter too) is one of integers, which the fold can start again
        var read = Regex.Matches(fold, @"\b__a\d\w*").Cast<Match>().Select(m => m.Value).Distinct().ToArray();
        if (read.Any(name => lanes.All(l => l.Groups[1].Value != name))) return text;
        for (int k = calls.Count - 1; k >= 0; k--)
        {
            var call = calls[k];
            string indent = call.Groups[1].Value, inner = indent + "    ";
            string folded = string.Concat(fold.Split('\n').Where(l => l.Length > 0).Select(l => $"{inner}{l}\n"))
                + string.Concat(lanes.Where(l => read.Contains(l.Groups[1].Value)).Select(l => $"{inner}{l.Groups[1].Value} = {l.Groups[2].Value};\n"));
            text = text.Substring(0, call.Index) + (call.Groups["ballot"].Success
                    ? $"{indent}if ({call.Groups["ballot"].Value} is var __marked and not 0) // folded first: no lanes live over the call\n{indent}{{\n{folded}{inner}{call.Groups["mark"].Value}__marked);\n{indent}}}\n"
                    : $"{indent}{call.Groups["room"].Value}{indent}{{\n{folded}{inner}{call.Groups["last"].Value}\n{indent}}}\n")
                + text.Substring(call.Index + call.Length);
        }

        return text;
    }

    /// <summary>Whether a line of <paramref name="lines"/> assigns or declares a local <paramref name="block"/> names.</summary>
    private static bool Rewrites(string lines, string block) => Regex.Matches(lines, @"\b(__\w+)\b\s*(?:[|&^+\-*/]|<<|>>)?=(?!=)|\bout [^,)]*?\b(\w+)(?=[,)])").Cast<Match>()
        .Select(m => m.Groups[1].Success ? m.Groups[1].Value : m.Groups[2].Value).Any(name => Regex.IsMatch(block, $@"\b{Regex.Escape(name)}\b"));

    private const string StoreLine = @"[^\n]*\b(?:StoreUnsafe|Interleaved\.Store\w*)\([^\n]*\n";

    /// <summary>A mark's line, and the stores after it (<see cref="CallsLast"/>).</summary>
    private static readonly Regex MarkThenStores = new($@"(?m)^([ \t]*d0\.Mark\([^\n]*\n)((?:{StoreLine})+)");

    /// <summary>The lines that append a vector's records (<c>Kernel.Record</c>).</summary>
    private static readonly Regex RecordBlock = new(@"(?m)^[ \t]*if \([^\n]* != [^\n]*\.Zero\)\n[ \t]*\{\n(?:[^\n]*RecordLanes\.Ids\([^\n]*\n)*[^\n]*\.AddLanes\([^\n]*\n[^\n]*\.AddLast\([^\n]*\n[ \t]*\}\n");

    /// <summary>The lines that append records, and the mark after them.</summary>
    private static readonly Regex RecordsThenMark = new($@"(?m)(?<records>(?:{RecordBlock})+)(?<indent>[ \t]*)(?<mark>d0\.Mark\(in entities, [^,]+, )(?<ballot>[^\n]+)\);\n");

    /// <summary>From where it starts, the lines up to the loop's stores (none a block) and those stores.</summary>
    private static readonly Regex ToStores = new($@"\G((?:(?!{StoreLine})[^\n{{}}]*\n)*)(?:{StoreLine})+");

    /// <summary>A rare call of a loop: a mark, or a list without room.</summary>
    private static readonly Regex RareCall = new(@"(?m)^([ \t]*)(?:(?<mark>d0\.Mark\(in entities, [^,]+, )(?<ballot>[^\n]+)\);\n|(?<room>if \(!global::EasyEcs\.Emit<[^\n]*\.AddLanes\([^\n]*\n)[ \t]*(?<last>[^\n]*\.AddLast\([^\n]*)\n)");

    /// <summary>An accumulator of integers before its loop (lanes, or the counter of a wider field): its name and what it starts from.</summary>
    private static readonly Regex AccumulatorStart = new(@"(?m)^[ \t]*var (__a\d\w*) = (0|" + Regex.Escape(Kernel.V) + @"\.Create<(?:s?byte|u?short|u?int|u?long)>\([^\n]*\));\n");

    /// <summary>A loop over a run's vectors.</summary>
    private static readonly Regex RunsLoop = new(@"(?m)^[ \t]*for \(nint last = ");

    /// <summary>
    /// A masked word's loop whose passing lanes nothing reads but the skip of a vector without a passing row (a mark that
    /// takes their bits, <see cref="MarkBits"/>; a step writing nothing else) tests the word's bits of the vector's rows
    /// instead, <paramref name="count"/> of them from <c>i</c>, and builds no lanes: the lanes were five vector
    /// instructions a vector (the shift, broadcast, shuffle, and, compare) and the test a <c>vptest</c> on the vector
    /// ports (MarkNarrow's masked words, lane-kernel.md "Shape 28"). Where a select or an and reads them the vector test
    /// stays: the word's bits tested before the mask was built measured 4-11 % slower on BattleServer (microarch.md).
    /// </summary>
    private static string SkipByBits(string text, string count)
    {
        var skip = SkipLine.Match(text);
        if (!skip.Success || Regex.Matches(text, @"\b__pass\b").Count != 2) return text;
        var declared = new Regex(@"(?m)^[ \t]*var __pass = [^\n]*\n").Match(text);
        if (!declared.Success || declared.Index > skip.Index) return text;
        string test = $"{skip.Groups[1].Value}if (((pass >> (int)i) & (ulong.MaxValue >> (64 - {count}))) == 0) continue;\n";
        return text.Substring(0, declared.Index) + text.Substring(declared.Index + declared.Length, skip.Index - declared.Index - declared.Length)
            + test + text.Substring(skip.Index + skip.Length);
    }

    /// <summary>A masked loop's skip of a vector without a passing row (<see cref="SkipByBits"/>), its indent captured.</summary>
    private static readonly Regex SkipLine = new(@"(?m)^([ \t]*)if \(__pass == [^\n]*\.Zero\) continue;\n");

    /// <summary>Whether <paramref name="text"/> has a <c>|</c> or <c>^</c> outside its parentheses.</summary>
    private static bool OrsAtTop(string text)
    {
        int depth = 0;
        foreach (char c in text)
        {
            if (c == '(') depth++;
            else if (c == ')') depth--;
            else if (depth == 0 && (c == '|' || c == '^')) return true;
        }
        return false;
    }

    /// <summary>A change's mark (<see cref="MarkBits"/>): its ballot, and the ballot's argument.</summary>
    private static readonly Regex MarkCall = new(@"d0\.Mark\(in entities, [^,]+, (global::EasyEcs\.Lanes\.Ballot\(((?>[^()]+|\((?<o>)|\)(?<-o>))*(?(o)(?!)))\))\);");

    /// <summary>A mask local of a method's loop (<c>__m0</c>, <c>__d0</c>, a bool local <c>__l0</c>), which <see cref="MarkBits"/> writes into the ballot.</summary>
    private static readonly Regex MarkedLocal = new(@"^__[mdl]\d+$");

    /// <summary>
    /// Before the loop over whole vectors of a method whose reductions carry a chain
    /// (<see cref="Kernel.Code.Chains"/>: one add, Min or Max of floats, 3-4 cycles per vector, or a product, up to 15, which bounds a short loop): a
    /// loop that runs two vectors per iteration, the second into a second set of those accumulators, folded into the
    /// first after it; the loop after it takes the vector left. The chain per vector halves (Energy, a float sum:
    /// 4.1 -> 2.1 cycles per vector on Ice Lake, 3.1 -> 2.1 on Zen 4, llvm-mca). The body is written twice, so its
    /// locals count twice: only while the loop's method stays within <see cref="InlinedLocals"/> (its column refs
    /// included); not in a masked word (four vectors at most), nor where a vector may run the method (a bail, a
    /// lookup), nor for a wide component.
    /// </summary>
    private static void Paired(StringBuilder loop, Kernel.Code simd, string vector, int columns)
    {
        if (PairedText(loop.ToString(), simd, vector, columns) is { } paired) loop.Append(paired);
    }

    /// <summary>
    /// <see cref="Paired"/>'s loop after <paramref name="before"/> (the loop's text so far: its setup), or null where the
    /// loop keeps one set of accumulators. The lane kernel's walk of a float reduction pairs exactly where this does
    /// (<c>LaneStepOf</c>), so a float sum adds its rows in the emitted loops' order.
    /// </summary>
    private static string? PairedText(string before, Kernel.Code simd, string vector, int columns)
    {
        if (simd.Chains.Length == 0 || simd.Bails || simd.Gathers || simd.Wide != null) return null;
        string one = string.Concat((simd.Body + simd.Stores).Split('\n').Where(l => l.Length > 0).Select(l => "        " + l + "\n"));
        string two = one;
        var paired = new StringBuilder();
        foreach (var chain in simd.Chains)
        {
            string name = chain.Name;
            two = Regex.Replace(two, $@"\b{name}\b", name + "b");
            paired.Append($"var {name}b = {name};\n");
        }
        string loop = $"for (nint last = rows - 2 * {vector}.Count; i <= last; i += {vector}.Count)\n{{\n"
            + "    {\n" + one + "    }\n" + $"    i += {vector}.Count;\n" + "    {\n" + two + "    }\n}\n";
        paired.Append(ReduceOp.PairOf(simd.Chains, "rows", vector + ".Count", loop,
            string.Concat(simd.Chains.Select(chain => $"{chain.Name} = {chain.Op!.Step(Kernel.V, chain.Name, chain.Name + "b")};\n"))));
        return Locals(before + paired + one + simd.Fold) + columns + 1 > InlinedLocals ? null : paired.ToString(); // + the next loop's own last
    }

    /// <summary>
    /// The hardware a vector loop of <paramref name="simd"/> needs, as one text for both widths (<see cref="Wide"/> and
    /// <see cref="Narrow"/> make each width's).
    /// </summary>
    private static string Hardware(Kernel.Code simd)
    {
        // Components of several fields need the shuffles of Interleaved; without them, every row runs the method.
        string needs = simd.Interleaves ? $" && global::EasyEcs.Interleaved.{Accelerated}" : "";
        // A wide component needs AVX-512's permutes or NEON's table lookups, and its layout the generator's (checked once
        // per job type).
        if (simd.Wide != null) needs += WideGuard;
        // Other entities' fields are AVX2 gathers (Kernel.Lookups.cs): without them, every row runs the method.
        if (simd.Gathers) needs += " && global::EasyEcs.LookupLanes.IsAccelerated";
        // EntityRandom draws multiply 8-byte lanes, emulated below AVX-512: two lanes per 128 bits lose to the scalar
        // draw (EntityRandomBenchmark under DOTNET_EnableAVX=0), so a Vector<T> of 128 bits leaves the rows to the method.
        if (simd.Draws) needs += $" && global::EasyEcs.RandomLanes.{Accelerated}";
        return $"{Kernel.V}.IsHardwareAccelerated{needs}";
    }

    /// <summary>
    /// The Vector512 loop's text: its vector type, square root and lane masks, a wide component's AVX-512 lines
    /// (<see cref="Kernel.Mark512"/>) and permutes behind <paramref name="layout"/> (null: no wide component; "": the
    /// hardware alone, for the schedule's line).
    /// </summary>
    private static string Wide(string s, string? layout) => Lines(s, Kernel.Mark512, Kernel.Mark128, Kernel.Mark256, Kernel.MarkNarrow)
        .Replace(WideGuard, layout == null ? "" : " && global::System.Runtime.Intrinsics.X86.Avx512F.IsSupported" + (layout.Length > 0 ? " && " + layout : ""))
        .Replace(Kernel.SquareRoot, Vector512 + ".Sqrt(").Replace(Kernel.V, Vector512).Replace(Accelerated, "IsAccelerated512").Replace(Kernel.LanesForm, "In512");

    /// <summary>The Vector&lt;T&gt; loop's text: <see cref="Wide"/>'s counterpart, a wide component's 128-bit lines and table lookups.</summary>
    private static string Narrow(string s, string? layout) => MaskedNumbers(Lines(s, Kernel.Mark128, Kernel.Mark512, Kernel.Mark256).Replace(Kernel.MarkNarrow, ""))
        .Replace(WideGuard, layout == null ? "" : " && global::System.Runtime.Intrinsics.Arm.AdvSimd.Arm64.IsSupported && global::EasyEcs.Interleaved.IsWideAccelerated" + (layout.Length > 0 ? " && " + layout : ""))
        .Replace(Kernel.V, Vector).Replace(Accelerated, "IsAccelerated").Replace(Kernel.LanesForm, "");

    /// <summary>
    /// A loop's text for a width without mask registers (Vector&lt;T&gt;, Vector128) with the masks of its selects taken as
    /// the numbers they are, -1 or 0 a lane (D197), then <see cref="Kernel.Selects(string)"/>: under a mask m an integer
    /// <c>x - 1</c> is <c>x + m</c>, <c>x + 1</c> is <c>x - m</c>, a zero is <c>AndNot(x, m)</c>, and two values both above
    /// zero are their Min above it. Each the same bits, one or two instructions less than the operation and its select. The
    /// Vector512 text keeps the selects: AVX-512 merges the operation under a mask register, and a mask used as a number
    /// would leave it.
    /// </summary>
    internal static string MaskedNumbers(string text)
    {
        if (text.IndexOf(SelectCall, System.StringComparison.Ordinal) < 0 && !BothPositive.IsMatch(text)) return Kernel.Selects(text);
        // the setup's broadcasts, by name: a masked loop reads its constants there (Constants)
        var broadcasts = Constant.Matches(text).Cast<Match>().ToDictionary(m => m.Groups[1].Value, m => m.Groups[2].Value);
        string ValueOf(string x) => broadcasts.TryGetValue(x, out var value) ? value : x;
        text = Rewritten(text, SelectCall, (args, _) =>
        {
            if (args is not [var mask, var a, var b] || !Operand.IsMatch(b)) return null;
            string value = Bare(a);
            foreach (var (op, by) in new[] { (" - ", " + "), (" + ", " - ") })
                if (value.StartsWith(b + op, System.StringComparison.Ordinal) && IntegerOne.IsMatch(ValueOf(value.Substring(b.Length + op.Length))))
                    return $"({b}{by}{mask})";
            return ZeroBroadcast.Match(ValueOf(value)) is { Success: true } zero && (zero.Groups[3].Success || IsZeroLiteral(zero.Groups[2].Value))
                ? $"{Kernel.V}.AndNot({b}, {mask})" : null;
        });
        text = BothPositive.Replace(text, m => $"{Kernel.V}.GreaterThan({Kernel.V}.Min({m.Groups[1].Value}, {m.Groups[3].Value}), {m.Groups[2].Value})");
        return Kernel.Selects(text);
    }

    private static readonly string AnyV = Regex.Escape(Kernel.V);

    /// <summary>A vector of ones of integer lanes.</summary>
    private static readonly Regex IntegerOne = new("^" + AnyV + @"(?:<(?:s?byte|u?short|u?int|u?long)>\.One|\.Create<(?:s?byte|u?short|u?int|u?long)>\(\(*(?:\(?\w+\)\()?1[uUlL]*\)*\))$");

    /// <summary>
    /// <c>GreaterThan(x, 0) &amp; GreaterThan(y, 0)</c> of int lanes: 8-byte lanes have no Min of one instruction, and
    /// a float's Min has a NaN's rules.
    /// </summary>
    private static readonly Regex BothPositive = new(@"\(" + AnyV + @"\.GreaterThan\((\w+), (" + AnyV + @"(?:<int>\.Zero|\.Create<int>\(0\)))\) & " + AnyV + @"\.GreaterThan\((\w+), \2\)\)");

    /// <summary>
    /// A wide component's Vector&lt;T&gt; loop of 256 bits (AVX2): <see cref="Narrow"/>'s text with the AVX2 lines
    /// (<see cref="Kernel.Mark256"/>); where the AVX-512 form runs (<paramref name="wide512"/>), it leaves the rows to it.
    /// </summary>
    private static string Narrow256(string s, string layout, bool wide512) => Lines(s, Kernel.Mark256, Kernel.Mark512, Kernel.Mark128).Replace(Kernel.MarkNarrow, "")
        .Replace(WideGuard, " && global::System.Runtime.Intrinsics.X86.Avx2.IsSupported && global::EasyEcs.Interleaved.IsWide256" + (wide512 ? " && !global::System.Runtime.Intrinsics.X86.Avx512F.IsSupported" : "")
            + (layout.Length > 0 ? " && " + layout : ""))
        .Replace(Kernel.V, Vector).Replace(Accelerated, "IsAccelerated").Replace(Kernel.LanesForm, "");

    /// <summary>
    /// The condition under which a method's vector loop runs on this hardware, for its schedule line (or null: it has
    /// none): a width's loop it has and that width's hardware, the job's layout checks aside (a constant the generator's
    /// layout already matched).
    /// </summary>
    internal static string? RunsVector(Kernel.Code? simd)
    {
        if (simd == null) return null;
        // the lane kernel runs at 128 bits wherever a width runs (and the masked words' loops it leaves need as much)
        if (LaneStepOf(simd) is { Interleaves: false }) return "global::System.Runtime.Intrinsics.Vector128.IsHardwareAccelerated";
        // a component of several fields runs where Interleaved has a width (LaneKernel.RunInterleaved's), as the emitted loops
        var widths = new List<string>();
        if (simd.Flat is { Selected512: true }) return $"{Avx512} && {Vector512}.IsHardwareAccelerated"; // masked stores alone
        if (simd.Flat != null) widths.Add($"{Vector}.IsHardwareAccelerated");
        if (simd.FlatOnly) return widths[0];
        if (simd.Wide == null || simd.Wide512) widths.Add(Wide(Hardware(simd), simd.Wide == null ? null : ""));
        if (simd.Wide == null || simd.Wide128) widths.Add(Narrow(Hardware(simd), simd.Wide == null ? null : ""));
        if (simd.Wide != null && simd.Wide256) widths.Add(Narrow256(Hardware(simd), "", simd.Wide512));
        // A width whose terms hold another's adds nothing to the or (a || a && b is a)
        var terms = widths.Distinct().Select(w => (Text: w, Terms: w.Split([" && "], System.StringSplitOptions.None))).ToList();
        var kept = terms.Where(t => !terms.Any(o => o.Text != t.Text && o.Terms.All(t.Terms.Contains))).Select(t => t.Text).ToList();
        return string.Join(" || ", kept.Select(w => w.Contains(" && ") && kept.Count > 1 ? $"({w})" : w));
    }

    /// <summary><paramref name="text"/> without the lines marked <paramref name="drops"/>, and without the mark <paramref name="keep"/>.</summary>
    private static string Lines(string text, string keep, params string[] drops)
    {
        foreach (var drop in drops)
            if (text.IndexOf(drop, System.StringComparison.Ordinal) >= 0)
                text = Regex.Replace(text, "(?m)^[ \\t]*" + Regex.Escape(drop) + "[^\\n]*\\n", "");
        return text.Replace(keep, "");
    }

    // A token of Hardware's text: what a wide component needs of each width (Wide, Narrow).
    // Each width's guard names its instruction set itself (Avx2.IsSupported), beside the property of Interleaved that asks
    // for it: the JIT folds the intrinsic while it imports Execute and never imports the loop the hardware lacks, but the
    // property is a call then, so its loop was imported and inlined, all of it dead. On ARM64 the 256-bit loop's hundreds of
    // helpers took a runner to the JIT's 512 locals, and the job stayed a call at some of its call sites.
    private const string WideGuard = "\u0001WideGuard";

    /// <summary>
    /// The constants of a loop over whole vectors (<c>var __u1 = V.Create&lt;float&gt;(2f);</c>, the setup's broadcasts
    /// of a literal) written where they are used instead: one IL local fewer each (a runner inlines no job of more than
    /// <see cref="InlinedLocals"/>), and the JIT, which hoists them all the same, sees their values (<c>Max(x, -50f)</c>
    /// is one <c>vmaxps</c>, a variable one needs the IEEE sequence of <c>vrangeps</c> and <c>vfixupimmps</c>). Not in a
    /// masked word's loop nor one that gathers: their bodies run under a <c>continue</c>, the JIT hoists nothing out of a
    /// block not every iteration runs, and the constants would be broadcast again per vector.
    /// </summary>
    private static void Constants(StringBuilder loop)
    {
        string text = loop.ToString();
        foreach (Match constant in Constant.Matches(text))
        {
            text = Regex.Replace(text.Replace(constant.Value, ""), $@"(?m)^ *{constant.Groups[1].Value} = .*\n", ""); // and where it is read again (Kernel.Reread)
            text = Regex.Replace(text, $@"\b{constant.Groups[1].Value}\b", constant.Groups[2].Value.Replace("$", "$$"));
        }
        loop.Clear().Append(text);
    }

    /// <summary>A setup line broadcasting a literal, or a named constant of a lane type (<c>int.MinValue</c>, <c>float.Pi</c>).</summary>
    internal static readonly Regex Constant = new(@"(?m)^var (__u\d+) = (" + Regex.Escape(Kernel.V) + @"\.Create<[\w.:]+>\((?:\(?-?(?:\d+\.?\d*|\.\d+)(?:[eE][+-]?\d+)?[fdmuUlL]*\)?|(?:int|long|uint|ulong|float|double)\.\w+)\));\n");

    /// <summary>
    /// The rows of a run after the last whole vector, when every row must take the vector form (<see cref="Kernel.Code.VectorTail"/>):
    /// copied into a vector's worth of rows (<c>Interleaved.LoadTail</c>), run as a masked vector whose passing lanes
    /// are those rows (and, in a word of passing rows, those of them that pass), and the written columns copied back.
    /// The job runs only where the Vector&lt;T&gt; loop is hardware (its <c>Vectorizes</c>), so the copy takes that form.
    /// In Execute it points the column refs at the copy; as a method of its own (<paramref name="split"/>) it declares them.
    /// </summary>
    private static Loop TailLoop(Kernel.Code simd, string[] components, bool masked, bool split)
    {
        const string unsafeType = "global::System.Runtime.CompilerServices.Unsafe", interleaved = "global::EasyEcs.Interleaved";
        var tail = new StringBuilder();
        tail.Append("nint __at = i;\nint __n = (int)(rows - i);\n");
        for (int k = 1; k <= components.Length; k++)
            tail.Append($"{(split ? $"ref {simd.Columns[k - 1]} " : "")}e{k} = ref {unsafeType}.As<{components[k - 1]}, {simd.Columns[k - 1]}>(ref {interleaved}.LoadTail(ref {unsafeType}.Add(ref r{k}, __at), __n));\n");
        tail.Append("i = 0;\n");
        foreach (var line in simd.Setup.Split('\n')) if (line.Length > 0) tail.Append(line).Append('\n');
        tail.Append($"var __pass = {interleaved}.Lanes{simd.Size * 8}({(masked ? "pass, (int)__at" : "ulong.MaxValue >> (64 - __n), 0")});\n");
        foreach (var line in (simd.MaskedBody + simd.MaskedStores + simd.Fold).Split('\n')) if (line.Length > 0) tail.Append(line).Append('\n');
        foreach (int k in simd.Written) tail.Append($"{interleaved}.StoreTail(ref {unsafeType}.Add(ref r{k}, __at), __n);\n");
        if (!split) tail.Append("i = rows;\n");
        // the passing lanes no line reads once the mark takes their bits (MarkBits): not declared
        string text = CallsLast(MarkBits(tail.ToString(), masked ? "(pass >> (int)__at)" : "(ulong.MaxValue >> (64 - __n))"), ""); // one vector: nothing chains
        if (Regex.Matches(text, @"\b__pass\b").Count == 1) text = Regex.Replace(text, @"(?m)^var __pass = [^\n]*\n", "");
        return new("Tail", "i < rows", MaskedNumbers(Lines(text, Kernel.MarkNarrow, Kernel.Mark512)).Replace(Kernel.Visited, masked ? "pass" : "ulong.MaxValue").Replace(Kernel.Row, "(int)__at").Replace(Kernel.V, Vector)
            .Replace(Kernel.LanesForm, "").ToString(), Tail: true);
    }

    /// <summary>
    /// The streaming form of a loop over whole vectors that writes columns without reading them
    /// (<see cref="Kernel.Code.Streamed"/>, <see cref="Kernel.FlatCode.Streamed"/>), as the statement Execute runs before
    /// its loops ("" for none), and its method appended to <paramref name="members"/>: the rows up to the first one
    /// whose address is a whole vector's run through the method (<c>StreamingStores.Head</c>), the loop with those
    /// columns' loads dropped and their stores non-temporal (<c>StreamingStores.Store</c>, which also checks the
    /// alignment), then the fence; it returns <c>i</c>, and the loops after it take the rows left as ever. Execute calls
    /// it only for a run past the last-level cache (<c>StreamingStores.Pays</c>, the bytes per row of every column the
    /// method takes), and the method is <c>NoInlining</c>: a run that pays is long (<c>StreamingStores.MinRows</c>), so
    /// the call costs nothing there, and a pass in the cache keeps the code it had, with one test per run.
    /// </summary>
    private static string StreamLoop(Kernel.Code simd, Kernel.FlatCode? flat, string[] components, string call, string columns,
        IReadOnlyList<Scoped> names, StringBuilder members)
    {
        var streamed = flat != null ? flat.Streamed : simd.Streamed;
        if (streamed.Length == 0) return "";
        // The rows are aligned on the narrowest streamed column (a pair's wider column is then aligned too; a store whose
        // address is not aligned is a plain one all the same).
        int align = streamed.FirstOrDefault(k => simd.Columns[k - 1] == simd.Lane) is var narrow and > 0 ? narrow : streamed[0];
        var (body, stores) = Kernel.Streaming(flat != null ? flat.Body : simd.Body, flat != null ? flat.Stores : simd.Stores, simd.Columns, streamed);
        var loop = new StringBuilder();
        foreach (var line in (flat != null ? flat.Setup : simd.Setup).Split('\n')) if (line.Length > 0) loop.Append(line).Append('\n');
        if (flat != null) body = HoistSpreads(body, simd, loop);
        string vectorBytes = $"{Kernel.V}<byte>.Count";
        if (flat != null)
        {
            // i counts lanes: the head is whole rows, run through the method, then lanes again.
            loop.Append($"i /= {flat.Fields};\n");
            loop.Append($"for (nint __end = i + global::EasyEcs.StreamingStores.Head(ref e{align}, i * {flat.Fields}, {flat.Fields}, {vectorBytes}); i < __end; i++)\n    {call}\n");
            loop.Append($"i *= {flat.Fields};\n");
            string count = $"{Kernel.V}<{simd.Lane}>.Count";
            loop.Append($"for (nint end = lanes - (lanes - i) % ({count} * {flat.Fields}); i < end; i += {count})\n{{\n");
        }
        else
        {
            string vector = $"{Kernel.V}<{simd.Lane}>";
            loop.Append($"for (nint __end = i + global::EasyEcs.StreamingStores.Head(ref e{align}, i, 1, {vectorBytes}); i < __end; i++)\n    {call}\n");
            loop.Append($"for (nint last = rows - {vector}.Count; i <= last; i += {vector}.Count)\n{{\n");
        }
        foreach (var line in (body + stores).Split('\n')) if (line.Length > 0) loop.Append("    ").Append(line).Append('\n');
        loop.Append("}\nglobal::EasyEcs.StreamingStores.Fence();\n");
        Constants(loop);
        string text = Unheld(loop.Replace(Kernel.Visited, "ulong.MaxValue").Replace(Kernel.Row, "(int)i").ToString());
        string wide = flat != null ? $"{Vector512}.IsHardwareAccelerated" : Wide(Hardware(simd), null);
        string narrowGuard = flat != null ? $"{Vector}.IsHardwareAccelerated" : Narrow(Hardware(simd), null);
        string wideText = flat != null ? text.Replace(Kernel.SquareRoot, Vector512 + ".Sqrt(").Replace(Kernel.V, Vector512).Replace(Kernel.LanesForm, "In512") : Wide(text, null);
        string narrowText = flat != null ? MaskedNumbers(text).Replace(Kernel.V, Vector).Replace(Kernel.LanesForm, "") : Narrow(text, null);

        var method = new StringBuilder();
        method.Append($"if ({wide})\n{{\n");
        Indented(method, "    ", wideText);
        method.Append($"}}\nelse if ({narrowGuard})\n{{\n");
        Indented(method, "    ", narrowText);
        method.Append("}\n");
        var used = Used(method.ToString(), names);
        const string inner = "            ";
        members.Append("\n        [global::System.Runtime.CompilerServices.MethodImpl(global::System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]\n");
        members.Append($"        private nint __Stream({string.Join(", ", used.Select(u => u.Parameter))})\n        {{\n");
        string[] refs = columns.Split('\n');
        for (int k = 1; k <= components.Length; k++)
            if (Names(method.ToString(), $"e{k}")) members.Append(inner).Append(refs[k - 1]).Append('\n');
        Indented(members, inner, method.ToString());
        members.Append($"{inner}return i;\n        }}\n");
        string bytes = string.Join(" + ", components.Select(c => $"global::System.Runtime.CompilerServices.Unsafe.SizeOf<{c}>()"));
        return $"if (global::EasyEcs.StreamingStores.Pays(in entities, rows, {bytes})) i = __Stream({string.Join(", ", used.Select(u => u.Argument))});\n";
    }

    /// <summary>
    /// The loops of a method that treats each field alike (<see cref="Kernel.FlatCode"/>): the columns as flat arrays of
    /// <c>rows * fields</c> lanes, no shuffles. The vector loops end at a multiple of <c>Count * fields</c> lanes, whole
    /// rows, so <c>i</c> becomes a row again for the rows left (<see cref="EmitLoops"/>), which run the method.
    /// A masked word's loops (<paramref name="masked"/>, a whole value's: <see cref="MaskedFlat"/>) skip the vectors of no
    /// passing row: where a vector holds one row or a part of one (<c>Count &lt;= fields</c>), by the row's bit of the
    /// word, the vector then stored as computed; where it holds several (Vector512 of 4-byte lanes, 8 lanes a row), by
    /// their lane mask (<c>Interleaved.RowLanes32In512</c>), each written column selected against its value in memory, so
    /// the rows that do not pass keep theirs.
    /// </summary>
    private static List<Loop> FlatLoops(Kernel.FlatCode flat, Kernel.Code simd, bool masked = false)
    {
        string Text(string vector, int count)
        {
            var loop = new StringBuilder();
            string lanes = $"{Kernel.V}<{simd.Lane}>.Count";
            string chunk = $"{lanes} * {flat.Fields}"; // whole vectors of whole rows
            int places = flat.Partial && flat.Fields == 3 ? 3 : 1; // the vectors of a chunk that differ (Kernel.Place)
            foreach (var line in flat.Setup.Split('\n'))
                for (int place = 0; line.Length > 0 && place < (line.Contains(Kernel.Place) ? places : 1); place++) loop.Append(line.Replace(Kernel.Place, $"{place}")).Append('\n');
            string body = HoistSpreads(flat.Body, simd, loop);
            if (masked && count > flat.Fields) loop.Append($"var __rb = global::EasyEcs.Interleaved.RowBits32In512({flat.Fields});\n");
            loop.Append($"for (nint end = lanes - (lanes - i) % ({chunk}); i < end; i += {lanes})\n{{\n");
            string stores = flat.Stores;
            // the vector's rows tested on the word's bits: a mask local would leave its k register for a vector
            // (vpmovm2d, then vptestmd for the test), the lesson of shape 4
            if (masked) loop.Append($"    if (((pass >> (int)(i >> {Log2(flat.Fields)})) & {(count > flat.Fields ? (1 << (count / flat.Fields)) - 1 : 1)}) == 0) continue; // the vector's row{(count > flat.Fields ? "s" : "")}\n");
            if (masked && flat.Selected512)
            {
                // the masked stores' masks anded with the word's rows' lanes: a row that does not pass is not written
                string mask = $"global::EasyEcs.Interleaved.RowLanes32In512(pass, i, {flat.Fields}, __rb)";
                if (simd.Lane != "int") mask = $"{Kernel.V}.As<int, {simd.Lane}>({mask})";
                stores = stores.Replace("global::EasyEcs.Interleaved.StoreSelected(", $"global::EasyEcs.Interleaved.StoreSelected({mask} & ");
            }
            else if (masked && count > flat.Fields)
            {
                // several rows a vector: each store kept against the column's value under their lane mask, built in the
                // select so the compare stays a mask register (vpcmpeqd k1, then vpblendmd {k1})
                string mask = $"global::EasyEcs.Interleaved.RowLanes32In512(pass, i, {flat.Fields}, __rb)";
                if (simd.Lane != "int") mask = $"{Kernel.V}.As<int, {simd.Lane}>({mask})";
                stores = FlatStore.Replace(stores, m => $"{Kernel.V}.StoreUnsafe({Kernel.V}.ConditionalSelect({mask}, {m.Groups[1].Value}, {Kernel.V}.LoadUnsafe(ref {m.Groups[2].Value}, (nuint)i)), ref {m.Groups[2].Value}, (nuint)i);");
            }
            if (places == 1) loop.Append(Indent((body + stores).Replace(Kernel.Place, "0")));
            else
                for (int place = 0; place < places; place++)
                    loop.Append("    {\n").Append(Indent(Indent((body + stores).Replace(Kernel.Place, $"{place}")))).Append(place < places - 1 ? $"    }}\n    i += {lanes};\n" : "    }\n");
            loop.Append("}\n");
            // (a masked loop's body runs under a continue: its constants stay setup locals, which the JIT hoists)
            if (!masked) Constants(loop);
            return loop.ToString();
        }
        string guard = $"{Kernel.V}.IsHardwareAccelerated && lanes - i >= {Kernel.V}<{simd.Lane}>.Count * {flat.Fields}";
        int size = simd.Size; // the lane's bytes: Vector512 holds 64 / size lanes, Vector<T> at most 32 / size
        // stores under a mask (shape 32): AVX-512's alone
        if (flat.Selected512)
            return [new("Flat512", Avx512 + " && " + guard.Replace(Kernel.V, Vector512), Text(Vector512, 64 / size).Replace(Kernel.V, Vector512).Replace(Kernel.LanesForm, "In512"))];
        return
        [
            new("Flat512", guard.Replace(Kernel.V, Vector512), Text(Vector512, 64 / size).Replace(Kernel.SquareRoot, Vector512 + ".Sqrt(").Replace(Kernel.V, Vector512).Replace(Kernel.LanesForm, "In512")),
            // (a Vector<T> wider than 256 bits, DOTNET_MaxVectorTBitWidth=512, would hold several rows: its masked words run the method)
            new("Flat", guard.Replace(Kernel.V, Vector) + (masked ? $" && {Vector}<{simd.Lane}>.Count <= {flat.Fields}" : ""),
                MaskedNumbers(Text(Vector, 32 / size)).Replace(Kernel.V, Vector).Replace(Kernel.LanesForm, "")),
        ];
    }

    /// <summary>
    /// A flat loop's row values spread over their lanes (<c>Interleaved.Rows</c>) with their index vector a local declared
    /// into <paramref name="before"/>, the loop's setup: read inside the call, the JIT loaded the constant from memory every
    /// vector (Respawn's Vector512 loop: <c>vmovups zmm3, [RWD00]</c> beside a hoisted copy it left unused;
    /// lane-kernel.md, "Shape 33"). One local per column, of the column's lanes.
    /// </summary>
    private static string HoistSpreads(string body, Kernel.Code simd, StringBuilder before)
    {
        var declared = new HashSet<string>();
        return RowsCall.Replace(body, m =>
        {
            string name = "__sp" + m.Groups[2].Value;
            if (declared.Add(name))
                before.Append($"var {name} = global::EasyEcs.Interleaved.Spread{Kernel.LanesForm}<{simd.Columns[int.Parse(m.Groups[2].Value) - 1]}>({m.Groups[3].Value});\n");
            return $"{m.Groups[1].Value}, {name})";
        });
    }

    /// <summary>A flat loop's load of a row's value spread over its lanes, its arguments before the index vector.</summary>
    private static readonly Regex RowsCall = new(@"(global::EasyEcs\.Interleaved\.Rows" + Regex.Escape(Kernel.LanesForm) + @"\(ref e(\d+), i, (\d+))\)");

    /// <summary>
    /// Whether the masked words of <paramref name="simd"/>'s job carry its reductions' lanes from word to word (shape 31):
    /// they take its emitted loops (never the lane kernel's, which a masked word's reduction does not take, nor the method
    /// or a flat loop) and something folds (<see cref="Carried"/>). Its job then has <c>__FoldWords</c>, which a fused walk
    /// holding the job calls too.
    /// </summary>
    internal static bool FoldsWords(Kernel.Code? simd) => simd is { FlatOnly: false, MaskedScalar: false } && Carried(simd).Count > 0;

    /// <summary>
    /// The accumulators a masked word's loops carry from word to word (shape 31): each one the fold reads, declared by
    /// its setup as a broadcast (<c>var __a1_0 = Vector.Create&lt;int&gt;(...)</c>) or a count (<c>var __a1_2c = 0;</c>),
    /// with its type. None for a kept row (its lanes hold rows of the word's own entities, and between two words a whole
    /// run folds into the partial result first, so a tie would keep the later row), a job whose every row takes the
    /// vector form (its tail folds its own lanes), or a fold of one sum (as cheap as carrying it).
    /// </summary>
    private static List<(string Name, string Type)> Carried(Kernel.Code simd)
    {
        var carried = new List<(string, string)>();
        if (simd.VectorTail || simd.Fold.Length == 0 || simd.Fold.Contains("KeptRow")) return carried;
        foreach (Match m in FoldedLanes.Matches(simd.Fold))
        {
            string name = m.Value;
            if (carried.Any(c => c.Item1 == name)) continue;
            // a vector's lanes, or a count of a long sum's lanes (Kernel.Counted: an int, CountWhereAllBitsSet per vector)
            var line = Regex.Match(simd.Setup, $@"(?m)^var {name} = (?:{Regex.Escape(Kernel.V)}\.Create<([\w.:]+)>\(|(0);$)");
            if (!line.Success) return [];
            carried.Add((name, line.Groups[2].Success ? "int" : $"{Kernel.V}<{line.Groups[1].Value}>"));
        }
        // the fold reads nothing else of the loop's (a local of the word's would not reach the job's method)
        if (Regex.IsMatch(FoldedLanes.Replace(simd.Fold, ""), @"\b__[a-z]+\d")) return [];
        // One sum's fold per word (a few shuffles and adds) costs what its carried form does (a flag's test, the
        // carried lanes loaded, added and stored): CycleHoles' one count at 256 bits ran 4-10 % slower carried, level
        // at the other widths. A fold of several accumulators, or a Min / Max (a tree of halves; of floats the IEEE
        // sequence, three instructions a step), pays: TallyHoles 4-18 % and SpreadHoles 8-58 % faster.
        return carried.Count >= 2 || ReduceOp.FoldsByTree(simd.Fold) ? carried : [];
    }

    private static readonly Regex FoldedLanes = new(@"\b__a\d+_\d+(?:_\d|c)?\b");

    /// <summary>The field of the thread's <c>__Carried</c> that carries <paramref name="accumulator"/> (<c>__a1_0</c>) across masked words, per width.</summary>
    private static string WordField(string accumulator) => "__carried.__w" + accumulator.Substring(3) + Kernel.LanesForm;

    /// <summary>
    /// A masked word's loop (<paramref name="text"/>, both widths' text) whose reductions carry their lanes across the
    /// words of a table (shape 31): the masked runner hands the job one word of 64 rows at a time, and the loop started
    /// its accumulators at the identity and folded them into the partial result after each word: per word four folds
    /// against four vectors of work (Tally at 512 bits). Now each word's lanes go after its loop into the thread's object
    /// of the job's type (<see cref="WordField"/>) with one operation of the fold's (a sum, a Min, a Max), the first word
    /// of the job's in the table copied (its flag <c>__words</c> set); the runner folds them once per table or chunk
    /// (<c>FoldWords</c>, <see cref="FoldWordsText"/>). A sum wraps or is FloatMode.Fast's, a Min or Max takes any
    /// order: the result does not depend on where the lanes fold.
    /// </summary>
    private static string CarriedWords(string text, string fold, List<(string Name, string Type)> carried)
    {
        string ran = "__words" + Kernel.LanesForm;
        foreach (var line in fold.Split('\n'))
        {
            if (line.Length == 0) continue;
            int found = text.LastIndexOf("\n" + line + "\n", System.StringComparison.Ordinal);
            if (found < 0) throw new System.InvalidOperationException($"a masked word's loop without its fold's line {line}");
            text = text.Remove(found + 1, line.Length + 1);
        }
        // Each word's lanes start at the identity as before, a chain of their own, and go into the carried lanes with one
        // operation of the fold's: carried across the words, a float Min / Max (vrangeps and two vfixupimmps, 13 cycles)
        // chained every vector of the table, and SpreadHoles at 256 bits ran 15 % slower than its fold per word.
        var combine = new StringBuilder();
        var first = new StringBuilder();
        foreach (var (name, _) in carried)
        {
            string line = fold.Split('\n').First(l => Names(l, name));
            string field = WordField(name);
            combine.Append($"    {ReduceOp.OfFold(line).Into(Kernel.V, field, name)}\n");
            first.Append($"    {field} = {name};\n");
        }
        return text + $"if ({ran})\n{{\n{combine}}}\nelse\n{{\n{first}    {ran} = true;\n}}\n";
    }

    /// <summary>
    /// The object that carries a masked word's lanes (<see cref="CarriedWords"/>), the job's flags and <c>__FoldWords</c>, which the
    /// runner calls through <c>FoldWords</c> after a table's or chunk's last word: each width whose loop ran folds its
    /// lanes into the partial results (the fold its loop had after each word) and starts again at the identity.
    /// Out of line: once per table, and the walk over words keeps its registers.
    /// </summary>
    private static string FoldWordsText(Kernel.Code simd, List<(string Name, string Type)> carried, IEnumerable<bool> widths, System.Func<int, string> field)
    {
        // The lanes in an object of the thread's (__Carried: one per job type and thread, made on its first word), the
        // job holding its reference and its flags: in the job's own fields the 512 bytes every pass's `new` zeroed, and
        // its partial result written into them and read whole, cost a pass over 37 rows 2-5 ns at every width; in
        // [ThreadStatic] statics of struct type, boxed, each word called the runtime's helper; taken on the first word, its
        // call kept the word's loop index live across it, in the frame (CycleHoles 15 % slower). The runner calls the fold
        // before a table's first word too, which takes the thread's object then. A thread runs one table's or chunk's
        // words at a time, and each job starts at the identity on its own first word (its flag), so a pass that threw
        // leaves nothing the next one reads, and a copy of the job made on another thread takes that thread's object.
        var sb = new StringBuilder("\n");
        var lanes = new StringBuilder();
        var foldText = new StringBuilder();
        foreach (bool wide in widths.Distinct())
        {
            string form = wide ? "In512" : "", vector = wide ? Vector512 : Vector;
            foreach (var (name, type) in carried) lanes.Append($"            public {type.Replace(Kernel.V, vector)} {WordField(name).Substring("__carried.".Length).Replace(Kernel.LanesForm, form)};\n");
            sb.Append($"        private bool __words{form};\n");
            string text = simd.Fold;
            foreach (var (name, _) in carried) text = Regex.Replace(text, $@"\b{name}\b", WordField(name));
            text = wide ? Wide(text, simd.Wide) : Narrow(text, simd.Wide);
            foldText.Append($"            if (__words{form})\n            {{\n");
            Indented(foldText, "                ", text.Replace(Kernel.LanesForm, form));
            foldText.Append($"                __words{form} = false;\n            }}\n");
        }
        foldText.Append("            __carried = __Carried.OfThread();\n");
        sb.Append("        private __Carried __carried;\n\n");
        sb.Append("        private sealed class __Carried\n        {\n").Append(lanes);
        sb.Append("\n            [global::System.ThreadStatic] private static __Carried __thread;\n\n");
        sb.Append("            internal static __Carried OfThread() => __thread ??= new __Carried();\n        }\n");
        sb.Append("\n        [global::System.Runtime.CompilerServices.MethodImpl(global::System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]\n");
        sb.Append("        internal void __FoldWords()\n        {\n");
        string all = foldText.ToString();
        // a run's partial result (l2, a copy of the field a2 in Execute) is the field itself here
        foreach (string l in Regex.Matches(all, @"\bl(\d+)\b").Cast<Match>().Select(m => m.Groups[1].Value).Distinct())
            sb.Append($"            ref var l{l} = ref {field(int.Parse(l))};\n");
        sb.Append(all).Append("        }\n");
        return sb.ToString();
    }

    /// <summary>A flat loop's store of a column (<see cref="Kernel.FlatCode.Stores"/>): the value and the column's ref.</summary>
    private static readonly Regex FlatStore = new(Regex.Escape(Kernel.V) + @"\.StoreUnsafe\((__c\d+_0), ref (e\d+), \(nuint\)i\);");

    /// <summary>
    /// Whether the masked words of <paramref name="simd"/> take its flat loop (shape 30): a whole value's job
    /// (<see cref="Kernel.Code.FlatOnly"/>, a flat loop its only loop) of a power of two of 4- or 8-byte lanes a row, so
    /// a vector holds whole rows or a part of one. Otherwise they run the method row by row.
    /// </summary>
    internal static bool MaskedFlat(Kernel.Code simd) =>
        simd is { FlatOnly: true, MaskedScalar: false, Flat.Fields: var n, Size: 4 or 8 } && (n & (n - 1)) == 0;

    private static int Log2(int n)
    {
        int log = 0;
        while ((1 << log) < n) log++;
        return log;
    }

    /// <summary>Appends each line of <paramref name="text"/> after <paramref name="indent"/>.</summary>
    private static void Indented(StringBuilder sb, string indent, string text)
    {
        foreach (var line in text.Split('\n')) if (line.Length > 0) sb.Append(indent).Append(line).Append('\n');
    }

    /// <summary>Whether <paramref name="text"/> names <paramref name="name"/> as a whole identifier.</summary>
    private static bool Names(string text, string name)
    {
        for (int at = text.IndexOf(name, System.StringComparison.Ordinal); at >= 0; at = text.IndexOf(name, at + 1, System.StringComparison.Ordinal))
            if ((at == 0 || !IsWord(text[at - 1])) && (at + name.Length == text.Length || !IsWord(text[at + name.Length])))
                return true;
        return false;
    }

    /// <summary>A row's <paramref name="call"/> of the method with its index, <c>i</c>, named <paramref name="index"/>.</summary>
    private static string Row(string call, string index) => System.Text.RegularExpressions.Regex.Replace(call, @"(?<![\w@.])i(?!\w)", index);

    private static bool IsWord(char c) => char.IsLetterOrDigit(c) || c == '_' || c == '@';

    /// <summary>
    /// The IL locals the C# compiler declares for <paramref name="text"/> (statements the generator wrote), counted
    /// from above: every declared name (<c>var</c>, a typed or <c>ref</c> local, an <c>out</c> variable, a loop's
    /// variable) is one, and a <c>default</c> argument (the method's owner) is the one temporary it adds, shared by every
    /// statement. The compiler keeps a slot per declared local (two of one type in scopes that do not overlap are two)
    /// and drops one only when its value is used once, right where it is set; so the count is exact or above, measured
    /// on every job of the benchmarks and tests.
    /// </summary>
    internal static int Locals(string text) => Declarations.Matches(text).Count + (Defaults.IsMatch(text) ? 1 : 0);

    private static readonly Regex Defaults = new(@"\bdefault\b(?!\s*\()");

    private static readonly Regex Declarations = new(
        @"(?<![\w.])(?:(?:var|bool|int|nint|uint|ulong|long|float|double)\s+@?\w+\s*(?:=(?!=)|;)|ref\s+(?:readonly\s+)?[\w.:<>\[\], ]+?\s+@?\w+\s*=\s*ref\b|out\s+(?:var|[\w.:<>\[\], ]+?)\s+(?!_\b)@?\w+(?=\s*[,)])|,\s*lanes\s*=)");
}
