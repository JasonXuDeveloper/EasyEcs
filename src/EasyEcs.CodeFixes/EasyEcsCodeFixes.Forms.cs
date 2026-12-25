using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Editing;

namespace EasyEcs.CodeFixes;

/// <summary>
/// The fixes that turn hand-written forms into the declarations the generator reads: a [ForEach] method's final destroy
/// into [Consume] (EECS084), a relaxation stepped one cell per pass into [GaussSeidel] (EECS117), and
/// a one-entity job with its calls into an [EntityMethod] method and its entry point's calls (EECS080), and a batch method's
/// hand-written vector loop into the method for one row the generator vectorizes (EECS103), and a total accumulated
/// through a 'ref' singleton into a Reduce&lt;T&gt; of an [Accumulate] singleton (EECS086). The analyzer decided each
/// (its properties); these only rewrite.
/// </summary>
public sealed partial class EasyEcsCodeFixes
{
    /// <summary>
    /// EECS109: a system's OnUpdate that walks Emitted&lt;T&gt; and clears it becomes <c>[Drain] static void
    /// Handle(in T record, ref S s, ...)</c> holding the loop's body (the singleton locals as 'ref' parameters, the World
    /// when the body uses it: the analyzer's property), its lines moved out by one level.
    /// </summary>
    private static MethodDeclarationSyntax? DrainMethod(SyntaxNode root, MethodDeclarationSyntax hook, ForEachStatementSyntax loop,
        System.Collections.Immutable.ImmutableDictionary<string, string?> props)
    {
        if (!props.TryGetValue("RecordParameters", out var others) || others == null || !props.TryGetValue("Record", out var record) || record == null) return null;
        var list = SyntaxFactory.ParseParameterList($"(in {record} {loop.Identifier.ValueText}{(others.Length > 0 ? ", " + others : "")})");
        if (list.ContainsDiagnostics) return null;
        var eol = EndOfLine(root);
        var leading = hook.GetLeadingTrivia();
        string indent = leading.Count > 0 && leading.Last().IsKind(SyntaxKind.WhitespaceTrivia) ? leading.Last().ToFullString() : "";
        if (hook.Modifiers.Count == 0 || hook.AttributeLists.Count > 0) return null;
        // [Drain] on a line of its own, where the hook's line began (its leading trivia), the modifiers indented below it.
        var attribute = SyntaxFactory.AttributeList(SyntaxFactory.SingletonSeparatedList(SyntaxFactory.Attribute(SyntaxFactory.IdentifierName("Drain"))))
            .WithLeadingTrivia(leading).WithTrailingTrivia(eol);
        var method = hook.WithoutLeadingTrivia();
        method = method.WithModifiers(method.Modifiers.Replace(method.Modifiers[0], method.Modifiers[0].WithLeadingTrivia(SyntaxFactory.Whitespace(indent))))
            .WithAttributeLists(SyntaxFactory.SingletonList(attribute))
            .WithIdentifier(SyntaxFactory.Identifier("Handle").WithTriviaFrom(hook.Identifier))
            .WithParameterList(list.WithTriviaFrom(hook.ParameterList));
        if (loop.Statement is ExpressionStatementSyntax only)
            return method.WithBody(null).WithParameterList(method.ParameterList.WithTrailingTrivia(SyntaxFactory.Space))
                .WithExpressionBody(SyntaxFactory.ArrowExpressionClause(only.Expression.WithoutTrivia().WithLeadingTrivia(SyntaxFactory.Space)))
                .WithSemicolonToken(SyntaxFactory.Token(SyntaxKind.SemicolonToken).WithTrailingTrivia(hook.GetTrailingTrivia()));
        if (loop.Statement is not BlockSyntax body) return null;

        // The body's lines one level out: the loop's indentation to the method's.
        var loopLeading = loop.GetLeadingTrivia();
        string inner = loopLeading.Count > 0 && loopLeading.Last().IsKind(SyntaxKind.WhitespaceTrivia) ? loopLeading.Last().ToFullString() : "";
        int shift = System.Math.Max(0, inner.Length - indent.Length);
        string newline = eol.ToFullString();
        var lines = body.WithoutTrivia().ToFullString().Replace("\r\n", "\n").Split('\n')
            .Select((line, i) => i == 0 ? indent + line.TrimStart() : line.Length >= shift && line.Substring(0, shift).Trim().Length == 0 ? line.Substring(shift) : line.TrimStart());
        var block = (BlockSyntax)SyntaxFactory.ParseStatement(string.Join(newline, lines));
        return method.WithExpressionBody(null).WithSemicolonToken(default)
            .WithParameterList(method.ParameterList.WithTrailingTrivia(eol))
            .WithBody(block.WithTrailingTrivia(hook.Body?.GetTrailingTrivia() ?? hook.GetTrailingTrivia()));
    }

