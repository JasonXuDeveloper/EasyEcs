using System.Collections.Generic;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Operations;

namespace EasyEcs.Generator;

/// <summary>
/// Struct values: a component, a nested struct of lanes (<c>System.Numerics.Vector2</c>) or a local of such a type is one
/// vector per lane, in lane order. <c>x = new T(args)</c>, <c>x with { ... }</c>, <c>default</c> and the component-wise
/// operators of the vector types (<c>a + b</c>, <c>v * s</c>, <c>-v</c>) become one statement per lane, each the IEEE
/// operation the scalar code performs on that lane (Vector2's operators compute each field on its own: no reassociation,
/// no fused multiply-add), so the lanes are the method's bit for bit. A constructor maps its parameters to fields when it
/// is a record's positional one or its body only assigns parameters to fields. Calls that combine lanes (Dot, Length)
/// stay scalar.
/// </summary>
internal sealed partial class Kernel
{
    /// <summary>The struct locals: one vector local per lane (null: a lane a flat loop's field leaves out).</summary>
    private readonly Dictionary<ILocalSymbol, string?[]> _structs = new(SymbolEqualityComparer.Default);

    private Compilation? _compilation;

    /// <summary>
    /// The vector types whose operators and constructors are component-wise: System.Numerics.Vector2 / 3 / 4, and Godot's
    /// Vector2 / 3 / 4 (each operator computes every field on its own, <c>left.X += right.X</c>).
    /// </summary>
    private static bool KnownVector(ITypeSymbol? t) =>
        t is INamedTypeSymbol { TypeKind: TypeKind.Struct, Name: "Vector2" or "Vector3" or "Vector4", ContainingNamespace: var ns }
        && (ns is { Name: "Numerics", ContainingNamespace: { Name: "System", ContainingNamespace.IsGlobalNamespace: true } }
            || ns is { Name: "Godot", ContainingNamespace.IsGlobalNamespace: true });

    /// <summary>
    /// A struct of lanes of this kernel's size: its lane paths, or null. A struct holding an inline array is not one: its elements are read one at a time (Kernel.Unrolled.cs), and
    /// whole values of it are not followed lane by lane. A tuple is one as a value: its elements, wherever memory has them.
    /// </summary>
    private IFieldSymbol[][]? StructPaths(ITypeSymbol? type) =>
        type is INamedTypeSymbol { IsTupleType: true, TupleElements: var elements } ? TuplePaths(elements) : TryPaths(type) is { } paths && paths.All(p => IsLane(p[p.Length - 1].Type)) && !IsInlineArray(type) && !paths.Any(p => p.Any(f => IsInlineArray(f.Type))) ? paths : null;

    private IFieldSymbol[][]? TuplePaths(System.Collections.Immutable.ImmutableArray<IFieldSymbol> elements)
    {
        var paths = new List<IFieldSymbol[]>();
        foreach (var element in elements)
        {
            if (IsLane(element.Type)) paths.Add([element]);
            else if (StructPaths(element.Type) is { } inner) paths.AddRange(inner.Select(p => (IFieldSymbol[])[element, .. p]));
            else return null;
        }
        return paths.ToArray();
    }

    /// <summary>
    /// The tuple literal a value is, also where it is converted to a tuple of other names or types (<c>(1f, 2f)</c> as a
    /// <c>(float X, float Y)</c>): whoever takes its elements checks the type of each. Null for any other value.
    /// </summary>
    private static ITupleOperation? TupleLiteral(IOperation op)
    {
        while (op is IConversionOperation { OperatorMethod: null, IsChecked: false } c) op = c.Operand;
        return op as ITupleOperation;
    }

    /// <summary>Lane f of component k: in a flat loop the field it translates is lane 0, the others are left out.</summary>
    private string? ComponentLane(int index, int f) =>
        _flat < 0 ? $"__c{index}_{f}{(_doubled.Contains(index) && _half >= 0 ? $"_{_half}" : "")}" : f == _flat ? $"__c{index}_0" : null;

    private string?[] Each(int lanes, System.Func<int, string?> lane)
    {
        var result = new string?[lanes];
        for (int f = 0; f < lanes; f++) result[f] = _flat >= 0 && f != _flat ? null : lane(f);
        return result;
    }

    private static string Names(IFieldSymbol[] path) => string.Join(".", path.Select(Symbols.MemberName));

