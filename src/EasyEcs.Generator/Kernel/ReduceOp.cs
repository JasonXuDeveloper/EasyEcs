using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Operations;

namespace EasyEcs.Generator;

/// <summary>
/// The table of the operations a vector loop reduces rows with, one row each: what a lane starts at, the step that
/// combines two vectors of lanes, how a vector's lanes fold into the value held before, and how code writes it. Every
/// place that reduces reads it: a caller's value by <c>ref</c>, a singleton by <c>ref</c>, a <c>Reduce&lt;T&gt;</c>
/// (attributes or a hand-written <c>Combine</c>), a variable an element loop writes (Kernel.cs, Kernel.Loops.cs), and the
/// loops that keep two sets of lanes or carry them between masked words (SystemGenerator.Loops.cs, .Lanes.cs). A new
/// operation is a row here, and its <c>ILaneFold</c> in Core's LaneKernel.Folds.cs. (A row kept by its key,
/// <c>[MinBy]</c> / <c>[MaxBy]</c>, is <see cref="Min"/> or <see cref="Max"/> of the key with the row's lanes beside it:
/// Kernel.KeptRow.)
/// <para>
/// Each is exact in lanes for the types it takes: an integer sum or product wraps, so any order gives the rows' result;
/// Min and Max take any order (floats as IEEE 754:2019 and Math do, NaN and -0 included), and so do the bitwise
/// operations. A sum or product of floats rounds by its order (<see cref="Ordered"/>): only under FloatMode.Fast.
/// A bool is a mask of the loop's lanes, whatever their size (all ones or zero).
/// </para>
/// </summary>
internal sealed record ReduceOp
{
    /// <summary>The operation as messages name it: the sum, the Min.</summary>
    public string Noun { get; }

    /// <summary>The C# operator (<c>+</c>), or "" for one that is a method: <see cref="Method"/>.</summary>
    private readonly string _sign;

    /// <summary>The method of Math and of the vectors (<c>Min</c>), or "" for an operator.</summary>
    private readonly string _method;

    /// <summary>The operator's step in the core (<c>ILaneFold</c>), or "" where the vectors or the core fold it by a member of its own.</summary>
    private readonly string _fold;

    private ReduceOp(string noun, string sign, string method, string fold) => (Noun, _sign, _method, _fold) = (noun, sign, method, fold);

    public static readonly ReduceOp Sum = new("sum", "+", "", "");
    public static readonly ReduceOp Product = new("product", "*", "", "ProductFold");
    public static readonly ReduceOp And = new("and", "&", "", "AndFold");
    public static readonly ReduceOp Or = new("or", "|", "", "OrFold");
    public static readonly ReduceOp Xor = new("exclusive or", "^", "", "XorFold");
    public static readonly ReduceOp Min = new("Min", "", "Min", "");
    public static readonly ReduceOp Max = new("Max", "", "Max", "");

    /// <summary>How code writes a reduction of a variable, for a reason.</summary>
    public static string Forms(string x) => $"'{x} += e' (-=, ++, *=, &=, |=, ^=) or '{x} = Math.Min({x}, e)' (Max)";

    private bool IsBitwise => _sign is "&" or "|" or "^";

    /// <summary>The operation a reduction attribute declares.</summary>
    public static ReduceOp Of(Parts.Op op) => op switch
    {
        Parts.Op.Sum => Sum,
        Parts.Op.Product => Product,
        Parts.Op.Min => Min,
        Parts.Op.Max => Max,
        Parts.Op.All => And,
        _ => Or,
    };

    /// <summary>The attribute that declares the operation for a field of <paramref name="type"/>, or null when none does (the bits of a number).</summary>
    public Parts.Op? Attribute(ITypeSymbol? type) =>
        this == Sum ? Parts.Op.Sum : this == Product ? Parts.Op.Product : this == Min ? Parts.Op.Min : this == Max ? Parts.Op.Max
        : !IsBool(type) ? null : this == And ? Parts.Op.All : this == Or ? Parts.Op.Any : null;

    private static bool IsBool(ITypeSymbol? type) => type?.SpecialType == SpecialType.System_Boolean;
    private static bool IsFloat(ITypeSymbol? type) => type?.SpecialType is SpecialType.System_Single or SpecialType.System_Double;

    /// <summary>Whether the operation's result on <paramref name="type"/> depends on the order of the rows (it rounds).</summary>
    public bool Ordered(ITypeSymbol type) => IsFloat(type) && (this == Sum || this == Product);

    /// <summary>
    /// Whether a vector's step on <paramref name="type"/> takes several cycles, each waiting for the one before: the loop
    /// keeps two sets of lanes (SystemGenerator.Paired).
    /// </summary>
    public bool Chained(ITypeSymbol type) => IsFloat(type) || this == Product;

