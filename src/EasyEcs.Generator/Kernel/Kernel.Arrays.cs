using System.Collections.Generic;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Operations;

namespace EasyEcs.Generator;

/// <summary>
/// Static fields a loop reads, and arrays in them (<c>static readonly float[] Xs</c>): the field's reference never
/// changes once its type is initialized, its elements may. An element at a constant index is a value of the run
/// (broadcast before the loop, read again after rows the method ran: <see cref="Reread"/>); at the counter of a loop
/// being unrolled it is broadcast from memory where it is used, as a local per element and step would take the job past
/// what a runner inlines (<see cref="FitUnrolled"/>); at an index of the row it is a table's lane (Kernel.Tables.cs).
/// Nothing in the loop checks an index: the job tests each array once per run (<see cref="Code.Arrays"/>), and a run
/// whose array is null or shorter than the loop reads goes to the method, row by row, which throws at the row it would.
/// What a caller's variable by <c>ref</c> may share with a static array is tested per run too (BodyMemory.cs).
/// </summary>
internal sealed partial class Kernel
{
    /// <summary>
    /// An array the loop reads without a check: the field as the job reads it and as the source names it, the length the
    /// reads need, the one it must have exactly (a loop to the array's own length, a table), and the setup's ref to its
    /// first element ("" for none).
    /// </summary>
    private sealed record ArrayRead(string Field, string Name, int Length, int? Exact, string First);

    /// <summary>The static arrays read so far, by field.</summary>
    private readonly Dictionary<string, ArrayRead> _arrays = new();

    /// <summary>The types with a static constructor of their own whose fields the loop reads, and whether every row reads one of them.</summary>
    private readonly Dictionary<INamedTypeSymbol, (string Field, bool Always)> _initialized = new(SymbolEqualityComparer.Default);

    /// <summary>The type that declares the method: its static constructor has run before the first row's call.</summary>
    private INamedTypeSymbol? _owner;

    /// <summary>Why this loop's job cannot test an array and run the method instead, or null (<see cref="Lane"/>).</summary>
    private string? _noArrays;

    /// <summary>Whether the uniform value being written is read at every vector, where it is used (<see cref="Uniform"/>).</summary>
    private bool _inPlace;

    // ---------------- the field ----------------

    /// <summary>
    /// The static readonly field <paramref name="op"/> reads: its own reference, or the placeholder that stands for one the
    /// job cannot name (Recorded.cs); null for anything else. The symbol is null where its assembly hides it.
    /// </summary>
    private (ITypeSymbol Type, IFieldSymbol? Field, string Owner)? StaticField(IOperation op)
    {
        while (op is IConversionOperation { Conversion.IsIdentity: true } c) op = c.Operand;
        return op switch
        {
            IFieldReferenceOperation { Field: { IsStatic: true, IsReadOnly: true } f } => (f.Type, f, f.ContainingType.Name),
            IInvocationOperation { TargetMethod: var placeholder } when Recorded.AccessOf(placeholder) is { IsStatic: true, IsReadOnly: true } access =>
                (placeholder.ReturnType, _compilation == null ? null : Recorded.Field(access, _compilation), access.Type.Substring(access.Type.LastIndexOfAny(['.', '+']) + 1)),
            _ => null,
        };
    }

    /// <summary>
    /// A static readonly field as the job reads it: by name, or through an accessor where the job cannot name it (a private
    /// field of the method's own type, or of a helper's: <see cref="Hidden"/>).
    /// </summary>
    private string StaticText(IOperation op, IFieldSymbol field)
    {
        Initializes(op, field.ContainingType, field.Name);
        if (BodyCopy.Blocking(field) == null) return $"{field.ContainingType.ToDisplayString(Symbols.Fqn)}.{field.Name}";
        return Recorded.AccessTo(field) is { } access ? Hidden(access, field.Type)
            : throw new Unsupported($"it reads {BodyCopy.Describe(BodyCopy.Blocking(field)!)}: make it internal", true);
    }

