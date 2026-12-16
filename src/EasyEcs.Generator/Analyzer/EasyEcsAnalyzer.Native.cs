using System.Collections.Concurrent;
using System.Collections.Immutable;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Diagnostics;

namespace EasyEcs.Generator;

/// <summary>
/// EECS134-135: the <c>[ExportWorld]</c> method (EasyEcs.Native) the generator cannot write the C exports for, read
/// through <see cref="ExportWorlds"/> as NativeGenerator reads it: one the exports cannot call (the fix makes it static
/// or internal where that settles it), and two in a compilation.
/// </summary>
public static partial class EasyEcsAnalyzer
{
    public static readonly DiagnosticDescriptor BadExportWorld = new("EECS134", "An [ExportWorld] method the exports cannot call",
        "[ExportWorld] method {0} cannot make the exported world: {1}; no C export is generated",
        Category, DiagnosticSeverity.Error, true,
        "The library's easyecs_world_create calls the [ExportWorld] method to make each world a native host asks for, " +
        "so it must be an ordinary static method without parameters returning EasyEcs.World, in a class or struct that " +
        "is not generic or file-local (a private method of a struct cannot be reached: make it internal). Without a " +
        "method the generator can call, it writes none of the exports, and the published library exports nothing.",
        helpLinkUri: Help("EECS134"));

    public static readonly DiagnosticDescriptor TwoExportWorlds = new("EECS135", "Two [ExportWorld] methods in one assembly",
        "{0} is one of {1} [ExportWorld] methods of this assembly: a native library exports one world, keep one; no C export is generated",
        Category, DiagnosticSeverity.Error, true,
        "The C exports (easyecs_world_create and the others) are symbols of the library, each exported once, and " +
        "easyecs_world_create makes the world of the one [ExportWorld] method. With two, the generator cannot tell " +
        "which to call and writes none. A library serving several kinds of world makes them in one method (picking by " +
        "configuration) or is split into one library per world, each its own Native AOT build.",
        helpLinkUri: Help("EECS135"), customTags: WellKnownDiagnosticTags.CompilationEnd);

    internal static void InitializeNative(AnalysisContext context) => context.RegisterCompilationStartAction(AnalyzeNative);

    private static void AnalyzeNative(CompilationStartAnalysisContext start)
    {
        if (start.Compilation.GetTypeByMetadataName(ExportWorlds.Attribute) == null) return; // no EasyEcs.Native: no action
        var methods = new ConcurrentQueue<IMethodSymbol>();
        start.RegisterSymbolAction(context =>
        {
            var method = (IMethodSymbol)context.Symbol;
            if (method.PartialDefinitionPart != null || !ExportWorlds.IsExportWorld(method)) return; // a partial method: once
            if (method.MethodKind == MethodKind.Ordinary) methods.Enqueue(method);
            if (ExportWorlds.Problem(method, context.Compilation) is { } problem)
                context.ReportDiagnostic(Diagnostic.Create(BadExportWorld, method.Locations.FirstOrDefault(),
                    problem.Fix != null ? ImmutableDictionary<string, string?>.Empty.Add(FixKind, problem.Fix) : null, method.Name, problem.Text));
        }, SymbolKind.Method);

        // A local function is no member: symbol actions never see it.
        start.RegisterSyntaxNodeAction(context =>
        {
            var syntax = (LocalFunctionStatementSyntax)context.Node;
            if (syntax.AttributeLists.Count == 0
                || context.SemanticModel.GetDeclaredSymbol(syntax, context.CancellationToken) is not IMethodSymbol function
                || !ExportWorlds.IsExportWorld(function)) return;
            context.ReportDiagnostic(Diagnostic.Create(BadExportWorld, syntax.Identifier.GetLocation(), function.Name,
                ExportWorlds.Problem(function, context.Compilation)?.Text));
        }, SyntaxKind.LocalFunctionStatement);

        start.RegisterCompilationEndAction(context =>
        {
            var all = methods.ToArray();
            if (all.Length < 2) return;
            foreach (var method in all)
                context.ReportDiagnostic(Diagnostic.Create(TwoExportWorlds, method.Locations.FirstOrDefault(),
                    method.ContainingType.Name + "." + method.Name, all.Length));
        });
    }
}

/// <summary>The rules of [ExportWorld] methods (EasyEcsAnalyzer.Native.cs), as one analyzer: Roslyn skips an analyzer only when every rule it reports is suppressed, so a
/// NoWarn of these rules saves their cost.</summary>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class NativeAnalyzer : EasyEcsAnalyzer.Area
{
    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics { get; } = ImmutableArray.Create(
        EasyEcsAnalyzer.BadExportWorld, EasyEcsAnalyzer.TwoExportWorlds);

    protected override void Register(AnalysisContext context) => EasyEcsAnalyzer.InitializeNative(context);
}