    /// <summary>
    /// What a lane starts at, a value of <paramref name="element"/> (the lanes of <paramref name="type"/>; a bool's mask):
    /// it changes nothing it is combined with (-0 for a float sum, which keeps a -0).
    /// </summary>
    public string Identity(ITypeSymbol type, string element)
    {
        if (this == And) return element is "byte" or "ushort" or "uint" or "ulong" ? element + ".MaxValue" : $"~({element})0"; // every bit set
        if (this == Product) return $"({element})1";
        if (this == Min) return element + (IsFloat(type) ? ".PositiveInfinity" : ".MaxValue");
        if (this == Max) return element + (IsFloat(type) ? ".NegativeInfinity" : ".MinValue");
        return $"{(IsFloat(type) ? "-" : "")}({element})0";
    }

    /// <summary>Two vectors combined lane by lane; <paramref name="vectors"/> names the vectors' type (<c>Vector512</c>, a lane type).</summary>
    public string Step(string vectors, string a, string b) => _sign.Length > 0 ? $"{a} {_sign} {b}" : $"{vectors}.{_method}({a}, {b})";

    /// <summary><see cref="Step"/> as an operand: an operator's in parentheses.</summary>
    public string Term(string vectors, string a, string b) => _sign.Length > 0 ? $"({Step(vectors, a, b)})" : Step(vectors, a, b);

    /// <summary>The statement combining vector <paramref name="b"/> into <paramref name="a"/>.</summary>
    public string Into(string vectors, string a, string b) => _sign.Length > 0 ? $"{a} {_sign}= {b};" : $"{a} = {Step(vectors, a, b)};";

    /// <summary>
    /// The step where only the lanes of <paramref name="lanes"/> take part, for an operation whose identity is made of the
    /// same bits (a bitwise one: the value's bits cleared, or set, in the other lanes), else null: a select keeps them.
    /// <paramref name="value"/> null is a bool true for an or, false for an and: the lanes themselves.
    /// </summary>
    public string? StepWhere(string a, string? value, string lanes) => !IsBitwise ? null
        : this == And ? $"({a} & {(value == null ? $"~{lanes}" : $"({value} | ~{lanes})")})"
        : $"({a} {_sign} {(value == null ? lanes : $"({value} & {lanes})")})";

    /// <summary>
    /// The statements that fold the vectors <paramref name="lanes"/> (one, or the halves of lanes twice as wide) into
    /// <paramref name="into"/>, a value of <paramref name="type"/>. A sum folds as the vectors' horizontal sum, a Min / Max,
    /// a product and a bitwise operation by a tree of halves (LaneKernel.MinAcross, Across), a bool by one test of its mask.
    /// </summary>
    public IEnumerable<string> Fold(string into, ITypeSymbol type, string element, IReadOnlyList<string> lanes)
    {
        const string kernel = "global::EasyEcs.LaneKernel.";
        if (lanes.Count == 0) yield break;
        string cast = type.ToDisplayString(Symbols.Fqn), held = type.TypeKind == TypeKind.Enum ? $"({element}){into}" : into;
        if (this == Sum)
        {
            // the halves of integers added lane by lane first: one horizontal sum less (floats keep their lanes' order)
            if (!IsFloat(type) && lanes.Count == 2) lanes = [Step(Kernel.V, lanes[0], lanes[1])];
            foreach (var half in lanes) yield return $"{into} = unchecked(({cast})({held} + {Kernel.V}.Sum({half})));\n";
            yield break;
        }
        // a widened field's two halves combined lane by lane first, then one tree (any order: IEEE's for floats): a fold
        // apart per half took a cell pass's job, three widths of folds, to the JIT's 512 locals, the folds past it calls
        // (TileTally; lane-kernel.md, "Shape 29")
        string all = lanes.Count == 1 ? lanes[0] : Step(Kernel.V, lanes[0], lanes[1]);
        if (_method.Length > 0) yield return $"{into} = global::System.Math.{_method}({into}, {kernel}{_method}Across({all}));\n";
        else if (IsBool(type))
            yield return $"{into} {_sign}= " + (this == Or ? $"{kernel}AnyAcross({all})" : this == And ? $"{kernel}AllAcross({all})"
                : $"{kernel}Across<{element}, global::EasyEcs.{_fold}>({all}) != 0") + ";\n";
        else yield return $"{into} = unchecked(({cast})({held} {_sign} {kernel}Across<{element}, global::EasyEcs.{_fold}>({all})));\n";
    }