    /// <summary><paramref name="op"/>, a struct of lanes, as one vector per lane.</summary>
    private string?[] StructOf(IOperation op)
    {
        var paths = StructPaths(op.Type) ?? throw new Unsupported($"'{Text(op)}' is a {op.Type?.ToDisplayString()}, not a struct of lanes of {_size} bytes");
        switch (op)
        {
            case IMemberReferenceOperation or IConversionOperation when _recordIds != null && EntityId(op):
                return EntityIdLanes();
            case IConversionOperation c when Keeps(c):
                return StructOf(c.Operand);
            case IConversionOperation { Operand: IDefaultValueOperation } c when SymbolEqualityComparer.Default.Equals(c.Type, c.Operand.Type) || c.Operand.Type == null:
                return Zeros(paths); // 'c ? new T(...) : default': the default literal, typed by the other arm
            case IConversionOperation or ITupleOperation when TupleLiteral(op) is { } tuple:
            {
                var lanes = new List<string?>();
                foreach (var element in tuple.Elements)
                {
                    var types = StructPaths(element.Type)?.Select(p => p[p.Length - 1].Type).ToArray() ?? [element.Type!];
                    if (!types.SequenceEqual(paths.Skip(lanes.Count).Take(types.Length).Select(p => p[p.Length - 1].Type), SymbolEqualityComparer.Default)) throw Not(op);
                    lanes.AddRange(ValueOf(element));
                }
                return lanes.Count == paths.Length ? lanes.ToArray() : throw Not(op);
            }
            case IPropertyReferenceOperation or IInvocationOperation when LookupValue(op) is { } gathered: // x.Value, lookup.Read(id): Kernel.Lookups.cs
                return gathered;
            case IParameterReferenceOperation { Parameter: var p } when _components.TryGetValue(p, out var c):
                return Enumerable.Range(0, paths.Length).Select(f => ComponentLane(c.Index, f)).ToArray();
            case ILocalReferenceOperation { Local: var local } when _structs.TryGetValue(local, out var names):
                return (string?[])names.Clone();
            case IPropertyReferenceOperation { Property: { IsStatic: true, Name: var name } } when KnownVector(op.Type) && name is "Zero" or "One" or "UnitX" or "UnitY" or "UnitZ" or "UnitW":
                return Each(paths.Length, f => Broadcast(Literal(System.Convert.ChangeType(
                    name == "Zero" ? 0 : name == "One" ? 1 : name == "Unit" + "XYZW"[f] ? 1 : 0, ClrType(paths[f][0].Type), System.Globalization.CultureInfo.InvariantCulture), paths[f][0].Type), paths[f][0].Type));
            case IPropertyReferenceOperation { Property.Name: "Value", Instance: IParameterReferenceOperation { Parameter: var p } } when _optionals.TryGetValue(p, out var o):
                Guard(o.Index); // m.Value whole: the rows must have it, as for a field of it
                return Enumerable.Range(0, paths.Length).Select(f => _flat < 0 ? $"__q{o.Index}_{f}" : null).ToArray();
            case IInlineArrayAccessOperation or IArrayElementReferenceOperation when TableRead(op) is { } picked: // a table at a lane index: Kernel.Tables.cs
                return picked;
            case IFieldReferenceOperation or IPropertyReferenceOperation or IParameterReferenceOperation or IArrayElementReferenceOperation or IInlineArrayAccessOperation or ILocalReferenceOperation
                or IInvocationOperation { TargetMethod.MethodKind: MethodKind.LocalFunction } when IsUniform(op): // (a placeholder of a field: MemberRead)
            {
                // a singleton's or a value's struct: each lane broadcast once per run
                var (scalar, lanes) = Uniform(op); // Kernel.Arrays.cs
                return Each(paths.Length, f => lanes($"{scalar}.{Names(paths[f])}", paths[f][paths[f].Length - 1].Type));
            }
            case IInlineArrayAccessOperation or ILocalReferenceOperation when ElementLanes(op, paths.Length) is { } lanes: // s.Points[1], a foreach's element
                return lanes;
            case IFieldReferenceOperation or IPropertyReferenceOperation or IInvocationOperation when MemberRead(op) != null:
                return Member(op);
            case IDefaultValueOperation:
                return Zeros(paths);
            case IObjectCreationOperation creation:
                return Create(creation, paths);
            case IWithOperation with:
            {
                var lanes = StructOf(with.Operand);
                if (with.Initializer != null) Initialize(lanes, paths, with.Initializer);
                return lanes;
            }
            case IBinaryOperation { OperatorMethod: { } method, IsChecked: false } b when KnownVector(method.ContainingType):
                return VectorBinary(b.OperatorKind, b.LeftOperand, b.RightOperand, b);
            case IUnaryOperation { OperatorMethod: { } method, OperatorKind: UnaryOperatorKind.Minus or UnaryOperatorKind.Plus } u when KnownVector(method.ContainingType):
            {
                var x = StructOf(u.Operand);
                return u.OperatorKind == UnaryOperatorKind.Plus ? x : x.Select(l => l == null ? null : $"(-{l})").ToArray();
            }
            case IInvocationOperation { Instance: null, TargetMethod: var m } call when KnownVector(m.ContainingType):
                return VectorCall(call, paths);
            case IConditionalOperation { IsRef: false, WhenFalse: { } whenFalse } t:
            {
                string condition = Hold(Expr(t.Condition), t.Condition.Type!);
                string?[] a, b;
                if (!TracksPresence || _half >= 0) (a, b) = (StructOf(t.WhenTrue), StructOf(whenFalse));
                else
                {
                    // Each arm reads under its lanes, as Expr's ternary: m.HasValue ? new T(m.Value.X) : default reads
                    // only rows that have it.
                    Prove(condition, t.Condition);
                    string? active = _active;
                    _active = And(active, condition);
                    a = StructOf(t.WhenTrue);
                    _active = And(active, $"~{condition}");
                    b = StructOf(whenFalse);
                    _active = active;
                }
                return Each(paths.Length, f => $"{V}.ConditionalSelect({As(_mask, Elem(paths[f][paths[f].Length - 1].Type), condition)}, {a[f]}, {b[f]})");
            }
            case ISwitchExpressionOperation select: // Kernel.Switches.cs: lane by lane, the first arm that matches
                return Switch(select, StructOf, (lanes, chosen, otherwise) =>
                    Each(paths.Length, f => $"{V}.ConditionalSelect({As(_mask, Elem(paths[f][paths[f].Length - 1].Type), lanes)}, {chosen[f]}, {otherwise[f]})"));
            default:
                throw Not(op);
        }
    }

