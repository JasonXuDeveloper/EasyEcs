using System.Collections.Generic;
using System.Linq;
using System.Text;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Text;

namespace EasyEcs.Generator;

/// <summary>
/// The C exports of an <c>[ExportWorld]</c> method (EasyEcs.Native, docs/plans/designs/interop.md): one
/// <c>[UnmanagedCallersOnly(EntryPoint = "easyecs_...")]</c> method per function of the ABI (EasyEcs.Native.NativeAbi),
/// each one line calling its body in EasyEcs.Native.NativeExports, which catches every exception. Written into the
/// method's own assembly, since Native AOT exports only the root assembly's entry points. One method per compilation
/// (two would export each symbol twice): with two, or an invalid one, nothing is written and the analyzer reports it
/// (EECS134, EECS135). Beside them, the functions of the components, singletons and queries the assembly exports
/// (<c>[assembly: ExportComponent&lt;T&gt;]</c>, <c>[assembly: ExportQuery&lt;T1, ...&gt;]</c>; Native/Exports.cs, EECS136-137):
/// one line each too, a query's types through a private struct implementing EasyEcs.Native.INativeQuery. The text goes
/// through <see cref="Code.Aliased"/>: the names it repeats through one alias block.
/// </summary>
[Generator(LanguageNames.CSharp)]
public sealed class NativeGenerator : IIncrementalGenerator
{
    public void Initialize(IncrementalGeneratorInitializationContext context)
    {
        var methods = context.SyntaxProvider
            .ForAttributeWithMetadataName(ExportWorlds.Attribute,
                static (node, _) => node is MethodDeclarationSyntax,
                static (ctx, _) => ExportWorldModel.Create((IMethodSymbol)ctx.TargetSymbol, ctx.SemanticModel.Compilation))
            .WithTrackingName("ExportWorlds");
        // The one valid method of the compilation, or null (none, two or more, or an invalid one).
        var exported = methods.Collect()
            .Select(static (all, _) => all.Length == 1 && all[0].Valid ? all[0] : null)
            .WithTrackingName("ExportWorld");
        // The exports the assembly's attribute lists declare (each list read alone: an edit elsewhere binds none), then the
        // functions they make (Exports.Plan: each component once, clashing names left out).
        var declared = context.SyntaxProvider
            .CreateSyntaxProvider(static (node, _) => node is AttributeListSyntax { Target.Identifier.ValueText: "assembly" },
                static (ctx, ct) => Declared((AttributeListSyntax)ctx.Node, ctx.SemanticModel, ct))
            .WithTrackingName("ExportDeclarations");
        var planned = declared.Collect()
            .Select(static (lists, _) => new EquatableArray<Exports.Planned>(Exports.Plan(lists.SelectMany(l => l).ToArray()).ToArray()))
            .WithTrackingName("Exports");
        // The names its aliases must not take (Code.Aliased: a user's type of that name would conflict with the alias).
        context.RegisterSourceOutput(exported.Combine(planned).Combine(Code.Reserved(context)), static (spc, pair) =>
        {
            if (pair.Left.Left is { } m)
                spc.AddSource("EasyEcs.WorldExports.g.cs", SourceText.From(Code.Aliased(Emit(m, pair.Left.Right), pair.Right), Encoding.UTF8));
        });
    }

    /// <summary>The exports of an <c>[assembly: ...]</c> list (none for another attribute), read as the analyzer reads them.</summary>
    private static EquatableArray<Exports.Export> Declared(AttributeListSyntax list, SemanticModel model, System.Threading.CancellationToken ct)
    {
        List<Exports.Export>? found = null;
        foreach (var attribute in list.Attributes)
        {
            if (model.GetSymbolInfo(attribute, ct).Symbol is not IMethodSymbol { ContainingType: var type }) continue;
            string? name = null;
            foreach (var argument in attribute.ArgumentList?.Arguments ?? default)
                if (argument.NameEquals?.Name.Identifier.ValueText == "Name" && model.GetConstantValue(argument.Expression, ct).Value is string given)
                    name = given;
            if (Exports.Read(type, name, model.Compilation) is { } export) (found ??= []).Add(export);
        }

        return new EquatableArray<Exports.Export>(found?.ToArray());
    }