    /// <summary>The operation the fold's statement <paramref name="line"/> (<see cref="Fold"/>) folds by.</summary>
    public static ReduceOp OfFold(string line) =>
        line.Contains(".MinAcross(") ? Min : line.Contains(".MaxAcross(") ? Max
        : line.Contains(".AnyAcross(") ? Or : line.Contains(".AllAcross(") ? And
        : new[] { Product, And, Or, Xor }.FirstOrDefault(op => line.Contains("." + op._fold + ">")) ?? Sum;

    /// <summary>Whether <paramref name="fold"/> folds lanes by a tree of halves: several shuffles and steps, where a sum or a bool's test is a few instructions.</summary>
    public static bool FoldsByTree(string fold) => Tree.IsMatch(fold);

    /// <summary>
    /// A paired loop (<paramref name="loop"/>, over <paramref name="rows"/>) and its sets' combines after it
    /// (<paramref name="combines"/>). A product's combine takes 10 to 15 cycles, as much as a short run's rows one by one, so
    /// both are skipped where no pair fits; the other steps cost less than the test saves.
    /// </summary>
    public static string PairOf(IEnumerable<Chain> chains, string rows, string count, string loop, string combines) =>
        !chains.Any(c => c.Op == Product) ? loop + combines
        : $"if ({rows} - i >= 2 * {count})\n{{\n{string.Concat((loop + combines).Split('\n').Where(l => l.Length > 0).Select(l => "    " + l + "\n"))}}}\n";

    private static readonly Regex Tree = new(@"\.(?:MinAcross|MaxAcross)\(|\.Across<");

    // ---------------- how code writes a reduction ----------------

    /// <summary>
    /// One write of a reduced variable: <c>total += e</c> and its forms. <paramref name="Value"/> is what the row adds
    /// (null: 1, for <c>++</c> / <c>--</c>; a bool constant, <c>found = true</c>), subtracted where
    /// <paramref name="Negated"/>.
    /// </summary>
    /// <param name="Guarded"><c>if (x &gt; total) total = x;</c>: equal to the Max for an integer, not for a float (NaN, -0).</param>
    public readonly record struct Write(ReduceOp Op, IOperation? Value, bool Negated = false, bool Guarded = false);

    /// <summary>
    /// How <paramref name="statement"/> (an assignment, an increment, an <c>if</c>) combines its row into the variable
    /// <paramref name="isTotal"/> recognizes, or null when it writes it in another way or reads it besides:
    /// <list type="bullet">
    /// <item><c>t += e</c>, <c>t -= e</c>, <c>t++</c>, <c>t--</c>, <c>t *= e</c>, <c>t &amp;= e</c>, <c>t |= e</c>, <c>t ^= e</c>;</item>
    /// <item><c>t = t + e</c> and the other operators, either side (<c>-</c>: t on the left), <c>t = t || e</c>, <c>t = t &amp;&amp; e</c>;</item>
    /// <item><c>t = Math.Min(t, e)</c>, <c>Max</c>, either side;</item>
    /// <item><c>if (e &gt; t) t = e;</c>, the comparison either way round;</item>
    /// <item><c>t = true</c> (an or) and <c>t = false</c> (an and) of a bool, under the conditions around it.</item>
    /// </list>
    /// </summary>
    public static Write? Read(IOperation statement, System.Func<IOperation, bool> isTotal)
    {
        var write = statement switch
        {
            ICompoundAssignmentOperation { IsChecked: false, OperatorMethod: null } a when isTotal(a.Target) && OfOperator(a.OperatorKind) is { } op =>
                new Write(op, a.Value, a.OperatorKind == BinaryOperatorKind.Subtract),
            IIncrementOrDecrementOperation { IsChecked: false, OperatorMethod: null } a when isTotal(a.Target) => new Write(Sum, null, a.Kind == OperationKind.Decrement),
            ISimpleAssignmentOperation { IsRef: false } a when isTotal(a.Target) => Assigned(a, isTotal),
            IConditionalOperation { Type: null } branch => Extremum(branch, isTotal),
            _ => (Write?)null,
        };
        return write is { Value: { } value } && value.DescendantsAndSelf().Any(isTotal) ? null : write;
    }

    /// <summary>The operation every write of the variable <paramref name="isTotal"/> recognizes makes in <paramref name="body"/>, when nothing else reads or writes it; else null.</summary>
    public static ReduceOp? Of(IOperation body, System.Func<IOperation, bool> isTotal)
    {
        ReduceOp? op = null;
        foreach (var use in body.DescendantsAndSelf().Where(isTotal))
        {
            Write? write = null;
            for (var at = use.Parent; at != null && write == null && at != body.Parent; at = at.Parent)
                if (at is IConditionalOperation { Type: null } or IExpressionStatementOperation or IReturnOperation { IsImplicit: true })
                    write = Read(at is IConditionalOperation ? at : at is IExpressionStatementOperation e ? e.Operation : ((IReturnOperation)at).ReturnedValue ?? at, isTotal);
            if (write is not { } found || op != null && op != found.Op) return null;
            op = found.Op;
        }
        return op;
    }

