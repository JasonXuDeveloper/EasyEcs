using System.Collections.Generic;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Operations;

namespace EasyEcs.Generator;

/// <summary>
/// A deconstruction (<c>var (x, y) = points[i]</c>, <c>(best, x) = (d, x2)</c>): the value read once, as a pattern's
/// subject is (<see cref="Subject"/>), and taken apart by what C# takes it apart by: a tuple's elements, or the members
/// the type's <c>Deconstruct</c> sets. Each part goes where the target says: a new local, a local, a lane of a component
/// or a struct of them, a target of its own (nested), or nowhere (a discard). Every part is read before any is written,
/// so a swap reads the old values.
/// </summary>
internal sealed partial class Kernel
{
    private void Deconstruct(IDeconstructionAssignmentOperation d, string? mask)
    {
        var info = d.Syntax is AssignmentExpressionSyntax syntax && d.SemanticModel is { } model ? model.GetDeconstructionInfo(syntax) : default;
        var parts = new List<(IOperation Target, Subject Value)>();
        Take(d.Target, Of(TupleLiteral(d.Value) ?? d.Value, _narrow, d), info, d, parts);
        // The new locals first: they read what the lanes and locals hold before the statement writes them.
        foreach (var (target, part) in parts)
            if (target is ILocalReferenceOperation { IsDeclaration: true, Local: var local }) Declare(local, part, d);
        var (names, values, types) = (new List<string?>(), new List<string?>(), new List<ITypeSymbol>());
        foreach (var (target, part) in parts)
        {
            if (target is ILocalReferenceOperation { IsDeclaration: true } || part.Wide != null) continue;
            Writable(target);
            if (part.Lanes != null)
            {
                var (lanes, laneTypes) = StructTarget(target, part.Lanes.Length);
                names.AddRange(lanes);
                values.AddRange(part.Lanes);
                types.AddRange(laneTypes);
            }
            else
            {
                names.Add(Target(target));
                values.Add(part.Lane!);
                types.Add(target.Type!);
            }
        }
        WriteLanes(names, values, types, mask);
        foreach (var (target, part) in parts) // ints of a narrow kernel: values of their own, which no write changes
            if (part.Wide != null && target is not ILocalReferenceOperation { IsDeclaration: true }) WriteWide(target, part.Wide, mask);
    }

    /// <summary>The parts of <paramref name="value"/> and the variable each goes to, in the order they are written.</summary>
    private void Take(IOperation target, Subject value, DeconstructionInfo info, IDeconstructionAssignmentOperation whole, List<(IOperation, Subject)> parts)
    {
        switch (target)
        {
            case IDiscardOperation:
                return;
            case IDeclarationExpressionOperation declared: // var (x, y), or one 'float x' of (float x, y)
                Take(declared.Expression, value, info, whole, parts);
                return;
            case ITupleOperation tuple:
                for (int i = 0; i < tuple.Elements.Length; i++)
                    Take(tuple.Elements[i], Element(value, info.Method, i, whole), info.Nested.IsDefaultOrEmpty ? default : info.Nested[i], whole, parts);
                return;
            default:
                if (value.Elements != null) throw Not(whole); // a tuple literal's tuple kept whole: no lanes of its own
                if (target.Type == null || !SameType(target.Type, value.Type))
                    throw new Unsupported($"'{Text(whole)}' converts a {value.Type.ToDisplayString()} to '{Text(target)}', a {target.Type?.ToDisplayString()}: convert it in a statement of its own", true);
                parts.Add((target, value));
                return;
        }
    }

    /// <summary>One type, whatever a tuple's elements are named.</summary>
    private bool SameType(ITypeSymbol a, ITypeSymbol b) =>
        SymbolEqualityComparer.Default.Equals(a, b) || a.IsTupleType && _compilation is CSharpCompilation compilation && compilation.ClassifyConversion(a, b).IsIdentity;

