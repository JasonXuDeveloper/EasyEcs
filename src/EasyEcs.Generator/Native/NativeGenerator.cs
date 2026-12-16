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
/// one line each too, a query's types through a private struct implementing EasyEcs.Native.INativeQuery: every function from
/// <see cref="Bindings.Functions"/>, the list the bindings' model states too. The text goes through
/// <see cref="Code.Aliased"/>: the names it repeats through one alias block. Beside it, <c>EasyEcs.Generated.WorldBindings</c>:
/// the model the bindings writer reads (<see cref="Bindings.Model"/>, the functions and each exported type's fields), in a
/// stage of its own (BindingsModel), so an edit of a field writes the model again and not the exports.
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
            .Select(static (lists, _) => new EquatableArray<Exports.Planned>(Exports.Plan(lists.SelectMany(l => l).Select(d => d.Export).ToArray()).ToArray()))
            .WithTrackingName("Exports");
        // The bindings' model (Bindings.Model): the plan again, with the layouts of the types it exports, so an edit of a
        // field writes the model again and leaves the exports as they are.
        var model = declared.Collect()
            .Select(static (lists, _) =>
            {
                var all = lists.SelectMany(l => l).ToArray();
                return Bindings.Model(Exports.Plan(all.Select(d => d.Export).ToArray()), all.SelectMany(d => d.Shapes));
            })
            .WithTrackingName("BindingsModel");
        // The names its aliases must not take (Code.Aliased: a user's type of that name would conflict with the alias).
        context.RegisterSourceOutput(exported.Combine(planned).Combine(Code.Reserved(context)), static (spc, pair) =>
        {
            if (pair.Left.Left is { } m)
                spc.AddSource("EasyEcs.WorldExports.g.cs", SourceText.From(Code.Aliased(Emit(m, pair.Left.Right), pair.Right), Encoding.UTF8));
        });
        context.RegisterSourceOutput(exported.Combine(model).Combine(Code.Reserved(context)), static (spc, pair) =>
        {
            if (pair.Left.Left is { } m)
                spc.AddSource("EasyEcs.WorldBindings.g.cs", SourceText.From(Code.Aliased(EmitModel(m, pair.Left.Right), pair.Right), Encoding.UTF8));
        });
    }

    /// <summary>An export as the generator keeps it: the attribute as the analyzer reads it, and the layouts of its valid types
    /// (Bindings.Shapes: the types themselves and the structs their fields hold).</summary>
    private sealed record Declaration(Exports.Export Export, EquatableArray<Bindings.Shape> Shapes);

    /// <summary>The exports of an <c>[assembly: ...]</c> list (none for another attribute), read as the analyzer reads them.</summary>
    private static EquatableArray<Declaration> Declared(AttributeListSyntax list, SemanticModel model, System.Threading.CancellationToken ct)
    {
        List<Declaration>? found = null;
        foreach (var attribute in list.Attributes)
        {
            if (model.GetSymbolInfo(attribute, ct).Symbol is not IMethodSymbol { ContainingType: var type }) continue;
            string? name = null;
            foreach (var argument in attribute.ArgumentList?.Arguments ?? default)
                if (argument.NameEquals?.Name.Identifier.ValueText == "Name" && model.GetConstantValue(argument.Expression, ct).Value is string given)
                    name = given;
            if (Exports.Read(type, name, model.Compilation) is not { } export) continue;
            var shapes = export.Problem == null ? type.TypeArguments.SelectMany(t => Bindings.Shapes(t)).ToArray() : [];
            (found ??= []).Add(new Declaration(export, new EquatableArray<Bindings.Shape>(shapes)));
        }

        return new EquatableArray<Declaration>(found?.ToArray());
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
        // Every C function (Bindings.Functions: the fixed ones, then each export's), one line calling its body; a
        // query's types first.
        foreach (var export in exports)
            if (export.Kind == Exports.Kind.Query) EmitQuery(sb, export);
        foreach (var function in Bindings.Functions(exports.ToArray()))
        {
            sb.Append($"\n    [global::System.Runtime.InteropServices.UnmanagedCallersOnly(EntryPoint = \"{function.Symbol}\")]\n");
            sb.Append($"    public static {Managed(function.Returns)} {Bindings.Pascal(function.Symbol.Substring("easyecs_".Length))}(");
            sb.Append(string.Join(", ", function.Parameters.Select(p => $"{Managed(p.Type)} {Code.Escape(p.Name)}")));
            sb.Append($") => global::EasyEcs.Native.NativeExports.{function.Call};\n");
        }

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

    /// <summary>The bindings' model as the constant <c>EasyEcs.Generated.WorldBindings.Model</c>, which the bindings writer
    /// reads from the built assembly (no code of it runs; Native AOT trims the unused class away).</summary>
    private static string EmitModel(ExportWorldModel m, string model) =>
        Code.Header + "namespace EasyEcs.Generated;\n\n"
                    + $"/// <summary>The exports of the world <c>{m.Display}</c> makes, as EasyEcs.Native's bindings writer reads them (easyecs.g.h, the Rust, Node and Go bindings).</summary>\n"
                    + "internal static class WorldBindings\n{\n"
                    + $"    internal const string Model = {Code.Literal(model)};\n}}\n";

    /// <summary>A query's types: its columns in order, and the creation of one entity from row <c>row</c> of each array.</summary>
    private static void EmitQuery(StringBuilder sb, Exports.Planned export)
    {
        sb.Append($"\n    private struct {Bindings.Pascal(export.Name)}Query : global::EasyEcs.Native.INativeQuery\n    {{\n");
        sb.Append("        public static void Columns(ref global::EasyEcs.Native.NativeQueryColumns columns)\n        {\n");
        foreach (var type in export.Types) sb.Append($"            columns.Add<{type}>();\n");
        sb.Append("        }\n\n");
        sb.Append("        public static global::EasyEcs.EntityId Create(global::EasyEcs.World world, global::System.ReadOnlySpan<nint> values, int row) =>\n");
        sb.Append($"            world.CreateEntity({string.Join(", ", export.Types.Select((t, i) => $"global::EasyEcs.Native.NativeExports.Row<{t}>(values[{i}], row)"))}).Id;\n");
        sb.Append($"\n        public static void Reserve(global::EasyEcs.World world, int count) => world.Reserve<{string.Join(", ", export.Types)}>(count);\n");
        sb.Append("    }\n");
    }

    /// <summary>A C type of the ABI as the generated method's: a pointer is an <c>nint</c>, so the file needs no
    /// <c>unsafe</c>.</summary>
    private static string Managed(string c) => c switch
    {
        "uint64_t" => "ulong",
        "int32_t" => "int",
        "uint32_t" => "uint",
        _ when c.EndsWith("*") || c.EndsWith("_fn") => "nint", // a pointer, or a callback's function pointer
        _ => throw new System.ArgumentException(c),
    };
}