    /// <summary>The <paramref name="count"/> lanes of a component's inline array element, a struct, or null: not one (Kernel.Unrolled.cs).</summary>
    private string?[]? ElementLanes(IOperation op, int count)
    {
        if (LaneChain(op) is not (IParameterReferenceOperation { Parameter: var p }, var members, >= 0 and var element) || !_components.TryGetValue(p, out var c)) return null;
        var paths = _paths[p];
        return Enumerable.Range(0, paths.Length).Where(f => paths[f].Length > members.Length && Enumerable.Range(0, members.Length).All(k => Is(members[k], paths[f][k])))
            .Skip(element * count).Take(count).Select(f => ComponentLane(c.Index, f)).ToArray();
    }

    private string?[] Zeros(IFieldSymbol[][] paths) => Each(paths.Length, f => $"{Vec(Elem(paths[f][paths[f].Length - 1].Type))}.Zero");

    /// <summary>A member of a struct value: the lanes under it (one for a lane field).</summary>
    private string?[] Member(IOperation op)
    {
        var (instance, member) = MemberRead(op) ?? throw Not(op);
        var paths = StructPaths(instance.Type) ?? throw Not(op);
        var lanes = StructOf(instance);
        return Enumerable.Range(0, paths.Length).Where(f => Is(member, paths[f][0])).Select(f => lanes[f]).ToArray();
    }

    /// <summary>A value as lanes: a struct's, or one lane value as a one-element array.</summary>
    private string?[] ValueOf(IOperation op) => StructPaths(op.Type) != null ? StructOf(op) : [Expr(op)];