    /// <summary>
    /// The loop reads the field at the start of a run, before its first row does. For a type with a static constructor of its
    /// own that is when the constructor runs, which the program sees: it must be a time the first row reads the type too, or
    /// the method stays row by row (<see cref="CheckInitialized"/>). A type without one is initialized whenever the runtime likes.
    /// </summary>
    private void Initializes(IOperation op, INamedTypeSymbol owner, string field)
    {
        if (!SeesInitialization(owner, _owner)) return;
        _initialized.TryGetValue(owner, out var known);
        _initialized[owner] = (known.Field ?? field, known.Always || _alive == null && Always(op));
    }

    /// <summary>Whether every row that starts the method evaluates <paramref name="op"/> (no row has returned before it).</summary>
    internal static bool Always(IOperation op)
    {
        for (var (inner, outer) = (op, op.Parent); outer != null; (inner, outer) = (outer, outer.Parent))
            switch (outer)
            {
                case IConditionalOperation branch when inner != branch.Condition:
                case IBinaryOperation { OperatorKind: BinaryOperatorKind.ConditionalAnd or BinaryOperatorKind.ConditionalOr } both when inner == both.RightOperand:
                case ISwitchCaseOperation or ISwitchExpressionArmOperation or ICoalesceOperation or IConditionalAccessOperation or IAnonymousFunctionOperation or ILocalFunctionOperation or ITryOperation:
                case IForLoopOperation { Condition: not IBinaryOperation { RightOperand.ConstantValue.HasValue: true } and not IBinaryOperation { RightOperand: IPropertyReferenceOperation { Property.Name: "Length", Instance.Type: IArrayTypeSymbol } } } or IWhileLoopOperation or IForEachLoopOperation when Runs(inner, outer):
                    return false;
            }
        return true;
    }

    /// <summary>Whether <paramref name="inner"/> is a loop's body, which a loop of no steps does not run.</summary>
    private static bool Runs(IOperation inner, IOperation loop) => inner == ((ILoopOperation)loop).Body && loop is not IForEachLoopOperation { Collection.Type: IArrayTypeSymbol };

    /// <summary>
    /// Whether the program sees when <paramref name="owner"/> is initialized: it has a static constructor of its own, which has
    /// not run before a method of <paramref name="caller"/> is called.
    /// </summary>
    internal static bool SeesInitialization(INamedTypeSymbol owner, INamedTypeSymbol? caller) =>
        owner.StaticConstructors.Any(c => !c.IsImplicitlyDeclared) && !SymbolEqualityComparer.Default.Equals(owner, caller);

    /// <summary>Throws the reason of a method that may not initialize a type before its first row reads it (<see cref="Initializes"/>).</summary>
    private void CheckInitialized(bool everyRow)
    {
        foreach (var e in _initialized.OrderBy(e => e.Key.Name, System.StringComparer.Ordinal))
            if (!e.Value.Always || everyRow)
                throw new Unsupported(ReadsConditionally(e.Key, e.Value.Field, everyRow ? "in a loop that marks rows or emits records" : "only under a condition"), true);
    }

    private static string ReadsConditionally(INamedTypeSymbol type, string field, string where = "only under a condition") =>
        $"it reads {type.Name}.{field} {where}, and {type.Name} has a static constructor, which a vector loop would run before the first row that reads it: give the field its value where it is declared";

    // ---------------- the array ----------------

    /// <summary>The static readonly array <paramref name="op"/> is, or null.</summary>
    private (IArrayTypeSymbol Type, IFieldSymbol? Field, string Name)? StaticArray(IOperation op) =>
        StaticField(op) is ({ } type, var field, var owner) && type is IArrayTypeSymbol { IsSZArray: true } array
            ? (array, field, $"{owner}.{field?.Name ?? Recorded.AccessOf(((IInvocationOperation)Unconverted(op)).TargetMethod)!.Name}") : null;

    private static IOperation Unconverted(IOperation op)
    {
        while (op is IConversionOperation { Conversion.IsIdentity: true } c) op = c.Operand;
        return op;
    }