    /// <summary>
    /// EECS119: a system's OnUpdate that collects ids and loops over them becomes <c>[ForEach(MaxRows = N), With&lt;T&gt;...]
    /// static void Name(Entity e, World world)</c> holding the loop's body (the analyzer wrote the attributes, the
    /// parameters and the body, its lines indented from 0); the filter field the CollectIds read goes when nothing else
    /// reads it. Returns the new root.
    /// </summary>
    private static SyntaxNode? Collected(SyntaxNode root, MethodDeclarationSyntax hook, System.Collections.Immutable.ImmutableDictionary<string, string?> props)
    {
        if (!props.TryGetValue("CollectedAttributes", out var attributes) || attributes == null || !props.TryGetValue("CollectedName", out var name) || name == null
            || !props.TryGetValue("CollectedParameters", out var parameters) || parameters == null || !props.TryGetValue("CollectedBody", out var body) || body == null) return null;
        var leading = hook.GetLeadingTrivia();
        bool indented = leading.Count > 0 && leading.Last().IsKind(SyntaxKind.WhitespaceTrivia);
        string indent = indented ? leading.Last().ToFullString() : "";
        string newline = EndOfLine(root).ToFullString();
        var text = new StringBuilder();
        text.Append(indent).Append('[').Append(attributes).Append(']').Append(newline);
        text.Append(indent).Append(string.Join(" ", hook.Modifiers.Select(m => m.ValueText))).Append(hook.Modifiers.Count > 0 ? " " : "")
            .Append("void ").Append(name).Append('(').Append(parameters).Append(')').Append(newline);
        text.Append(indent).Append('{').Append(newline);
        foreach (var line in body.Split('\n')) text.Append(line.Length == 0 ? "" : indent + "    " + line).Append(newline);
        text.Append(indent).Append('}').Append(newline);
        if (SyntaxFactory.ParseMemberDeclaration(text.ToString()) is not MethodDeclarationSyntax method || method.ContainsDiagnostics) return null;
        // The hook's comments and blank lines stay above the method.
        var above = SyntaxFactory.TriviaList(leading.Take(indented ? leading.Count - 1 : leading.Count));
        method = method.WithLeadingTrivia(above.AddRange(method.GetLeadingTrivia())).WithTrailingTrivia(hook.GetTrailingTrivia());

        FieldDeclarationSyntax? filter = null;
        if (props.TryGetValue("CollectedFilter", out var field) && field != null && hook.Parent is TypeDeclarationSyntax type)
            filter = type.Members.OfType<FieldDeclarationSyntax>().FirstOrDefault(f => f.Declaration.Variables.Count == 1 && f.Declaration.Variables[0].Identifier.ValueText == field);
        if (filter == null) return root.ReplaceNode(hook, method);
        var tracked = root.TrackNodes(hook, filter);
        tracked = tracked.ReplaceNode(tracked.GetCurrentNode(hook)!, method);
        return tracked.RemoveNode(tracked.GetCurrentNode(filter)!, SyntaxRemoveOptions.KeepNoTrivia);
    }

    /// <summary>
    /// EECS086 for a total: parameter <paramref name="parameter"/> (<c>ref T s</c>) becomes <c>ref Reduce&lt;T&gt; s</c> and
    /// each <c>s.F</c> of the method <c>s.Value.F</c>; with the property <c>Declare</c>, T's declaration (the diagnostic's
    /// additional location) gets <c>[Accumulate]</c>, so the pass's result is combined into the total.
    /// </summary>
    private static async Task<Solution> Accumulated(Document document, Diagnostic diagnostic, ParameterSyntax parameter, CancellationToken token)
    {
        var solution = document.Project.Solution;
        var model = await document.GetSemanticModelAsync(token).ConfigureAwait(false);
        var root = await document.GetSyntaxRootAsync(token).ConfigureAwait(false);
        if (model == null || root == null || parameter.Type == null || model.GetDeclaredSymbol(parameter, token) is not { } symbol
            || parameter.Parent?.Parent is not MethodDeclarationSyntax method) return solution;

        // The uses s.F become s.Value.F (each use of the parameter is a field access: the analyzer checked).
        var uses = method.DescendantNodes().OfType<IdentifierNameSyntax>()
            .Where(n => n.Identifier.ValueText == parameter.Identifier.ValueText && n.Parent is MemberAccessExpressionSyntax { Expression: var e } && e == n
                        && SymbolEqualityComparer.Default.Equals(model.GetSymbolInfo(n, token).Symbol, symbol)).ToList();
        var reduce = SyntaxFactory.GenericName(SyntaxFactory.Identifier("Reduce"),
            SyntaxFactory.TypeArgumentList(SyntaxFactory.SingletonSeparatedList(parameter.Type.WithoutTrivia()))).WithTriviaFrom(parameter.Type);
        var updated = method.ReplaceNodes(uses.Cast<SyntaxNode>().Append(parameter.Type), (original, _) => original == parameter.Type
            ? reduce
            : SyntaxFactory.MemberAccessExpression(SyntaxKind.SimpleMemberAccessExpression, (IdentifierNameSyntax)original, SyntaxFactory.IdentifierName("Value")));

        var declared = diagnostic.Properties.TryGetValue("Declare", out var declare) && declare is "Accumulate" or "AccumulateSum"
            ? diagnostic.AdditionalLocations.FirstOrDefault() : null;
        bool sums = declare == "AccumulateSum";
        diagnostic.Properties.TryGetValue("Ops", out var ops);
        var tree = declared?.SourceTree;
        if (declared == null || tree == null) return solution.WithDocumentSyntaxRoot(document.Id, root.ReplaceNode(method, updated));
        if (tree == root.SyntaxTree)
        {
            var type = root.FindNode(declared.SourceSpan, getInnermostNodeForTie: true).FirstAncestorOrSelf<TypeDeclarationSyntax>();
            if (type == null) return solution;
            return solution.WithDocumentSyntaxRoot(document.Id, root.ReplaceNodes(new SyntaxNode[] { method, type },
                (original, rewritten) => original == method ? updated : WithAccumulate((TypeDeclarationSyntax)rewritten, sums, ops)));
        }

        solution = solution.WithDocumentSyntaxRoot(document.Id, root.ReplaceNode(method, updated));
        if (solution.GetDocument(tree) is not { } other || await other.GetSyntaxRootAsync(token).ConfigureAwait(false) is not { } otherRoot
            || otherRoot.FindNode(declared.SourceSpan, getInnermostNodeForTie: true).FirstAncestorOrSelf<TypeDeclarationSyntax>() is not { } declaration)
            return solution;
        return solution.WithDocumentSyntaxRoot(other.Id, otherRoot.ReplaceNode(declaration, WithAccumulate(declaration, sums, ops)));
    }