    /// <summary><c>new T(args) { ... }</c>: the fields its constructor assigns from the arguments, the rest zero, then the initializer.</summary>
    private string?[] Create(IObjectCreationOperation creation, IFieldSymbol[][] paths)
    {
        var lanes = Zeros(paths);
        var ctor = creation.Constructor;
        if (ctor is { Parameters.Length: > 0 })
        {
            IOperation Arg(int i) => creation.Arguments.First(a => a.Parameter?.Ordinal == i).Value;
            if (KnownVector(creation.Type))
            {
                // new Vector3(x, y, z), new Vector3(xy, z), new Vector3(s): the arguments' lanes in order, or one value in all
                var parts = Enumerable.Range(0, ctor.Parameters.Length).SelectMany(i =>
                    IsLane(ctor.Parameters[i].Type) || StructPaths(ctor.Parameters[i].Type) != null ? ValueOf(Arg(i)) : throw Not(creation)).ToArray();
                if (parts.Length == 1 && paths.Length > 1 && IsLane(ctor.Parameters[0].Type))
                {
                    string? one = parts[0] == null ? null : Hold(parts[0]!, ctor.Parameters[0].Type);
                    return Each(paths.Length, _ => one);
                }
                if (parts.Length != paths.Length) throw Not(creation);
                return Each(paths.Length, f => parts[f]);
            }
            var assigned = Assigns(ctor);
            for (int i = 0; i < ctor.Parameters.Length; i++)
                if (assigned[i] is { } member && Reaches(paths, [member])) Set(lanes, paths, [member], ValueOf(Arg(i)), creation);
        }
        else if (ctor is { IsImplicitlyDeclared: false } && !KnownVector(creation.Type))
            Assigns(ctor); // a parameterless constructor of its own: only when it sets nothing (no body, no initializer)
        if (creation.Initializer != null) Initialize(lanes, paths, creation.Initializer);
        return lanes;
    }

    /// <summary>An initializer's assignments (<c>{ X = 1, Value = v }</c>) over lanes, in order.</summary>
    private void Initialize(string?[] lanes, IFieldSymbol[][] paths, IObjectOrCollectionInitializerOperation initializer)
    {
        foreach (var init in initializer.Initializers)
        {
            if (init is not ISimpleAssignmentOperation { Target: var target, Value: var value } || Chain(target) is not (IInstanceReferenceOperation, { Length: > 0 } members))
                throw Not(init);
            if (Reaches(paths, members)) Set(lanes, paths, members, ValueOf(value), init);
        }
    }

    /// <summary>
    /// Whether the members <paramref name="members"/> hold the lane a flat loop's field translates (every lane outside
    /// one): an argument or initializer of another field is left out, not translated (it reads that field).
    /// </summary>
    private bool Reaches(IFieldSymbol[][] paths, ISymbol[] members) =>
        _flat < 0 || paths[_flat].Length >= members.Length && Enumerable.Range(0, members.Length).All(k => Is(members[k], paths[_flat][k]));

    /// <summary>Lanes under the members <paramref name="members"/> set to <paramref name="value"/>.</summary>
    private void Set(string?[] lanes, IFieldSymbol[][] paths, ISymbol[] members, string?[] value, IOperation op)
    {
        var under = Enumerable.Range(0, paths.Length)
            .Where(f => paths[f].Length >= members.Length && Enumerable.Range(0, members.Length).All(k => Is(members[k], paths[f][k]))).ToArray();
        if (under.Length != value.Length) throw Not(op);
        for (int k = 0; k < under.Length; k++) lanes[under[k]] = value[k];
    }

    /// <summary>
    /// The member each parameter of a constructor sets (null where it sets none): from its source in this compilation
    /// (<see cref="Recorded.Assignments"/>), else from what its assembly's generator recorded (<see cref="Recorded.Constructor"/>).
    /// </summary>
    private ISymbol?[] Assigns(IMethodSymbol ctor)
    {
        var type = ctor.ContainingType;
        if (!ctor.DeclaringSyntaxReferences.IsEmpty)
        {
            if (_compilation == null) throw new Unsupported($"{type.Name}'s constructor is not declared in this compilation, so the fields it sets are not known");
            var (members, why) = Recorded.Assignments(ctor, _compilation, default);
            return members ?? throw new Unsupported(why!);
        }
        if (Recorded.Constructor(ctor) is { } recorded)
        {
            if (recorded.Reason != null || recorded.Members.Length != ctor.Parameters.Length) throw new Unsupported(recorded.Reason ?? $"{type.Name}'s constructor was recorded for other parameters");
            return recorded.Members.Select(name => name.Length == 0 ? null
                : type.GetMembers(name).FirstOrDefault(m => m is IFieldSymbol { IsStatic: false } or IPropertySymbol { IsStatic: false })
                  ?? throw new Unsupported($"{type.Name} has no member '{name}' its constructor was recorded to set")).ToArray();
        }
        // An assembly built without the records: metadata holds no body to read, nor a mark of a record's positional
        // constructor, and a parameter named after a property proves nothing (the body may compute it).
        string reason = $"it calls {type.Name}'s constructor, which is declared in another assembly, so the fields it sets are not known";
        // Fixable when every field can be set by name, through itself or its property: 'x with { F = ... }' says the same.
        var settable = type.GetMembers().OfType<IFieldSymbol>().Where(f => !f.IsStatic).Select(f => Symbols.Associated(f) switch
        {
            IPropertySymbol { SetMethod.DeclaredAccessibility: Accessibility.Public } property => property.Name,
            null when f is { DeclaredAccessibility: Accessibility.Public, IsReadOnly: false } => f.Name,
            _ => null,
        }).ToArray();
        if (settable.Length == 0 || settable.Any(n => n == null)) throw new Unsupported(reason);
        string fields = string.Join(", ", settable.Select(n => $"{n} = ..."));
        throw new Unsupported($"{reason}: set them by name instead ('new {type.Name} {{ {fields} }}', or 'with {{ {fields} }}')", true);
    }