    /// <summary>The static array of a read the loop does not check, as the job names it: at least <paramref name="length"/> long, or exactly.</summary>
    private string ArrayOf(IOperation array, int length, bool exact = false)
    {
        if (_noArrays != null) throw new Unsupported($"it reads array '{Text(array)}' {_noArrays}");
        string field = Scalar(array);
        var read = _arrays.TryGetValue(field, out var known) ? known : new ArrayRead(field, StaticArray(array)!.Value.Name, 0, null, "");
        _arrays[field] = read with { Length = System.Math.Max(read.Length, length), Exact = exact ? length : read.Exact };
        return field;
    }

    /// <summary>Element <paramref name="k"/> of a static array, as scalar C#: from the setup by its index, in place from a ref to the first element.</summary>
    private string ArrayElement(IOperation array, int k)
    {
        string field = ArrayOf(array, k + 1);
        if (!_inPlace) return $"{field}[{k}]";
        var read = _arrays[field];
        if (read.First.Length == 0)
        {
            _arrays[field] = read = read with { First = Temp("arr") };
            _setup.Append($"ref {StaticArray(array)!.Value.Type.ElementType.ToDisplayString(Symbols.Fqn)} {read.First} = ref global::System.Runtime.InteropServices.MemoryMarshal.GetArrayDataReference({field});\n");
        }
        return $"global::System.Runtime.CompilerServices.Unsafe.Add(ref {read.First}, {k})";
    }

    /// <summary>The element a uniform read of an array names, or the reason it has no form here.</summary>
    private string ArrayElement(IArrayElementReferenceOperation access)
    {
        if (StaticArray(access.ArrayReference) == null)
            throw new Unsupported($"it reads '{Text(access)}', an element of an array that is not in a static readonly field: a vector loop reads the arrays of such fields, whose references do not change during the run");
        if (access.Indices.Length != 1 || StepConstant(access.Indices[0]) is not { } k)
            throw new Unsupported($"it reads '{Text(access)}' at an index the vector loop does not know: it reads an array's elements at constants, at the counter of a loop of constant bounds of at most {MaxSteps} steps, or at an int of the row");
        if (k < 0) throw new Unsupported($"it reads '{Text(access)}' at {k}, outside the array (which throws)");
        return ArrayElement(access.ArrayReference, k);
    }

    /// <summary>
    /// The int <paramref name="op"/> is in the step being translated: a constant, an unrolled loop's counter, their sums,
    /// differences and products (<c>Xs[2 * k + 1]</c>), or the length of a static array as declared; else null.
    /// </summary>
    private int? StepConstant(IOperation op)
    {
        while (op is IConversionOperation { IsImplicit: true } or IConversionOperation { Conversion.IsIdentity: true }) op = ((IConversionOperation)op).Operand;
        if (op.ConstantValue is { HasValue: true, Value: var constant }) return constant is int value ? value : null;
        switch (op)
        {
            case ILocalReferenceOperation { Local: var local }:
                return _constants.TryGetValue(local, out int step) ? step : null;
            case IPropertyReferenceOperation { Property.Name: "Length", Instance: { } array } when DeclaredLength(array) is { } length:
                ArrayOf(array, length, exact: true);
                return length;
            case IBinaryOperation { OperatorMethod: null, IsChecked: false } b when b.Type?.SpecialType == SpecialType.System_Int32
                && StepConstant(b.LeftOperand) is { } x && StepConstant(b.RightOperand) is { } y:
                return b.OperatorKind switch
                {
                    BinaryOperatorKind.Add => unchecked(x + y),
                    BinaryOperatorKind.Subtract => unchecked(x - y),
                    BinaryOperatorKind.Multiply => unchecked(x * y),
                    _ => null,
                };
            default:
                return null;
        }
    }