    /// <summary>
    /// <paramref name="type"/> with <c>[Accumulate]</c> first in its first attribute list (a list of its own when it has none).
    /// For <paramref name="sums"/> (a plain numeric struct) it also gets <c>[Sum]</c> beside it, <c>partial</c>, and on each member
    /// or positional parameter
    /// of <paramref name="ops"/> ("Name:Op,...") the attribute of its operation: the struct's [Sum] is every other field's.
    /// </summary>
    private static TypeDeclarationSyntax WithAccumulate(TypeDeclarationSyntax type, bool sums = false, string? ops = null)
    {
        if (sums)
        {
            if (!type.Modifiers.Any(SyntaxKind.PartialKeyword))
                type = type.WithModifiers(type.Modifiers.Add(SyntaxFactory.Token(SyntaxKind.PartialKeyword).WithTrailingTrivia(SyntaxFactory.Space)));
            foreach (var entry in (ops ?? "").Split(new[] { ',' }, System.StringSplitOptions.RemoveEmptyEntries))
            {
                var parts = entry.Split(':');
                if (type.ParameterList?.Parameters.FirstOrDefault(p => p.Identifier.ValueText == parts[0]) is { } positional)
                {
                    // A positional record's member: the attribute goes on its parameter.
                    var on = SyntaxFactory.AttributeList(SyntaxFactory.SingletonSeparatedList(SyntaxFactory.Attribute(SyntaxFactory.IdentifierName(parts[1]))))
                        .WithLeadingTrivia(positional.GetLeadingTrivia()).WithTrailingTrivia(SyntaxFactory.Space);
                    var bare = positional.WithLeadingTrivia(SyntaxFactory.TriviaList());
                    type = type.ReplaceNode(positional, bare.WithAttributeLists(bare.AttributeLists.Insert(0, on)));
                    continue;
                }
                var member = type.Members.FirstOrDefault(m => m switch
                {
                    FieldDeclarationSyntax f => f.Declaration.Variables.Any(v => v.Identifier.ValueText == parts[0]),
                    PropertyDeclarationSyntax pr => pr.Identifier.ValueText == parts[0],
                    _ => false,
                });
                if (member == null) continue;
                var attribute = SyntaxFactory.Attribute(SyntaxFactory.IdentifierName(parts[1]));
                // The new list takes the member's indentation; the member (its own first list included) follows on the same line.
                var lead = member.GetLeadingTrivia();
                var list = SyntaxFactory.AttributeList(SyntaxFactory.SingletonSeparatedList(attribute)).WithLeadingTrivia(lead).WithTrailingTrivia(SyntaxFactory.Space);
                var lists = member.AttributeLists.Count == 0 ? member.AttributeLists
                    : member.AttributeLists.Replace(member.AttributeLists[0], member.AttributeLists[0].WithLeadingTrivia(SyntaxFactory.TriviaList()));
                type = type.ReplaceNode(member, member.WithLeadingTrivia(SyntaxFactory.TriviaList()).WithAttributeLists(lists.Insert(0, list)));
            }
        }

        var attributes = sums
            ? new[] { SyntaxFactory.Attribute(SyntaxFactory.IdentifierName("Accumulate")), SyntaxFactory.Attribute(SyntaxFactory.IdentifierName("Sum")) }
            : new[] { SyntaxFactory.Attribute(SyntaxFactory.IdentifierName("Accumulate")) };
        if (type.AttributeLists.Count > 0)
            return type.WithAttributeLists(type.AttributeLists.Replace(type.AttributeLists[0], type.AttributeLists[0].WithAttributes(type.AttributeLists[0].Attributes.InsertRange(0, attributes))));
        var leading = type.GetLeadingTrivia();
        var indent = leading.Where(t => t.IsKind(SyntaxKind.WhitespaceTrivia)).LastOrDefault();
        var attributeList = SyntaxFactory.AttributeList(SyntaxFactory.SeparatedList(attributes)).WithLeadingTrivia(leading)
            .WithTrailingTrivia(SyntaxFactory.EndOfLine("\n"));
        return type.WithoutLeadingTrivia().WithLeadingTrivia(indent).WithAttributeLists(SyntaxFactory.SingletonList(attributeList));
    }

    /// <summary>
    /// EECS084: the method without its final destroy, with <c>Consume</c> after <c>ForEach</c> in its attribute list,
    /// and without its Entity parameter <paramref name="entity"/> when that was its only use (null: kept).
    /// </summary>
    private static MethodDeclarationSyntax Consumed(MethodDeclarationSyntax method, ExpressionStatementSyntax destroy, string? entity)
    {
        var list = (AttributeListSyntax)method.AttributeLists.SelectMany(l => l.Attributes).First(IsForEach).Parent!;
        var updated = method.ReplaceNodes(new SyntaxNode[] { list, destroy }, (original, rewritten) => original == list
            ? AfterForEach((AttributeListSyntax)rewritten, "Consume")
            : rewritten);
        // The destroy goes with its line: it is the body's last statement.
        updated = updated.RemoveNode(updated.Body!.Statements.Last(), SyntaxRemoveOptions.KeepNoTrivia)!;
        if (entity != null && updated.ParameterList.Parameters.FirstOrDefault(p => p.Identifier.ValueText == entity) is { } parameter)
            updated = updated.WithParameterList(updated.ParameterList.WithParameters(updated.ParameterList.Parameters.Remove(parameter)));
        return updated;
    }

    /// <summary><paramref name="list"/>, the attribute list holding [ForEach], with <paramref name="marker"/> right after it.</summary>
    private static AttributeListSyntax AfterForEach(AttributeListSyntax list, string marker)
    {
        int at = list.Attributes.IndexOf(list.Attributes.First(IsForEach)) + 1;
        return list.WithAttributes(list.Attributes.Insert(at, SyntaxFactory.Attribute(SyntaxFactory.IdentifierName(marker))));
    }

    /// <summary>EECS117: the method with <c>GaussSeidel</c> after <c>ForEach</c> in its attribute list.</summary>
    private static MethodDeclarationSyntax WithGaussSeidel(MethodDeclarationSyntax method)
    {
        var list = (AttributeListSyntax)method.AttributeLists.SelectMany(l => l.Attributes).First(IsForEach).Parent!;
        return method.ReplaceNode(list, AfterForEach(list, "GaussSeidel"));
    }

