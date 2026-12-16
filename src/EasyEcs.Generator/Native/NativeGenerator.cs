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
/// (EECS134, EECS135). The text goes through <see cref="Code.Aliased"/>: the names it repeats through one alias block.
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
        // The names its aliases must not take (Code.Aliased: a user's type of that name would conflict with the alias).
        context.RegisterSourceOutput(exported.Combine(Code.Reserved(context)), static (spc, pair) =>
        {
            if (pair.Left is { } m) spc.AddSource("EasyEcs.WorldExports.g.cs", SourceText.From(Code.Aliased(Emit(m), pair.Right), Encoding.UTF8));
        });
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
    ];

    private static string Emit(ExportWorldModel m)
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

        return sb.Append("}\n").ToString();
    }
}