    /// <summary>
    /// The length a static array is declared with (<c>= new float[16]</c>, <c>= { 1, 2 }</c>, <c>= [1, 2]</c>), or null: not
    /// a static array, or one whose declaration does not say. The job tests that the array has it: a static constructor may
    /// have put another array there.
    /// </summary>
    private int? DeclaredLength(IOperation array)
    {
        if (StaticArray(array) is not (_, { } field, _) || _compilation == null) return null;
        var value = (field.DeclaringSyntaxReferences.FirstOrDefault()?.GetSyntax() as VariableDeclaratorSyntax)?.Initializer?.Value;
        switch (value)
        {
            case InitializerExpressionSyntax list:
                return list.Expressions.Count;
            case ImplicitArrayCreationExpressionSyntax { Initializer: var list }:
                return list.Expressions.Count;
            case CollectionExpressionSyntax list:
                return list.Elements.All(e => e is ExpressionElementSyntax) ? list.Elements.Count : null;
            case ArrayCreationExpressionSyntax { Initializer: { } list }:
                return list.Expressions.Count;
            case ArrayCreationExpressionSyntax { Type.RankSpecifiers: [{ Sizes: [var size] }, ..] }:
                return ModelOf(_compilation, size.SyntaxTree).GetConstantValue(size) is { HasValue: true, Value: int length and >= 0 } ? length : null;
            default:
                return null;
        }
    }

    // ---------------- the value in lanes ----------------

    /// <summary>
    /// Whether a uniform value reads an array (a static one, an inline one) at an unrolled loop's counter: it is then another value per step,
    /// written where it is used instead of in a local of the setup.
    /// </summary>
    private bool ReadsSteps(IOperation op) => _constants.Count + _elements.Count > 0 && op.DescendantsAndSelf().Any(o => o switch
    {
        IArrayElementReferenceOperation { Indices: [var index] } => AtCounter(index),
        IInlineArrayAccessOperation { Argument: var index } => AtCounter(index),
        ILocalReferenceOperation { Local: var local } => _elements.ContainsKey(local),
        _ => false,
    });

    private bool AtCounter(IOperation index) =>
        index.DescendantsAndSelf().Any(i => i is ILocalReferenceOperation { Local: var counter } && _constants.ContainsKey(counter));

    /// <summary><see cref="Scalar"/> of a uniform value, and how its lanes are written: broadcast once per run, or where it is used.</summary>
    private (string Scalar, System.Func<string, ITypeSymbol, string> Lanes) Uniform(IOperation op)
    {
        bool before = _inPlace;
        _inPlace = ReadsSteps(op);
        try
        {
            return (Scalar(op), _inPlace ? (scalar, type) => $"{V}.Create<{Elem(type)}>({(IsEnum(type) ? $"({Elem(type)})({scalar})" : scalar)})" : Broadcast);
        }
        finally
        {
            _inPlace = before;
        }
    }

    /// <summary>The job's test that the arrays read are there and long enough (<see cref="Code.Arrays"/>); throws the reason of a method whose job cannot test them.</summary>
    /// <param name="everyRow">Every row takes the vector form (<see cref="Code.VectorTail"/>).</param>
    private EquatableArray<string> ArrayTests(bool everyRow)
    {
        if (_arrays.Values.FirstOrDefault(a => a.Length > a.Exact) is { } past)
            throw new Unsupported($"it reads element {past.Length - 1} of array '{past.Name}', which its declaration gives {past.Exact} elements (such a row throws)");
        if (everyRow && _arrays.Count > 0)
            throw new Unsupported($"it reads array '{_arrays.Values.First().Name}' in a loop that marks rows or emits records: a run whose array is too short goes to the method, which such a loop cannot run during the pass; keep the values in an [InlineArray] of a singleton");
        return new(_arrays.Values.OrderBy(a => a.Field, System.StringComparer.Ordinal)
            .Select(a => a.Field + (a.Exact is { } length ? $" is {{ Length: {length} }}" : a.Length > 0 ? $" is {{ Length: >= {a.Length} }}" : " is not null")).ToArray());
    }
}
