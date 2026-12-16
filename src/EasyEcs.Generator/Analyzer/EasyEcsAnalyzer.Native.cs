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
/// or internal where that settles it), and two in a compilation. EECS136-138: the exported components, singletons and
/// queries (<c>[assembly: ExportComponent&lt;T&gt;]</c>, <c>ExportQuery</c>) read through <see cref="Exports"/>: a type
/// the functions cannot carry, two exports of one C name, exports without an [ExportWorld] method.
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

    public static readonly DiagnosticDescriptor BadExport = new("EECS136", "An export the C functions cannot carry",
        "{0} cannot be exported: {1}; its C functions are not generated",
        Category, DiagnosticSeverity.Error, true,
        "A component, singleton or query the library exports crosses as its bytes: C reads its fields where the struct " +
        "puts them, and a query's runs hand out the world's own rows to be written in place. So each type is a component " +
        "or singleton with fields in declaration order (not LayoutKind.Explicit or Auto), not generic, one generated code " +
        "can name; a query's components are distinct and keep no index or group (raw writes would leave those stale: export " +
        "such a component with ExportComponent, whose set keeps them); the C name is lower case words of letters and " +
        "digits, each starting with a letter, joined by single underscores. A managed type is the compiler's error (the " +
        "attributes take unmanaged types).",
        helpLinkUri: Help("EECS136"), customTags: WellKnownDiagnosticTags.CompilationEnd);

    public static readonly DiagnosticDescriptor ExportNameClash = new("EECS137", "Two exports of one C name",
        "{0}: {1}; give one a Name, its C functions are not generated",
        Category, DiagnosticSeverity.Error, true,
        "Every export's C functions start with its name (easyecs_position_get), so two components or singletons of one " +
        "name would export each symbol twice, and easyecs_size_of could not tell them apart; a query's run is the C type " +
        "{name}_run, so a component of that name clashes with it (a query may share its name with a component: their " +
        "functions differ). A component a query names is exported under its own ExportComponent's name, else its type's; " +
        "one type exported under two names is the same clash. Set Name on one.",
        helpLinkUri: Help("EECS137"), customTags: WellKnownDiagnosticTags.CompilationEnd);

    public static readonly DiagnosticDescriptor ExportsWithoutWorld = new("EECS138", "Exports without an [ExportWorld] method",
        "{0} exports nothing: this assembly has no [ExportWorld] method, so the generator writes no C function",
        Category, DiagnosticSeverity.Warning, true,
        "The exported components', singletons' and queries' functions take a world handle that easyecs_world_create makes " +
        "from the assembly's [ExportWorld] method; without one (or with two, EECS135) the generator writes none of them. " +
        "Put the attributes in the project published as the shared library, beside its [ExportWorld] method.",
        helpLinkUri: Help("EECS138"), customTags: WellKnownDiagnosticTags.CompilationEnd);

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
            if (all.Length >= 2)
                foreach (var method in all)
                    context.ReportDiagnostic(Diagnostic.Create(TwoExportWorlds, method.Locations.FirstOrDefault(),
                        method.ContainingType.Name + "." + method.Name, all.Length));
            AnalyzeExports(context, all.Length);
        });
    }

    /// <summary>EECS136-138 over the assembly's export attributes, read and planned as NativeGenerator does.</summary>
    private static void AnalyzeExports(CompilationAnalysisContext context, int worlds)
    {
        var attributes = new System.Collections.Generic.List<AttributeData>();
        var exports = new System.Collections.Generic.List<Exports.Export>();
        foreach (var attribute in context.Compilation.Assembly.GetAttributes())
            if (Exports.Read(attribute, context.Compilation) is { } export)
            {
                attributes.Add(attribute);
                exports.Add(export);
            }

        if (exports.Count == 0) return;
        for (int i = 0; i < exports.Count; i++)
            if (exports[i].Problem is { Length: > 0 } problem)
                context.ReportDiagnostic(Diagnostic.Create(BadExport, Where(attributes[i]), Display(attributes[i]), problem));
        var clashes = new System.Collections.Generic.List<(int Export, string Name)>();
        Exports.Plan(exports, clashes);
        foreach (var (export, text) in clashes)
            context.ReportDiagnostic(Diagnostic.Create(ExportNameClash, Where(attributes[export]), Display(attributes[export]), text));
        if (worlds == 0)
            context.ReportDiagnostic(Diagnostic.Create(ExportsWithoutWorld, Where(attributes[0]), Display(attributes[0])));
    }

    private static Location? Where(AttributeData attribute) => attribute.ApplicationSyntaxReference?.GetSyntax().GetLocation();

    /// <summary>The attribute as the message names it: <c>ExportQuery&lt;Position, Velocity&gt;</c>.</summary>
    private static string Display(AttributeData attribute) =>
        attribute.AttributeClass!.Name.Replace("Attribute", "") + "<" + string.Join(", ", attribute.AttributeClass.TypeArguments.Select(t => t.Name)) + ">";
}

/// <summary>The rules of [ExportWorld] methods (EasyEcsAnalyzer.Native.cs), as one analyzer: Roslyn skips an analyzer only when every rule it reports is suppressed, so a
/// NoWarn of these rules saves their cost.</summary>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class NativeAnalyzer : EasyEcsAnalyzer.Area
{
    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics { get; } = ImmutableArray.Create(
        EasyEcsAnalyzer.BadExportWorld, EasyEcsAnalyzer.TwoExportWorlds, EasyEcsAnalyzer.BadExport, EasyEcsAnalyzer.ExportNameClash,
        EasyEcsAnalyzer.ExportsWithoutWorld);

    protected override void Register(AnalysisContext context) => EasyEcsAnalyzer.InitializeNative(context);
}