    /// <summary>
    /// EECS116: what the fix deletes besides the step it rewrites (the diagnostic's additional location): the commit (the
    /// method the diagnostic is on, a plain copy) when nothing else names it, with its system when it is the system's only
    /// member and the system is named only by <c>AddSystem&lt;T&gt;()</c> statements (which go too), and the buffer's
    /// element type (TNext) when it is declared in source and named only in what the fix deletes or rewrites away. Null
    /// when the commit stays: the fix then rewrites the step alone, and EECS121 reports the copy it leaves.
    /// </summary>
    private static async Task<CommitRemoval?> RemovalOf(Document document, Diagnostic diagnostic, CancellationToken token)
    {
        var solution = document.Project.Solution;
        var root = await document.GetSyntaxRootAsync(token).ConfigureAwait(false);
        var model = await document.GetSemanticModelAsync(token).ConfigureAwait(false);
        if (root?.FindNode(diagnostic.Location.SourceSpan).FirstAncestorOrSelf<MethodDeclarationSyntax>() is not { } commitSyntax
            || model?.GetDeclaredSymbol(commitSyntax, token) is not { } commit || commit.DeclaringSyntaxReferences.Length != 1
            || commitSyntax.Parent is not TypeDeclarationSyntax systemSyntax)
            return null;
        if (await Named(commit, solution, token).ConfigureAwait(false) is not { Count: 0 }) return null;

        // The commit's system goes with it when the commit is all it holds; then AddSystem<T>() statements are its only names.
        var gone = new List<SyntaxReference>();
        var system = commit.ContainingType;
        if (systemSyntax.Members.Count == 1 && system.DeclaringSyntaxReferences.Length == 1)
        {
            foreach (var at in await Named(system, solution, token).ConfigureAwait(false) ?? [])
            {
                var name = (await at.SourceTree!.GetRootAsync(token).ConfigureAwait(false)).FindNode(at.SourceSpan, getInnermostNodeForTie: true);
                if (name.Parent is not TypeArgumentListSyntax { Arguments.Count: 1, Parent: GenericNameSyntax { Identifier.ValueText: "AddSystem" } add }
                    || add.Parent is not MemberAccessExpressionSyntax { Parent: InvocationExpressionSyntax { ArgumentList.Arguments.Count: 0, Parent: ExpressionStatementSyntax statement } })
                    return null;
                gone.Add(statement.GetReference());
            }
            gone.Add(systemSyntax.GetReference());
        }
        else gone.Add(commitSyntax.GetReference());

        // The buffer's element: named only in the commit (gone), the step's buffer parameter and the span it declares (both
        // rewritten away), and not in the rewritten step itself (a step that wrote TNext values keeps it, cast from the row).
        ITypeSymbol? next = commit.Parameters.FirstOrDefault(p => p.RefKind == RefKind.In)?.Type is INamedTypeSymbol { TypeArguments.Length: 1 } buffer ? buffer.TypeArguments[0] : null;
        SyntaxReference? nextSyntax = null;
        if (next is INamedTypeSymbol { DeclaringSyntaxReferences.Length: 1 } declared && diagnostic.Properties.TryGetValue("Lane", out var lane) && lane != null
            && diagnostic.Properties["Next"] is { } nextName && diagnostic.Properties["Into"] is { } intoName
            && declared.DeclaringSyntaxReferences[0].GetSyntax(token) is BaseTypeDeclarationSyntax nextDeclaration
            && diagnostic.AdditionalLocations[0].SourceTree is { } stepTree)
        {
            var step = (await stepTree.GetRootAsync(token).ConfigureAwait(false)).FindNode(diagnostic.AdditionalLocations[0].SourceSpan).FirstAncestorOrSelf<MethodDeclarationSyntax>();
            bool rewrittenAway = true;
            foreach (var at in await Named(declared, solution, token).ConfigureAwait(false) ?? [])
            {
                var name = (await at.SourceTree!.GetRootAsync(token).ConfigureAwait(false)).FindNode(at.SourceSpan, getInnermostNodeForTie: true);
                bool inGone = gone.Any(g => g.SyntaxTree == at.SourceTree && g.Span.Contains(at.SourceSpan));
                bool inStep = step != null && step.SyntaxTree == at.SourceTree && step.Span.Contains(at.SourceSpan)
                    && (name.FirstAncestorOrSelf<ParameterSyntax>()?.Identifier.ValueText == nextName
                        || name.FirstAncestorOrSelf<LocalDeclarationStatementSyntax>() is { Declaration.Variables: { Count: 1 } v } && v[0].Identifier.ValueText == intoName
                        // a cell method's new TNext(...) assigned to its out cell, which becomes a new TCell(...)
                        || name.Parent is ObjectCreationExpressionSyntax { Parent: AssignmentExpressionSyntax { Left: IdentifierNameSyntax assigned } } created
                           && created.Type == name && assigned.Identifier.ValueText == nextName);
                if (!inGone && !inStep && !nextDeclaration.Span.Contains(at.SourceSpan)) rewrittenAway = false;
            }
            if (rewrittenAway) nextSyntax = nextDeclaration.GetReference();
        }
        bool nextGone = nextSyntax != null;
        if (nextSyntax != null && !gone.Any(g => g.SyntaxTree == nextSyntax.SyntaxTree && g.Span.Contains(nextSyntax.Span))) gone.Add(nextSyntax);
        return new CommitRemoval(gone, nextGone, next?.Name ?? "");
    }

    /// <summary>What EECS116's fix deletes besides the step: the commit (or its system and its AddSystem statements), and TNext's declaration when nothing else names it.</summary>
    private sealed class CommitRemoval(List<SyntaxReference> gone, bool nextGone, string nextName)
    {
        public List<SyntaxReference> Gone { get; } = gone;
        public bool NextGone { get; } = nextGone;
        public string NextName { get; } = nextName;
    }

    /// <summary>
    /// The places of the user's documents that name <paramref name="symbol"/> (its declaration aside), or null when one is
    /// outside source. Generated code is not the user's: the generator writes it again from what the fix leaves.
    /// </summary>
    private static async Task<List<Location>?> Named(ISymbol symbol, Solution solution, CancellationToken token)
    {
        var found = new List<Location>();
        foreach (var reference in await Microsoft.CodeAnalysis.FindSymbols.SymbolFinder.FindReferencesAsync(symbol, solution, token).ConfigureAwait(false))
        foreach (var at in reference.Locations)
        {
            if (!at.Location.IsInSource) return null;
            if (solution.GetDocument(at.Location.SourceTree) is { } named and not SourceGeneratedDocument) found.Add(at.Location);
        }
        return found;
    }