    /// <summary>A component-wise operator of a vector type: vector op vector, vector op scalar, scalar * vector.</summary>
    private string?[] VectorBinary(BinaryOperatorKind kind, IOperation left, IOperation right, IOperation op)
    {
        string text = kind switch
        {
            BinaryOperatorKind.Add => "+", BinaryOperatorKind.Subtract => "-", BinaryOperatorKind.Multiply => "*", BinaryOperatorKind.Divide => "/",
            _ => throw Not(op),
        };
        int lanes = StructPaths(op.Type)!.Length;
        string?[] Side(IOperation side)
        {
            if (StructPaths(side.Type) != null) return StructOf(side);
            if (!IsLane(side.Type)) throw Not(op);
            string one = Hold(Expr(side), side.Type!);
            return Each(lanes, _ => one);
        }
        var (l, r) = (Side(left), Side(right));
        return Each(lanes, f => $"({l[f]} {text} {r[f]})");
    }

    /// <summary>
    /// The compiler wrote the equality of <paramref name="type"/>, a record struct: <c>Equals</c> of every field, nested
    /// record structs the same way. One written by hand (an <c>Equals</c> or an operator) says something else.
    /// </summary>
    private static bool FieldwiseEquality(ITypeSymbol type) =>
        type is INamedTypeSymbol { IsRecord: true, TypeKind: TypeKind.Struct }
        && type.GetMembers("Equals").OfType<IMethodSymbol>().All(m => m.IsImplicitlyDeclared)
        && type.GetMembers().OfType<IFieldSymbol>().All(f => f.IsStatic || IsLaneType(f.Type) || FieldwiseEquality(f.Type));

    /// <summary>
    /// <c>a == b</c> / <c>a != b</c> of a vector type as a mask: the and of its lanes' equalities, or the or of their
    /// inequalities (System.Numerics' compares each field as floats, NaN unequal and the zeros equal, as
    /// <c>Vector128.EqualsAll</c>; Godot's compares each field with <c>==</c>; <c>!=</c> is the negation of <c>==</c>
    /// in both), so a row passes exactly where the method's compare does. A record struct's own compares each field with
    /// <c>Equals</c> (<see cref="FieldwiseEquality"/>), to which two NaN are equal.
    /// </summary>
    private string VectorEquality(IBinaryOperation b)
    {
        var paths = StructPaths(b.LeftOperand.Type) ?? throw Not(b);
        var (l, r) = (StructOf(b.LeftOperand), StructOf(b.RightOperand));
        if (l.Length != paths.Length || r.Length != paths.Length || l.Any(x => x == null) || r.Any(x => x == null))
            throw new Unsupported($"'{Text(b)}' compares every field, which a loop of one field at a time does not hold");
        bool record = !KnownVector(b.OperatorMethod!.ContainingType);
        _equality |= !record; // a row of a vector type is one packed compare, a record struct's a branch per field
        bool equals = b.OperatorKind == BinaryOperatorKind.Equals;
        // a != of two columns that are each the whole vector, its lanes floats: the rows compared as they lie (Code.RowTest)
        if (!equals && !record && WholeColumn(b.LeftOperand, paths.Length) is { } left && WholeColumn(b.RightOperand, paths.Length) is { } right
            && paths.Length is 2 or 4 && paths.All(f => f[f.Length - 1].Type.SpecialType == SpecialType.System_Single))
            _rowTest = (b, left, right, paths.Length);
        var lanes = Enumerable.Range(0, paths.Length).Select(f =>
        {
            var type = paths[f][paths[f].Length - 1].Type;
            string eq;
            if (record && IsFloat(type))
            {
                string x = Hold(l[f]!, type), y = Hold(r[f]!, type);
                eq = $"({Compare("Equals", x, y, type)} | ~({Compare("Equals", x, x, type)} | {Compare("Equals", y, y, type)}))";
            }
            else eq = Compare("Equals", l[f]!, r[f]!, type);
            return equals ? eq : $"(~{eq})";
        });
        return $"({string.Join(equals ? " & " : " | ", lanes)})";
    }

