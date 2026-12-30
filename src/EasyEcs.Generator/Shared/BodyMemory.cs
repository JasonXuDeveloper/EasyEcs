using System.Collections.Generic;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Operations;

namespace EasyEcs.Generator;

/// <summary>
/// The memory a [ForEach] method's body names, beside its parameters, that a caller's variable by <c>ref</c> may lie in:
/// static fields (<c>ref Table.Scales[3]</c> for a <c>ref float</c> beside a row that reads <c>Table.Scales[k]</c>): what
/// <see cref="Symbols.MayShareMemory"/> says of the parameters, for the static fields the body and the helpers of this
/// compilation it calls name, cold branches included. A field's own memory and the elements of an array in it are tested
/// per run (SystemGenerator.EmitInPlace); what a static class instance or collection leads to is not at an address a run
/// knows, so such a method runs through the ref itself, as <see cref="Symbols.Unlocated"/>'s do. So does one that reads a
/// component through a handle, wherever the <c>Entity</c> comes from: the row, a component's field, an index lookup
/// (<see cref="ReadsThrough"/>). Code of another assembly is not seen.
/// </summary>
internal sealed class BodyMemory
{
    /// <param name="Value">The parameter taken by <c>ref</c>.</param>
    /// <param name="Memory">The static memory as the first argument (and the rows) of <c>LaneKernel.Holds</c>.</param>
    public sealed record Read(int Value, string Memory);

    private static readonly BodyMemory None = new();

    private readonly List<Read> _reads = [];
    private readonly SortedDictionary<string, string> _accessors = new(System.StringComparer.Ordinal);

    /// <summary>The pairs a run tests.</summary>
    public EquatableArray<Read> Reads => new(_reads.Distinct().ToArray());

    /// <summary>The externs of the job that read the fields it cannot name.</summary>
    public string Accessors => string.Concat(_accessors.Values);

    /// <summary>
    /// A variable by <c>ref</c> and what it may be reached through that no run can test, or null: a field's memory at an
    /// address no run knows, a component of an <c>Entity</c>, or (<c>Early</c>) a field whose read before the rows would run
    /// its type's static constructor early.
    /// </summary>
    public (IParameterSymbol Value, string Of, IFieldSymbol? Early)? Unlocated { get; private set; }

    /// <summary>The static memory <paramref name="method"/> reads beside its variables by <c>ref</c>; none for a parallel pass, whose chunks hold copies.</summary>
    public static BodyMemory Of(IMethodSymbol method, SyntaxNode syntax, SemanticModel model, bool outside, System.Threading.CancellationToken ct)
    {
        var values = method.Parameters.Where(p => p.RefKind == RefKind.Ref && Symbols.Classify(p, outside) == Symbols.ParamKind.Context).ToArray();
        if (values.Length == 0 || Symbols.IsParallel(method) || model.GetOperation(syntax, ct) is not { } body) return None;
        var found = new BodyMemory();
        found.Walk(method, body, true, values, new HashSet<ISymbol>(SymbolEqualityComparer.Default), model.Compilation, ct);
        return found;
    }

    /// <param name="always">Whether every row runs <paramref name="body"/>.</param>
    private void Walk(IMethodSymbol root, IOperation body, bool always, IParameterSymbol[] values, HashSet<ISymbol> seen, Compilation compilation, System.Threading.CancellationToken ct)
    {
        int returned = body.DescendantsAndSelf().OfType<IReturnOperation>().Where(r => !r.IsImplicit).Select(r => r.Syntax.Span.End).DefaultIfEmpty(int.MaxValue).Min();
        foreach (var op in body.DescendantsAndSelf())
        {
            ct.ThrowIfCancellationRequested();
            bool Always() => always && op.Syntax.Span.End <= returned && Kernel.Always(op);
            if (op is IFieldReferenceOperation { Field: { IsStatic: true, IsConst: false } field }) Add(root, field, Always, values);
            if (Unlocated == null && values.FirstOrDefault(v => ReadsThrough(op, v.Type, compilation)) is { } value) Unlocated = (value, "an Entity", null);
            var called = op switch
            {
                IInvocationOperation call => call.TargetMethod,
                IObjectCreationOperation { Constructor: { } constructor } => constructor,
                IPropertyReferenceOperation { Property: var p } => p.GetMethod ?? p.SetMethod,
                IBinaryOperation { OperatorMethod: { } o } => o,
                IUnaryOperation { OperatorMethod: { } o } => o,
                IConversionOperation { OperatorMethod: { } o } => o,
                _ => null,
            };
            foreach (var target in op is IPropertyReferenceOperation { Property: { GetMethod: { } get, SetMethod: { } set } } ? [get, set] : new[] { called })
            {
                var definition = target == null ? null : (target.ReducedFrom ?? target).OriginalDefinition;
                definition = definition?.PartialImplementationPart ?? definition;
                if (definition?.DeclaringSyntaxReferences.FirstOrDefault()?.GetSyntax(ct) is not { } declaration || Symbols.IsGenerated(definition) || !seen.Add(definition)) continue;
                if (declaration is Microsoft.CodeAnalysis.CSharp.Syntax.ArrowExpressionClauseSyntax arrow) declaration = arrow.Expression; // int P => e;
                if (Kernel.ModelOf(compilation, declaration.SyntaxTree).GetOperation(declaration, ct) is { } callee)
                    Walk(root, callee, Always(), values, seen, compilation, ct);
            }
        }
    }