    /// <summary>
    /// EECS116: the step that writes a second buffer beside its tile (the diagnostic's additional location, in any
    /// document) steps the tile by ref: the tile parameter becomes 'ref', the buffer parameter goes, the body's
    /// <c>var into = ...next...;</c> and <c>into.Clear();</c> go, and the row loop declares <c>into</c> over
    /// <c>tile.Write(row)</c> (through <c>MemoryMarshal.Cast</c> to the lanes it was cast to, or to the buffer's element),
    /// each slice or index at <c>row.Index</c> (+ a term) taken at the term. With <paramref name="removal"/>, the commit
    /// (or its system and the statements that add it) and TNext's declaration go too, in whichever documents they are.
    /// </summary>
    private static async Task<Solution> SteppedByRef(Document document, Diagnostic diagnostic, CommitRemoval? removal, CancellationToken token)
    {
        var solution = document.Project.Solution;
        var where = diagnostic.AdditionalLocations[0];
        var target = solution.GetDocument(where.SourceTree) ?? document;
        var root = await target.GetSyntaxRootAsync(token).ConfigureAwait(false);
        if (root?.FindNode(where.SourceSpan).FirstAncestorOrSelf<MethodDeclarationSyntax>() is not { } method
            || (diagnostic.Properties["Fix"] == "CellStep" ? CellStepped(method, diagnostic.Properties) : method.Body == null ? null : SteppedMethod(root, method, diagnostic.Properties)) is not { } rewritten)
            return solution;
        var editor = new SolutionEditor(solution);
        (await editor.GetDocumentEditorAsync(target.Id, token).ConfigureAwait(false)).ReplaceNode(method, rewritten);
        if (removal != null)
            foreach (var gone in removal.Gone)
                if (solution.GetDocument(gone.SyntaxTree) is { } at)
                    (await editor.GetDocumentEditorAsync(at.Id, token).ConfigureAwait(false)).RemoveNode(await gone.GetSyntaxAsync(token).ConfigureAwait(false), SyntaxRemoveOptions.KeepNoTrivia);
        return editor.GetChangedSolution();
    }

    /// <summary>
    /// The cell method of <see cref="SteppedByRef"/> stepping its tile: its out cell of TNext becomes one of the cell's own
    /// type, each <c>new TNext(...)</c> assigned to it a <c>new TCell(...)</c> (the analyzer checked TCell's constructor);
    /// null when the properties no longer match it.
    /// </summary>
    private static MethodDeclarationSyntax? CellStepped(MethodDeclarationSyntax method, System.Collections.Immutable.ImmutableDictionary<string, string?> props)
    {
        if (props["Next"] is not { } nextName || props["Cell"] is not { } cell || props["NextCell"] is not { } nextCell
            || method.ParameterList.Parameters.FirstOrDefault(p => p.Identifier.ValueText == nextName) is not { Type: { } declared }
            || declared.ToString() != nextCell)
            return null;
        var cellType = SyntaxFactory.ParseTypeName(cell);
        var created = method.DescendantNodes().OfType<ObjectCreationExpressionSyntax>()
            .Where(c => c.Parent is AssignmentExpressionSyntax { Left: IdentifierNameSyntax assigned } && assigned.Identifier.ValueText == nextName).ToArray();
        var rewritten = method.ReplaceNodes(created.Select(c => c.Type).Append(declared), (old, _) => cellType.WithTriviaFrom(old));
        return rewritten;
    }