    /// <summary>
    /// The column of a component read whole as a vector of <paramref name="lanes"/> lanes (<c>facing.Value</c>, the
    /// component's one field), or null.
    /// </summary>
    private int? WholeColumn(IOperation op, int lanes) =>
        op is IFieldReferenceOperation { Instance: IParameterReferenceOperation { Parameter: var p } } && _components.TryGetValue(p, out var c)
            && c.Fields.Length == lanes ? c.Index : null;

    /// <summary>The static functions of System.Numerics' vectors that act on each lane alone; the others name their reason.</summary>
    private string?[] VectorCall(IInvocationOperation call, IFieldSymbol[][] paths)
    {
        var m = call.TargetMethod;
        IOperation Arg(int i) => call.Arguments.First(a => a.Parameter?.Ordinal == i).Value;
        switch (m.Name)
        {
            case "Add" or "Subtract" or "Multiply" or "Divide" when m.Parameters.Length == 2:
                return VectorBinary(m.Name switch
                {
                    "Add" => BinaryOperatorKind.Add, "Subtract" => BinaryOperatorKind.Subtract, "Multiply" => BinaryOperatorKind.Multiply, _ => BinaryOperatorKind.Divide,
                }, Arg(0), Arg(1), call);
            case "Negate" when m.Parameters.Length == 1:
                return StructOf(Arg(0)).Select(l => l == null ? null : $"(-{l})").ToArray();
            case "Min" or "Max" when m.Parameters.Length == 2: // each lane as Math.Min / Max (IEEE 754:2019)
            {
                var (a, b) = (StructOf(Arg(0)), StructOf(Arg(1)));
                return Each(paths.Length, f => $"{V}.{m.Name}({a[f]}, {b[f]})");
            }
            case "Clamp" when m.Parameters.Length == 3: // Min(Max(value, min), max), the order Vector2 / 3 / 4.Clamp takes
            {
                var (a, lo, hi) = (StructOf(Arg(0)), StructOf(Arg(1)), StructOf(Arg(2)));
                return Each(paths.Length, f => $"{V}.Min({V}.Max({a[f]}, {lo[f]}), {hi[f]})");
            }
            case "Abs" or "SquareRoot" when m.Parameters.Length == 1:
            {
                var a = StructOf(Arg(0));
                return Each(paths.Length, f => m.Name == "Abs" ? $"{V}.Abs({a[f]})" : $"{SquareRoot}{a[f]})");
            }
            default:
                throw Not(call);
        }
    }

    // ---------------- writes ----------------

    /// <summary>A struct local declared: one vector local per lane.</summary>
    private void DeclareStruct(ILocalSymbol local, IOperation init)
    {
        var lanes = StructOf(init);
        var names = new string?[lanes.Length];
        for (int f = 0; f < lanes.Length; f++)
        {
            if (lanes[f] == null) continue;
            names[f] = Temp("l");
            _body.Append($"var {names[f]} = {lanes[f]};\n");
        }
        _structs[local] = names;
    }

    /// <summary>
    /// A struct written (a component, a member of one, a struct local or a member of one) in the lanes of
    /// <paramref name="mask"/>.
    /// </summary>
    private void WriteStruct(IOperation target, string?[] value, string? mask)
    {
        var (names, types) = StructTarget(target, value.Length);
        WriteLanes(names, value, types, mask);
    }