    /// <param name="Display">The method as the docs name it (<c>Game.Create</c>).</param>
    /// <param name="Direct">The call when generated code can make it (<c>global::Game.Create()</c>), else null: an
    /// UnsafeAccessor reaches the private method through <paramref name="Owner"/>.</param>
    /// <param name="Owner">The class's metadata name (<c>Ns.Outer+Inner</c>), for UnsafeAccessorType.</param>
    private sealed record ExportWorldModel(string Name, string Display, string? Direct, string Owner, bool Valid)
    {
        public static ExportWorldModel Create(IMethodSymbol method, Compilation compilation)
        {
            var owner = method.ContainingType;
            string metadata = owner.MetadataName;
            for (var t = owner.ContainingType; t != null; t = t.ContainingType) metadata = t.MetadataName + "+" + metadata;
            if (!owner.ContainingNamespace.IsGlobalNamespace) metadata = owner.ContainingNamespace.ToDisplayString() + "." + metadata;
            return new ExportWorldModel(method.Name, owner.ToDisplayString() + "." + method.Name,
                ExportWorlds.Reachable(method, compilation) ? $"{owner.ToDisplayString(Symbols.Fqn)}.{Code.Escape(method.Name)}()" : null,
                metadata, ExportWorlds.Problem(method, compilation) == null);
        }
    }

    /// <summary>
    /// The ABI's functions: C name, the generated method's name and signature, and the body it calls. A pointer is an
    /// <c>nint</c> (the C <c>uint64_t*</c>, <c>const char*</c>, <c>int32_t*</c> of NativeAbi's list), so the file needs no
    /// <c>unsafe</c> and the user's project no <c>AllowUnsafeBlocks</c>.
    /// </summary>
    private static readonly (string Export, string Signature, string Call)[] Functions =
    [
        ("easyecs_abi_version", "uint AbiVersion()", "AbiVersion()"),
        ("easyecs_last_error", "nint LastError()", "LastErrorMessage()"),
        ("easyecs_world_create", "int WorldCreate(nint created)", "WorldCreate<Factory>(created)"),
        ("easyecs_world_destroy", "int WorldDestroy(ulong world)", "WorldDestroy(world)"),
        ("easyecs_world_update", "int WorldUpdate(ulong world)", "WorldUpdate(world)"),
        ("easyecs_world_group", "int WorldGroup(ulong world, nint name, nint group)", "WorldGroup(world, name, group)"),
        ("easyecs_world_update_group", "int WorldUpdateGroup(ulong world, int group)", "WorldUpdateGroup(world, group)"),
        ("easyecs_entity_count", "int EntityCount(ulong world)", "EntityCount(world)"),
        ("easyecs_entity_destroy", "int EntityDestroy(ulong world, ulong entity)", "EntityDestroy(world, entity)"),
        ("easyecs_entity_is_alive", "int EntityIsAlive(ulong world, ulong entity)", "EntityIsAlive(world, entity)"),
        ("easyecs_size_of", "int SizeOf(nint name)", "SizeOf<Layout>(name)"),
    ];