    /// <summary>
    /// Whether <paramref name="op"/> is an <c>Entity</c> (or a <c>ListedEntity</c>), a <c>World</c> or an <c>EntityList</c> it passes over used to reach a component that may hold a
    /// <paramref name="value"/>: a member of it, or a call it is handed to, but its identity (<c>Id</c>, <c>IsAlive</c>, a
    /// comparison), a read naming a type that holds none, a structural change of the row's own (a loop that keeps copies
    /// makes it after the pass) and a helper with a body here, which is walked. A generated member (<c>e.Health</c>) does not bind in the generator.
    /// </summary>
    private static bool ReadsThrough(IOperation op, ITypeSymbol value, Compilation compilation)
    {
        if (Symbols.Named(op.Type, Symbols.EntityList)) return op.Parent is IInvocationOperation { TargetMethod.Name: "ForEach" } pass && pass.Instance == op; // its rows, by the lambda's parameters
        if (!Symbols.Named(op.Type, Symbols.Entity) && !Symbols.Named(op.Type, Symbols.ListedEntity) && !Symbols.Named(op.Type, Symbols.World)) return false;
        var user = op.Parent;
        if (user is IArgumentOperation { Parameter.RefKind: RefKind.Out }) return false; // given one, not read through
        while (user is IArgumentOperation or IParenthesizedOperation or IConversionOperation { OperatorMethod: null }) user = user.Parent;
        bool own = op is IParameterReferenceOperation;
        return user switch
        {
            IPropertyReferenceOperation { Property.Name: var name } => !Symbols.IdentityEntityMembers.Contains(name),
            IInvocationOperation { TargetMethod: { TypeArguments: [var read] } target } when Symbols.ReadOnlyEntityMembers.Contains(target.Name) =>
                target.Name != "Has" && (Symbols.MayHold(read, value) || Symbols.Reaches(read, value)),
            IInvocationOperation { TargetMethod: var target } => !(own && Symbols.IsStructural(target)) && (Symbols.IsGenerated(target) || target.OriginalDefinition.DeclaringSyntaxReferences.Length == 0),
            IInvalidOperation => !(own && Symbols.UnboundEntityWriter(user, Kernel.ModelOf(compilation, user.Syntax.SyntaxTree))),
            _ => false,
        };
    }

    private void Add(IMethodSymbol root, IFieldSymbol field, System.Func<bool> always, IParameterSymbol[] values)
    {
        foreach (var value in values)
        {
            var element = field.Type is IArrayTypeSymbol ? Symbols.RunElement(field.Type) : null;
            bool elements = element != null && Symbols.MayHold(element, value.Type), itself = !field.IsReadOnly && Symbols.MayHold(field.Type, value.Type);
            if (elements || itself)
            {
                // The test reads the field before the first row does: not where that is when a static constructor runs (Kernel.Arrays.cs)
                bool early = Kernel.SeesInitialization(field.ContainingType, root.ContainingType) && !always();
                if (!early && Text(field) is { } text)
                    _reads.Add(new Read(value.Ordinal, elements ? $"global::System.MemoryExtensions.AsSpan({text})" : $"in {text}, 1"));
                else Unlocated ??= (value, Named(field), early ? field : null);
            }
            if (element == null ? Symbols.Reaches(field.Type, value.Type) : Symbols.Reaches(element, value.Type)) Unlocated ??= (value, Named(field), null);
        }
    }

    private static string Named(IFieldSymbol field) => $"static field {field.ContainingType.Name}.{field.Name}";

    /// <summary>The field as the job reads it, or null when nothing it can write names the field.</summary>
    private string? Text(IFieldSymbol field)
    {
        if (BodyCopy.Blocking(field) == null) return $"{field.ContainingType.ToDisplayString(Symbols.Fqn)}.{Symbols.MemberName(field)}";
        if (Recorded.AccessTo(field) is not { } access) return null;
        string name = "__shared_" + Kernel.AccessorName(access);
        _accessors[name] = Kernel.StaticAccessor(name, access, field.Type);
        return $"{name}(null)";
    }
}