    /// <summary>The lanes a write of <paramref name="target"/>, a struct of <paramref name="count"/> lanes, goes to, and their types.</summary>
    private (string?[] Names, ITypeSymbol[] Types) StructTarget(IOperation target, int count)
    {
        var (root, members) = Chain(target);
        string?[] destinations;
        IFieldSymbol[][] paths;
        switch (root)
        {
            case IParameterReferenceOperation { Parameter: var p } when _components.TryGetValue(p, out var c):
                if (!c.Ref) throw new Unsupported($"it writes '{Text(target)}', which is neither a local nor the lane of a component taken by ref");
                _written.Add(c.Index);
                paths = _paths[p];
                destinations = Enumerable.Range(0, paths.Length).Select(f => ComponentLane(c.Index, f)).ToArray();
                break;
            case ILocalReferenceOperation { Local: var local } when _structs.TryGetValue(local, out var names):
                paths = StructPaths(local.Type)!;
                destinations = names;
                break;
            default:
                throw new Unsupported($"it writes '{Text(target)}', which is neither a local nor the lane of a component taken by ref");
        }
        var under = Enumerable.Range(0, paths.Length)
            .Where(f => paths[f].Length > members.Length && Enumerable.Range(0, members.Length).All(k => Is(members[k], paths[f][k]))).ToArray();
        if (under.Length != count) throw Not(target);
        return (under.Select(f => destinations[f]).ToArray(), under.Select(f => paths[f][paths[f].Length - 1].Type).ToArray());
    }

    /// <summary>
    /// One statement's writes: <paramref name="values"/> to the lanes <paramref name="names"/> (null: a lane another flat
    /// loop's kernel writes) in the lanes of <paramref name="mask"/>, every value read before any is written. Only a value
    /// that reads a lane written before its own write takes a local (a swap): one more of the 32 a runner inlines
    /// (SystemGenerator.InlinedLocals).
    /// </summary>
    private void WriteLanes(IReadOnlyList<string?> names, IReadOnlyList<string?> values, IReadOnlyList<ITypeSymbol> types, string? mask)
    {
        var held = values.ToArray();
        for (int k = 0; k < held.Length; k++)
        {
            if (values[k] is not { } value || !ReadsAny(value, names.Take(k).Where((_, j) => values[j] != null))) continue;
            held[k] = Temp("t");
            _body.Append($"var {held[k]} = {value};\n");
        }
        for (int k = 0; k < held.Length; k++)
        {
            if (names[k] is not { } name) continue;
            string lane = held[k] ?? throw new Unsupported("a statement mixes fields");
            if (lane != name) Write(name, lane, types[k], mask); // (else the lane keeps its value)
        }
    }

    /// <summary>Whether the expression <paramref name="text"/> names any of <paramref name="names"/> (null entries skipped).</summary>
    private static bool ReadsAny(string text, IEnumerable<string?> names) =>
        names.Any(n => n != null && Generator.Code.Word(text, n) >= 0);

    /// <summary>Whether <paramref name="text"/> is one name (a lane, a local), not an expression.</summary>
    private static bool IsName(string text) => text.Length > 0 && (char.IsLetter(text[0]) || text[0] == '_') && text.All(c => char.IsLetterOrDigit(c) || c == '_');

    /// <summary>The lane local a write of a struct local's lane field goes to (<c>v.X = -v.X</c>), or null.</summary>
    private string? StructLocalLane(IOperation target)
    {
        if (Chain(target) is not (ILocalReferenceOperation { Local: var local }, { Length: > 0 } members) || !_structs.TryGetValue(local, out var names)) return null;
        int f = Leaf(StructPaths(local.Type)!, members);
        return f < 0 ? null : names[f] ?? throw new Unsupported("a statement mixes fields");
    }

    /// <summary>
    /// The lanes of components a flat loop's statement reads or writes through a struct (<c>position</c>,
    /// <c>position.Value</c>): how many, or 0 when <paramref name="op"/> is no such reference (or a part of a longer one).
    /// </summary>
    private int Covers(IOperation op)
    {
        if (op.Parent is IMemberReferenceOperation { Instance: var instance } && instance == op) return 0; // part of a chain
        if (StructPaths(op.Type) == null) return 0;
        var (root, members) = Chain(op);
        if (root is not IParameterReferenceOperation { Parameter: var p } || !_components.ContainsKey(p)) return 0;
        var paths = _paths[p];
        return Enumerable.Range(0, paths.Length).Count(f => paths[f].Length > members.Length && Enumerable.Range(0, members.Length).All(k => Is(members[k], paths[f][k])));
    }
}