    private static string Emit(ExportWorldModel m, EquatableArray<Exports.Planned> exports)
    {
        var sb = new StringBuilder(Code.Header);
        sb.Append("namespace EasyEcs.Generated;\n\n");
        sb.Append($"/// <summary>The C exports of the world <c>{m.Display}</c> makes ([ExportWorld]): EasyEcs.Native.NativeAbi lists them.</summary>\n");
        sb.Append($"{Code.GeneratedCode(Symbols.GeneratorName)}\ninternal static class WorldExports\n{{\n");
        // The method as a type argument (IWorldFactory's static Create): no function pointer, so no unsafe code.
        sb.Append("    private struct Factory : global::EasyEcs.Native.IWorldFactory\n    {\n");
        if (m.Direct != null) sb.Append($"        public static global::EasyEcs.World Create() => {m.Direct};\n");
        else
        {
            // A private method of a class: reached through the class's name (UnsafeAccessorType), the value ignored.
            sb.Append("        public static global::EasyEcs.World Create() => Create(null);\n\n");
            sb.Append($"        [global::System.Runtime.CompilerServices.UnsafeAccessor(global::System.Runtime.CompilerServices.UnsafeAccessorKind.StaticMethod, Name = \"{m.Name}\")]\n");
            sb.Append($"        private static extern global::EasyEcs.World Create([global::System.Runtime.CompilerServices.UnsafeAccessorType(\"{m.Owner}\")] object owner);\n");
        }

        sb.Append("    }\n\n");
        foreach (var (export, signature, call) in Functions)
        {
            sb.Append($"    [global::System.Runtime.InteropServices.UnmanagedCallersOnly(EntryPoint = \"{export}\")]\n");
            sb.Append($"    public static {signature} => global::EasyEcs.Native.NativeExports.{call};\n");
        }

        foreach (var export in exports) EmitExport(sb, export);
        // easyecs_size_of's table: a component's or singleton's bytes, a query's run (a count and pointers).
        sb.Append("\n    private struct Layout : global::EasyEcs.Native.INativeLayout\n    {\n");
        sb.Append("        public static int SizeOf(string name) => name switch\n        {\n");
        foreach (var export in exports)
            sb.Append($"            \"{Exports.Key(export)}\" => {(export.Kind == Exports.Kind.Query
                ? $"{2 + export.Types.Length} * global::System.IntPtr.Size"
                : $"global::System.Runtime.CompilerServices.Unsafe.SizeOf<{export.Types[0]}>()")},\n");
        sb.Append("            _ => 0,\n        };\n    }\n");
        return sb.Append("}\n").ToString();
    }

    /// <summary>The functions of one export (a component's five, a singleton's two, a query's two), each a line calling its body in NativeExports with its C name.</summary>
    private static void EmitExport(StringBuilder sb, Exports.Planned export)
    {
        string method = Pascal(export.Name);
        sb.Append('\n');
        if (export.Kind == Exports.Kind.Query)
        {
            // The query's types: its columns in order, and the creation of one entity from row `row` of each array.
            string query = method + "Query";
            int n = export.Types.Length;
            sb.Append($"    private struct {query} : global::EasyEcs.Native.INativeQuery\n    {{\n");
            sb.Append("        public static void Columns(ref global::EasyEcs.Native.NativeQueryColumns columns)\n        {\n");
            foreach (var type in export.Types) sb.Append($"            columns.Add<{type}>();\n");
            sb.Append("        }\n\n");
            sb.Append("        public static global::EasyEcs.EntityId Create(global::EasyEcs.World world, global::System.ReadOnlySpan<nint> values, int row) =>\n");
            sb.Append($"            world.CreateEntity({string.Join(", ", export.Types.Select((t, i) => $"global::EasyEcs.Native.NativeExports.Row<{t}>(values[{i}], row)"))}).Id;\n");
            sb.Append($"\n        public static void Reserve(global::EasyEcs.World world, int count) => world.Reserve<{string.Join(", ", export.Types)}>(count);\n");
            sb.Append("    }\n\n");
            string values = string.Join(", ", Enumerable.Range(1, n).Select(i => $"values{i}"));
            Export(sb, export.Name, "spawn", $"int {method}Spawn(ulong world, int count, {string.Join(", ", Enumerable.Range(1, n).Select(i => $"nint values{i}"))}, nint entities)",
                $"QuerySpawn<{query}>(world, count, [{values}], entities");
            Export(sb, export.Name, "runs", $"int {method}Runs(ulong world, nint runs, int capacity)", $"QueryRuns<{query}>(world, runs, capacity");
            return;
        }

        string t0 = export.Types[0];
        if (export.Kind == Exports.Kind.Singleton)
        {
            Export(sb, export.Name, "get", $"int {method}Get(ulong world, nint value)", $"SingletonGet<{t0}>(world, value");
            Export(sb, export.Name, "set", $"int {method}Set(ulong world, nint value)", $"SingletonSet<{t0}>(world, value");
            return;
        }

        Export(sb, export.Name, "get", $"int {method}Get(ulong world, ulong entity, nint value)", $"ComponentGet<{t0}>(world, entity, value");
        Export(sb, export.Name, "set", $"int {method}Set(ulong world, ulong entity, nint value)", $"ComponentSet<{t0}>(world, entity, value");
        Export(sb, export.Name, "remove", $"int {method}Remove(ulong world, ulong entity)", $"ComponentRemove<{t0}>(world, entity");
        Export(sb, export.Name, "get_many", $"int {method}GetMany(ulong world, nint entities, int count, nint values)", $"ComponentGetMany<{t0}>(world, entities, count, values");
        Export(sb, export.Name, "set_many", $"int {method}SetMany(ulong world, nint entities, int count, nint values)", $"ComponentSetMany<{t0}>(world, entities, count, values");
    }

    /// <summary>One export: <c>easyecs_{name}_{suffix}</c> calling <paramref name="call"/> with the C name last (its failures' messages).</summary>
    private static void Export(StringBuilder sb, string name, string suffix, string signature, string call)
    {
        string symbol = $"easyecs_{name}_{suffix}";
        sb.Append($"    [global::System.Runtime.InteropServices.UnmanagedCallersOnly(EntryPoint = \"{symbol}\")]\n");
        sb.Append($"    public static {signature} => global::EasyEcs.Native.NativeExports.{call}, \"{symbol}\");\n");
    }

    /// <summary>A C name as a method's (<c>unit_stats</c> UnitStats): one to one, as each word starts with a letter (Exports' name rule).</summary>
    private static string Pascal(string name)
    {
        var text = new StringBuilder(name.Length);
        bool start = true;
        foreach (char c in name)
        {
            if (c == '_') start = true;
            else
            {
                text.Append(start ? char.ToUpperInvariant(c) : c);
                start = false;
            }
        }

        return text.ToString();
    }
}