    /// <summary>The step of <see cref="SteppedByRef"/> rewritten by ref, or null when the analyzer's properties no longer match it.</summary>
    private static MethodDeclarationSyntax? SteppedMethod(SyntaxNode root, MethodDeclarationSyntax method, System.Collections.Immutable.ImmutableDictionary<string, string?> props)
    {
        if (method.Body is not { } body || props["Tile"] is not { } tileName || props["Next"] is not { } nextName || props["Into"] is not { } intoName
            || props["Cell"] is not { } cell || props["NextCell"] is not { } nextCell)
            return null;
        props.TryGetValue("Lane", out var lane);

        var declaration = body.Statements.OfType<LocalDeclarationStatementSyntax>()
            .FirstOrDefault(s => s.Declaration.Variables is { Count: 1 } v && v[0].Identifier.ValueText == intoName);
        var rows = body.DescendantNodes().OfType<ForEachStatementSyntax>().FirstOrDefault(f =>
            f.Expression is InvocationExpressionSyntax { Expression: MemberAccessExpressionSyntax { Name.Identifier.ValueText: "Rows", Expression: IdentifierNameSyntax t } }
            && t.Identifier.ValueText == tileName && f.Statement.DescendantNodes().OfType<IdentifierNameSyntax>().Any(i => i.Identifier.ValueText == intoName));
        if (declaration?.Declaration.Variables[0].Initializer?.Value is not { } init || rows == null) return null;
        string row = rows.Identifier.ValueText;

        // The new initializer: the span of the next buffer becomes the row Write hands out, cast as before.
        var write = SyntaxFactory.ParseExpression($"{tileName}.Write({row})");
        var span = init.DescendantNodesAndSelf().OfType<InvocationExpressionSyntax>().First(i =>
            i.Expression is MemberAccessExpressionSyntax { Name.Identifier.ValueText: "AsSpan" } a && a.Expression.DescendantNodesAndSelf().OfType<IdentifierNameSyntax>().Any(n => n.Identifier.ValueText == nextName));
        bool qualified = root.DescendantNodes().OfType<UsingDirectiveSyntax>().Any(u => u.Name?.ToString() == "System.Runtime.InteropServices");
        string marshal = qualified ? "MemoryMarshal" : "System.Runtime.InteropServices.MemoryMarshal";
        var value = lane == null ? SyntaxFactory.ParseExpression($"{marshal}.Cast<{cell}, {nextCell}>({write})")
            : lane == cell ? write
            : init.ReplaceNodes(new SyntaxNode[] { span, init.DescendantNodes().OfType<GenericNameSyntax>().First(g => g.Identifier.ValueText == "Cast").TypeArgumentList.Arguments[0] },
                (old, _) => old == span ? write : SyntaxFactory.ParseTypeName(cell));
        var declared = declaration.WithDeclaration(declaration.Declaration.WithVariables(SyntaxFactory.SingletonSeparatedList(
            declaration.Declaration.Variables[0].WithInitializer(SyntaxFactory.EqualsValueClause(value.WithoutTrivia()))))).WithoutLeadingTrivia().WithTrailingTrivia(EndOfLine(root));

        // Each use in the row loop: at row.Index (+ a term) becomes at the term.
        var uses = rows.Statement.DescendantNodes().Where(n => n switch
        {
            InvocationExpressionSyntax { Expression: MemberAccessExpressionSyntax { Name.Identifier.ValueText: "Slice", Expression: IdentifierNameSyntax i } } => i.Identifier.ValueText == intoName,
            ElementAccessExpressionSyntax { Expression: IdentifierNameSyntax i } => i.Identifier.ValueText == intoName,
            _ => false,
        }).ToArray();
        static ExpressionSyntax? Term(ExpressionSyntax at) => at is BinaryExpressionSyntax sum ? sum.Right : null; // row.Index alone: no term
        var statement = rows.Statement.ReplaceNodes(uses, (_, now) => now switch
        {
            InvocationExpressionSyntax slice => Term(slice.ArgumentList.Arguments[0].Expression) is { } term
                ? slice.WithArgumentList(slice.ArgumentList.WithArguments(SyntaxFactory.SingletonSeparatedList(SyntaxFactory.Argument(term.WithoutTrivia()))))
                : ((MemberAccessExpressionSyntax)slice.Expression).Expression.WithTriviaFrom(slice),
            ElementAccessExpressionSyntax index => index.WithArgumentList(index.ArgumentList.WithArguments(SyntaxFactory.SingletonSeparatedList(SyntaxFactory.Argument(
                Term(index.ArgumentList.Arguments[0].Expression)?.WithoutTrivia() ?? SyntaxFactory.LiteralExpression(SyntaxKind.NumericLiteralExpression, SyntaxFactory.Literal(0)))))),
            _ => now,
        });
        // In a block the declaration takes the first statement's indentation; a single statement becomes a block the
        // formatter lays out.
        var loopBody = statement is BlockSyntax { Statements.Count: > 0 } block
            ? block.WithStatements(block.Statements.Insert(0, declared.WithLeadingTrivia(block.Statements[0].GetLeadingTrivia().Where(t => t.IsKind(SyntaxKind.WhitespaceTrivia)))))
            : SyntaxFactory.Block(declared, statement.WithoutLeadingTrivia()).WithAdditionalAnnotations(Microsoft.CodeAnalysis.Formatting.Formatter.Annotation);
        var stepped = body.ReplaceNode(rows, rows.WithStatement(loopBody));

        // The declaration and the clears of the whole buffer go (the pass zeroes the rows the step skips).
        var gone = stepped.Statements.Where(s => s is LocalDeclarationStatementSyntax { Declaration.Variables: { Count: 1 } v } && v[0].Identifier.ValueText == intoName
            || s is ExpressionStatementSyntax { Expression: InvocationExpressionSyntax { Expression: MemberAccessExpressionSyntax { Name.Identifier.ValueText: "Clear", Expression: IdentifierNameSyntax i } } } && i.Identifier.ValueText == intoName);
        stepped = stepped.RemoveNodes(gone, SyntaxRemoveOptions.KeepNoTrivia)!;

        var parameters = method.ParameterList.Parameters;
        var tile = parameters.First(p => p.Identifier.ValueText == tileName);
        parameters = parameters.Replace(tile, Modify(tile, SyntaxKind.RefKeyword));
        parameters = parameters.Remove(parameters.First(p => p.Identifier.ValueText == nextName));
        return method.WithBody(stepped).WithParameterList(method.ParameterList.WithParameters(parameters));
    }

    /// <summary>
    /// EECS080: the job struct as a static class with an [EntityMethod] method Run (the job's fields its last parameters,
    /// in their order), each creation and Run call as one call of the entry point, and the filter field gone once
    /// nothing else uses it.
    /// </summary>
    private static async Task<Solution> ToEntityMethod(Document document, Diagnostic diagnostic, CancellationToken token)
    {
        var solution = document.Project.Solution;
        var props = diagnostic.Properties;
        var root = await document.GetSyntaxRootAsync(token).ConfigureAwait(false);
        var model = await document.GetSemanticModelAsync(token).ConfigureAwait(false);
        if (root == null || model == null || root.FindNode(diagnostic.Location.SourceSpan).FirstAncestorOrSelf<StructDeclarationSyntax>() is not { } job
            || model.GetDeclaredSymbol(job, token) is not { } type) return solution;

        // The call sites: (statement, call) pairs, then the filter field when there is one.
        var locations = diagnostic.AdditionalLocations;
        int calls = locations.Count / 2;
        var edits = new Dictionary<DocumentId, DocumentEditor>();
        async Task<DocumentEditor?> Editor(SyntaxTree? tree)
        {
            if (tree == null || solution.GetDocument(tree) is not { } at) return null;
            if (!edits.TryGetValue(at.Id, out var editor)) edits[at.Id] = editor = await DocumentEditor.CreateAsync(at, token).ConfigureAwait(false);
            return editor;
        }

        var replaced = new List<Location>();
        for (int k = 0; k < calls; k++)
        {
            var statementAt = locations[2 * k];
            var callAt = locations[2 * k + 1];
            if (!props.TryGetValue("Call" + k, out var text) || text == null || await Editor(callAt.SourceTree).ConfigureAwait(false) is not { } editor) return solution;
            var tree = editor.OriginalRoot;
            var statement = tree.FindNode(statementAt.SourceSpan).FirstAncestorOrSelf<LocalDeclarationStatementSyntax>();
            var call = tree.FindNode(callAt.SourceSpan, getInnermostNodeForTie: true).FirstAncestorOrSelf<InvocationExpressionSyntax>();
            if (statement == null || call == null) return solution;
            editor.RemoveNode(statement, SyntaxRemoveOptions.KeepNoTrivia);
            editor.ReplaceNode(call, SyntaxFactory.ParseExpression(text).WithTriviaFrom(call));
            replaced.Add(callAt);
        }

        // The filter field, when every use of it is one of the calls replaced.
        if (locations.Count % 2 == 1 && await Editor(locations[locations.Count - 1].SourceTree).ConfigureAwait(false) is { } fieldEditor
            && fieldEditor.OriginalRoot.FindNode(locations[locations.Count - 1].SourceSpan) is var declaratorNode
            && declaratorNode.FirstAncestorOrSelf<VariableDeclaratorSyntax>() is { } declarator
            && declarator.Parent?.Parent is FieldDeclarationSyntax { Declaration.Variables.Count: 1 } fieldDeclaration
            && fieldEditor.SemanticModel.GetDeclaredSymbol(declarator, token) is { } field)
        {
            var references = await Microsoft.CodeAnalysis.FindSymbols.SymbolFinder.FindReferencesAsync(field, solution, token).ConfigureAwait(false);
            if (references.SelectMany(r => r.Locations).All(l => replaced.Any(c => c.SourceTree == l.Location.SourceTree && c.SourceSpan.Contains(l.Location.SourceSpan))))
            {
                fieldEditor.RemoveNode(fieldDeclaration, SyntaxRemoveOptions.KeepNoTrivia);
                // The first member gone: the next one does not start its type with the blank line that set it apart.
                if (fieldDeclaration.Parent is TypeDeclarationSyntax owner && owner.Members.IndexOf(fieldDeclaration) == 0 && owner.Members.Count > 1)
                {
                    var next = owner.Members[1];
                    fieldEditor.ReplaceNode(next, (node, _) => node.WithLeadingTrivia(node.GetLeadingTrivia().SkipWhile(t => t.IsKind(SyntaxKind.EndOfLineTrivia))));
                }
            }
        }

        if (await Editor(job.SyntaxTree).ConfigureAwait(false) is not { } jobEditor || Method(job, type, model, props, token) is not { } converted) return solution;
        jobEditor.ReplaceNode(job, converted);
        foreach (var editor in edits.Values)
            solution = solution.WithDocumentSyntaxRoot(editor.OriginalDocument.Id, editor.GetChangedRoot());
        return solution;
    }