    /// <summary>
    /// Part <paramref name="i"/> of <paramref name="subject"/> for <paramref name="user"/> (a positional pattern, a
    /// deconstruction): a tuple's element, or the member <paramref name="deconstruct"/> sets its i-th out parameter from.
    /// </summary>
    private Subject Element(Subject subject, IMethodSymbol? deconstruct, int i, IOperation user)
    {
        if (subject.Elements != null) return subject.Elements[i];
        if (subject.Type.IsTupleType && subject.Type is INamedTypeSymbol { TupleElements: var elements } && i < elements.Length)
            return MemberOf(subject, elements[i], user);
        if (deconstruct != null) return MemberOf(subject, Deconstructs(deconstruct, user)[i], user);
        throw new Unsupported($"{Positional(user)} {subject.Type.Name} through no Deconstruct, which sets no fields the vector loop can name");
    }

    private static string Positional(IOperation user) => user is IPatternOperation ? $"its positional pattern '{Text(user)}' reads" : $"'{Text(user)}' takes apart";

    /// <summary>
    /// The member each out parameter of a <c>Deconstruct</c> sets: a record's synthesized one its positional properties;
    /// one declared here whose body only assigns members of the struct to its out parameters, those; the vector types'
    /// own, their fields by name.
    /// </summary>
    private ISymbol[] Deconstructs(IMethodSymbol deconstruct, IOperation user)
    {
        var type = deconstruct.ContainingType;
        var set = new ISymbol?[deconstruct.Parameters.Length];
        ISymbol? Named(string name) => type.GetMembers().FirstOrDefault(m => m is IFieldSymbol { IsStatic: false } or IPropertySymbol { IsStatic: false }
            && string.Equals(m.Name, name, System.StringComparison.OrdinalIgnoreCase));
        if (deconstruct.IsImplicitlyDeclared && type.IsRecord || KnownVector(type))
            for (int i = 0; i < set.Length; i++) set[i] = Named(deconstruct.Parameters[i].Name);
        else if (deconstruct.DeclaringSyntaxReferences.FirstOrDefault()?.GetSyntax() is MethodDeclarationSyntax syntax && _compilation != null
                 && ModelOf(_compilation, syntax.SyntaxTree).GetOperation(syntax) is IMethodBodyOperation body)
        {
            var statements = body.BlockBody?.Operations ?? (body.ExpressionBody != null ? body.ExpressionBody.Operations : []);
            foreach (var statement in statements)
            {
                var e = statement is IExpressionStatementOperation { Operation: var inner } ? inner : statement;
                var pairs = e switch
                {
                    ISimpleAssignmentOperation a => [(a.Target, a.Value)],
                    IDeconstructionAssignmentOperation { Target: ITupleOperation targets, Value: ITupleOperation values } when targets.Elements.Length == values.Elements.Length
                        => targets.Elements.Zip(values.Elements, (t, v) => (t, v)).ToArray(),
                    IReturnOperation { ReturnedValue: null } => [],
                    _ => null as (IOperation, IOperation)[],
                } ?? throw new Unsupported($"{type.Name}.Deconstruct does more than set its out parameters from {type.Name}'s fields ('{Text(statement)}')");
                foreach (var (target, value) in pairs)
                {
                    if (target is not IParameterReferenceOperation { Parameter: var p } || !SymbolEqualityComparer.Default.Equals(p.ContainingSymbol, deconstruct)
                        || Chain(Unwrap(value)) is not (IInstanceReferenceOperation, { Length: 1 } chain) || set[p.Ordinal] != null)
                        throw new Unsupported($"{type.Name}.Deconstruct does more than set its out parameters from {type.Name}'s fields ('{Text(statement)}')");
                    set[p.Ordinal] = chain[0];
                }
            }
        }
        for (int i = 0; i < set.Length; i++)
            if (set[i] == null)
                throw new Unsupported($"{Positional(user)} {type.Name} through {type.Name}.Deconstruct, whose out parameter '{deconstruct.Parameters[i].Name}' is set from no field the vector loop can name");
        return set!;
    }
}