    /// <summary>
    /// The operation <paramref name="value"/> combines two operands by (<c>a + b</c>, <c>a || b</c>, <c>Math.Min(a, b)</c>),
    /// or null: what a hand-written Combine sets a field to, and the right side of <c>t = t + e</c>.
    /// </summary>
    public static (ReduceOp Op, IOperation Left, IOperation Right)? Combination(IOperation value) => value switch
    {
        IBinaryOperation { OperatorMethod: null, IsChecked: false } b when b.OperatorKind != BinaryOperatorKind.Subtract && OfOperator(b.OperatorKind) is { } op =>
            (op, b.LeftOperand, b.RightOperand),
        IInvocationOperation { Instance: null, Arguments.Length: 2, TargetMethod: { Name: "Min" or "Max" } m } call when Kernel.IsMath(m) =>
            (m.Name == "Min" ? Min : Max, call.Arguments[0].Value, call.Arguments[1].Value),
        _ => null,
    };

    private static ReduceOp? OfOperator(BinaryOperatorKind kind) => kind switch
    {
        BinaryOperatorKind.Add or BinaryOperatorKind.Subtract => Sum,
        BinaryOperatorKind.Multiply => Product,
        BinaryOperatorKind.And or BinaryOperatorKind.ConditionalAnd => And,
        BinaryOperatorKind.Or or BinaryOperatorKind.ConditionalOr => Or,
        BinaryOperatorKind.ExclusiveOr => Xor,
        _ => null,
    };

    private static Write? Assigned(ISimpleAssignmentOperation a, System.Func<IOperation, bool> isTotal)
    {
        if (IsBool(a.Target.Type) && a.Value.ConstantValue is { HasValue: true, Value: bool constant }) return new Write(constant ? Or : And, a.Value);
        if (a.Value is IBinaryOperation { OperatorKind: BinaryOperatorKind.Subtract, OperatorMethod: null, IsChecked: false } less)
            return isTotal(less.LeftOperand) ? new Write(Sum, less.RightOperand, true) : null;
        if (Combination(a.Value) is not var (op, left, right)) return null;
        return isTotal(left) ? new Write(op, right) : isTotal(right) ? new Write(op, left) : null;
    }

    private static Write? Extremum(IConditionalOperation branch, System.Func<IOperation, bool> isTotal)
    {
        static IOperation Bare(IOperation x) { while (x is IConversionOperation { IsImplicit: true } c) x = c.Operand; return x; }
        var write = branch.WhenTrue is IBlockOperation { Operations: [var only] } ? only : branch.WhenTrue;
        if (branch.WhenFalse != null || write is not IExpressionStatementOperation { Operation: ISimpleAssignmentOperation { IsRef: false } a } || !isTotal(a.Target)
            || Bare(branch.Condition) is not IBinaryOperation { OperatorMethod: null, OperatorKind: BinaryOperatorKind.LessThan or BinaryOperatorKind.LessThanOrEqual
                or BinaryOperatorKind.GreaterThan or BinaryOperatorKind.GreaterThanOrEqual } compare) return null;
        bool left = isTotal(Bare(compare.LeftOperand));
        if (left == isTotal(Bare(compare.RightOperand))) return null;
        var value = Bare(left ? compare.RightOperand : compare.LeftOperand);
        if (Kernel.Text(Bare(a.Value)) != Kernel.Text(value)) return null;
        bool greater = compare.OperatorKind is BinaryOperatorKind.GreaterThan or BinaryOperatorKind.GreaterThanOrEqual; // x > total and total < x: a maximum
        return new Write(greater != left ? Max : Min, a.Value, Guarded: true);
    }

    public override string ToString() => Noun;
}

/// <summary>
/// A reduction's accumulator whose step takes several cycles a vector (<see cref="ReduceOp.Chained"/>), which a loop of two
/// vectors keeps two sets of.
/// </summary>
/// <param name="Op">How the sets combine; null for a kept row's key and row, which fold together (SystemGenerator.TwoSets).</param>
/// <param name="Ordered">Its rows' order shows in the result (a float sum under FloatMode.Fast): every form of the loop adds them in one order.</param>
internal readonly record struct Chain(string Name, ReduceOp? Op, bool Ordered = false);