    /// <summary>The static class the job becomes: its modifiers but ref / readonly, and one [EntityMethod] method Run.</summary>
    private static MemberDeclarationSyntax? Method(StructDeclarationSyntax job, INamedTypeSymbol type, SemanticModel model,
        System.Collections.Immutable.ImmutableDictionary<string, string?> props, CancellationToken token)
    {
        if (job.Members.OfType<MethodDeclarationSyntax>().FirstOrDefault(m => m.Identifier.ValueText == "Execute") is not { } execute
            || !props.TryGetValue("Parameters", out var pairs) || !props.TryGetValue("Modifiers", out var modifiers)) return null;
        var names = new Dictionary<string, string>();
        foreach (var pair in (pairs ?? "").Split(new[] { ';' }, System.StringSplitOptions.RemoveEmptyEntries))
        {
            var parts = pair.Split('=');
            names[parts[0]] = parts[1];
        }

        // The body, each field read now a parameter.
        SyntaxNode body = (SyntaxNode?)execute.Body ?? execute.ExpressionBody!;
        var renamed = body.ReplaceNodes(body.DescendantNodes().OfType<ExpressionSyntax>().Where(e => e is IdentifierNameSyntax or MemberAccessExpressionSyntax { Expression: ThisExpressionSyntax }),
            (original, rewritten) =>
            {
                var name = original as IdentifierNameSyntax ?? ((MemberAccessExpressionSyntax)original).Name as IdentifierNameSyntax;
                if (name == null || original is IdentifierNameSyntax && original.Parent is MemberAccessExpressionSyntax { Name: var right, Expression: ThisExpressionSyntax } && right == original) return rewritten;
                return model.GetSymbolInfo(name, token).Symbol is IFieldSymbol f && SymbolEqualityComparer.Default.Equals(f.ContainingType, type)
                       && names.TryGetValue(f.Name, out var parameter)
                    ? SyntaxFactory.IdentifierName(parameter).WithTriviaFrom(original)
                    : rewritten;
            });

        var parameters = new List<string>();
        var executeParameters = execute.ParameterList.Parameters;
        if (!props.ContainsKey("DropEntity") || props["DropEntity"] == null)
            parameters.Add($"{executeParameters[0].Type} {executeParameters[0].Identifier.ValueText}");
        var kinds = (modifiers ?? "").Split(',');
        var required = new List<string>(); // components the body never names: [With<T>]
        for (int k = 1; k < executeParameters.Count; k++)
            if (kinds[k - 1] == "with") required.Add($"With<{executeParameters[k].Type}>");
            else parameters.Add($"{kinds[k - 1]} {executeParameters[k].Type} {executeParameters[k].Identifier.ValueText}");
        foreach (var field in job.Members.OfType<FieldDeclarationSyntax>())
            foreach (var variable in field.Declaration.Variables)
                parameters.Add($"{field.Declaration.Type} {names[variable.Identifier.ValueText]}");

        props.TryGetValue("Filter", out var filter);
        if (!string.IsNullOrEmpty(filter)) required.Add(filter!);
        filter = string.Join(", ", required);
        string eol = EndOfLine(job.SyntaxTree.GetRoot()).ToFullString();
        var leading = job.GetLeadingTrivia();
        string indent = leading.Count > 0 && leading.Last().IsKind(SyntaxKind.WhitespaceTrivia) ? leading.Last().ToFullString() : "";
        // Execute's comments stay, not the blank lines that set it apart from the fields.
        var methodLeading = SyntaxFactory.TriviaList(execute.GetLeadingTrivia().SkipWhile(t => t.IsKind(SyntaxKind.EndOfLineTrivia)
            || t.IsKind(SyntaxKind.WhitespaceTrivia) && t.Token.LeadingTrivia.IndexOf(t) + 1 < t.Token.LeadingTrivia.Count
            && t.Token.LeadingTrivia[t.Token.LeadingTrivia.IndexOf(t) + 1].IsKind(SyntaxKind.EndOfLineTrivia))).ToFullString();
        string methodIndent = execute.GetLeadingTrivia() is { Count: > 0 } t && t.Last().IsKind(SyntaxKind.WhitespaceTrivia) ? t.Last().ToFullString() : indent + "    ";
        var keep = job.Modifiers.Where(m => !m.IsKind(SyntaxKind.RefKeyword) && !m.IsKind(SyntaxKind.ReadOnlyKeyword)).Select(m => m.ValueText);
        var text = new StringBuilder();
        text.Append(string.Join(" ", keep.Concat(["static", "class"]))).Append(' ').Append(job.Identifier.ValueText).Append(eol);
        text.Append(indent).Append('{').Append(eol);
        text.Append(methodLeading).Append("[EntityMethod").Append(string.IsNullOrEmpty(filter) ? "" : ", " + filter).Append(']').Append(eol);
        text.Append(methodIndent).Append("static void Run(").Append(string.Join(", ", parameters)).Append(')');
        text.Append(renamed is ArrowExpressionClauseSyntax arrow ? " " + arrow.ToFullString().Trim() + ";" + eol : eol + renamed.ToFullString().TrimEnd() + eol);
        text.Append(indent).Append('}');
        var converted = SyntaxFactory.ParseMemberDeclaration(text.ToString());
        return converted?.WithLeadingTrivia(job.GetLeadingTrivia()).WithTrailingTrivia(job.GetTrailingTrivia());
    }

    /// <summary>
    /// EECS103 on an element loop: the hand-written vector loop and its scalar loop (the span the analyzer gave) replaced
    /// by the plain loop it wrote; null when the properties do not hold a span of this document.
    /// </summary>
    private static Document? ElementLoop(Document document, SyntaxNode root, System.Collections.Immutable.ImmutableDictionary<string, string?> props)
    {
        if (!props.TryGetValue("LoopStart", out var start) || !int.TryParse(start, out int from)
            || !props.TryGetValue("LoopEnd", out var end) || !int.TryParse(end, out int to)
            || !props.TryGetValue("LoopText", out var text) || text == null || from < 0 || to > root.FullSpan.End || from > to) return null;
        var source = root.GetText();
        return document.WithText(source.WithChanges(new Microsoft.CodeAnalysis.Text.TextChange(Microsoft.CodeAnalysis.Text.TextSpan.FromBounds(from, to), text)));
    }

    /// <summary>
    /// EECS103: the method with the parameters and statements of the method for one row the analyzer wrote (attributes,
    /// modifiers, name and comments kept): one statement as an expression body, several as a block; null when the
    /// properties do not parse.
    /// </summary>
    private static MethodDeclarationSyntax? PerRow(SyntaxNode root, MethodDeclarationSyntax method, System.Collections.Immutable.ImmutableDictionary<string, string?> props)
    {
        if (!props.TryGetValue("PerRowParameters", out var parameters) || parameters == null
            || !props.TryGetValue("PerRowBody", out var body) || body == null) return null;
        var list = SyntaxFactory.ParseParameterList("(" + parameters + ")");
        var statements = body.Split('\n').Select(s => SyntaxFactory.ParseStatement(s)).ToList();
        if (list.ContainsDiagnostics || statements.Any(s => s.ContainsDiagnostics)) return null;
        var updated = method.WithParameterList(list.WithTriviaFrom(method.ParameterList));
        var eol = EndOfLine(root);
        if (statements.Count == 1 && statements[0] is ExpressionStatementSyntax only)
            return updated.WithBody(null).WithExpressionBody(SyntaxFactory.ArrowExpressionClause(only.Expression.WithLeadingTrivia(SyntaxFactory.Space))
                    .WithLeadingTrivia(SyntaxFactory.Space))
                .WithParameterList(updated.ParameterList.WithTrailingTrivia())
                .WithSemicolonToken(SyntaxFactory.Token(SyntaxKind.SemicolonToken).WithTrailingTrivia(method.GetTrailingTrivia()));

        // The block indented as the method's own lines are.
        var leading = method.GetLeadingTrivia();
        string indent = leading.Count > 0 && leading.Last().IsKind(SyntaxKind.WhitespaceTrivia) ? leading.Last().ToFullString() : "";
        var text = new StringBuilder();
        text.Append(indent).Append('{').Append(eol.ToFullString());
        foreach (var statement in statements) text.Append(indent).Append("    ").Append(statement.ToFullString().Trim()).Append(eol.ToFullString());
        text.Append(indent).Append('}');
        var block = (BlockSyntax)SyntaxFactory.ParseStatement(text.ToString());
        return updated.WithExpressionBody(null).WithSemicolonToken(default)
            .WithParameterList(updated.ParameterList.WithTrailingTrivia(eol))
            .WithBody(block.WithLeadingTrivia(SyntaxFactory.Whitespace(indent)).WithTrailingTrivia(method.GetTrailingTrivia()));
    }

    /// <summary>
    /// EECS107: the method as a pair method, with the parameters and statements the analyzer wrote (PairRewrite: the
    /// lookups the search read at the candidate as [Neighbor] parameters, the candidate's statements as the body);
    /// attributes, modifiers, name and comments kept; null when the properties do not parse.
    /// </summary>
    private static MethodDeclarationSyntax? PairMethod(SyntaxNode root, MethodDeclarationSyntax method, System.Collections.Immutable.ImmutableDictionary<string, string?> props)
    {
        if (method.Body == null || !props.TryGetValue("PairParameters", out var parameters) || parameters == null
            || !props.TryGetValue("PairBody", out var body) || body == null) return null;
        var list = SyntaxFactory.ParseParameterList("(" + parameters + ")");
        if (list.ContainsDiagnostics) return null;
        var leading = method.GetLeadingTrivia();
        string indent = leading.Count > 0 && leading.Last().IsKind(SyntaxKind.WhitespaceTrivia) ? leading.Last().ToFullString() : "";
        string eol = EndOfLine(root).ToFullString();
        var text = new StringBuilder();
        text.Append(indent).Append('{').Append(eol);
        foreach (var line in body.Split('\n')) text.Append(line.Length == 0 ? "" : indent + "    " + line).Append(eol);
        text.Append(indent).Append('}');
        if (SyntaxFactory.ParseStatement(text.ToString()) is not BlockSyntax block || block.ContainsDiagnostics) return null;
        return method.WithParameterList(list.WithTriviaFrom(method.ParameterList))
            .WithBody(block.WithLeadingTrivia(method.Body.GetLeadingTrivia()).WithTrailingTrivia(method.Body.GetTrailingTrivia()));
    }
}
