using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Text;
using static EasyEcs.Generator.Code;

namespace EasyEcs.Generator;

/// <summary>
/// Generates the plumbing of systems (<c>[EcsSystem]</c> ref structs, no partial needed): per system a code struct
/// (<c>ISystemCode</c>) with one struct job per <c>[ForEach]</c> method, the calls of its hooks and the data its methods
/// read and write (the parallel scheduler batches systems by it); per assembly one system set (<c>ISystemSet</c>,
/// <c>__EasyEcsSystems</c>) whose switches call every system's code directly, registered by a module initializer.
/// [ForEach] methods of other types get entry points.
/// Incremental-generator rules followed: <c>ForAttributeWithMetadataName</c> / cheap syntax predicates as entry points,
/// models are equatable records of strings (no symbols, syntax or locations survive the transform), invalid input is
/// skipped silently (EasyEcsAnalyzer reports it), and every stage has a tracking name for cache tests. The set's model
/// holds the systems' names only, so an edit inside a system's body never regenerates it.
/// </summary>
[Generator(LanguageNames.CSharp)]
public sealed partial class SystemGenerator : IIncrementalGenerator
{
    public void Initialize(IncrementalGeneratorInitializationContext context)
    {
        // Declarations only: a transform reruns on each compilation for every node it matches, so none of these binds a
        // body. One model per type, built by the transform of the node that holds the type's first attribute of its
        // kind (no Collect regrouping): an [EcsSystem] ref struct with its [ForEach] / [Drain] methods, hooks,
        // [UpdateInterval(n, Phase = p)] and where it is declared (for pairing systems); the [ForEach] / [Drain]
        // methods of another type; a type's [EntityMethod] methods.
        var systems = context.SyntaxProvider
            .ForAttributeWithMetadataName(Symbols.EcsSystemAttribute,
                static (node, _) => node is StructDeclarationSyntax,
                static (ctx, ct) => SystemDeclaration.Create(ctx, ct))
            .Where(static m => m is not null)
            .WithTrackingName("Systems");
        var updates = systems.Select(static (d, _) => d!.Update).WithTrackingName("SystemUpdates");
        var places = systems.Select(static (d, _) => d!.Place!).Where(static p => p is not null).WithTrackingName("SystemPlaces");
        var runners = context.SyntaxProvider
            .ForAttributeWithMetadataName(Symbols.ForEachAttribute,
                static (node, _) => node is MethodDeclarationSyntax,
                static (ctx, ct) => UpdateModel.Runner(ctx, ct))
            .Where(static m => m is not null)
            .Select(static (m, _) => m!)
            .WithTrackingName("ForEachMethods");
        // [Drain] methods: passes over the records of Emitted<T>, in the same models as [ForEach] methods (a type with
        // both is ForEachMethods').
        var records = context.SyntaxProvider
            .ForAttributeWithMetadataName(Symbols.DrainAttribute,
                static (node, _) => node is MethodDeclarationSyntax,
                static (ctx, ct) => UpdateModel.Records(ctx, ct))
            .Where(static m => m is not null)
            .Select(static (m, _) => m!)
            .WithTrackingName("DrainMethods");
        // [EntityMethod] methods: entry points that run the method's job on one entity (entity.Run), in a system too.
        var ones = context.SyntaxProvider
            .ForAttributeWithMetadataName(Symbols.EntityMethodAttribute,
                static (node, _) => node is MethodDeclarationSyntax,
                static (ctx, ct) => UpdateModel.EntityMethods(ctx, ct))
            .Where(static m => m is not null)
            .Select(static (m, _) => m!)
            .WithTrackingName("EntityMethods");

        // Entry points are API the user's code calls: source output, from declarations alone. Each calls a partial
        // method whose body the implementation output writes (with the jobs), so an IDE typing, which skips
        // implementation output, never reads a body, and an edit inside one changes no source output.
        context.RegisterSourceOutput(runners, static (spc, model) => AddEntryPoints(spc, model));
        context.RegisterSourceOutput(records, static (spc, model) => AddEntryPoints(spc, model));
        context.RegisterSourceOutput(ones, static (spc, model) => AddEntryPoints(spc, model));

        // What the bodies say (SystemGenerator.Kernels.cs): each method's vector loop, structural changes, chases, ...,
        // in stages only implementation output reads, put back into its type's model before the code is written.
        var bodies = BodiesOf(context);
        var reserved = Code.Reserved(context);
        var systemCode = WithBodies(updates, bodies.Systems, "SystemCode");
        context.RegisterImplementationSourceOutput(systemCode.Combine(reserved), static (spc, input) => Add(spc, input.Left, input.Right));
        context.RegisterImplementationSourceOutput(WithBodies(runners, bodies.Runners, "ForEachCode").Combine(reserved), static (spc, input) => Add(spc, input.Left, input.Right));
        context.RegisterImplementationSourceOutput(WithBodies(records, bodies.Records, "DrainCode").Combine(reserved), static (spc, input) => Add(spc, input.Left, input.Right));
        context.RegisterImplementationSourceOutput(WithBodies(ones, bodies.Ones, "EntityMethodCode").Combine(reserved), static (spc, input) => Add(spc, input.Left, input.Right));

        // The assembly's system set: its non-generic systems and the closed generic systems it names (its own generic
        // systems' and those of referenced assemblies' public ones), registered without runtime code generation.
        var closed = context.SyntaxProvider
            .CreateSyntaxProvider(static (node, _) => SetEntry.IsCandidate(node), static (ctx, _) => SetEntry.Closed(ctx))
            .Where(static e => e is not null)
            .WithTrackingName("ClosedSystems")
            .Collect();
        var set = updates.Where(static s => s.Owner.TypeParameters.Length == 0)
            .Select(static (s, _) => new SetEntry(s.Owner.FullName, CodeName(s.Owner), SetEntry.HooksOf(s.Hooks.Select(h => h.Kind))))
            .Collect().Combine(closed)
            .Select(static (pair, _) => new EquatableArray<SetEntry>(pair.Left.Concat(pair.Right!).Distinct()
                .OrderBy(e => e!.System, System.StringComparer.Ordinal).ToArray()!))
            .WithTrackingName("SystemSet");
        // Pairs of systems that may share one walk (SystemGenerator.Fusion.cs): their code, and the set's declarations.
        // The pairs are one value, not a Collect of them: a Collect over no pair runs again on every compilation.
        var fusions = FusionPairs(systemCode, places);
        context.RegisterImplementationSourceOutput(fusions.SelectMany(static (all, _) => all).Combine(reserved), static (spc, input) => AddFusion(spc, input.Left, input.Right));
        var declared = fusions.Select(static (all, _) => new EquatableArray<SetFusion>(
            all.Select(p => new SetFusion(p.First.Owner.FullName, p.Second.Owner.FullName, p.FullCodeName)).ToArray())).WithTrackingName("SetFusions");
        context.RegisterImplementationSourceOutput(set.Combine(declared), static (spc, input) =>
        {
            if (input.Left.Length > 0) spc.AddSource("__EasyEcsSystems.g.cs", SourceText.From(EmitSet(input.Left, input.Right), Encoding.UTF8));
        });

        // world.ForEach(static (ref P p) => ...): each call intercepted by the job of its lambda (SystemGenerator.Lambdas.cs).
        InitializeLambdas(context, reserved);
        // c.Load128<T>(x + k, dy, dz) in a column loop: checked once per loop (SystemGenerator.TileLoads.cs).
        InitializeTileLoads(context);

        // What the assemblies referencing this one read back (Recorder.cs): constructors' fields, helpers' bodies.
        Recorder.Initialize(context);
    }

    /// <summary>
    /// The models of the calls <paramref name="isCandidate"/> finds, for a stage only implementation output reads. The
    /// syntax provider returns the call itself and the binding (<paramref name="create"/>) runs in a later step: Roslyn
    /// runs every syntax provider's transform whenever any step asks for syntax, so a model bound in that transform
    /// would be built on every keystroke in the IDE although no output it skips reads it, while a later step is
    /// skipped with the output. In a build the step reruns per compilation, as the transform did; the calls of one
    /// file share one semantic model.
    /// </summary>
    private static IncrementalValuesProvider<T> BoundLater<T>(IncrementalGeneratorInitializationContext context,
        System.Func<SyntaxNode, System.Threading.CancellationToken, bool> isCandidate,
        System.Func<SemanticModel, InvocationExpressionSyntax, System.Threading.CancellationToken, T?> create) where T : class =>
        context.SyntaxProvider
            .CreateSyntaxProvider(isCandidate, static (ctx, _) => (InvocationExpressionSyntax)ctx.Node)
            .Collect()
            .Combine(context.CompilationProvider)
            .SelectMany((input, ct) =>
            {
                var models = new List<T>();
                SemanticModel? model = null;
                foreach (var call in input.Left) // in the order of the files: one semantic model per file
                {
                    ct.ThrowIfCancellationRequested();
                    if (model?.SyntaxTree != call.SyntaxTree) model = input.Right.GetSemanticModel(call.SyntaxTree);
                    if (create(model, call, ct) is { } found) models.Add(found);
                }

                return models;
            });

    /// <summary>The entry points of a type that is not a system, or of a type's [EntityMethod] methods: declarations only.</summary>
    private static void AddEntryPoints(SourceProductionContext context, UpdateModel model) =>
        context.AddSource($"{model.Owner.HintName}.{(model.One ? "EntityMethod" : "ForEach")}.EntryPoints.g.cs", SourceText.From(EmitEntryPoints(model), Encoding.UTF8));

    private static void Add(SourceProductionContext context, UpdateModel model, EquatableArray<string> reserved)
    {
        var owner = model.Owner;
        context.AddSource($"{owner.HintName}.{(model.One ? "EntityMethod" : owner.IsSystem ? "System" : "ForEach")}.g.cs", SourceText.From(Code.Aliased(Emit(model), reserved), Encoding.UTF8));
        if (model.One || !owner.IsSystem || !owner.IsPublic || owner.TypeParameters.Length == 0) return;
        // Assembly attributes cannot follow the namespace of the code's file.
        string ns = owner.Namespace.Length > 0 ? owner.Namespace + "." : "";
        string open = $"global::{ns}{CodeTypeName(owner)}<{new string(',', owner.Arity - 1)}>";
        context.AddSource($"{owner.HintName}.SystemCode.g.cs", SourceText.From(
            $"{Header}\n[assembly: global::EasyEcs.GenericSystemCode(typeof({owner.Definition}), typeof({open}))]\n", Encoding.UTF8));
    }

    // ---------------- emit ----------------

    /// <summary>
    /// One file per type with [ForEach] methods or [EcsSystem], outside the type (which needs no partial): a file-local
    /// class holds an UnsafeAccessor per method (private methods too), its struct job and its filter. A system gets its
    /// code struct (<see cref="EmitSystemCode"/>), which the set calls; any other type gets the passes of its entry
    /// points (<see cref="EmitPasses"/>; the entry points themselves are source output, <see cref="EmitEntryPoints"/>).
    /// </summary>
    private static string Emit(UpdateModel model)
    {
        model = WithSharedWalks(model);
        var owner = model.Owner;
        var sb = new StringBuilder(Header);
        // The using directives the copies of methods with element loops need for their extension calls.
        foreach (var u in model.Methods.Where(m => m.Elements is { Body.Length: > 0 }).SelectMany(m => m.Elements!.Usings).Distinct().OrderBy(u => u, System.StringComparer.Ordinal))
            sb.Append(u).Append('\n');
        // A non-generic system's jobs are the assembly's (a fused pair of systems runs them: AddFusion), named after it and
        // called __ForEach in this file as every other type's file-local class is.
        bool shared = SharesJobs(model);
        if (shared) sb.Append($"using __ForEach = {JobsOf(owner)};\n");
        sb.Append('\n');
        if (owner.Namespace.Length > 0) sb.Append("namespace ").Append(owner.Namespace).Append(";\n\n");
        if (model.One || !owner.IsSystem) EmitPasses(sb, model);

        // Generic over the owner's type parameters (a generic system or runner type): one instantiation per closed type.
        if (shared) sb.Append($"[global::System.ComponentModel.EditorBrowsable(global::System.ComponentModel.EditorBrowsableState.Never)]\ninternal static class {JobsName(owner)}\n{{\n");
        else sb.Append($"file static class __ForEach{owner.TypeParameters}{owner.Constraints}\n{{\n");
        for (int i = 0; i < model.Methods.Length; i++)
        {
            EmitAccessor(sb, owner, model.Methods[i], i);
            EmitJob(sb, owner, model.Methods[i], i);
        }

        bool system = owner.IsSystem && !model.One;
        if (system)
        {
            foreach (var hook in model.Hooks) EmitHookAccessor(sb, owner, hook);
            EmitFusedJobs(sb, model);
        }

        sb.Append("}\n");
        if (system) EmitSystemCode(sb, model);
        EmitTilePools(sb, model);
        return sb.ToString();
    }

    /// <summary>
    /// The pools of the tiles' cells, raised when the assembly loads (TileCells.SizePool) for each closed
    /// <c>Tile&lt;TCell, TTile&gt;</c> the type's methods take: a buffer of a tile's cells comes back to the pool, and a
    /// FillPool at startup fills it with lists of that length, with no MaxPooledLength line in user code. A tile a Jacobi
    /// step steps (by ref, no colors) takes TileCells.Steps: its second buffer is a list of the cells too, which
    /// World.ReserveBuffers then reserves.
    /// </summary>
    private static void EmitTilePools(StringBuilder sb, UpdateModel model)
    {
        var pools = model.Methods.SelectMany(m => m.Parameters)
            .Where(p => p.Kind == Symbols.ParamKind.Tile && p.Pooled)
            .Select(p => $"global::EasyEcs.TileCells.{(p is { RefKind: "ref", Colors.Length: 0 } ? "Steps" : "SizePool")}<{p.Cell}, {p.Shape}>();")
            .Distinct().OrderBy(p => p, System.StringComparer.Ordinal).ToArray();
        if (pools.Length == 0) return;
        sb.Append($"\nfile static class __TilePools\n{{\n    {Code.ModuleInitializer}\n    internal static void Pool()\n    {{\n");
        foreach (var pool in pools) sb.Append("        ").Append(pool).Append('\n');
        sb.Append("    }\n}\n");
    }

    /// <summary>The code struct of a system (<c>__Movement_SystemCode</c>), public for a public generic system, whose closed types other assemblies' sets name.</summary>
    private static string CodeTypeName(OwnerModel owner) => $"__{owner.FlatName}_SystemCode";

    /// <summary>
    /// Whether the jobs of <paramref name="model"/> are the assembly's (<see cref="JobsName"/>), not its file's: a
    /// non-generic system's, which a fused pair of systems may run (<see cref="AddFusion"/>).
    /// </summary>
    private static bool SharesJobs(UpdateModel model) => model.Owner.IsSystem && !model.One && model.Owner.TypeParameters.Length == 0;

    /// <summary>The class holding a non-generic system's jobs, accessors and filters (<see cref="SharesJobs"/>).</summary>
    private static string JobsName(OwnerModel owner) => $"__{owner.FlatName}_Jobs";

    /// <summary><see cref="JobsName"/> as another file names it.</summary>
    private static string JobsOf(OwnerModel owner) => $"global::{(owner.Namespace.Length > 0 ? owner.Namespace + "." : "")}{JobsName(owner)}";

    /// <summary>The code struct as a set names it, closed over the system's own type parameters.</summary>
    private static string CodeName(OwnerModel owner) =>
        $"global::{(owner.Namespace.Length > 0 ? owner.Namespace + "." : "")}{CodeTypeName(owner)}{owner.TypeParameters}";

    /// <summary>
    /// The assembly's system set: its systems numbered in name order, a module initializer that registers it, and one
    /// switch per hook whose cases call each system's code directly (a direct call the JIT may inline).
    /// </summary>
    private static string EmitSet(EquatableArray<SetEntry> entries, EquatableArray<SetFusion> fusions)
    {
        var sb = new StringBuilder(Header).Append('\n');
        const string world = "global::EasyEcs.World", handle = "global::EasyEcs.SystemHandle";
        sb.Append("[global::System.ComponentModel.EditorBrowsable(global::System.ComponentModel.EditorBrowsableState.Never)]\n");
        sb.Append("file readonly struct __EasyEcsSystems : global::EasyEcs.ISystemSet\n{\n");
        sb.Append($"    {Code.ModuleInitializer}\n    internal static void Register() => global::EasyEcs.SystemCode.Register<__EasyEcsSystems>();\n\n");
        sb.Append("    public static void Declare(ref global::EasyEcs.SystemDeclarations systems)\n    {\n");
        foreach (var entry in entries) sb.Append($"        systems.Add<{entry.System}, {entry.Code}>();\n");
        // Pairs of systems that run as one walk when the schedule puts them next to each other (by their numbers).
        var known = fusions.Where(f => entries.Any(e => e.System == f.First) && entries.Any(e => e.System == f.Second)).ToArray();
        int Number(string system) { for (int i = 0; ; i++) if (entries[i].System == system) return i; }
        foreach (var fusion in known) sb.Append($"        systems.Fuse({Number(fusion.First)}, {Number(fusion.Second)}); // {fusion.Code}\n");
        sb.Append("    }\n");
        if (known.Length > 0)
        {
            sb.Append($"\n    public static bool RunFused({world} world, int fusion, {handle} first, {handle} second, ulong secondTick)\n    {{\n        switch (fusion)\n        {{\n");
            for (int i = 0; i < known.Length; i++)
                sb.Append($"            case {i}: return {known[i].Code}.Update(world, first, second, secondTick);\n");
            sb.Append("        }\n\n        return false;\n    }\n");
        }
        // Update calls every system; Create and Destroy only those with the hook (the others keep ISystemCode's empty default).
        foreach (var hook in new[] { "Update", "Create", "Destroy" })
        {
            var cases = Enumerable.Range(0, entries.Length).Where(i => hook == "Update" || entries[i].Hooks.Contains(hook[0])).ToArray();
            sb.Append($"\n    public static void {hook}({world} world, int system, {handle} handle)\n    {{\n");
            if (cases.Length > 0)
            {
                sb.Append("        switch (system)\n        {\n");
                foreach (int i in cases) sb.Append($"            case {i}: {entries[i].Code}.{hook}(world, handle); return;\n");
                sb.Append("        }\n");
            }

            sb.Append("    }\n");
        }

        sb.Append("}\n");
        return sb.ToString();
    }

    /// <summary>
    /// The method itself, reached from outside its type: compiled to a direct call, inlined like one. Generated names
    /// end in the method's index (<c>Heal_0</c>, <c>HealJob0</c>, <c>HealFilter0</c>): overloads and methods named like a
    /// generated member (<c>Code</c>) cannot collide, and profilers still show the method's name.
    /// </summary>
    private static void EmitAccessor(StringBuilder sb, OwnerModel owner, ForEachModel method, int index)
    {
        string parameters = string.Concat(method.Parameters.Select(p => $", {p.Declared} {Escape(p.Name)}"));
        // The instance parameter must not take the name of one of the method's own parameters (CS0100).
        string self = SelfName(method.Parameters.Select(p => p.Name));
        if (method.Elements is { Cells: true } cells)
        {
            // A cell method: the pass over its tile's rows under the accessor's name (SystemGenerator.Cells.cs), and the
            // method itself under its own, which runs the cells the vector form leaves.
            string name = $"{method.Name}_{index}";
            sb.Append(cells.Body.Replace(AccessorPrefix, name));
            sb.Append($"    [global::System.Runtime.CompilerServices.UnsafeAccessor(global::System.Runtime.CompilerServices.UnsafeAccessorKind.StaticMethod, Name = \"{method.Name}\")]\n");
            sb.Append($"    internal static extern {method.Returns} {name}__Cell({owner.AccessorParameter} {self}{parameters});\n\n");
            return;
        }
        if (method.Elements is { Body.Length: > 0 } elements)
        {
            // The method copied with its element loops' vector forms (Kernel.Loops.cs), under the accessor's name, so
            // the jobs call it as they call the method, inlined as the method would be (its loops' vector forms are
            // calls of their own, made only for a span of a whole vector). Warnings and nullable annotations are the
            // method's, reported there.
            string prefix = $"{method.Name}_{index}", copy = prefix;
            const string impls = "global::System.Runtime.CompilerServices.MethodImpl(global::System.Runtime.CompilerServices.MethodImplOptions.";
            if (elements.Vectors.Length > 0)
            {
                // Spans with nothing for the vector form run the method itself, the others the copy, a call of its own.
                copy = $"{prefix}__Vectors";
                string arguments = string.Concat(method.Parameters.Select(p => $", {Passed(p)}"));
                sb.Append($"    [{impls}{(method.OutOfLine ? "NoInlining" : "AggressiveInlining")})]\n");
                sb.Append($"    internal static {method.Returns} {prefix}({owner.AccessorParameter} {self}{parameters})\n    {{\n");
                sb.Append($"        if ({elements.Vectors.Replace(AccessorPrefix, prefix)}) {copy}({self}{arguments});\n        else {prefix}__Method({self}{arguments});\n    }}\n\n");
                sb.Append($"    [global::System.Runtime.CompilerServices.UnsafeAccessor(global::System.Runtime.CompilerServices.UnsafeAccessorKind.StaticMethod, Name = \"{method.Name}\")]\n");
                sb.Append($"    private static extern {method.Returns} {prefix}__Method({owner.AccessorParameter} {self}{parameters});\n\n");
            }
            sb.Append("#pragma warning disable\n#nullable restore\n");
            if (method.OutOfLine || copy != prefix) sb.Append($"    [{impls}NoInlining)]\n");
            sb.Append($"    internal static {method.Returns} {copy}({owner.AccessorParameter} {self}{parameters})\n");
            var (body, statics) = Named(elements.Body, prefix);
            sb.Append(body).Append("\n#nullable disable\n#pragma warning restore\n\n").Append(statics);
            sb.Append(elements.Accessors.Replace(AccessorPrefix, prefix)); // the private helpers and fields it reaches
            return;
        }
        // A stencil over a tile is compiled as a root of its own, so the JIT spends its inlining budget (a multiple of
        // the root's size) on the method's loop, its samples and the helpers they call: inlined into this small
        // accessor (or the job), a method of that size uses up the budget and calls its samples. The accessor runs
        // unoptimized (NoOptimization: no inlining in it, one call per entity), and is never inlined itself.
        // Otherwise a Scratch method that loops or calls runs in its own frame (ForEachModel.OutOfLine); the method
        // still inlines into the accessor, so the call per row is the only cost.
        string impl = method.Parameters.Any(p => p.Kind == Symbols.ParamKind.Tile)
            ? ", global::System.Runtime.CompilerServices.MethodImpl(global::System.Runtime.CompilerServices.MethodImplOptions.NoInlining | global::System.Runtime.CompilerServices.MethodImplOptions.NoOptimization)"
            : method.OutOfLine
                ? ", global::System.Runtime.CompilerServices.MethodImpl(global::System.Runtime.CompilerServices.MethodImplOptions.NoInlining)"
                : "";
        sb.Append($"    [global::System.Runtime.CompilerServices.UnsafeAccessor(global::System.Runtime.CompilerServices.UnsafeAccessorKind.StaticMethod, Name = \"{method.Name}\"){impl}]\n");
        sb.Append($"    internal static extern {method.Returns} {method.Name}_{index}{method.TypeParameters}({owner.AccessorParameter} {self}{parameters}){method.Constraints};\n\n");
    }

    /// <summary>A parameter of a method given on to the same parameter of another one.</summary>
    private static string Passed(ParamModel p) =>
        (p.Declared.StartsWith("ref readonly ") ? "in " : p.Declared.StartsWith("ref ") ? "ref " : p.Declared.StartsWith("in ") ? "in " : "") + Escape(p.Name);

    /// <summary>
    /// The names an entry point of method <paramref name="m"/> gives its parameters, free of the method's own context
    /// parameters and type parameters, its signature, and how it passes them on to its pass (<see cref="EntryPass"/>).
    /// </summary>
    private sealed class Entry
    {
        public readonly string Entity, World, Since, Slice, Local, Ran, Pass, TypeArguments;
        public readonly bool Sliced;
        public readonly List<string> Signature = [];
        public readonly List<string> Arguments = [];

        public Entry(OwnerModel owner, ForEachModel method, int m, bool perEntity)
        {
            var contexts = method.Parameters.Where(p => p.Kind == Symbols.ParamKind.Context).ToArray();
            var names = new HashSet<string>(contexts.Select(p => p.Name).Concat(method.TypeParameterNames));
            // The entity keeps the name the method gives it (Buy(Entity shop, ...) -> Buy(shop, ...)).
            Entity = perEntity ? Free(method.Parameters.FirstOrDefault(p => p.Kind == Symbols.ParamKind.Entity)?.Name ?? "entity") : "";
            if (perEntity) names.Add(Entity);
            World = Free("world");
            Since = Free("since");
            Slice = Free("slice");
            Local = Free("job");
            Ran = perEntity ? Free("ran") : "";
            Sliced = !perEntity && method.Slices > 1;
            Signature.Add(perEntity ? $"global::EasyEcs.Entity {Escape(Entity)}" : $"global::EasyEcs.World {World}");
            Arguments.Add(perEntity ? Escape(Entity) : World);
            if (method.Since)
            {
                Signature.Add($"ulong {Since}");
                Arguments.Add(Since);
            }

            if (Sliced)
            {
                Signature.Add($"int {Slice}");
                Arguments.Add(Slice);
            }

            foreach (var p in contexts)
            {
                Signature.Add($"{p.Declared} {Escape(p.Name)}");
                Arguments.Add((p.Declared.StartsWith("ref readonly ", System.StringComparison.Ordinal) ? "in " : p.RefKind == "ref" ? "ref " : "") + Escape(p.Name));
            }

            // The pass: a partial method of the entry points' class, generic over the owner's and the method's type parameters.
            Pass = $"__{method.Name}_{m}";
            TypeArguments = Joined(owner.TypeParameters, method.TypeParameters);

            string Free(string name)
            {
                while (names.Contains(name)) name = "_" + name;
                return name;
            }
        }

        /// <summary>Two type parameter lists (<c>&lt;T&gt;</c>, or "") as one.</summary>
        private static string Joined(string a, string b) =>
            a.Length == 0 ? b : b.Length == 0 ? a : a.Substring(0, a.Length - 1) + ", " + b.Substring(1);
    }

    /// <summary>The class of a type's entry points (<c>MoverForEach</c>, <c>ShopEntityMethods</c>).</summary>
    private static string EntryClass(UpdateModel model) => model.Owner.FlatName + (model.One ? "EntityMethods" : "ForEach");

    /// <summary>
    /// The entry points of a type that is not a system, static extension members of the type, written from declarations
    /// alone (source output: the user's code calls them). [ForEach] methods run the job over the world (taking the world,
    /// the change tick for [Changed&lt;T&gt;] / [Removed&lt;T&gt;], the slice of a sliced method); [EntityMethod] methods
    /// run it on the entity they take with <c>entity.Run</c> and return whether it ran. Both take the method's context
    /// parameters. Each calls its pass, a partial method whose body the implementation output writes
    /// (<see cref="EmitPasses"/>): where that output is skipped (an IDE while typing) the call compiles to nothing.
    /// </summary>
    private static string EmitEntryPoints(UpdateModel model)
    {
        var owner = model.Owner;
        bool perEntity = model.One;
        var sb = new StringBuilder(Header).Append('\n');
        if (owner.Namespace.Length > 0) sb.Append("namespace ").Append(owner.Namespace).Append(";\n\n");
        sb.Append("[global::System.ComponentModel.EditorBrowsable(global::System.ComponentModel.EditorBrowsableState.Never)]\n");
        sb.Append($"{(owner.IsPublic ? "public" : "internal")} static partial class {EntryClass(model)}\n{{\n");
        sb.Append($"    extension{owner.TypeParameters}({owner.FullName}){owner.Constraints}\n    {{\n");
        for (int m = 0; m < model.Methods.Length; m++)
        {
            var method = model.Methods[m];
            var entry = new Entry(owner, method, m, perEntity);
            if (perEntity)
            {
                string which = method.Since ? $" and its filtered components changed (or went) at or after tick <paramref name=\"{entry.Since}\"/>"
                    : method.HasFilter ? " and passes its filters" : "";
                sb.Append($"        /// <summary>Runs <c>{method.Name}</c> on <paramref name=\"{entry.Entity}\"/> when it is alive, has the method's components{which}: true when it ran. Owner thread only.</summary>\n");
            }
            else if (method.Record.Length > 0)
                sb.Append($"        /// <summary>Runs <c>{method.Name}</c> on each record of <paramref name=\"{entry.World}\"/>'s Emitted, in the order they were emitted, then clears them. Owner thread only.</summary>\n");
            else
            {
                string which = method.Since ? $" whose filtered components changed (or went) at or after tick <paramref name=\"{entry.Since}\"/>"
                    : entry.Sliced ? $" in slice <paramref name=\"{entry.Slice}\"/> (0 to {method.Slices - 1}) of each matching table's rows" : "";
                sb.Append($"        /// <summary>Runs <c>{method.Name}</c> for every matching entity of <paramref name=\"{entry.World}\"/>{which}. Owner thread only.</summary>\n");
            }

            sb.Append($"        {Code.GeneratedCode(Symbols.GeneratorName)}\n");
            sb.Append($"        {(method.PublicEntry ? "public" : "internal")} static {(perEntity ? "bool" : "void")} {Escape(method.Name)}{method.TypeParameters}({string.Join(", ", entry.Signature)}){method.Constraints}\n        {{\n");
            string call = $"{EntryClass(model)}.{entry.Pass}{entry.TypeArguments}({string.Join(", ", entry.Arguments)}{(perEntity ? $", ref {entry.Ran}" : "")});";
            if (perEntity) sb.Append($"            bool {entry.Ran} = false;\n            {call}\n            return {entry.Ran};\n");
            else sb.Append($"            {call}\n");
            sb.Append("        }\n\n");
        }

        sb.Append("    }\n");
        for (int m = 0; m < model.Methods.Length; m++)
        {
            var entry = new Entry(owner, model.Methods[m], m, perEntity);
            sb.Append($"\n    static partial void {PassSignature(model, model.Methods[m], entry)};\n");
        }

        sb.Append("}\n");
        return sb.ToString();
    }

    /// <summary>The signature of an entry point's pass (<see cref="Entry.Pass"/>), with the owner's and the method's constraints.</summary>
    private static string PassSignature(UpdateModel model, ForEachModel method, Entry entry) =>
        $"{entry.Pass}{entry.TypeArguments}({string.Join(", ", entry.Signature)}{(model.One ? $", ref bool {entry.Ran}" : "")}){model.Owner.Constraints}{method.Constraints}";

    /// <summary>
    /// The passes of the entry points (<see cref="EmitEntryPoints"/>), implementation output: the bodies of their partial
    /// methods, inlined into the entry points. A [ForEach] method's runs the job over the world; an [EntityMethod]
    /// method's runs it on the entity (<c>entity.Run</c>), setting whether it ran.
    /// </summary>
    private static void EmitPasses(StringBuilder sb, UpdateModel model)
    {
        var owner = model.Owner;
        bool perEntity = model.One;
        sb.Append($"static partial class {EntryClass(model)}\n{{\n");
        for (int m = 0; m < model.Methods.Length; m++)
        {
            var method = model.Methods[m];
            var entry = new Entry(owner, method, m, perEntity);
            string forEach = "__ForEach" + owner.TypeParameters, job = $"{forEach}.{method.Name}Job{m}{method.TypeParameters}";
            // A pass takes its filter field, even an empty one (NoFilter); entity.Run without a filter tests none.
            string filter = method.Since
                ? perEntity ? $", in {forEach}.{method.Name}Filter{m}, {entry.Since}" : $", {forEach}.{method.Name}Filter{m}.Since({entry.Since})" // the static filter and the tick: no copy per call
                : method.HasFilter || !perEntity ? $", in {forEach}.{method.Name}Filter{m}" : "";
            if (entry.Sliced) filter = method.Sliced($"{forEach}.{method.Name}Filter{m}", entry.Slice);
            if (m > 0) sb.Append('\n');
            sb.Append("    [global::System.Runtime.CompilerServices.MethodImpl(global::System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]\n");
            sb.Append($"    static partial void {PassSignature(model, method, entry)}\n    {{\n");
            if (perEntity)
            {
                // The world, for singletons, lookups and a World parameter: a default handle has none (Run returns false for it).
                if (method.NeedsWorld || method.Parameters.Any(p => p.Kind == Symbols.ParamKind.Singleton))
                    sb.Append($"        if ({Escape(entry.Entity)}.World is not {{ }} {entry.World}) return;\n");
                sb.Append($"        var {entry.Local} = new {job}{Fields(method, entry.World)};\n");
                sb.Append($"        {entry.Ran} = {Escape(entry.Entity)}.Run<{method.ComponentTypes}, {job}>(ref {entry.Local}{filter});\n");
            }
            else EmitPass(sb, method, forEach, m, entry.World, entry.Local, filter, filter, "        ");

            sb.Append("    }\n");
        }

        sb.Append("}\n\n");
    }

    /// <summary>The EntityList of a lambda pass over one (<see cref="ForEachModel.Listed"/>), in its interceptor.</summary>
    private const string ListReceiver = "__list";

    /// <summary>
    /// One pass of method <paramref name="i"/>: its job made and run over the world, its reductions and [Consume]
    /// after it. A vector loop that marks rows or emits records (<see cref="Kernel.Code.VectorTail"/>) runs only where its
    /// vectors are hardware (the job's <c>Vectorizes</c>, a JIT-time constant), its marked rows changed when the pass
    /// ends; elsewhere, where a clamp's bounds would throw or where a destroy may reach other rows of the pass, the
    /// method's own job (<c>Job{i}Rows</c>) runs it row by row.
    /// </summary>
    private static void EmitPass(StringBuilder sb, ForEachModel method, string forEach, int i, string world, string local, string filter, string whole, string indent)
    {
        if (method.Pair != null)
        {
            EmitPairPass(sb, method, forEach, i, world, local, indent); // SystemGenerator.Pairs.cs
            return;
        }

        string job = $"{forEach}.{method.Name}Job{i}{method.TypeParameters}";
        if (method.Record.Length > 0) // [Drain]: the records in order, then cleared
        {
            sb.Append($"{indent}var {local} = new {job}{Fields(method, world)};\n");
            sb.Append($"{indent}global::EasyEcs.Emitted<{method.Record}>.Drain({world}, ref {local});\n");
            return;
        }

        void Pass(ForEachModel m, string name, string at)
        {
            sb.Append($"{at}var {local} = new {name}{Fields(m, world)};\n");
            if (m.Steps is >= 0 and var s) // a stepping tile: the wakes from what else it reads, then a walk per color
            {
                foreach (var wake in m.Parameters[s].Wakes)
                    sb.Append(wake.StartsWith("cells:", System.StringComparison.Ordinal)
                        ? $"{at}{local}.p{s}.WakeOnCells<{wake.Substring(6)}>();\n"
                        : $"{at}{local}.p{s}.WakeOn<{wake.Substring(10)}>();\n");
                string walk = $"{world}.{m.ForEach}<{m.ComponentTypes}, {name}>(ref {local}{filter}{m.Chunks});";
                // A sleeping pass walks the tiles that woke, when its queues are complete; else the query (every tile).
                if (m.WalksWoken)
                    walk = $"{{ if (!{local}.p{s}.{(m.Parallel ? $"StepWokenParallel(ref {local}, {m.ChunkSize})" : $"StepWoken(ref {local})")}) {walk} }}";
                sb.Append($"{at}do {walk}\n{at}while ({local}.p{s}.Next());\n");
            }
            else if (m.MaxRows > 0) // the first rows collected, then the method on each outside the walk
                sb.Append($"{at}{world}.ForEachCollected<{m.ComponentTypes}, {name}>(ref {local}, {m.MaxRows}{filter});\n");
            else sb.Append($"{at}{(m.Listed ? ListReceiver : world)}.{m.ForEach}<{m.ComponentTypes}, {name}>(ref {local}{filter}{m.Chunks});\n");
            EmitReductions(sb, m, world, local, at);
            EmitConsume(sb, m, world, whole, at);
        }

        if (method.HasChaseTwin)
        {
            // Past the cache of its chases' forms (any of its lookups), the twin prefetching the chases; else today's job.
            sb.Append($"{indent}if ({ChaseGate([method], world)})\n{indent}{{\n");
            Pass(method with { IsChaseTwin = true }, $"{forEach}.{method.Name}Job{i}Chases{method.TypeParameters}", indent + "    ");
            sb.Append($"{indent}}}\n{indent}else\n{indent}{{\n");
            Pass(method, job, indent + "    ");
            sb.Append($"{indent}}}\n");
            return;
        }

        // A vector loop whose whole runs take Vector512 alone (Kernel.Code.Whole512): below it the method's own job, whose
        // runner walks rows with less around them than the masked runner's walk of runs (Sync at 1,000 rows 5-9 %
        // faster with AVX2 than the same method rows through the masked job; a fused group keeps the masked job).
        if (method.Simd is { Whole512: true })
        {
            sb.Append($"{indent}if ({job}.Vectorizes)\n{indent}{{\n");
            Pass(method, job, indent + "    ");
            sb.Append($"{indent}}}\n{indent}else\n{indent}{{\n");
            Pass(method with { Simd = null }, $"{forEach}.{method.Name}Job{i}Rows{method.TypeParameters}", indent + "    ");
            sb.Append($"{indent}}}\n");
            return;
        }
        if (method.Simd is not { VectorTail: true } simd)
        {
            Pass(method, job, indent);
            return;
        }

        // a Math.Clamp whose bounds are out of order throws: the method's own job runs then (Kernel.Code.InOrder)
        string inOrder = string.Concat(simd.InOrder.Select(test => " && " + ParameterValue.Replace(test, m =>
            method.Parameters[int.Parse(m.Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture)] is var p && p.Kind == Symbols.ParamKind.Singleton
                ? $"{world}.SingletonRef<{p.Type}>().Value" : Escape(p.Name))));
        // a destroy that may take another row out of the pass (a child): the method's own job, which sees it go
        string alone = simd.StructuralChanges.Contains("Destroy")
            ? $" && ({world}.DestroysAlone<{job}>({(simd.CountsRows ? "true" : "false")}) || {world}.DestroysAlone<{method.ComponentTypes}, {job}>({(simd.CountsRows ? "true" : "false")}{filter}))" : "";
        sb.Append($"{indent}if ({job}.Vectorizes{inOrder}{alone})\n{indent}{{\n");
        Pass(method, job, indent + "    ");
        if (MarksRows(simd)) sb.Append($"{indent}    {local}.d0.ForEach(ref {local}); // the rows the pass marked, each with the method's changes in order\n");
        else if (simd.StructuralChanges.Length == 1)
        {
            var (kind, type) = ChangeOf(simd.StructuralChanges[0]);
            sb.Append($"{indent}    {local}.d0.{kind switch { "Set" => $"SetAll({local}.v0)", "SetDefault" => $"SetAll(default({type}))", "Destroy" => "DestroyAll()", _ => $"{kind}All<{type}>()" }}; // the rows the pass marked\n");
        }

        sb.Append($"{indent}}}\n{indent}else\n{indent}{{\n");
        Pass(method with { Simd = null }, $"{forEach}.{method.Name}Job{i}Rows{method.TypeParameters}", indent + "    ");
        sb.Append($"{indent}}}\n");
    }

    /// <summary>Whether the job makes the changes of each marked row itself (<c>IMarkedRow</c>): several, or by running the method.</summary>
    private static bool MarksRows(Kernel.Code simd) => simd.StructuralChanges.Length > 1 || simd.StructuralChanges.Length == 1 && simd.StructuralChanges[0] == "Replay";

    /// <summary>A change of <see cref="Kernel.Code.StructuralChanges"/>: its kind and component ("" for a destroy).</summary>
    private static (string Kind, string Type) ChangeOf(string change)
    {
        int at = change.IndexOf(' ');
        return at < 0 ? (change, "") : (change.Substring(0, at), change.Substring(at + 1));
    }

    /// <summary>A parameter's value as the vector loop's setup names it (<c>__p2</c>, Kernel.cs).</summary>
    private static readonly System.Text.RegularExpressions.Regex ParameterValue = new(@"\b__p(\d+)\b");

    /// <summary>
    /// [Consume] in bulk: the pass made no structural change, so the rows that pass its filter (<paramref name="filter"/>,
    /// as the pass's call takes it) when it ends are exactly the rows it visited. One DestroyAll destroys them.
    /// </summary>
    private static void EmitConsume(StringBuilder sb, ForEachModel method, string world, string filter, string indent)
    {
        if (!method.ConsumesInBulk) return;
        sb.Append($"{indent}{world}.DestroyAll<{method.ComponentTypes}>({(filter.Length == 0 ? "" : filter.Substring(2))}); // [Consume]: the rows the pass visited\n");
    }

    /// <summary>
    /// The job's initializer: the system (instance methods), the world, singletons resolved once per pass, and the
    /// caller's values (by reference, unless a parallel job copies them for its threads).
    /// </summary>
    private static string Fields(ForEachModel method, string world)
    {
        var fields = new List<string>();
        if (method.NeedsWorld) fields.Add($"World = {world}");
        for (int i = 0; i < method.Parameters.Length; i++)
            if (JobField(method, i, world) is { Initializer: { } initializer }) fields.Add(initializer);
        foreach (var (value, of) in Searched(method))
            fields.Add($"h{of}_{value} = global::EasyEcs.Lookup<{method.Parameters[of].Type}>.MayHold({world}, in {Escape(method.Parameters[value].Name)})");
        if (method.Simd is { StructuralChanges.Length: > 0 }) fields.Add($"d0 = global::EasyEcs.MarkedRows.Rent({world})");
        return fields.Count == 0 ? "()" : $" {{ {string.Join(", ", fields)} }}";
    }

    /// <summary>Whether a run of the job tests where the caller's values by <c>ref</c> lie: in parallel each chunk has its own copies.</summary>
    private static bool TestsRuns(ForEachModel method) => method.IsBatch && !method.Parallel && !method.Direct;

    /// <summary>
    /// The caller's values by <c>ref</c> that may lie in a row read through a <c>Lookup&lt;T&gt;</c>, with its parameter: the
    /// job looks for each among the columns of <c>T</c> once per pass (<c>h2_3</c>, <c>Lookup&lt;T&gt;.MayHold</c>).
    /// </summary>
    private static IEnumerable<(int Value, int Of)> Searched(ForEachModel method) =>
        TestsRuns(method) ? method.Shared.Where(s => method.Parameters[s.Of].Kind == Symbols.ParamKind.Lookup) : [];

    /// <summary>
    /// The job's field for parameter <paramref name="i"/>, if it has one: its declaration (lines) and what the job's
    /// initializer sets it to (null when the job fills it itself). Singletons are resolved once per pass, not per
    /// entity; the caller's values are held by reference unless a parallel job copies them for its threads.
    /// </summary>
    /// <summary>
    /// The singletons a job holds by reference (<c>s1</c>, on one thread), as a lane walk's fold takes them: a running
    /// total folded into its fields (SystemGenerator.Lanes.cs).
    /// </summary>
    private static List<Scoped> Singletons(ForEachModel method)
    {
        var singletons = new List<Scoped>();
        for (int i = 0; i < method.Parameters.Length; i++)
            if (!method.Parallel && method.Parameters[i] is { Kind: Symbols.ParamKind.Singleton } p)
                singletons.Add(new($"s{i}", $"ref {p.Type} s{i}", $"ref s{i}"));
        return singletons;
    }

    /// <summary>
    /// The run that holds a caller's value taken by ref (<see cref="Symbols.MayShareMemory"/>) runs in place: the method on
    /// each row through the ref itself (<c>x2</c>, where the run's other forms use its local <c>l2</c>), so a row reads what
    /// the one before it wrote there, and the run is done. A method of the job's own (<paramref name="members"/>), out of
    /// line: what stays in Execute is one comparison per pair and run, and no value of the loops lives over the call (a
    /// column's ref that did was read back from the frame for every vector). A batch method (component spans) runs once,
    /// over the run's spans. The twin of a method that chases other entities prefetches them here too.
    /// </summary>
    private static void EmitInPlace(StringBuilder sb, StringBuilder members, ForEachModel method, string[] components, string call, bool masked, IReadOnlyList<Scoped> scope)
    {
        bool shares = TestsRuns(method) && method.Shared.Length + method.Statics.Length > 0;
        bool arrays = method.Simd is { Arrays.Length: > 0 };
        if (!shares && !arrays) return;
        const string holds = "global::EasyEcs.LaneKernel.Holds(";
        bool spans = method.Parameters.Any(p => p.Kind == Symbols.ParamKind.ComponentSpan);
        string Column(int k) => spans ? $"c{k}" : $"in r{k}, rows";
        var tests = new List<string>();
        if (arrays) tests.Add($"!{ArraysFit}");
        foreach (var (value, of) in shares ? method.Shared : new([]))
        {
            var kinds = method.Parameters;
            // the parameter's column in the query (ForEachModel.Query): the component parameters', then the views' fields
            bool Queried(ParamModel p) => p.Kind is Symbols.ParamKind.Component or Symbols.ParamKind.ComponentSpan or Symbols.ParamKind.Mutable;
            if (Queried(kinds[of])) tests.Add($"{holds}{Column(kinds.Take(of + 1).Count(Queried))}, in x{value})");
            else if (kinds[of].Kind == Symbols.ParamKind.View)
            {
                int first = kinds.Count(Queried) + kinds.Take(of).Where(p => p.Kind == Symbols.ParamKind.View).Sum(p => p.Fields.Length);
                tests.AddRange(Enumerable.Range(first + 1, kinds[of].Fields.Length).Select(k => $"{holds}{Column(k)}, in x{value})"));
            }
            else if (kinds[of].Kind == Symbols.ParamKind.Lookup)
                tests.Add($"global::EasyEcs.Lookup<{kinds[of].Type}>.Holds(World, in x{value}, {(spans ? "entities.Length" : "rows")}, ref h{of}_{value})");
            else if (kinds[of].Kind == Symbols.ParamKind.Optional) tests.Add($"{holds}in m{of}.Lanes, rows, in x{value})");
            else if (kinds[of].Kind == Symbols.ParamKind.Context && kinds[of].RefKind.Length == 0) // a span or an array
                tests.Add($"{holds}{(kinds[of].Type.EndsWith("[]", System.StringComparison.Ordinal) ? $"global::System.MemoryExtensions.AsSpan(x{of})" : $"x{of}")}, in x{value})");
            else tests.Add($"{holds}in {(kinds[of].Kind == Symbols.ParamKind.Singleton ? "s" : "x")}{of}, 1, in x{value})");
        }
        if (shares) tests.AddRange(method.Statics.Select(s => $"{holds}{s.Memory}, in x{s.Value})"));
        // the fields themselves, not the run's locals of them: nothing to write back, and no local's address taken
        string row = Regex.Replace(call, @"\bref l(\d+)\b", m => $"ref {(method.Parameters[int.Parse(m.Groups[1].Value)].Kind == Symbols.ParamKind.Reduction ? "a" : "x")}{m.Groups[1].Value}");
        var passed = new List<Scoped>();
        if (Names(row, "entities")) passed.Add(new("entities", "in global::EasyEcs.EntitySpan entities", "in entities"));
        if (masked) passed.Add(new("pass", "ulong pass", "pass"));
        for (int k = 1; k <= components.Length; k++)
            passed.Add(spans ? new($"c{k}", $"global::System.Span<{components[k - 1]}> c{k}", $"c{k}") : new($"r{k}", $"ref {components[k - 1]} r{k}", $"ref r{k}"));
        passed.AddRange(scope.Where(s => Names(row, s.Name)));
        const string indent = "            ";
        string why = arrays && !shares ? "an array the loop reads is too short: row by row, the method throws where it reads past it"
            : (arrays ? "an array the loop reads is too short, or " : "") + "the caller's value lies in what the run reads: row by row through it";
        sb.Append($"{indent}if ({string.Join(" || ", tests)}) // {why}\n{indent}{{\n");
        if (FoldsWords(method.Simd)) sb.Append($"{indent}    __FoldWords(); // the words before this one, into it\n");
        if (!spans) passed.Add(new("rows", "nint rows", "rows"));
        sb.Append($"{indent}    __InPlace({string.Join(", ", passed.Select(s => s.Argument))});\n");
        sb.Append($"{indent}    return;\n{indent}}}\n");
        members.Append("\n        [global::System.Runtime.CompilerServices.MethodImpl(global::System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]\n");
        members.Append($"        private void __InPlace({string.Join(", ", passed.Select(s => s.Parameter))})\n        {{\n");
        if (method.IsChaseTwin)
        {
            EmitChases(members, method, indent, row);
            members.Append("        }\n");
        }
        else members.Append(spans ? $"{indent}{row}\n        }}\n"
            : $"{indent}for (nint i = 0; i < rows; i++)\n{indent}    {(masked ? "if (((pass >> (int)i) & 1) != 0) " : "")}{row}\n        }}\n");
    }

    /// <summary>The job's test that says whether every static array its loop reads without a check is long enough.</summary>
    private const string ArraysFit = "__FitArrays()";

    /// <summary>
    /// <see cref="ArraysFit"/>, tested at the start of each run: at Tier1 a constant, as the JIT knows a static readonly
    /// array. A member of its own: the patterns' temporaries would count among Execute's locals.
    /// </summary>
    private static string ArrayFitness(Kernel.Code simd, string indent) => simd.Arrays.Length == 0 ? ""
        : $"{indent}[global::System.Runtime.CompilerServices.MethodImpl(global::System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]\n"
          + $"{indent}private static bool {ArraysFit} => {string.Join($"\n{indent}    && ", simd.Arrays)};\n\n";

    private static (string Declaration, string? Initializer)? JobField(ForEachModel method, int i, string world)
    {
        var p = method.Parameters[i];
        switch (p.Kind)
        {
            case Symbols.ParamKind.Singleton:
                return method.Parallel
                    ? ($"public global::EasyEcs.SingletonRef<{p.Type}> s{i};", $"s{i} = {world}.SingletonRef<{p.Type}>()")
                    : ($"public ref {p.Type} s{i};", $"s{i} = ref {world}.SingletonRef<{p.Type}>().Value");
            case Symbols.ParamKind.Context:
                return p.RefKind.Length == 0 || method.Parallel
                    ? ($"public {p.Type} x{i};", $"x{i} = {Escape(p.Name)}")
                    : ($"public ref {(p.RefKind == "in" ? "readonly " : "")}{p.Type} x{i};", $"x{i} = ref {Escape(p.Name)}");
            case Symbols.ParamKind.Reduction: // the partial result, of the pass or of a chunk's copy; every one starts at Identity
                return ($"public global::EasyEcs.Reduce<{p.Type}> a{i};", $"a{i} = new global::EasyEcs.Reduce<{p.Type}> {{ Value = {p.Type}.Identity }}");
            case Symbols.ParamKind.Scratch: // this thread's box (null until the first row of a chunk)
                return ($"public global::System.Runtime.CompilerServices.StrongBox<{p.Type}> t{i};", null);
            case Symbols.ParamKind.Lookup when p.Key.Length > 0: // its index, built before the pass
                return ($"public object k{i};", $"k{i} = global::EasyEcs.LookupExtensions.Prepared<{p.Type}, {p.Key}>({world})");
            case Symbols.ParamKind.Lookup when method.Prefetches(i): // whether its chases are past the last-level cache, once per pass
                return ($"public bool f{i};\npublic global::EasyEcs.ChaseGate g{i};", $"f{i} = global::EasyEcs.Lookup<{p.Type}>.PrefetchesPastLastLevel({world})");
            // The grid's index, built before the pass, and the entity's neighbors: a field, not a local, which the
            // caller's zero-initialized locals would clear on every row before TileNeighbors.Of clears it again.
            case Symbols.ParamKind.Tile when method.FirstOfGrid(i) && p.RefKind == "ref":
                return ($"public object k{i};\npublic global::EasyEcs.TileNeighbors n{i};\npublic {StepsType(method, i)} p{i};",
                    $"k{i} = global::EasyEcs.LookupExtensions.Prepared<{p.Grid}, {p.Key}>({world}), p{i} = {StepsType(method, i)}.Of({world}, {(p.Sleeps ? "true" : "false")}, {p.Sweeps})");
            case Symbols.ParamKind.Tile when p.RefKind == "ref":
                return ($"public {StepsType(method, i)} p{i};", $"p{i} = {StepsType(method, i)}.Of({world}, {(p.Sleeps ? "true" : "false")}, {p.Sweeps})");
            // A tile taken by value: the neighbors its pass keeps (TileNeighborCache), begun before the pass.
            case Symbols.ParamKind.Tile when method.FirstOfGrid(i):
                return ($"public object k{i};\npublic global::EasyEcs.TileNeighbors n{i};\npublic {NeighborsType(method, i)} h{i};",
                    $"k{i} = global::EasyEcs.LookupExtensions.Prepared<{p.Grid}, {p.Key}>({world}), h{i} = {NeighborsType(method, i)}.Of({world})");
            // On one thread the singleton's list itself; in parallel the target of the chunks' lists, and the chunk's own,
            // which starts as the world's pool of them. q: which of the two, a constant (a field would grow the job).
            case Symbols.ParamKind.Emit:
                return method.Parallel
                    ? ($"public global::EasyEcs.SingletonRef<global::EasyEcs.Emitted<{p.Type}>> o{i};\npublic global::EasyEcs.DynamicBuffer<{p.Type}> e{i};\npublic const bool q{i} = true;",
                        $"o{i} = global::EasyEcs.Emitted<{p.Type}>.Joined({world}), e{i} = global::EasyEcs.Emitted<{p.Type}>.Chunks({world})")
                    : ($"public ref global::EasyEcs.DynamicBuffer<{p.Type}> e{i};\npublic const bool q{i} = false;", $"e{i} = ref global::EasyEcs.Emitted<{p.Type}>.List({world})");
            default:
                return null;
        }
    }

    /// <summary>The colors of the stepping tile of <paramref name="method"/>, declared beside its jobs (<see cref="EmitColors"/>).</summary>
    private static string ColorsType(ForEachModel method) => $"__ForEach{method.Owner.TypeParameters}.{method.Name}Colors{method.Order}";

    /// <summary>The per-world state of the pass of the stepping tile parameter <paramref name="i"/>.</summary>
    private static string StepsType(ForEachModel method, int i)
    {
        var p = method.Parameters[i];
        return $"global::EasyEcs.TileSteps<{p.Cell}, {p.Shape}, {p.Grid}, {p.Key}, {ColorsType(method)}>";
    }

    /// <summary>The kept neighbors of tile parameter <paramref name="i"/> (by value), keyed by the method's <see cref="EmitNeighbors"/> type.</summary>
    private static string NeighborsType(ForEachModel method, int i)
    {
        var p = method.Parameters[i];
        return $"global::EasyEcs.TileNeighborCache<{p.Shape}, {p.Grid}, {p.Key}, __ForEach{method.Owner.TypeParameters}.{method.Name}Neighbors{method.Order}>";
    }

    /// <summary>The type that keys the neighbors the passes of a method taking a tile by value keep in each world.</summary>
    private static void EmitNeighbors(StringBuilder sb, ForEachModel method)
    {
        if (!Enumerable.Range(0, method.Parameters.Length).Any(i => method.Parameters[i] is { Kind: Symbols.ParamKind.Tile, RefKind: not "ref" } && method.FirstOfGrid(i))) return;
        sb.Append($"    /// <summary>Keys the neighbors <c>{method.Name}</c>'s passes keep.</summary>\n");
        sb.Append($"    internal readonly struct {method.Name}Neighbors{method.Order};\n\n");
    }

    /// <summary>
    /// The colors of a stepping tile's method: one for Jacobi; for [GaussSeidel], by the parities of the key's integer
    /// fields (TileColoring: two for a shape that reads its faces, a bit per field otherwise). Its type also keys the
    /// pass's state in each world.
    /// </summary>
    private static void EmitColors(StringBuilder sb, ForEachModel method)
    {
        if (method.Steps is not (>= 0 and var s)) return;
        var p = method.Parameters[s];
        string count = "1", of = "0";
        if (p.Colors.Length > 0)
        {
            var parts = p.Colors.Split(';');
            count = $"global::EasyEcs.TileColoring.Count<{p.Shape}>({parts[2]})";
            of = $"global::EasyEcs.TileColoring.Of<{p.Shape}>({parts[0]}, {parts[1]})";
        }
        sb.Append($"    /// <summary>The colors of <c>{method.Name}</c>'s tiles{(p.Colors.Length > 0 ? ", by the parities of their keys" : ": one, a Jacobi step")}.</summary>\n");
        sb.Append($"    internal readonly struct {method.Name}Colors{method.Order} : global::EasyEcs.ITileColors<{p.Key}>\n    {{\n");
        sb.Append($"        public static int Count => {count};\n\n");
        sb.Append($"        public static int Of({p.Key} key) => {of};\n    }}\n\n");
    }

    /// <summary>
    /// A pass's reductions (<c>Reduce&lt;T&gt;</c>), combined into the job by the pass: each replaces its singleton
    /// (added when missing), once per pass, or for an [Accumulate] singleton is combined into it, the world's value
    /// first (added at Identity when missing).
    /// </summary>
    private static void EmitReductions(StringBuilder sb, ForEachModel method, string world, string job, string indent)
    {
        for (int i = 0; i < method.Parameters.Length; i++)
            if (method.Parameters[i] is { Kind: Symbols.ParamKind.Reduction } p)
            {
                if (!p.Accumulates)
                {
                    sb.Append($"{indent}{world}.GetOrAddSingleton<{p.Type}>() = {job}.a{i}.Value;\n");
                    continue;
                }

                string total = job.Replace(".", "_") + "_total" + i;
                sb.Append($"{indent}ref var {total} = ref {world}.GetOrAddSingleton({p.Type}.Identity); // [Accumulate]: the total, then this pass\n");
                sb.Append($"{indent}{total} = {p.Type}.Combine({total}, {job}.a{i}.Value);\n");
            }
    }

    /// <summary>
    /// A hook method of the system, reached from outside its type (an UnsafeAccessor by the system's type: a private
    /// method of a ref struct has no other way in).
    /// </summary>
    private static void EmitHookAccessor(StringBuilder sb, OwnerModel owner, HookModel hook)
    {
        string parameters = string.Concat(hook.Arguments.Select((a, i) => a == 'W' ? $", global::EasyEcs.World world{i}" : $", global::EasyEcs.SystemHandle system{i}"));
        sb.Append($"    [global::System.Runtime.CompilerServices.UnsafeAccessor(global::System.Runtime.CompilerServices.UnsafeAccessorKind.StaticMethod, Name = \"{hook.Name}\")]\n");
        sb.Append($"    internal static extern void {hook.Name}_{hook.Kind}({owner.AccessorParameter} owner{parameters});\n\n");
    }

    /// <summary>
    /// The system's code struct (<c>ISystemCode</c>), static members only, called directly by the assembly's set:
    /// Update runs the OnUpdate method, then the [ForEach] methods in declaration order; Create and Destroy run the
    /// other hooks; Access declares what the methods read and write; Interval and Phase are its [UpdateInterval].
    /// </summary>
    private static void EmitSystemCode(StringBuilder sb, UpdateModel model)
    {
        var owner = model.Owner;
        const string world = "global::EasyEcs.World", handle = "global::EasyEcs.SystemHandle";
        string forEach = "__ForEach" + owner.TypeParameters;
        sb.Append("\n[global::System.ComponentModel.EditorBrowsable(global::System.ComponentModel.EditorBrowsableState.Never)]\n");
        sb.Append($"{(owner.IsPublic && owner.TypeParameters.Length > 0 ? "public" : "internal")} readonly struct {CodeTypeName(owner)}{owner.TypeParameters} : global::EasyEcs.ISystemCode{owner.Constraints}\n{{\n");
        if (model.Interval > 0)
            sb.Append($"    public static int Interval => {model.Interval};\n\n    public static int Phase => {model.Phase};\n\n");
        sb.Append($"    public static void Update({world} world, {handle} system)\n    {{\n");
        EmitHookCall(sb, model, "Update");
        var groups = FusionGroups(model);
        for (int i = 0; i < model.Methods.Length; i++)
        {
            if (groups[i] > 1) // methods that share one walk (SystemGenerator.Fusion.cs)
            {
                EmitFusedCall(sb, model, i, groups[i]);
                i += groups[i] - 1;
                continue;
            }

            EmitMethodPass(sb, model, i);
        }

        sb.Append("    }\n\n");
        foreach (var hook in new[] { "Create", "Destroy" })
        {
            if (!model.Hooks.Any(h => h.Kind == hook)) continue; // ISystemCode's default does nothing
            sb.Append($"    public static void {hook}({world} world, {handle} system)\n    {{\n");
            EmitHookCall(sb, model, hook);
            sb.Append("    }\n\n");
        }

        // How each method runs (SystemInfo.Loops): one array for the type, made once. A vector loop the hardware lacks
        // (AVX-512's permutes, ARM64's table lookups, AVX2's gathers) says so on the machine that runs it.
        static string Line(ForEachModel m, string note) => RunsVector(m.Simd) is { } runs
            ? $"{Code.Literal(m.Describe())} + ({runs} ? \"\" : \"; rows on this hardware\"){(note.Length > 0 ? " + " + Code.Literal(note) : "")}"
            : Code.Literal(m.Describe() + note);
        sb.Append($"    private static readonly string[] __loops = [{string.Join(", ", model.Methods.Select((m, i) => Line(m, FusionNote(model, groups, i))))}];\n\n");
        sb.Append("    public static string[] Loops => __loops;\n\n");
        EmitAccess(sb, model);
        sb.Append("}\n");
    }

    /// <summary>The pass of method <paramref name="i"/> of the system's Update, on its own (no other method in its walk).</summary>
    private static void EmitMethodPass(StringBuilder sb, UpdateModel model, int i)
    {
        string forEach = "__ForEach" + model.Owner.TypeParameters;
        {
            var method = model.Methods[i];
            string job = $"{forEach}.{method.Name}Job{i}", filterName = $"{forEach}.{method.Name}Filter{i}";
            // [Changed<T>] / [Removed<T>]: rows written (or that lost T) since this system last ran.
            string filter = method.Since ? $", {filterName}.Since(system.LastRunTick + 1)" : $", in {filterName}";
            string whole = filter;
            if (method.Slices > 1) filter = method.Sliced(filterName, $"(int)(system.RunCount % {method.Slices})"); // this run's slice
            // WorldOptions.MeasureSystems: the entities the pass matches as it starts (SystemStats.LastEntities); one
            // field test per pass otherwise, nothing in the row loop. Count takes no slice: a sliced pass reports its share.
            string count = $"world.Count<{method.ComponentTypes}>({(whole.Length == 0 ? "" : whole.Substring(2))})";
            if (method.Slices > 1) count = $"{count} / {method.Slices}";
            if (method.MaxRows > 0) count = $"global::System.Math.Min({count}, {method.MaxRows})";
            if (method.Record.Length > 0) // the records it handles
                count = $"(world.HasSingleton<global::EasyEcs.Emitted<{method.Record}>>() ? world.GetSingleton<global::EasyEcs.Emitted<{method.Record}>>().Items.Count : 0)";
            sb.Append($"        if (global::EasyEcs.SystemCode.Measuring(world)) global::EasyEcs.SystemCode.Visit(system, {count});\n");
            EmitPass(sb, method, forEach, i, "world", $"job{i}", filter, whole, "        ");
        }
    }

    /// <summary>The call of the system's <paramref name="kind"/> hook, if it has one: its parameters in its order.</summary>
    private static void EmitHookCall(StringBuilder sb, UpdateModel model, string kind)
    {
        foreach (var hook in model.Hooks)
            if (hook.Kind == kind)
                sb.Append($"        __ForEach{model.Owner.TypeParameters}.{hook.Name}_{kind}(default{string.Concat(hook.Arguments.Select(a => a == 'W' ? ", world" : ", system"))});\n");
    }

    /// <summary>
    /// <c>ref</c> parameters are writes, <c>in</c> parameters reads. Anything that can reach the world beyond its
    /// parameters (EntitySpan / World parameters, an Entity parameter used for more than its identity, [Consume], a pair
    /// method, an OnUpdate method) runs alone.
    /// </summary>
    private static void EmitAccess(StringBuilder sb, UpdateModel model)
    {
        sb.Append("    public static void Access(ref global::EasyEcs.SystemAccess access)\n    {\n");
        bool alone = model.Hooks.Any(h => h.Kind == "Update") || model.Methods.Any(m => m.Consume // [Consume] destroys
            || m.Parameters.Any(p => p.Kind is Symbols.ParamKind.Entities or Symbols.ParamKind.World
                || p.Kind == Symbols.ParamKind.Entity && !m.Identifies
                || p.Kind == Symbols.ParamKind.Neighbor)); // a pair pass sorts its tables on its first run and keeps per-world pair state
        if (alone)
        {
            sb.Append("        access.RunAlone();\n    }\n");
            return;
        }

        // One line per declaration: a type taken twice (a parameter and a [Changed<T>] filter, a lookup and a tile of one
        // grid) is declared once.
        var lines = new List<string>();
        void Declare(string line) { if (!lines.Contains(line)) lines.Add(line); }

        // A view's fields: writes and reads of its components.
        foreach (var field in model.Methods.SelectMany(m => m.Parameters).Where(p => p.Kind == Symbols.ParamKind.View).SelectMany(p => p.Fields))
            Declare($"{(field.Access == "in" ? "Read" : "Write")}<{field.Type}>()");

        // A cell step's out declares nothing: the driving cell's tile, taken by ref, writes those cells.
        foreach (var p in model.Methods.SelectMany(m => m.Parameters).Where(p => p.Kind is not (Symbols.ParamKind.Entity or Symbols.ParamKind.Scratch or Symbols.ParamKind.View or Symbols.ParamKind.CellStep))
                     .Select(p => (p.Kind, p.Type, p.RefKind, p.Key, p.Grid)).Distinct())
        {
            if (p is { Kind: Symbols.ParamKind.Lookup, Key.Length: > 0 }) // a read, and its index built before a parallel stage
            {
                Declare($"Index<{p.Type}, {p.Key}>()");
                continue;
            }
            if (p.Kind == Symbols.ParamKind.Tile) // reads of the cells and the grid component, the grid's index built before
            {
                Declare($"Index<{p.Grid}, {p.Key}>()");
                Declare($"{(p.RefKind == "ref" ? "Write" : "Read")}<{p.Type}>()"); // a stepping tile (ref) writes its cells
                continue;
            }

            if (p.Kind == Symbols.ParamKind.Record) // reads and clears Emitted<T>
            {
                Declare($"WriteSingleton<global::EasyEcs.Emitted<{p.Type}>>()");
                continue;
            }

            if (p.Kind == Symbols.ParamKind.Emit) // appends to Emitted<T>, once per pass
            {
                Declare($"WriteSingleton<global::EasyEcs.Emitted<{p.Type}>>()");
                continue;
            }

            string kind = p.Kind is Symbols.ParamKind.Singleton or Symbols.ParamKind.Reduction ? "Singleton" : "";
            Declare($"{(p.RefKind == "ref" ? "Write" : "Read")}{kind}<{p.Type}>()");
        }

        // [Changed<T>], [Removed<T>] and the ChangedAny / RemovedAny sets read T's change ticks, which writers and
        // removers of T stamp.
        foreach (var type in model.Methods.SelectMany(m => m.Changed.Concat(m.Removed).Concat(m.ChangedAny).Concat(m.RemovedAny)).Distinct())
            Declare($"Read<{type}>()");

        foreach (var line in lines) sb.Append("        access.").Append(line).Append(";\n");
        sb.Append("    }\n");
    }

    /// <summary>
    /// The row loop of the twin job of a method that chases other entities (<see cref="ForEachModel.Chases"/>), run only
    /// past the cache of its form (its pass's call site decides: ChaseGate), group prefetching (AMAC): each chase's dependent loads
    /// one stage per k rows (k = <see cref="ForEachModel.ChaseDistance"/>), the first stage furthest ahead, since each
    /// address is known only once the stage before brought its line in: an entity's record 2k rows ahead, then its row k
    /// ahead (for each element of a buffer of links too); an index probe's slot or bucket, then its entry. First the
    /// first stage of the first rows; the last rows, and every row of a
    /// run too short to prefetch, run as before. A prefetch never faults and changes nothing: a dead or recycled target, or
    /// a key no entity has, only wastes it.
    /// </summary>
    private static void EmitChases(StringBuilder sb, ForEachModel method, string indent, string call)
    {
        const int k = ForEachModel.ChaseDistance;
        const int span = 2 * k;
        string At(Chase c, string row) => ChasedRow(method, c, row);
        string Lookup(Chase c) => $"new global::EasyEcs.Lookup<{method.Parameters[c.Lookup].Type}>(World, null)";
        // Stage s (1-based) of chase c at row `row`, or null when the chase has no such stage.
        string? Stage(Chase c, int s, string row) => c.Kind switch
        {
            ChaseKind.Probe => $"global::EasyEcs.LookupExtensions.PrefetchKey<{method.Parameters[c.Lookup].Type}, {method.Parameters[c.Lookup].Key}>(k{c.Lookup}, {At(c, row)}{c.Id}, {s});",
            _ when s == 2 && !c.Row => null, // Has: the record alone
            ChaseKind.Buffer => $"foreach (ref readonly var __link in {At(c, row)}.AsReadOnlySpan()) {Lookup(c)}.{(s == 1 ? "Prefetch" : "PrefetchRow")}(__link{c.Id});",
            _ => $"{Lookup(c)}.{(s == 1 ? "Prefetch" : "PrefetchRow")}({At(c, row)}{c.Id});",
        };
        string scattered = SamplesChases(method)
            ? $" && (gate.IsStale(rows) ? gate.Keep(IsFar({string.Join(", ", ChasedColumns(method).Select(c => $"ref r{c}"))}, rows)) : gate.IsOpen)"
            : "";
        // The rows the loop prefetches for, tested at its end: with the gate's branches around a for loop, the JIT split the
        // loop's blocks and every row took two more jumps (4 % of a scattered chase). i starts after the gate's call, which would spill it.
        sb.Append($"{indent}nint last = rows > {span}{scattered} ? rows - {span} : 0; // the chases {k} and {span} rows ahead\n{indent}nint i = 0;\n{indent}if (last > 0)\n{indent}{{\n");
        sb.Append($"{indent}    for (nint j = 0; j < {span}; j++)\n{indent}    {{\n");
        foreach (var c in method.Chases) sb.Append($"{indent}        {Stage(c, 1, "j")}\n");
        sb.Append($"{indent}    }}\n");
        sb.Append($"{indent}    do\n{indent}    {{\n");
        foreach (var c in method.Chases)
            for (int s = 1; s <= 2; s++)
                if (Stage(c, s, $"i + {(3 - s) * k}") is { } line)
                    sb.Append($"{indent}        {line}\n");
        sb.Append($"{indent}        {call}\n{indent}    }} while (++i < last);\n{indent}}}\n");
        sb.Append($"{indent}if (i < rows)\n{indent}    do\n{indent}        {call}\n{indent}    while (++i < rows);\n");
    }

    /// <summary>The column (1-based) of the component whose rows hold the ids or keys of chase <paramref name="c"/>.</summary>
    private static int ChasedColumn(ForEachModel method, Chase c) =>
        1 + method.Parameters.Take(c.Component).Count(p => p.Kind is Symbols.ParamKind.Component or Symbols.ParamKind.Mutable);

    private static string ChasedRow(ForEachModel method, Chase c, string row) =>
        $"global::System.Runtime.CompilerServices.Unsafe.Add(ref r{ChasedColumn(method, c)}, {row})";

    private static IEnumerable<int> ChasedColumns(ForEachModel method) => method.Chases.Select(c => ChasedColumn(method, c)).Distinct();

    /// <summary>
    /// A twin samples the ids its rows chase (ChaseSpread) when each chase reads another entity at an id in the
    /// row. A key says nothing about where its entry lies, and a buffer's elements are a read away.
    /// </summary>
    private static bool SamplesChases(ForEachModel method) => method.Chases.All(c => c.Kind == ChaseKind.Entity);

    /// <summary>
    /// <c>IsFar</c>: whether the entities some chase of a run lands on lie further apart than the L2 holds, kept in the job's
    /// gate (ChaseGate) for the runs after it. Out of line, so the row loop's locals stay what they were (the JIT inlines
    /// no job past 32), and static, so the job's address is not taken (its fields would be read from memory at every row).
    /// </summary>
    private static void EmitIsFar(StringBuilder sb, ForEachModel method)
    {
        string columns = string.Join(", ", ChasedColumns(method).Select(c => $"ref {method.Query[c - 1]} r{c}"));
        sb.Append("\n        private global::EasyEcs.ChaseGate gate;\n");
        sb.Append("\n        [global::System.Runtime.CompilerServices.MethodImpl(global::System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]\n");
        sb.Append($"        private static bool IsFar({columns}, nint rows)\n        {{\n");
        for (int c = 0; c < method.Chases.Length; c++) sb.Append($"            var s{c} = default(global::EasyEcs.ChaseSpread);\n");
        sb.Append("            for (nint j = 0, step = rows / global::EasyEcs.ChaseSpread.Sampled; j < rows; j += step)\n            {\n");
        for (int c = 0; c < method.Chases.Length; c++) sb.Append($"                s{c}.Add({ChasedRow(method, method.Chases[c], "j")}{method.Chases[c].Id});\n");
        sb.Append("            }\n            return ");
        sb.Append(string.Join(" || ", method.Chases.Select((c, i) => $"s{i}.PastL2<{method.Parameters[c.Lookup].Type}>()"))).Append(";\n        }\n");
    }

    private static void EmitJob(StringBuilder sb, OwnerModel owner, ForEachModel method, int number, string suffix = "")
    {
        if (method.Pair != null)
        {
            EmitPairJob(sb, owner, method, number); // SystemGenerator.Pairs.cs
            return;
        }
        if (method.Record.Length > 0)
        {
            EmitRecordJob(sb, owner, method, number);
            return;
        }

        // A vector loop that must take every row has the method's own job beside it, for hardware without its vectors.
        // So has a vector loop whose whole runs take Vector512 alone (Kernel.Code.Whole512), for hardware without it.
        if (suffix.Length == 0 && method.Simd is { VectorTail: true } or { Whole512: true }) EmitJob(sb, owner, method with { Simd = null }, number, "Rows");
        // A method chasing other entities has a twin prefetching them, for the passes past the cache of its form.
        if (suffix.Length == 0 && method.HasChaseTwin) EmitJob(sb, owner, method with { IsChaseTwin = true }, number, "Chases");
        if (suffix.Length == 0)
        {
            EmitColors(sb, method);
            EmitNeighbors(sb, method);
        }
        string job = $"{method.Name}Job{number}{suffix}{method.TypeParameters}";
        var components = method.Query.ToArray();
        int index = 0;
        bool runs = method.Runs || method.Simd != null; // per row of a run: components and handles at the row's offset
        // A batch job copies the caller's ref values into locals for its run (written back after it): through the
        // ref field, every row would load and store memory, a dependency chain of ~2.5 ns per row. No finally: Execute
        // would no longer inline, so a method that throws loses its changes of the run in progress.
        bool[] local = method.Parameters.Select(p => method.IsBatch && (p.Kind == Symbols.ParamKind.Context && p.RefKind == "ref" && !method.Direct || p.Kind == Symbols.ParamKind.Reduction)).ToArray();
        string Field(int i) => method.Parameters[i].Kind == Symbols.ParamKind.Reduction ? $"a{i}" : $"x{i}";
        // A view's fields take the columns after the component parameters' (ForEachModel.Query), in parameter order.
        int viewed = method.Parameters.Count(p => p.Kind is Symbols.ParamKind.Component or Symbols.ParamKind.ComponentSpan or Symbols.ParamKind.Mutable);
        // A Mut<T> field stamps the rows it writes: through the run's change-tick column (v{i}_{j}), or the entity.
        string View(ParamModel p, int at) => $"new {p.Type} {{ {string.Join(", ", p.Fields.Select((f, j) => (f.Access, runs) switch
        {
            ("mut", true) => $"{f.Name} = new global::EasyEcs.Mut<{f.Type}>(ref global::System.Runtime.CompilerServices.Unsafe.Add(ref r{++viewed}, i), in v{at}_{j}, (int)i)",
            ("mut", false) => $"{f.Name} = new global::EasyEcs.Mut<{f.Type}>(ref c{++viewed}, entity)",
            (_, true) => $"{f.Name} = ref global::System.Runtime.CompilerServices.Unsafe.Add(ref r{++viewed}, i)",
            _ => $"{f.Name} = ref c{++viewed}",
        }))} }}";
        var args = string.Join(", ", method.Parameters.Select((p, i) => p.Kind switch
        {
            Symbols.ParamKind.Component when runs => $"{p.RefKind} global::System.Runtime.CompilerServices.Unsafe.Add(ref r{++index}, i)",
            Symbols.ParamKind.Entity when runs => "entities.At(i)", // i < rows, the run's length: no bounds check
            Symbols.ParamKind.Optional when runs => $"m{i}[(int)i]",
            Symbols.ParamKind.Mutable when runs => $"new global::EasyEcs.Mut<{p.Type}>(ref global::System.Runtime.CompilerServices.Unsafe.Add(ref r{++index}, i), in u{i}, (int)i)",
            Symbols.ParamKind.Component => $"{p.RefKind} c{++index}",
            Symbols.ParamKind.Mutable => $"new global::EasyEcs.Mut<{p.Type}>(ref c{++index}, entity)",
            Symbols.ParamKind.ComponentSpan => $"c{++index}", // Span<T> converts to ReadOnlySpan<T> for read-only parameters
            Symbols.ParamKind.Singleton => method.Parallel ? $"{p.RefKind} s{i}.Value" : $"{p.RefKind} s{i}",
            Symbols.ParamKind.Entity => "entity",
            Symbols.ParamKind.Entities => "entities",
            Symbols.ParamKind.Optional => $"global::EasyEcs.Maybe<{p.Type}>.{(p.RefKind == "ref" ? "ForWrite" : "ForRead")}(entity)",
            Symbols.ParamKind.Reduction => $"ref {(local[i] ? "l" : "a")}{i}", // a run's local: registers (Reduce<T> holds no ref)
            // This thread's box, resolved once per chunk (per pass on one thread): the job's copy keeps it.
            // Keyed by the method's own job, so its twins (Rows, Chases) find the same box: the gate never changes what the method sees.
            Symbols.ParamKind.Scratch => $"new global::EasyEcs.Scratch<{p.Type}>(ref (t{i} ??= global::EasyEcs.Scratch<{p.Type}>.Of<{method.Name}Job{number}{method.TypeParameters}>()).Value)",
            Symbols.ParamKind.Lookup => $"new global::EasyEcs.Lookup<{p.Type}>(World, {(p.Key.Length > 0 ? $"k{i}" : "null")})",
            Symbols.ParamKind.Tile when p.RefKind == "ref" => $"ref w{i}", // the step's tile, a local the call writes through
            Symbols.ParamKind.Tile => $"new global::EasyEcs.Tile<{p.Cell}, {p.Shape}>({(runs ? "entities[(int)i]" : "entity")}, in n{method.GridOf(i)})",
            // this: a vector loop's column refs are e1, e2..., one of which may share the field's name
            Symbols.ParamKind.Emit => $"new global::EasyEcs.Emit<{p.Type}>(ref {(method.Simd != null && i <= components.Length ? "this." : "")}e{i}, q{i})",
            Symbols.ParamKind.View => View(p, i),
            Symbols.ParamKind.Context when local[i] => $"ref l{i}",
            Symbols.ParamKind.Context => $"{(p.RefKind.Length == 0 ? "" : p.RefKind + " ")}x{i}",
            Symbols.ParamKind.CellStep => null, // written through the stepped tile, which the pass takes
            _ => "World",
        }).OfType<string>().Prepend(owner.AccessorArgument));

        // The JIT specializes World.ForEach on this struct and inlines Execute and the user's method into the loop (only
        // Execute for a method that runs out of line: ForEachModel.OutOfLine).
        string iface = "I" + method.Loop;
        // A batch job has no structural path at all; ForEachBatchParallel asks for the marker all the same, as every parallel loop.
        bool stable = method.Stable && (!method.IsBatch || method.Parallel);
        string marker = stable ? ", global::EasyEcs.INoStructuralChanges" : "";
        // A ref struct holds each singleton as a ref field, a register in the row loop: a SingletonRef's box would be
        // null-checked on every row. Parallel jobs are copied into work items on the heap, so they hold SingletonRefs.
        string kind = method.Parallel ? "struct" : "ref struct";
        bool woken = suffix.Length == 0 && method.WalksWoken;
        if (woken) marker += ", global::EasyEcs.ITileStep";
        if (method.Simd is { } marks && MarksRows(marks)) marker += ", global::EasyEcs.IMarkedRow";
        sb.Append($"    internal {kind} {job} : global::EasyEcs.{iface}<{method.ComponentTypes}>{marker}{method.Constraints}\n    {{\n");
        // Only when the method takes the World: an unused field would still be copied into the row loop, where it
        // holds a callee-saved register a job that calls out (a structural change) needs for its loop state.
        if (method.NeedsWorld) sb.Append("        public global::EasyEcs.World World;\n");
        for (int i = 0; i < method.Parameters.Length; i++)
            if (JobField(method, i, "") is { } field)
                foreach (var line in field.Declaration.Split('\n')) sb.Append("        ").Append(line).Append('\n');
        foreach (var (value, of) in Searched(method)) sb.Append($"        public nint h{of}_{value};\n");
        if (method.Simd is { StructuralChanges.Length: > 0 } marking)
        {
            var changes = marking.StructuralChanges.Select(ChangeOf).ToArray();
            sb.Append("        public global::EasyEcs.MarkedRows d0; // the rows the change is applied to after the pass\n");
            for (int c = 0; c < changes.Length; c++)
                if (changes[c].Kind == "Set") sb.Append($"        public {changes[c].Type} v{c}; // the value it sets\n");
            if (changes[0].Kind == "Replay")
            {
                // The method only reads: run on the row it marked, it makes the row's changes, whichever they are.
                string again = string.Join(", ", method.Parameters.Select((p, i) => p.Kind switch
                {
                    Symbols.ParamKind.Component => $"{p.RefKind} entity.Read<{p.Type}>()",
                    Symbols.ParamKind.Entity => "entity",
                    Symbols.ParamKind.Singleton => $"{p.RefKind} s{i}",
                    Symbols.ParamKind.Context => $"{(p.RefKind.Length == 0 ? "" : p.RefKind + " ")}x{i}",
                    _ => "World",
                }).Prepend(owner.AccessorArgument));
                sb.Append($"\n        void global::EasyEcs.IMarkedRow.Execute(global::EasyEcs.Entity entity) => __ForEach{owner.TypeParameters}.{method.Name}_{number}{method.TypeParameters}({again});\n");
            }
            else if (changes.Length > 1)
            {
                sb.Append("\n        void global::EasyEcs.IMarkedRow.Execute(global::EasyEcs.Entity entity)\n        {\n");
                for (int c = 0; c < changes.Length; c++)
                    sb.Append($"            entity.{changes[c].Kind switch { "Set" => $"Set(in v{c})", "SetDefault" => $"Set(default({changes[c].Type}))", _ => $"{changes[c].Kind}<{changes[c].Type}>()" }};\n");
                sb.Append("        }\n");
            }
        }
        if (method.Simd is { Bails: true }) sb.Append($"        private static global::EasyEcs.ColdRows {Kernel.Cold}; // the rows the method runs where a vector cannot, kept from pass to pass\n");
        if (sb[sb.Length - 2] != '{') sb.Append('\n'); // a blank line after the fields, if any
        if (method.Simd is { VectorTail: true } every)
            sb.Append($"        internal static bool Vectorizes => global::System.Numerics.Vector.IsHardwareAccelerated{(every.Interleaves ? " && global::EasyEcs.Interleaved.IsAccelerated" : "")}"
                + $"{(every.Records512 ? $" && {Vector512}.IsHardwareAccelerated" : "")};\n\n");
        else if (method.Simd is { Whole512: true } wide)
            sb.Append($"        internal static bool Vectorizes => {(wide.RowTest != null ? "(" : "")}{Vector512}.IsHardwareAccelerated{(wide.Interleaves ? " && global::EasyEcs.Interleaved.IsAccelerated512" : "")}"
                + $"{(wide.RowTest != null ? $") || {Vector256}.IsHardwareAccelerated" : "")};\n\n");
        // A wide component's permute tables and layout check (Kernel.Wide.cs): statics, built once per job type.
        if (method.Simd is { Statics.Length: > 0 } statics)
        {
            foreach (var line in statics.Statics.Split('\n')) sb.Append(line.Length > 0 ? "        " + line : "").Append('\n');
        }
        if (method.Simd is { } reads) sb.Append(ArrayFitness(reads, "        "));
        if (!method.Direct && method.StaticAccessors.Length > 0)
            foreach (var line in method.StaticAccessors.Split('\n')) sb.Append(line.Length > 0 ? "        " + line : "").Append('\n');
        string call = $"__ForEach{owner.TypeParameters}.{method.Name}_{number}{method.TypeParameters}({args});";
        string first = method.IsBatch ? "global::EasyEcs.EntitySpan entities, " : method.TakesEntity ? "global::EasyEcs.Entity entity, " : "";
        string each = method.IsBatch ? "global::System.Span<{0}> c{1}" : "ref {0} c{1}";
        // A grid's neighbors, found once per entity for every Tile of the grid the method takes.
        string tileEntity = runs ? "entities[(int)i]" : "entity";
        // A tile taken by value reads them from the neighbors its pass keeps (searched when not kept, D73).
        string grids = string.Concat(Enumerable.Range(0, method.Parameters.Length).Select(i => method.Parameters[i] switch
        {
            { Kind: Symbols.ParamKind.Tile, RefKind: "ref" } p when method.FirstOfGrid(i) =>
                $"global::EasyEcs.TileNeighbors.Of<{p.Shape}, {p.Grid}, {p.Key}>(k{i}, {tileEntity}, out n{i}); ",
            { Kind: Symbols.ParamKind.Tile } when method.FirstOfGrid(i) => $"h{i}.Around(k{i}, {tileEntity}, out n{i}); ",
            _ => "",
        }));
        if (method.Steps is >= 0 and var steps)
        {
            // A stepping tile: the tiles of the color running that may change step (Enter), each sweep of a Gauss-Seidel
            // step until one changes nothing (Sweep), then the step's change is recorded (Leave).
            var tile = method.Parameters[steps];
            string sweep = tile.Colors.Length > 0 ? $"do {call} while (p{steps}.NextSweep({tileEntity})); " : call + " ";
            call = $"if (p{steps}.Enter({tileEntity})) {{ {grids}var w{steps} = new global::EasyEcs.Tile<{tile.Cell}, {tile.Shape}>({tileEntity}, in n{method.GridOf(steps)}); {sweep}p{steps}.Leave({tileEntity}, in n{method.GridOf(steps)}); }}";
            if (runs) call = $"{{ {call} }}";
        }
        else if (grids.Length > 0) call = runs ? $"{{ {grids}{call} }}" : grids + call;
        // A vector loop sends the vectors it cannot run (a lookup it cannot resolve, a cold branch) and those its backoff
        // skips to the method (Kernel.RunRows): one call of a row loop of its own (__Rows) per span, so the vector loop's code holds no
        // row loop of its own for them (D131, the form measured). Locals of the run (a reduction, a context, a Maybe's or
        // a Mut's column, a grid's neighbors) keep the rows in place.
        bool apart = runs && !local.Contains(true) && grids.Length == 0
            && method.Parameters.All(p => p.Kind is not (Symbols.ParamKind.Optional or Symbols.ParamKind.Mutable or Symbols.ParamKind.View));
        bool rowsTakeEntities = Names(call, "entities"); // a span of 32 bytes, copied for the call at every bail
        string? rows = method.Simd is { Gathers: true } or { Bails: true } && apart
            ? $"__Rows({(rowsTakeEntities ? "entities, " : "")}{{0}}{List(components.Length, k => $"ref r{k}")}, i, __end, rows);" : null;
        // A masked word's rows after its last whole vector, out of line (__Rest, from the first of them): inline, the
        // call of the method per row kept the columns' refs and the row count live across a call, and the register
        // allocator stored them to the frame on every masked word, before the walk's whole-word test (lane-kernel.md
        // "Shape 25"). Only for a method that does not take the row's entity: the run's EntitySpan, passed along, is
        // five more values stored per word. Lanes of 4 bytes or more take it only where 256-bit vectors run (a constant
        // the importer folds, so the other branch is never imported): at 128 bits nothing was stored before the
        // whole-word test, and the call on nearly every word cost 9-23 % (KernelBenchmark.HolesGenerated under
        // DOTNET_EnableAVX=0). A lane kernel of narrower lanes takes it at 128 bits too: with the loop inline its walk's
        // index got a frame home, stored and loaded per vector (FlagLanesBenchmark.SignedHolesVector under SSE, 8-14 %).
        bool restApart = apart && method.Simd is { FlatOnly: false, MaskedScalar: false, VectorTail: false } && !method.IsChaseTwin
            && !args.Contains("entities");
        bool restNarrow = restApart && LaneStepOf(method.Simd) is { Size: < 4 };
        // A vector loop also takes the words of 64 rows of which some pass (IForEachMasked): their passing rows as a
        // lane mask, the other lanes stored back as loaded; on one thread (ForEachMasked) or in each chunk of a parallel
        // pass (ForEachMaskedParallel).
        var loops = new StringBuilder(); // the loops Execute calls when it is split (EmitLoops)
        bool foldsWords = false; // the masked words carry a reduction's lanes: the runner folds them (FoldWords)
        for (int pass = 0; pass < (method.Simd != null ? 2 : 1); pass++)
        {
        bool masked = pass == 1;
        if (masked) sb.Append('\n');
        sb.Append("        [global::System.Runtime.CompilerServices.MethodImpl(global::System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]\n");
        sb.Append($"        public void Execute({first}{(masked ? "ulong pass, " : "")}{List(components.Length, i => string.Format(each, components[i - 1], i))})\n");
        if (!runs && !local.Contains(true) && grids.Length == 0 && method.Steps < 0 && !method.ConsumesEach)
            sb.Append($"            => {call}\n");
        else
        {
            sb.Append("        {\n");
            int start = sb.Length;
            const string indent = "            ";
            if (!runs) EmitInPlace(sb, loops, method, components, call, false, []);
            // The run's locals, which a loop moved out of Execute takes by reference (EmitLoops).
            var scope = new List<Scoped>();
            for (int i = 0; i < method.Parameters.Length; i++)
                if (local[i])
                {
                    sb.Append($"            var l{i} = {Field(i)};\n");
                    var p = method.Parameters[i];
                    scope.Add(new($"l{i}", $"ref {(p.Kind == Symbols.ParamKind.Reduction ? $"global::EasyEcs.Reduce<{p.Type}>" : p.Type)} l{i}", $"ref l{i}"));
                }
            for (int i = 0; i < method.Parameters.Length; i++)
                if (runs && method.Parameters[i] is { Kind: Symbols.ParamKind.Optional } p)
                {
                    sb.Append($"{indent}var m{i} = new global::EasyEcs.MaybeColumn<{p.Type}>(in entities, {(p.RefKind == "ref" && p.Tracked ? "true" : "false")});\n");
                    scope.Add(new($"m{i}", $"in global::EasyEcs.MaybeColumn<{p.Type}> m{i}", $"in m{i}"));
                }
            // A Mut's change-tick column, looked up once per run: a write stamps its row with no lookup.
            for (int i = 0; i < method.Parameters.Length; i++)
                if (runs && method.Parameters[i] is { Kind: Symbols.ParamKind.Mutable } p)
                {
                    sb.Append($"{indent}var u{i} = global::EasyEcs.MutColumn.Of<{p.Type}>(in entities);\n");
                    scope.Add(new($"u{i}", $"in global::EasyEcs.MutColumn u{i}", $"in u{i}"));
                }
            for (int i = 0; i < method.Parameters.Length; i++)
                if (runs && method.Parameters[i] is { Kind: Symbols.ParamKind.View } view)
                    for (int j = 0; j < view.Fields.Length; j++)
                        if (view.Fields[j].Access == "mut")
                        {
                            sb.Append($"{indent}var v{i}_{j} = global::EasyEcs.MutColumn.Of<{view.Fields[j].Type}>(in entities);\n");
                            scope.Add(new($"v{i}_{j}", $"in global::EasyEcs.MutColumn v{i}_{j}", $"in v{i}_{j}"));
                        }
            if (runs)
            {
                // The columns' refs and the row count in locals: the spans are passed in memory, and a caller's value
                // passed by ref is a store the JIT cannot prove misses them, so it would reload them on every row.
                for (int k = 1; k <= components.Length; k++)
                    sb.Append($"{indent}ref {components[k - 1]} r{k} = ref global::System.Runtime.InteropServices.MemoryMarshal.GetReference(c{k});\n");
                sb.Append($"{indent}nint rows = {(components.Length > 0 ? "c1.Length" : "entities.Length")};\n");
                EmitInPlace(sb, loops, method, components, call, masked, scope);
                // A whole run's rows below the Vector512 loop (Code.Whole512): their locals count in Execute's.
                var (holds, held) = HeldPerRun(method, call, indent);
                string? wholeRows = !masked && method.Simd is { RowsRun: true, Bails: false, Gathers: false }
                    ? holds + SteppedRows(held, components.Length, indent, note: " // the rows after the last whole vector, every row where no vector pays: the method itself")
                    : !masked && method.Simd is { Whole512: true } wholes
                    ? RowTest(wholes, components, call, indent, scope, loops) + SteppedRows(call, components.Length, indent, note: " // the rows after the last whole vector: the method itself")
                    : null;
                // The rows after the last whole vector of a loop that leaves for the method's rows, on an index of their own:
                // the vector loop's, live over the method's call here, had a place in the frame and went through it every vector
                // (Kernel.Reread; KernelBenchmark's Hurt at 1,000 rows, 1.04-1.19 times).
                bool leaves = method.Simd is { Bails: true } or { Gathers: true };
                string at = leaves ? "at" : "i", from = leaves ? "nint at = i" : "", last = leaves ? Row(call, at) : call;
                string left = method.Simd == null
                    ? $"{indent}for (nint i = 0; i < rows; i++) // nint: no sign extension per row\n{indent}    {call}\n"
                    : masked && restApart
                        ? restNarrow
                            ? $"{indent}if (i < rows) __Rest(pass >> (int)i, {List(components.Length, k => $"ref global::System.Runtime.CompilerServices.Unsafe.Add(ref r{k}, i)")}, rows - i); // the rows after the last whole vector that pass: the method itself\n"
                            : $"{indent}if (global::System.Runtime.Intrinsics.Vector256.IsHardwareAccelerated) {{ if (i < rows) __Rest(pass >> (int)i, {List(components.Length, k => $"ref global::System.Runtime.CompilerServices.Unsafe.Add(ref r{k}, i)")}, rows - i); }} // the rows after the last whole vector that pass: the method itself\n"
                          + (holds.Length == 0 ? $"{indent}else for ({from}; {at} < rows; {at}++)\n{indent}    if (((pass >> (int){at}) & 1) != 0) {last}\n"
                              : $"{indent}else\n{indent}{{\n{HeldPerRun(method, call, indent + "    ").Holds}{indent}    for ({from}; {at} < rows; {at}++)\n{indent}        if (((pass >> (int){at}) & 1) != 0) {held}\n{indent}}}\n")
                    : masked
                        ? $"{indent}for ({from}; {at} < rows; {at}++) // the rows after the last whole vector that pass: the method itself\n{indent}    if (((pass >> (int){at}) & 1) != 0) {last}\n"
                        : wholeRows ?? $"{indent}for ({from}; {at} < rows; {at}++) // the rows after the last whole vector: the method itself\n{indent}    {last}\n";
                // The masked words of a component only a flat loop takes run the method, and so do those whose loop
                // declares more locals than the JIT inlines. Narrow lanes take their lane masks from Interleaved.Lanes8 / Lanes16.
                if (method.Simd is { FlatOnly: true } or { MaskedScalar: true } && !MaskedFlat(method.Simd) && masked) sb.Append($"{indent}nint i = 0;\n");
                else if (method.Simd is { } simd && EmitLoops(sb, loops, simd, components, indent, call, masked, rows, scope, start, Singletons(method), Field, leaves ? left : wholeRows)) foldsWords = true;
                if (method.Simd is { VectorTail: true }) { } // the tail took the last rows
                else if (method.IsChaseTwin) EmitChases(sb, method, indent, call);
                else sb.Append(left);
            }
            else sb.Append($"{indent}{call}\n");
            // [Consume] of a method that may change structure: the entity goes after its row, a hole the pass closes.
            if (method.ConsumesEach) sb.Append($"{indent}entity.Destroy();\n");
            for (int i = 0; i < method.Parameters.Length; i++)
                if (local[i]) sb.Append($"            {Field(i)} = l{i};\n");
            sb.Append("        }\n");
        }
        }
        sb.Append(loops);
        if (restApart)
        {
            // A masked word's rows after its last whole vector that pass, one by one, out of the walk over words.
            sb.Append("\n        [global::System.Runtime.CompilerServices.MethodImpl(global::System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]\n");
            sb.Append($"        private void __Rest(ulong pass, {List(components.Length, k => $"ref {components[k - 1]} r{k}")}, nint rows)\n");
            var (holds, held) = HeldPerRun(method, call, "            ");
            sb.Append($"        {{\n{holds}            for (nint i = 0; i < rows; i++)\n                if (((pass >> (int)i) & 1) != 0) {held}\n        }}\n");
        }
        if (rows != null)
        {
            // The rows [i, end) of a run, or those of a word that pass, one by one (Kernel.RunRows), out of the vector loop: returns
            // end, so the loop keeps no row index over the call. A bail's end is the vector's lanes, negative: ColdRows says it here.
            // The job's refs in locals: read through the job, which the call passes by reference, each was a load per row.
            string refs = string.Concat(Enumerable.Range(0, method.Parameters.Length).Select(i => (method.Parameters[i], JobField(method, i, "")?.Declaration) switch
            {
                ({ Kind: Symbols.ParamKind.Singleton }, { } held) when held.StartsWith("public ref ") => $"            ref var s{i} = ref this.s{i};\n",
                ({ Kind: Symbols.ParamKind.Context } p, { } held) when held.StartsWith("public ref ") => $"            ref {(p.RefKind == "in" ? "readonly " : "")}var x{i} = ref this.x{i};\n",
                _ => "",
            }));
            foreach (bool word in method.Simd!.MaskedScalar ? [false] : new[] { false, true })
            {
                sb.Append("\n        [global::System.Runtime.CompilerServices.MethodImpl(global::System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]\n");
                sb.Append($"        private nint __Rows({(rowsTakeEntities ? "global::EasyEcs.EntitySpan entities, " : "")}{(word ? "ulong pass, " : "")}{List(components.Length, k => $"ref {components[k - 1]} r{k}")}, nint i, nint end, nint rows)\n");
                sb.Append($"        {{\n{(method.Simd.Bails ? $"            if (end < 0) end = {Kernel.Cold}.End(ref r1, i, -end, rows);\n" : "")}{refs}{(word && method.Simd.Bails ? PassingRows(call, "            ") : SteppedRows((word ? "if (((pass >> (int)i) & 1) != 0) " : "") + call, components.Length, "            ", "end"))}            return end;\n        }}\n");
            }
        }
        // Its ref parameters (Span<T> for a batch, Mut<T>): carried over when the method moves the entity it visits,
        // and stamped when the component tracks changes: by the loop, every row it visits, except a Mut's, which
        // stamps the rows it writes. The queried [With<T>] component of a method without one is read.
        var queried = method.Parameters.Where(p => p.Kind is Symbols.ParamKind.Component or Symbols.ParamKind.ComponentSpan or Symbols.ParamKind.Mutable).ToArray();
        int writes = 0, own = 0;
        for (int k = 0; k < components.Length; k++)
        {
            if (queried.Any(p => p.Type == components[k] && p.RefKind == "ref")
                || method.Parameters.Any(p => p.Kind == Symbols.ParamKind.View && p.Fields.Any(f => f.Type == components[k] && f.Access != "in")))
                writes |= 1 << k;
            if (queried.Any(p => p.Type == components[k] && p.Kind == Symbols.ParamKind.Mutable)
                || method.Parameters.Any(p => p.Kind == Symbols.ParamKind.View && p.Fields.Any(f => f.Type == components[k] && f.Access == "mut")))
                own |= 1 << k;
        }
        if (woken) // a woken tile, run as the query's walk would run it (its components, the filter)
            sb.Append($"\n        public void Step(global::EasyEcs.Entity tile) => tile.Run<{method.ComponentTypes}, {job}>(ref this, in __ForEach{owner.TypeParameters}.{method.Name}Filter{number});\n");
        string declaring = method.Simd != null ? "IForEachBatch" : iface; // IForEachMasked declares no masks of its own
        sb.Append($"\n        static int global::EasyEcs.{declaring}<{method.ComponentTypes}>.WriteMask => {writes};\n");
        if (method.IsChaseTwin && SamplesChases(method)) EmitIsFar(sb, method);
        sb.Append($"\n        static bool global::EasyEcs.{declaring}<{method.ComponentTypes}>.OneQuery => true; // the method's filter is a constant\n");
        if (own != 0) sb.Append($"        static int global::EasyEcs.{declaring}<{method.ComponentTypes}>.SelfStamped => {own};\n");
        // Tracked components written through a Maybe: the parallel pass opens their blocks as it opens its own columns'.
        var optional = method.Parallel
            ? method.Parameters.Where(p => p is { Kind: Symbols.ParamKind.Optional, RefKind: "ref", Tracked: true }).Select(p => p.Type).Distinct().ToArray()
            : [];
        if (optional.Length > 0)
        {
            sb.Append($"        private static readonly global::EasyEcs.ComponentSet __optionalWrites = global::EasyEcs.ComponentSet.Create(){string.Concat(optional.Select(t => $".With<{t}>()"))};\n");
            sb.Append($"        static global::EasyEcs.ComponentSet global::EasyEcs.{declaring}<{method.ComponentTypes}>.OptionalWrites => __optionalWrites;\n");
        }
        if (foldsWords)
            sb.Append($"        static void global::EasyEcs.IForEachMasked<{method.ComponentTypes}>.FoldWords<TSelf>(ref TSelf job) => global::System.Runtime.CompilerServices.Unsafe.As<TSelf, {job}>(ref job).__FoldWords();\n");
        var reductions = Enumerable.Range(0, method.Parameters.Length).Where(i => method.Parameters[i].Kind == Symbols.ParamKind.Reduction).ToArray();
        var emits = Enumerable.Range(0, method.Parameters.Length).Where(i => method.Parameters[i].Kind == Symbols.ParamKind.Emit).ToArray();
        if (method.Parallel && reductions.Length + emits.Length > 0)
        {
            // The chunks' partial results and records, combined in chunk order (TSelf is this job: the runtime passes its own TJob).
            const string unsafeType = "global::System.Runtime.CompilerServices.Unsafe";
            sb.Append($"        static bool global::EasyEcs.{declaring}<{method.ComponentTypes}>.Merges => true;\n\n");
            bool entity = method.TakesEntity || method.Parameters.Any(p => p.Kind == Symbols.ParamKind.Entities);
            sb.Append($"        static int global::EasyEcs.{declaring}<{method.ComponentTypes}>.RowBytes => {RowBytes(method.Query, entity, [method])};\n\n");
            sb.Append($"        static void global::EasyEcs.{declaring}<{method.ComponentTypes}>.Merge<TSelf>(ref TSelf job, in TSelf chunk)\n        {{\n");
            sb.Append($"            ref var into = ref {unsafeType}.As<TSelf, {job}>(ref job);\n");
            sb.Append($"            ref var part = ref {unsafeType}.As<TSelf, {job}>(ref {unsafeType}.AsRef(in chunk));\n");
            MergeLines(sb, method, "into", "part");
            sb.Append("        }\n");
        }

        sb.Append("    }\n\n");

        if (suffix.Length > 0) return; // the filter is the vector job's
        EmitFilter(sb, method, number);
    }

    /// <summary>
    /// A merging job's RowBytes: the bytes of the columns one row of its pass reads and writes (the query's components,
    /// the Maybe&lt;T&gt; ones, the entity's id when it takes the entity), from which a parallel pass sizes its chunks
    /// (World.MergedChunkRows: at least World.MinChunkBytes each), so its boundaries follow the data alone.
    /// </summary>
    private static string RowBytes(IEnumerable<string> query, bool entity, IEnumerable<ForEachModel> methods)
    {
        const string size = "global::System.Runtime.CompilerServices.Unsafe.SizeOf";
        var types = query.Concat(methods.SelectMany(m => m.Parameters).Where(p => p.Kind == Symbols.ParamKind.Optional).Select(p => p.Type))
            .Distinct().Select(t => $"{size}<{t}>()");
        if (entity) types = types.Append("8"); // an EntityId: index and incarnation
        return string.Join(" + ", types);
    }

    /// <summary>The method's filter, a field of the file's class (<c>{Name}Filter{number}</c>).</summary>
    private static void EmitFilter(StringBuilder sb, ForEachModel method, int number)
    {
        if (!method.HasFilter)
        {
            // A pass without a filter takes this empty one by reference: the optional default argument would be a
            // 192-byte temporary the caller zeroes on every call (twice with the count of MeasureSystems).
            if (!method.One) sb.Append($"    internal static readonly global::EasyEcs.QueryFilter {method.Name}Filter{number} = default;\n\n");
            return;
        }

        // Attribute type arguments cannot name type parameters (CS8968): the filter is one field, even for a generic method.
        sb.Append($"    internal static readonly global::EasyEcs.QueryFilter {method.Name}Filter{number} = {FilterChain(method)};\n\n");
    }

    /// <summary>
    /// The job of a [Drain] method (an <c>IDrain&lt;T&gt;</c> ref struct, run by
    /// <c>Emitted&lt;T&gt;.Drain</c>): its singletons resolved once per pass as ref fields, its lookups and emits as a
    /// [ForEach] job's on one thread, the method called on each record.
    /// </summary>
    private static void EmitRecordJob(StringBuilder sb, OwnerModel owner, ForEachModel method, int number)
    {
        string job = $"{method.Name}Job{number}{method.TypeParameters}";
        sb.Append($"    internal ref struct {job} : global::EasyEcs.IDrain<{method.Record}>\n    {{\n");
        if (method.NeedsWorld) sb.Append("        public global::EasyEcs.World World;\n");
        for (int i = 0; i < method.Parameters.Length; i++)
            if (JobField(method, i, "") is { } field)
                foreach (var line in field.Declaration.Split('\n')) sb.Append("        ").Append(line).Append('\n');
        if (sb[sb.Length - 2] != '{') sb.Append('\n');
        var args = string.Join(", ", method.Parameters.Select((p, i) => p.Kind switch
        {
            Symbols.ParamKind.Record => "in record",
            Symbols.ParamKind.Singleton => $"{p.RefKind} s{i}",
            Symbols.ParamKind.Lookup => $"new global::EasyEcs.Lookup<{p.Type}>(World, {(p.Key.Length > 0 ? $"k{i}" : "null")})",
            Symbols.ParamKind.Emit => $"new global::EasyEcs.Emit<{p.Type}>(ref e{i}, q{i})",
            Symbols.ParamKind.Context => $"{(p.RefKind.Length == 0 ? "" : p.RefKind + " ")}x{i}",
            _ => "World",
        }).Prepend(owner.AccessorArgument));
        sb.Append("        [global::System.Runtime.CompilerServices.MethodImpl(global::System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]\n");
        sb.Append($"        public void Execute(in {method.Record} record) => __ForEach{owner.TypeParameters}.{method.Name}_{number}({args});\n");
        sb.Append("    }\n\n");
    }

    /// <summary>The filter of <paramref name="method"/> as the expression that builds it.</summary>
    private static string FilterChain(ForEachModel method) => "global::EasyEcs.QueryFilter.Create()" + string.Concat(
        method.With.Select(t => $".With<{t}>()").Concat(method.Without.Select(t => $".Without<{t}>()"))
            .Concat(AnyCalls("WithAny", method.WithAny, "()")).Concat(method.Changed.Select(t => $".Changed<{t}>(0)")).Concat(method.Removed.Select(t => $".Removed<{t}>(0)"))
            .Concat(AnyCalls("ChangedAny", method.ChangedAny, "(0)")).Concat(AnyCalls("RemovedAny", method.RemovedAny, "(0)")));

    // A token of VectorLoops' text (U+0001 occurs in no C# token outside a literal): Interleaved.IsAccelerated /
    // IsAccelerated512.
    private const string Accelerated = "\u0001Accelerated";

    private const string Vector = "global::System.Numerics.Vector", Vector512 = "global::System.Runtime.Intrinsics.Vector512", Vector256 = "global::System.Runtime.Intrinsics.Vector256";

    /// <summary>
    /// The rows from <c>i</c> to <paramref name="end"/> where the method may run most of a pass: with each column's ref
    /// stepped by one row (<c>t1 = ref Unsafe.Add(ref t1, 1)</c>), as the per-row runner walks them. Indexed at <c>i</c> each
    /// row took a <c>lea</c> per column more. The rows after the last whole vector of a job whose whole runs take Vector512
    /// alone (Kernel.Code.Whole512), which below AVX-512 are every row (Sync's row is one compare: 18 % slower than the
    /// method's own job at 1,000 rows with AVX2), and those a vector loop sends to the method (<c>__Rows</c>).
    /// </summary>
    private static string SteppedRows(string call, int components, string indent, string end = "rows", string note = "")
    {
        const string add = "global::System.Runtime.CompilerServices.Unsafe.Add";
        var text = new StringBuilder();
        for (int k = 1; k <= components; k++)
            if (call.Contains($"{add}(ref r{k}, i)")) text.Append($"{indent}ref var t{k} = ref {add}(ref r{k}, i);\n");
        string stepped = call;
        var steps = new StringBuilder();
        for (int k = 1; k <= components; k++)
            if (call.Contains($"{add}(ref r{k}, i)"))
            {
                stepped = stepped.Replace($"{add}(ref r{k}, i)", $"t{k}");
                steps.Append($"{indent}    t{k} = ref {add}(ref t{k}, 1);\n");
            }
        if (end != "rows" && steps.Length > 0 && !Names(stepped, "i")) // no row index: the first column's ref says when to stop, as the runner's does
        {
            int first = Enumerable.Range(1, components).First(k => call.Contains($"{add}(ref r{k}, i)"));
            return text + $"{indent}ref var last = ref {add}(ref r{first}, {end});\n{indent}while (global::System.Runtime.CompilerServices.Unsafe.IsAddressLessThan(ref t{first}, ref last))\n{indent}{{\n{indent}    {stepped}\n{steps}{indent}}}\n";
        }
        return text + $"{indent}for (; i < {end}; i++){note}\n{indent}{{\n{indent}    {stepped}\n{steps}{indent}}}\n";
    }

    /// <summary>
    /// <paramref name="call"/> reading its light <c>in</c> singletons from copies, and the lines that make them, for the rows of a
    /// job where some hardware runs no vector (Kernel.Code.RowsRun); any other job's call as it is. Through the job's ref each row
    /// loaded the ref, then the value, and computed again what depends on it alone, as a store to a column may have changed
    /// either: KernelBenchmark.Brake took 1.15 to 1.5 times as long as the method row by row on an Apple M4, 1.15 to 1.33 here
    /// with AVX2. The vector loops read a singleton once per run already, so nothing the method does can write one.
    /// </summary>
    private static (string Holds, string Call) HeldPerRun(ForEachModel method, string call, string indent)
    {
        var holds = new StringBuilder();
        for (int i = 0; method.Simd is { RowsRun: true } && i < method.Parameters.Length; i++)
            if (method.Parameters[i] is { Kind: Symbols.ParamKind.Singleton, RefKind: "in", Light: true })
            {
                string field = method.Parallel ? $"s{i}.Value" : $"s{i}";
                holds.Append($"{indent}var __s{i} = {field}; // read once: in registers over the rows\n");
                call = Regex.Replace(call, $@"\bin {Regex.Escape(field)}(?![\w.])", $"in __s{i}");
            }
        return (holds.ToString(), call);
    }

    /// <summary>The values a struct holds, its structs' counted: 5 for any more, or for a reference or fixed buffer among them.</summary>
    private static int Values(ITypeSymbol type)
    {
        if (type.IsReferenceType || type.TypeKind is not (TypeKind.Struct or TypeKind.Enum)) return 5;
        if (type.TypeKind == TypeKind.Enum || type.SpecialType != SpecialType.None) return 1;
        if (Kernel.IsInlineArray(type)) return 5;
        int count = 0;
        foreach (var field in type.GetMembers().OfType<IFieldSymbol>())
            if (!field.IsStatic && !field.IsConst && (count += field.IsFixedSizeBuffer ? 5 : Values(field.Type)) > 4) return 5;
        return count;
    }

    /// <summary>
    /// The rows from <c>i</c> to <c>end</c> of a word of 64 that pass, from one bit of <c>pass</c> to the next, as the per-row runner
    /// walks them. A test of each row's bit instead is a jump the processor cannot foresee: with one row in ten missing at
    /// random, the rows a cold branch sends here took 1.14 times the per-row runner's time. The rows of a lookup are one
    /// vector's each time, always as many, and keep that test: 1.03 to 1.05 times with this walk, whose end is the unforeseen jump there.
    /// </summary>
    private static string PassingRows(string call, string indent) =>
        $"{indent}for (ulong left = (pass & ulong.MaxValue >> -(int)end) >> (int)i << (int)i; left != 0; left &= left - 1) // end is 1 to 64, shifts are mod 64\n"
        + $"{indent}{{\n{indent}    i = global::System.Numerics.BitOperations.TrailingZeroCount(left);\n{indent}    {call}\n{indent}}}\n";

    /// <summary>
    /// The whole run's rows below the Vector512 loop of a vector type's <c>!=</c> (Kernel.Code.RowTest, shape 33): the
    /// two columns compared as they lie, 32 bytes of each a Vector256 (two rows of a Vector4, four of a Vector2), a vector
    /// whose rows are all equal skipped (<c>EqualsAll</c>: NaN unequal and the zeros equal, as the method's compare), and
    /// from any other a block of rows untested (Core's <c>RowBlocks</c>). Rows that never change skip every vector,
    /// where deinterleaving both values cost 1.4x the method (lane-kernel.md "Shape 33"). A block's rows run the method,
    /// whose branch rows that all change predict; once blocks have grown, one whose rows mix
    /// runs the vector loop instead (<see cref="MixedRows"/>, shape 35): the method mispredicted on every other row there.
    /// </summary>
    private static string RowTest(Kernel.Code simd, string[] components, string call, string indent, IReadOnlyList<Scoped> scope, StringBuilder members)
    {
        if (simd.RowTest is not { } test) return "";
        var parts = test.Split(' ');
        int left = int.Parse(parts[0]), right = int.Parse(parts[1]), lanes = int.Parse(parts[2]), rows = 8 / lanes;
        const string @as = "global::System.Runtime.CompilerServices.Unsafe.As";
        var text = new StringBuilder();
        void Line(int depth, string line) => text.Append(indent).Append(' ', 4 * depth).Append(line).Append('\n');
        // where the Vector512 loop ran, it left less than a vector: the method on them, as it was before the row test
        Line(0, $"if ({Vector256}.IsHardwareAccelerated && !{Vector512}.IsHardwareAccelerated) // the rows compared as they lie, {rows} a vector: none passes where all are equal");
        Line(0, "{");
        Line(1, $"ref float __l = ref {@as}<{components[left - 1]}, float>(ref r{left});");
        Line(1, $"ref float __r = ref {@as}<{components[right - 1]}, float>(ref r{right});");
        Line(1, $"var __blocks = new global::EasyEcs.RowBlocks(ref __l, ref __r, {lanes}, wide: {(SkipsWide(simd) ? "true" : "false")}, i, rows);");
        Line(1, "while (__blocks.Next(ref i, out nint stop, out bool mixed))");
        Line(1, "{");
        Line(2, $"if (mixed && global::EasyEcs.Interleaved.IsAccelerated) i = {MixedRows(simd, components, call, scope, members)};");
        Line(2, "else");
        Line(2, "{");
        foreach (string line in RowBlock(call, components, scope, members)) Line(3, line);
        Line(2, "}");
        Line(1, "}");
        Line(0, "}");
        return text.ToString();
    }

    /// <summary>
    /// A row test's block (RowTest) as the call that runs it: the method on the rows <c>[i, stop)</c> untested, stepped by
    /// ref, in a NoInlining method of the job. Its loop is then the method's whole body, as the per-row runner's is: inside
    /// Execute, between the test and the tail, the same instructions ran 12-24 % longer than that runner on rows that
    /// always change (Mirror at 1,000 rows with AVX2, the loop placed across a 64-byte line); a call per block is a call per
    /// RowBlocks.First rows at most. A method that reads nothing but its columns takes the block's own refs and its row count,
    /// so that the loop starts the method: whether the predictor learns the branches of 10,000 rows of which a tenth pass
    /// depends on where the loop's branches lie (Follow, 7 us or 12-18 us for the same instructions 25 bytes further on:
    /// lane-kernel.md, "Shape 35"). Any other takes the run's refs, its rows' indexes and what it reads of Execute.
    /// </summary>
    private static string[] RowBlock(string call, string[] components, IReadOnlyList<Scoped> scope, StringBuilder members)
    {
        const string add = "global::System.Runtime.CompilerServices.Unsafe.Add";
        string rows = SteppedRows(call, components.Length, ""), columns = call;
        for (int k = 1; k <= components.Length; k++) columns = columns.Replace($"{add}(ref r{k}, i)", "");
        if (Names(columns, "i") || Names(columns, "entities") || scope.Any(s => Names(columns, s.Name)))
            return [$"i = {BlockMethod("__Block", "", rows + "return i;\n", components, scope, members)};"];
        members.Append("\n        [global::System.Runtime.CompilerServices.MethodImpl(global::System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]\n");
        members.Append($"        private void __Block({List(components.Length, k => $"ref {components[k - 1]} r{k}")}, nint rows)\n        {{\n            nint i = 0;\n");
        Indented(members, "            ", rows);
        members.Append("        }\n");
        return [$"__Block({List(components.Length, k => $"ref {add}(ref r{k}, i)")}, stop - i);", "i = stop;"];
    }

    /// <summary>
    /// A row test's block of rows that mix (RowTest; lane-kernel.md, "Shape 35") as the call that runs it: the masked
    /// words' <c>Vector&lt;T&gt;</c> loop over the rows <c>[i, stop)</c>, every row computed and selected and no vector
    /// tested, in a NoInlining method as the method's block is; the rows it leaves, less than a vector, are the next test's.
    /// </summary>
    private static string MixedRows(Kernel.Code simd, string[] components, string call, IReadOnlyList<Scoped> scope, StringBuilder members)
    {
        var loop = Tidied(VectorLoops(simd with { Whole512 = false, Skip = null }, components, call, masked: false, rows: null, split: true), fromZero: false).Single(l => l.Name == "Loop");
        string columns = string.Concat(Enumerable.Range(1, components.Length).Where(k => Names(loop.Body, $"e{k}")).Select(k =>
            $"ref {simd.Columns[k - 1]} e{k} = ref global::System.Runtime.CompilerServices.Unsafe.As<{components[k - 1]}, {simd.Columns[k - 1]}>(ref r{k});\n"));
        return BlockMethod("__Mixed", columns, loop.Body + "return i;\n", components, scope, members);
    }

    /// <summary>
    /// The NoInlining method <paramref name="name"/> of the job (<paramref name="members"/>) that runs <paramref name="body"/>
    /// over the rows <c>[i, rows)</c> of the run and returns the row after those it ran, as Execute's call of it for the rows
    /// <c>[i, stop)</c>. It takes what the body names of Execute's scope.
    /// </summary>
    private static string BlockMethod(string name, string columns, string body, string[] components, IReadOnlyList<Scoped> scope, StringBuilder members)
    {
        var names = new List<Scoped> { new("entities", "in global::EasyEcs.EntitySpan entities", "in entities") };
        for (int k = 1; k <= components.Length; k++) names.Add(new($"r{k}", $"ref {components[k - 1]} r{k}", $"ref r{k}"));
        names.Add(new("rows", "nint rows", "stop"));
        names.Add(new("i", "nint i", "i"));
        names.AddRange(scope);
        var used = Used(body, names);
        members.Append("\n        [global::System.Runtime.CompilerServices.MethodImpl(global::System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]\n");
        members.Append($"        private nint {name}({string.Join(", ", used.Select(u => u.Parameter))})\n        {{\n");
        Indented(members, "            ", columns + body);
        members.Append("        }\n");
        return $"{name}({string.Join(", ", used.Select(u => u.Argument))})";
    }

    /// <summary>The hardware of AVX-512's masked stores (Interleaved.StoreSelected: Kernel.FlatCode.Selected512).</summary>
    private const string Avx512 = "global::System.Runtime.Intrinsics.X86.Avx512F.IsSupported";

    /// <summary>
    /// A WithAny / ChangedAny / RemovedAny set as calls of at most 9 components each (calls join one set): a set of one
    /// (several attributes naming the same type) names it twice.
    /// </summary>
    private static IEnumerable<string> AnyCalls(string kind, EquatableArray<string> types, string arguments)
    {
        const int max = 9;
        for (int at = 0; at < types.Length; at += max)
        {
            var call = types.Skip(at).Take(max).ToList();
            if (call.Count == 1) call.Add(call[0]);
            yield return $".{kind}<{string.Join(", ", call)}>{arguments}";
        }
    }

    // ---------------- models (equatable, symbol-free) ----------------

    /// <param name="FullName">The type as C# names it (<c>global::Ns.Outer.Inner</c>).</param>
    /// <param name="MetadataName">The type as the runtime names it (<c>Ns.Outer+Inner</c>), for UnsafeAccessorType.</param>
    /// <param name="IsVisible">Generated code can name the type (it and its containing types are internal or public).</param>
    /// <param name="IsSystem">An [EcsSystem] ref struct the generator writes code for (<see cref="Symbols.GeneratesSystem"/>).</param>
    /// <param name="AccessorType">MetadataName closed over the generated class's type parameters (<c>Ns.Regen`1[[!0]]</c>).</param>
    /// <param name="TypeParameters">The type parameters of the type and its containing types (<c>&lt;T&gt;</c>), or "".</param>
    /// <param name="Definition">The generic definition as <c>typeof</c> names it (<c>global::Ns.Regen&lt;&gt;</c>), or "".</param>
    private sealed record OwnerModel(string Namespace, string FullName, string MetadataName, string FlatName, string HintName,
        bool IsVisible, bool IsPublic, bool IsSystem, string AccessorType, string TypeParameters,
        string Constraints, string Definition, int Arity)
    {
        /// <summary>
        /// The owner parameter of an UnsafeAccessor of the type's static methods: a system by its type (UnsafeAccessorType
        /// takes no value type), any other type by name (private types too).
        /// </summary>
        public string AccessorParameter => IsSystem ? FullName : $"[global::System.Runtime.CompilerServices.UnsafeAccessorType(\"{AccessorType}\")] object";

        /// <summary>The value an accessor call passes for the owner (ignored by a static method).</summary>
        public string AccessorArgument => IsSystem ? "default" : "null";

        public static OwnerModel From(INamedTypeSymbol type)
        {
            string ns = type.ContainingNamespace.IsGlobalNamespace ? "" : type.ContainingNamespace.ToDisplayString();
            var levels = new List<INamedTypeSymbol>();
            for (var t = type; t != null; t = t.ContainingType) levels.Insert(0, t);
            var typeParameters = Symbols.ChainTypeParameters(type);
            string metadata = (ns.Length > 0 ? ns + "." : "") + string.Join("+", levels.Select(t => t.MetadataName));
            string accessor = typeParameters.Count == 0 ? metadata
                : metadata + "[" + string.Join(",", typeParameters.Select((_, i) => $"[!{i}]")) + "]";
            string definition = typeParameters.Count == 0 ? ""
                : "global::" + (ns.Length > 0 ? ns + "." : "") + string.Join(".", levels.Select(t => t.Arity == 0 ? t.Name : $"{t.Name}<{new string(',', t.Arity - 1)}>"));
            bool isPublic = true;
            for (var t = type; t != null; t = t.ContainingType) isPublic &= t.DeclaredAccessibility == Accessibility.Public;
            return new OwnerModel(ns, type.ToDisplayString(Symbols.Fqn), metadata, Symbols.FlatName(type), Symbols.HintName(type),
                Symbols.IsVisible(type), isPublic, Symbols.GeneratesSystem(type), accessor,
                Symbols.TypeParameterList(typeParameters), Symbols.Constraints(typeParameters), definition, typeParameters.Count);
        }
    }

    /// <param name="Type">The component, singleton or value type (a span's or Maybe's element).</param>
    /// <param name="RefKind">"ref" or "in" ("" for a context parameter passed by value).</param>
    /// <param name="Declared">The parameter as declared, with its modifier (<c>in global::Health</c>), for the accessor.</param>
    /// <param name="Tracked">A Maybe's or Mut's element tracks changes (a write through it is stamped).</param>
    /// <param name="Key">A Lookup's index key type when its index is built before the pass (<see cref="Symbols.LookupKey"/>), else "".</param>
    /// <param name="Cell">A Tile's cell type, else "".</param>
    /// <param name="Grid">A Tile's tile component (its key is <paramref name="Key"/>), else "".</param>
    /// <param name="Fields">A view's component fields, in declaration order (empty for any other parameter).</param>
    /// <param name="Accumulates">A Reduce&lt;T&gt; of a singleton declared [Accumulate]: the pass's result is combined into the world's value.</param>
    /// <param name="Shape">A Tile's shape (its grid's component, or Ground&lt;T&gt; of it), else "".</param>
    /// <param name="Colors">
    /// A stepping tile's (<c>ref Tile</c>) colors: "" for Jacobi; for [GaussSeidel], the parity of the key's sum and
    /// the bits of its fields' parities, as expressions over <c>key</c>, then the field count ("sum;bits;n").
    /// </param>
    /// <param name="Sweeps">[GaussSeidel(MaxSweeps = N)]'s N.</param>
    /// <param name="Sleeps">A stepping tile's pass lets tiles sleep: the method reads nothing whose change the pass cannot see.</param>
    /// <param name="Light">A singleton of at most four values: the JIT holds a copy of it in registers (<see cref="HeldPerRun"/>).</param>
    /// <param name="Wakes">What else wakes a stepping tile: "cells:T" (another tile of the grid, its buffer of T) or "component:T" (a tracked component of the entity).</param>
    private sealed record ParamModel(Symbols.ParamKind Kind, string Type, string RefKind, string Name, string Declared, bool Tracked = false, string Key = "",
        string Cell = "", string Grid = "", EquatableArray<ViewFieldModel> Fields = default, bool Accumulates = false, string Shape = "",
        string Colors = "", int Sweeps = 0, bool Sleeps = false, EquatableArray<string> Wakes = default, bool Woken = false, bool Pooled = false,
        bool Light = false);

    /// <summary>A view's component field: its name, its component, and "ref" (written) or "in" (read).</summary>
    /// <summary>A view's field: its name, component, and how the job sets it: "ref", "in" (ref readonly) or "mut" (a Mut&lt;T&gt;).</summary>
    private sealed record ViewFieldModel(string Name, string Type, string Access);

    /// <summary>A view parameter (of a [ForEach] method or a lambda pass): its type and its fields as the job sets them.</summary>
    private static ParamModel ViewParameter(IParameterSymbol p, string declared) =>
        new(Symbols.ParamKind.View, p.Type.ToDisplayString(Symbols.Fqn), "", p.Name, declared,
            Fields: new EquatableArray<ViewFieldModel>(Views.Fields((INamedTypeSymbol)p.Type)
                .Select(f => new ViewFieldModel(Escape(f.Symbol.Name), f.Component.ToDisplayString(Symbols.Fqn), f.Mut ? "mut" : f.Writes ? "ref" : "in")).ToArray()));

    /// <param name="Stable">
    /// The method cannot make structural changes: it is static, takes no <c>World</c>, and uses its <c>Entity</c>
    /// parameter (if any) only to read (<see cref="ReadOnlyEntityMembers"/>). Its job gets INoStructuralChanges.
    /// </param>
    /// <param name="Parallel">[ForEach(Parallel = true)] on a method that can run on several threads (ForEachParallel).</param>
    private sealed record ForEachModel(OwnerModel Owner, string Name, bool IsStatic, bool Stable, bool Parallel, int Order,
        EquatableArray<string> Query, EquatableArray<ParamModel> Parameters, EquatableArray<string> With,
        EquatableArray<string> Without, EquatableArray<string> WithAny, EquatableArray<string> Changed,
        EquatableArray<string> Removed, EquatableArray<string> ChangedAny, EquatableArray<string> RemovedAny, string Returns, string TypeParameters, string Constraints,
        EquatableArray<string> TypeParameterNames, bool PublicEntry)
    {
        /// <summary>The World method that runs the job.</summary>
        public string ForEach => Loop + (Parallel ? "Parallel" : "");

        public bool HasFilter => With.Length + Without.Length + WithAny.Length > 0 || Since;

        /// <summary>A stepping tile whose sleeping pass may walk only the tiles that woke (its job is an ITileStep).</summary>
        public bool WalksWoken => Steps >= 0 && Parameters[Steps].Woken && Loop == "ForEachEntity" && !IsChaseTwin;

        /// <summary>Filters rows by change tick ([Changed&lt;T&gt;] / [Removed&lt;T&gt;] / [ChangedAny&lt;…&gt;] / [RemovedAny&lt;…&gt;]).</summary>
        public bool Since => Changed.Length + Removed.Length + ChangedAny.Length + RemovedAny.Length > 0;

        /// <summary>[ForEach(Slices = N)]: visits one of N slices of its rows per run (1: all of them).</summary>
        public int Slices { get; init; } = 1;

        /// <summary>[ForEach(Parallel = true, ChunkSize = N)]: the rows a thread takes at a time (0: chosen by the runtime).</summary>
        public int ChunkSize { get; init; }

        /// <summary>
        /// [ForEach(MaxRows = N)]: the rows it runs on at most per run, collected first and run outside the walk
        /// (World.ForEachCollected, its components copies); 0: every row, in one walk.
        /// </summary>
        public int MaxRows { get; init; }

        /// <summary>The chunkSize argument of a parallel call that sets it, else nothing.</summary>
        public string Chunks => Parallel && ChunkSize > 0 ? $", chunkSize: {ChunkSize}" : "";

        /// <summary>Uses its Entity parameters (if any) only as identities (<see cref="Symbols.OnlyIdentifies"/>).</summary>
        public bool Identifies { get; init; }

        /// <summary>[EntityMethod]: the job runs on one entity (entity.Run), from an entry point that takes it.</summary>
        public bool One { get; init; }

        /// <summary>A lambda pass over an EntityList: its job runs on the list's entities, one by one (EntityList.ForEach).</summary>
        public bool Listed { get; init; }

        /// <summary>[Consume]: the entities the pass visits are destroyed.</summary>
        public bool Consume { get; init; }

        /// <summary>[Drain]: the record type it handles (its first parameter's), else "".</summary>
        public string Record { get; init; } = "";

        /// <summary>
        /// [Consume] after the pass, with one DestroyAll of its filter: a method that makes no structural change (or a
        /// batch method, which cannot) leaves the set of matching rows as it found it, so those rows are the ones it visited.
        /// </summary>
        public bool ConsumesInBulk => Consume && (Stable || IsBatch) && MaxRows == 0; // a budget leaves rows a DestroyAll would take

        /// <summary>[Consume] of a method that may change structure: each entity is destroyed after its row.</summary>
        public bool ConsumesEach => Consume && !ConsumesInBulk;

        /// <summary>The filter argument of a sliced method: its filter (or none) cut to slice <paramref name="slice"/>.</summary>
        public string Sliced(string filter, string slice) =>
            $", {filter}.Slice({slice}, {Slices})";

        /// <summary>The queried component types, as type arguments of World.ForEach / IForEach.</summary>
        public string ComponentTypes => string.Join(", ", Query);

        /// <summary>Runs per entity with its handle: it takes the Entity, a Maybe looked up through it, a Mut that stamps through it, or a Tile of it.</summary>
        public bool TakesEntity => One || ConsumesEach || MaxRows > 0 || Parameters.Any(p => p.Kind is Symbols.ParamKind.Entity or Symbols.ParamKind.Optional or Symbols.ParamKind.Mutable or Symbols.ParamKind.Tile)
            || Stamps;

        /// <summary>A view parameter with a Mut&lt;T&gt; field: it stamps the rows it writes, as a Mut parameter does.</summary>
        private bool Stamps => Parameters.Any(p => p.Kind == Symbols.ParamKind.View && p.Fields.Any(f => f.Access == "mut"));

        public bool TakesWorld => Parameters.Any(p => p.Kind == Symbols.ParamKind.World);

        /// <summary>The first Tile parameter of its grid (whose neighbors and index its fields hold): parameter <paramref name="i"/> is one.</summary>
        public bool FirstOfGrid(int i) => Parameters[i].Kind == Symbols.ParamKind.Tile && GridOf(i) == i;

        /// <summary>The first Tile parameter of the grid of Tile parameter <paramref name="i"/>.</summary>
        public int GridOf(int i)
        {
            for (int j = 0; j < i; j++)
                if (Parameters[j].Kind == Symbols.ParamKind.Tile && Parameters[j].Grid == Parameters[i].Grid && Parameters[j].Shape == Parameters[i].Shape) return j;
            return i;
        }

        /// <summary>The stepping tile parameter (<c>ref Tile</c>), or -1.</summary>
        public int Steps
        {
            get
            {
                for (int i = 0; i < Parameters.Length; i++)
                    if (Parameters[i] is { Kind: Symbols.ParamKind.Tile, RefKind: "ref" }) return i;
                return -1;
            }
        }

        /// <summary>The job holds the World: the method takes it, or a Lookup reads through it.</summary>
        public bool NeedsWorld => Parameters.Any(p => p.Kind is Symbols.ParamKind.World or Symbols.ParamKind.Lookup);

        /// <summary>The World loop (and, with an I, the job interface) the method runs as.</summary>
        public string Loop => Simd != null ? "ForEachMasked" : IsBatch ? "ForEachBatch" : TakesEntity ? "ForEachEntity" : "ForEach";

        /// <summary>Takes component spans, or runs per row inside runs of rows: World.ForEachBatch.</summary>
        public bool IsBatch => Parameters.Any(p => p.Kind == Symbols.ParamKind.ComponentSpan) || Runs || Simd != null;

        /// <summary>The method's vector loop (<see cref="Kernel"/>), or null: it runs one row at a time.</summary>
        public Kernel.Code? Simd { get; init; }

        /// <summary>Why it runs one row at a time (Kernel.Vectorize's reason, EECS055's), when it does.</summary>
        public string Scalar { get; init; } = "";

        /// <summary>
        /// A pair method ([Neighbor] parameters): its job runs per pair of rows within the cutoff its body tests
        /// (SystemGenerator.Pairs.cs), with its own vector loop; null for any other method (and for a system's method
        /// until its implementation stage puts it in: <see cref="LoopModel"/>).
        /// </summary>
        public PairModel? Pair { get; init; }

        /// <summary>
        /// The method's loops over spans (Kernel.Loops.cs): the body copied with their vector forms, which the generated
        /// file runs in place of the method itself, and a line per loop; null when it has none.
        /// </summary>
        public ElementCode? Elements { get; init; }

        /// <summary>
        /// Its reads of other entities at ids its rows hold (<see cref="Generator.Chases"/>). Without a
        /// vector loop, a pass past the cache of its form (ChaseGate) runs its twin job (<see cref="IsChaseTwin"/>), which walks
        /// runs of rows and prefetches them <see cref="ChaseDistance"/> rows ahead; any other pass runs today's job.
        /// </summary>
        public EquatableArray<Chase> Chases { get; init; } = new([]);

        /// <summary>
        /// Has a twin job prefetching its chases: no vector loop and some chase (<see cref="Chases"/>). In parallel the twin
        /// is a batch job over each chunk's runs of rows (ForEachBatchParallel, the same chunks as ForEachParallel's), so
        /// only a method a parallel batch job can run (no Maybe, Mut or view Mut, as <see cref="Runs"/>).
        /// </summary>
        public bool HasChaseTwin => Simd == null && !One && MaxRows == 0 && Chases.Length > 0 && (!Parallel || ParallelRuns);

        /// <summary>A parallel job can run it over runs of rows: it takes no Maybe, Mut or view Mut (stamped through the entity).</summary>
        private bool ParallelRuns => !Parameters.Any(p => p.Kind is Symbols.ParamKind.Optional or Symbols.ParamKind.Mutable) && !Stamps;

        /// <summary>
        /// This is the twin (<c>Job{i}Chases</c>): a job over runs of rows prefetching the chases, run only by a pass
        /// whose call site found it past the cache of its form (ChaseGate, once per pass).
        /// </summary>
        public bool IsChaseTwin { get; init; }

        /// <summary>
        /// How many rows ahead of the row it runs the row form prefetches a chase's row (its record twice as far: the
        /// record must be in cache before the row's address is known): 8, the best distance of the screen
        /// (LookupChaseDistanceBenchmark at 1M and 16M entities).
        /// </summary>
        public const int ChaseDistance = 8;

        /// <summary>
        /// The vector loop prefetches for Lookup parameter <paramref name="i"/> (<see cref="Kernel.Code.Prefetched"/>): the
        /// job's field <c>f{i}</c> says, once per pass, whether the pass is past the last-level cache
        /// (<c>Lookup&lt;T&gt;.PrefetchesPastLastLevel</c>).
        /// </summary>
        public bool Prefetches(int i) => Simd is { } simd && simd.Prefetched.Contains(i);

        /// <summary>
        /// One line on the loop the method got (SystemInfo.Loops): "vector" with its forms (flat, interleaved fields,
        /// masked words, parallel chunks, a cold branch), or "scalar" and why.
        /// </summary>
        public string Describe()
        {
            if (Pair != null) return Pair.Describe(Name);
            if (Record.Length > 0) return $"{Name}: the records of Emitted<{Record.Replace("global::", "")}>, in order, then cleared";
            if (MaxRows > 0) return $"{Name}: at most {MaxRows} rows per run, collected first, then run one by one outside the walk";
            if (Elements is { Cells: true } cells) return $"{Name}: a tile per entity; {cells.Loops[0]}";
            if (Simd is not { } simd) return $"{Name}: scalar ({(Scalar.Length > 0 ? Scalar : "not a vector kernel")}){(HasChaseTwin ? ", lookups prefetched past the cache" : "")}"
                + (Elements is { } elements ? string.Concat(elements.Loops.Select(l => "; " + l)) : "");
            var lanes = LaneStepOf(simd);
            var parts = new List<string>
            {
                lanes == null ? $"vector (Vector512 or Vector<{simd.Lane}>)"
                : lanes.SumsFloats ? $"vector (lane kernel: Vector512, Vector<{simd.Lane}>'s width)" // a float sum's order
                : lanes.Interleaves ? "vector (lane kernel: Vector512, Vector256, Vector128 on ARM64)" // Interleaved's widths
                : "vector (lane kernel: Vector512, Vector256, Vector128)",
            };
            if (simd.Flat is { Selected512: true }) parts[0] = "vector (Vector512 only: AVX-512's masked stores)";
            if (simd.Records512) parts[0] = "vector (Vector512 only: records of several 8-byte fields)";
            if (simd.Whole512) parts[0] = $"vector (whole runs Vector512{(simd.RowTest != null ? " or rows compared in Vector256" : "")}, masked words Vector512 or Vector<{simd.Lane}>)";
            if (simd.Flat != null) parts.Add("flat");
            else if (simd.Interleaves) parts.Add("interleaved fields");
            if (simd.Wide != null)
            {
                var bits = new List<string>();
                if (simd.Wide256) bits.Add("256");
                if (simd.Wide128) bits.Add("128");
                var widths = new List<string>();
                if (simd.Wide512) widths.Add("Vector512");
                if (bits.Count > 0) widths.Add($"Vector<{simd.Lane}> of {string.Join(" or ", bits)} bits");
                parts[0] = $"vector ({string.Join(" or ", widths)}{(widths.Count == 1 && bits.Count < 2 ? " only" : "")})";
                parts.Add(simd.Wide512 || simd.Wide256 ? simd.Wide128 ? "wide component (permutes, table lookups)" : "wide component (permutes)" : "wide component (table lookups)");
            }
            if (simd.Gathers) parts.Add("gathers (Lookup<T>)");
            if (simd.Draws) parts.Add("EntityRandom draws (vectors of 256 bits and up)");
            if (simd.Prefetched.Length > 0) parts.Add("lookups prefetched past the last-level cache");
            if (simd.Streams) parts.Add("write-only columns streamed past the last-level cache");
            if (Parallel) parts.Add("in parallel chunks");
            parts.Add((simd.FlatOnly || simd.MaskedScalar) && !MaskedFlat(simd) ? "masked words scalar" : "masked words vector");
            if (simd.Cold != null) parts.Add($"cold branch ({simd.Cold})");
            foreach (var write in simd.StructuralChanges) parts.Add($"{write.Replace("global::", "")} after the pass, on the rows it marks{(write == "Destroy" ? " (row by row where a destroy may take another row of the pass with it)" : "")}");
            if (simd.VectorTail) parts.Add("last rows through a copy");
            return $"{Name}: {string.Join(", ", parts)}";
        }

        /// <summary>
        /// Takes a Scratch and its body loops or calls: the row loop calls it instead of inlining it. Profile-guided
        /// inlining takes such a method into the row loop (a Scratch argument makes it look cheap to inline), where its
        /// own loop shares the callee-saved registers with the row loop's refs and the scratch box, runs out of them and
        /// keeps its counters on the stack: 30-40% slower than the same method behind a call. A method without a loop or
        /// a call is too small to spill and pays more for a call than it saves (a counter: 10-50%), so it stays inlined.
        /// </summary>
        public bool OutOfLine { get; init; }

        /// <summary>What pass fusion knows of a system's method (<see cref="Generator.Fusion"/>); null outside a system.</summary>
        public FusionSide? Fusion { get; init; }

        /// <summary>
        /// The caller's values by ref may lie in memory no run can test for (<see cref="Symbols.Unlocated"/>,
        /// <see cref="BodyMemory.Unlocated"/>): the job runs the method through the refs themselves, not through a run's copies.
        /// </summary>
        public bool Direct { get; init; }

        /// <summary>A caller's value by ref and a parameter whose memory it may lie in (<see cref="Symbols.MayShareMemory"/>).</summary>
        public EquatableArray<(int Value, int Of)> Shared { get; init; } = new([]);

        /// <summary>A caller's value by ref and the static memory its rows read that it may lie in, with the accessors that reach it (<see cref="BodyMemory"/>).</summary>
        public EquatableArray<BodyMemory.Read> Statics { get; init; } = new([]);

        public string StaticAccessors { get; init; } = "";

        /// <summary>
        /// Changes no structure (on one thread) and takes a Maybe, a Mut, a Reduce or a caller's value by ref: its job walks
        /// runs of rows, finding each optional column once per run (a presence bit per row), stamping a Mut's writes by row
        /// (no entity lookup) and keeping partial results and the caller's values in locals for the run. In parallel, a
        /// method that reduces (and takes no Maybe or Mut) runs the same way, a chunk's runs at a time
        /// (ForEachBatchParallel): its partial results stay in registers instead of a load and a store per row.
        /// </summary>
        public bool Runs => !One && !Listed && MaxRows == 0 && Stable && !Parameters.Any(p => p.Kind == Symbols.ParamKind.ComponentSpan) && (Parallel
            ? (Parameters.Any(p => p.Kind == Symbols.ParamKind.Reduction) || IsChaseTwin) && ParallelRuns
            : Parameters.Any(p => p.Kind is Symbols.ParamKind.Optional or Symbols.ParamKind.Mutable or Symbols.ParamKind.Reduction || p is { Kind: Symbols.ParamKind.Context, RefKind: "ref" }) || Stamps
                || IsChaseTwin); // the rows ahead of the row it runs: their chases prefetched

        /// <summary>
        /// The method as its declaration says (signature, attributes, parameter kinds, owner): no body is read, so what
        /// a body decides keeps its default here (stable, parallel, identities, a Lookup's key, chases, the vector loop,
        /// the pair job, out of line, fusion) until <see cref="WithBody"/> puts it in, in implementation output.
        /// </summary>
        public static ForEachModel? Declare(IMethodSymbol method, Compilation compilation, System.Threading.CancellationToken ct)
        {
            if (!Symbols.IsValidForEach(method)) return null;
            ct.ThrowIfCancellationRequested();

            // Spans are modeled as their element type: Span<T> writes T, ReadOnlySpan<T> reads it.
            bool outside = Symbols.IsRunner(method);
            string record = Symbols.IsDrain(method) ? Symbols.RecordType(method)!.ToDisplayString(Symbols.Fqn) : "";
            var parameters = method.Parameters.Select((p, at) =>
            {
                string declared = (p.RefKind switch { RefKind.Ref => "ref ", RefKind.In => "in ", RefKind.RefReadOnlyParameter => "ref readonly ", RefKind.Out => "out ", _ => "" })
                    + p.Type.ToDisplayString(Symbols.Fqn);
                if (at == 0 && record.Length > 0) return new ParamModel(Symbols.ParamKind.Record, record, "in", p.Name, declared);
                return Symbols.Classify(p, outside) switch
                {
                    Symbols.ParamKind.ComponentSpan => new ParamModel(Symbols.ParamKind.ComponentSpan,
                        Symbols.SpanElement(p.Type)!.ToDisplayString(Symbols.Fqn),
                        Symbols.Named(((INamedTypeSymbol)p.Type).ConstructedFrom, "System.Span<T>") ? "ref" : "in", p.Name, declared),
                    Symbols.ParamKind.Optional => new ParamModel(Symbols.ParamKind.Optional, // Maybe<T> writes, ReadOnlyMaybe<T> reads (EECS025 says when a Maybe only reads)
                        Symbols.MaybeElement(p.Type)!.ToDisplayString(Symbols.Fqn), Symbols.IsReadOnlyMaybe(p.Type) ? "in" : "ref", p.Name, declared,
                        Symbols.Implements(Symbols.MaybeElement(p.Type)!, Symbols.TrackChanges)),
                    Symbols.ParamKind.Mutable => new ParamModel(Symbols.ParamKind.Mutable, // a write: the scheduler sees its writer
                        Symbols.MutOf(p)!.ToDisplayString(Symbols.Fqn), "ref", p.Name, declared,
                        Symbols.Implements(Symbols.MutOf(p)!, Symbols.TrackChanges)),
                    Symbols.ParamKind.Reduction => new ParamModel(Symbols.ParamKind.Reduction, // a write of the singleton, once per pass
                        Symbols.ReduceElement(p.Type)!.ToDisplayString(Symbols.Fqn), "ref", p.Name, declared, Accumulates: Symbols.Accumulates(Symbols.ReduceElement(p.Type)!)),
                    Symbols.ParamKind.Scratch => new ParamModel(Symbols.ParamKind.Scratch, Symbols.ScratchElement(p.Type)!.ToDisplayString(Symbols.Fqn), "", p.Name, declared),
                    Symbols.ParamKind.Emit => new ParamModel(Symbols.ParamKind.Emit, // a write of Emitted<T>, once per pass
                        Symbols.EmitElement(p.Type)!.ToDisplayString(Symbols.Fqn), "ref", p.Name, declared),
                    Symbols.ParamKind.Lookup => new ParamModel(Symbols.ParamKind.Lookup, Symbols.LookupElement(p.Type)!.ToDisplayString(Symbols.Fqn), "in", p.Name, declared), // its Key: BodyModel
                    Symbols.ParamKind.Tile => TileModel(p, declared),
                    Symbols.ParamKind.View => ViewParameter(p, declared),
                    Symbols.ParamKind.Context => new ParamModel(Symbols.ParamKind.Context, p.Type.ToDisplayString(Symbols.Fqn),
                        p.RefKind switch { RefKind.Ref => "ref", RefKind.In => "in", _ => "" }, p.Name, declared),
                    var kind => new ParamModel(kind, p.Type.ToDisplayString(Symbols.Fqn), p.RefKind == RefKind.Ref ? "ref" : "in", p.Name, declared, Light: kind == Symbols.ParamKind.Singleton && Values(p.Type) <= 4),
                };
            }).ToArray();
            parameters = Sleeping(method, parameters); // a stepping tile: whether its tiles may sleep, and what wakes them
            var with = new List<string>();
            var without = new List<string>();
            var withAny = new List<string>();
            var changed = new List<string>();
            var removed = new List<string>();
            var changedAny = new List<string>();
            var removedAny = new List<string>();
            void Add(Symbols.FilterKind kind, ITypeSymbol filtered)
            {
                // every [ChangedAny<..>] / [RemovedAny<..>] of a method joins its one set
                var list = kind switch
                {
                    Symbols.FilterKind.With => with, Symbols.FilterKind.Without => without, Symbols.FilterKind.WithAny => withAny,
                    Symbols.FilterKind.Changed => changed, Symbols.FilterKind.Removed => removed,
                    Symbols.FilterKind.ChangedAny => changedAny, _ => removedAny,
                };
                string type = filtered.ToDisplayString(Symbols.Fqn);
                if (!list.Contains(type)) list.Add(type);
            }

            if (record.Length == 0) foreach (var (kind, type, _) in Symbols.AttributeFilters(method)) Add(kind, type);
            // A Tile reads the entity's cells and tile component: the rows must have both.
            foreach (var p in method.Parameters)
                if (Symbols.TileElements(p.Type) is { } tile && Symbols.Classify(p) == Symbols.ParamKind.Tile)
                {
                    Add(Symbols.FilterKind.With, tile.Grid);
                    if (compilation.GetTypeByMetadataName("EasyEcs.DynamicBuffer`1") is { } buffer) Add(Symbols.FilterKind.With, buffer.Construct(tile.Cell));
                }

            var query = parameters.Where(p => p.Kind is Symbols.ParamKind.Component or Symbols.ParamKind.ComponentSpan or Symbols.ParamKind.Mutable)
                .Select(p => p.Type).ToList();
            // A view's components follow the component parameters' (the columns of its vector loop's desugared method, too).
            query.AddRange(parameters.Where(p => p.Kind == Symbols.ParamKind.View).SelectMany(p => p.Fields.Select(f => f.Type)));
            // No component parameter: the first [With<T>] (else [Changed<T>]) becomes the queried component (passed to the
            // job, not the method).
            if (query.Count == 0 && record.Length == 0)
            {
                if (with.Count == 0) query.Add(changed[0]); // the [Changed<T>] filter keeps its T: it also filters rows
                else
                {
                    query.Add(with[0]);
                    with.RemoveAt(0);
                }
            }
            // The system group's filters ([Without<Inactive>] public struct Gameplay : ISystemGroup, ISystemGroupWith<T> /
            // ISystemGroupWithout<T>) join every method's (after the queried component is chosen: a group's [With<T>] only filters).
            if (record.Length == 0) foreach (var (kind, type, _, _) in Symbols.GroupFilters(method)) Add(kind, type);
            if (query.Count > 0) with.RemoveAll(query.Contains); // a group's [With<T>] (or a Tile's) the method already queries

            // Declaration order by member index: a text position would change (and re-emit the file) on any edit above it.
            int order = method.ContainingType.GetMembers().IndexOf(method);
            return new ForEachModel(OwnerModel.From(method.ContainingType), method.Name, method.IsStatic, false, false, order,
                new EquatableArray<string>(query.ToArray()),
                new EquatableArray<ParamModel>(parameters), new EquatableArray<string>(with.ToArray()),
                new EquatableArray<string>(without.ToArray()), new EquatableArray<string>(withAny.ToArray()),
                new EquatableArray<string>(changed.ToArray()), new EquatableArray<string>(removed.ToArray()),
                new EquatableArray<string>(changedAny.ToArray()), new EquatableArray<string>(removedAny.ToArray()),
                (method.ReturnsByRef ? "ref " : method.ReturnsByRefReadonly ? "ref readonly " : "")
                    + (method.ReturnsVoid ? "void" : method.ReturnType.ToDisplayString(Symbols.Fqn)),
                Symbols.TypeParameterList(method.TypeParameters), Symbols.Constraints(method.TypeParameters),
                new EquatableArray<string>(method.TypeParameters.Select(t => t.Name).ToArray()),
                // A public entry point names only public types: its context parameters' and its constraints'.
                method.Parameters.Where(p => Symbols.Classify(p, outside) == Symbols.ParamKind.Context).All(p => Symbols.IsPublic(p.Type))
                    && method.TypeParameters.SelectMany(t => t.ConstraintTypes).All(Symbols.IsPublic)) {
                    Slices = Symbols.Slices(method), ChunkSize = Symbols.ChunkSize(method), MaxRows = Symbols.MaxRows(method),
                    One = Symbols.IsEntityMethod(method), Consume = Symbols.IsConsume(method), Record = record,
                    Shared = new(Symbols.MayShareMemory(method, outside).ToArray()), Direct = Symbols.Unlocated(method, outside) != null,
                };
        }

        /// <summary>The method with what its body decides (<see cref="BodyModel"/>) put in.</summary>
        public ForEachModel WithBody(BodyModel body)
        {
            var parameters = Parameters.ToArray();
            for (int i = 0; i < parameters.Length && i < body.Keys.Length; i++)
                if (body.Keys[i].Length > 0) parameters[i] = parameters[i] with { Key = body.Keys[i] };
            return this with
            {
                Stable = body.Stable, Parallel = body.Parallel, Identifies = body.Identifies, Parameters = new EquatableArray<ParamModel>(parameters),
                Simd = body.Simd, Scalar = body.Scalar, Pair = body.Pair, Chases = Usable(body.Chases, parameters), OutOfLine = body.OutOfLine,
                Fusion = body.Fusion, Elements = body.Elements, Statics = body.Statics, StaticAccessors = body.StaticAccessors,
                Direct = Direct || body.Unlocated,
            };
        }

        /// <summary>
        /// The chases a twin job can prefetch: a probe's index must be the one the job holds (its Lookup is keyed, so the
        /// index is built before the pass).
        /// </summary>
        public static EquatableArray<Chase> Usable(EquatableArray<Chase> chases, ParamModel[] parameters) =>
            new(chases.Where(c => c.Kind != ChaseKind.Probe || parameters[c.Lookup].Key.Length > 0).ToArray());

        /// <summary>
        /// The vector loop of a [ForEach] method (Kernel.Vectorize, its helpers inlined), with the job fields its uniform
        /// values are read from, or null with the reason it runs one row at a time.
        /// </summary>
        public static Kernel.Code? VectorLoop(IMethodSymbol method, MethodDeclarationSyntax syntax, SemanticModel model, bool parallel,
            System.Threading.CancellationToken ct, out string? scalar)
        {
            return Kernel.Vectorize(method, syntax, model, parallel ? static (i, kind) => kind switch
            {
                Symbols.ParamKind.Singleton => $"s{i}.Value", // a parallel job's SingletonRef
                Symbols.ParamKind.Reduction => $"l{i}",
                _ => $"x{i}",
            } : static (i, kind) => kind switch
            {
                Symbols.ParamKind.Singleton => $"s{i}",
                Symbols.ParamKind.Reduction => $"l{i}", // the run's partial result, a local of the batch job
                _ => $"x{i}",
            }, ct, out scalar);
        }

        /// <summary>The body has a loop or a call (syntax only: a call's target is not resolved).</summary>
        public static bool LoopsOrCalls(MethodDeclarationSyntax syntax) =>
            ((SyntaxNode?)syntax.Body ?? syntax.ExpressionBody)?.DescendantNodes().Any(static n => n is ForStatementSyntax
                or ForEachStatementSyntax or ForEachVariableStatementSyntax or WhileStatementSyntax or DoStatementSyntax
                or InvocationExpressionSyntax) == true;
    }


    private static ParamModel TileModel(IParameterSymbol p, string declared)
    {
        var (cell, shape, grid) = Symbols.TileElements(p.Type)!.Value;
        string cellName = cell.ToDisplayString(Symbols.Fqn);
        var key = Symbols.TileKey(grid)!;
        var method = (IMethodSymbol)p.ContainingSymbol;
        bool steps = Symbols.IsSteppingTile(p);
        string colors = "";
        if (steps && Symbols.IsGaussSeidel(method) && Symbols.KeyParities(key, "key") is { Count: > 0 } parities)
        {
            var bits = new List<string>();
            for (int i = 0; i < parities.Count; i++) bits.Add($"(((int)({parities[i]}) & 1) << {i})");
            colors = $"(int)({string.Join(" + ", parities)}) & 1;{string.Join(" | ", bits)};{parities.Count}";
        }
        return new ParamModel(Symbols.ParamKind.Tile, $"global::EasyEcs.DynamicBuffer<{cellName}>", steps ? "ref" : "in", p.Name, declared,
            Key: key.ToDisplayString(Symbols.Fqn), Cell: cellName, Grid: grid.ToDisplayString(Symbols.Fqn), Shape: shape.ToDisplayString(Symbols.Fqn),
            Colors: colors, Sweeps: steps ? Symbols.MaxSweeps(method) : 0,
            Pooled: !Symbols.ContainsTypeParameter(cell) && !Symbols.ContainsTypeParameter(shape));
    }

    /// <summary>
    /// A stepping tile's pass may let its tiles sleep when the method reads nothing else whose change it cannot see: its
    /// other parameters are tiles of the same grid (their cells' changes wake), the entity, a Scratch, and components of
    /// the entity that track changes (theirs wake it). The parameters, the stepping tile's model carrying the verdict.
    /// </summary>
    private static ParamModel[] Sleeping(IMethodSymbol method, ParamModel[] parameters)
    {
        int stepping = -1;
        for (int i = 0; i < parameters.Length; i++)
            if (parameters[i] is { Kind: Symbols.ParamKind.Tile, RefKind: "ref" }) { stepping = i; break; }
        if (stepping < 0) return parameters;
        var tile = parameters[stepping];
        var wakes = new List<string>();
        bool sleeps = true;
        for (int i = 0; i < parameters.Length && sleeps; i++)
        {
            if (i == stepping) continue;
            var p = parameters[i];
            switch (p.Kind)
            {
                case Symbols.ParamKind.Entity or Symbols.ParamKind.Scratch or Symbols.ParamKind.CellStep:
                    break;
                case Symbols.ParamKind.Tile when p.Grid == tile.Grid && p.RefKind == "in":
                    if (!wakes.Contains("cells:" + p.Cell)) wakes.Add("cells:" + p.Cell);
                    break;
                case Symbols.ParamKind.Component or Symbols.ParamKind.Mutable
                    when p.Tracked || Symbols.Implements(method.Parameters[i].Type, Symbols.TrackChanges):
                    if (!wakes.Contains("component:" + p.Type)) wakes.Add("component:" + p.Type);
                    break;
                default:
                    sleeps = false;
                    break;
            }
        }
        var copy = (ParamModel[])parameters.Clone();
        // A pass that sleeps walks only the tiles that woke when its rows pass no filter but the tile's: a filter would
        // leave a woken tile out of a walk without the pass knowing it (TileSteps.StepWoken).
        bool woken = sleeps && !Symbols.AttributeFilters(method).Any() && !Symbols.GroupFilters(method).Any();
        copy[stepping] = tile with { Sleeps = sleeps, Wakes = new EquatableArray<string>(sleeps ? wakes.ToArray() : new string[0]), Woken = woken };
        return copy;
    }

    private sealed record UpdateModel(OwnerModel Owner, EquatableArray<ForEachModel> Methods)
    {
        /// <summary>The type's [EntityMethod] methods: entry points only (in a file of their own).</summary>
        public bool One { get; init; }

        /// <summary>The system's [UpdateInterval(n, Phase = p)]: n (0 without one) and p.</summary>
        public int Interval { get; init; }

        public int Phase { get; init; }

        /// <summary>The system's hooks.</summary>
        public EquatableArray<HookModel> Hooks { get; init; } = new([]);

        /// <summary>The attributes of the methods a type's passes run: [ForEach] and [Drain].</summary>
        public static readonly string[] Passes = [Symbols.ForEachAttribute, Symbols.DrainAttribute];
        private static readonly string[] ForEachAttributes = [Symbols.ForEachAttribute];
        private static readonly string[] EntityMethodAttributes = [Symbols.EntityMethodAttribute];

        /// <summary>
        /// The [ForEach] and [Drain] methods of a type that is not a system, in declaration order, built by the transform
        /// of the method that holds the type's first [ForEach] (null from every other: one model per type, without a
        /// Collect regrouping them). A type whose methods are all invalid has none.
        /// </summary>
        public static UpdateModel? Runner(GeneratorAttributeSyntaxContext ctx, System.Threading.CancellationToken ct)
        {
            var type = ((IMethodSymbol)ctx.TargetSymbol).ContainingType;
            return Symbols.IsSystem(type) ? null : Of(ctx, type, ForEachAttributes, Passes, ct);
        }

        /// <summary>
        /// The [Drain] methods of a type that is not a system and has no [ForEach] method (whose model holds them,
        /// <see cref="Runner"/>), built by the transform of the method that holds the first.
        /// </summary>
        public static UpdateModel? Records(GeneratorAttributeSyntaxContext ctx, System.Threading.CancellationToken ct)
        {
            var type = ((IMethodSymbol)ctx.TargetSymbol).ContainingType;
            return Symbols.IsSystem(type) || MethodsWith(type, ForEachAttributes).Count > 0 ? null : Of(ctx, type, Passes, Passes, ct);
        }

        /// <summary>The [EntityMethod] methods of a type (a system's too: they need no system code), as <see cref="Runner"/> builds them.</summary>
        public static UpdateModel? EntityMethods(GeneratorAttributeSyntaxContext ctx, System.Threading.CancellationToken ct) =>
            Of(ctx, ((IMethodSymbol)ctx.TargetSymbol).ContainingType, EntityMethodAttributes, EntityMethodAttributes, ct) is { } model ? model with { One = true } : null;

        /// <summary>
        /// The model of the methods of <paramref name="type"/> carrying one of <paramref name="attributes"/>, when the
        /// transform's node holds the first of <paramref name="keys"/> on the type's first method carrying one.
        /// </summary>
        private static UpdateModel? Of(GeneratorAttributeSyntaxContext ctx, INamedTypeSymbol type, string[] keys, string[] attributes, System.Threading.CancellationToken ct)
        {
            var keyed = MethodsWith(type, keys);
            if (keyed.Count == 0 || !HoldsFirst(ctx, keyed[0], keys)) return null;
            var models = Declared(MethodsWith(type, attributes), ctx.SemanticModel.Compilation, ct);
            return models.Length == 0 ? null : new UpdateModel(OwnerModel.From(type), new EquatableArray<ForEachModel>(models));
        }

        /// <summary>The methods of <paramref name="type"/> carrying one of <paramref name="attributes"/>, in declaration order.</summary>
        public static List<IMethodSymbol> MethodsWith(INamedTypeSymbol type, string[] attributes)
        {
            var methods = new List<IMethodSymbol>();
            foreach (var member in type.GetMembers())
                if (member is IMethodSymbol method && method.GetAttributes().Any(a => attributes.Any(n => Symbols.Named(a.AttributeClass, n))))
                    methods.Add(method);
            return methods;
        }

        /// <summary>The declaration models of the valid ones of <paramref name="methods"/>, in their order.</summary>
        public static ForEachModel[] Declared(List<IMethodSymbol> methods, Compilation compilation, System.Threading.CancellationToken ct)
        {
            var models = new List<ForEachModel>();
            foreach (var method in methods)
            {
                ct.ThrowIfCancellationRequested();
                if (ForEachModel.Declare(method, compilation, ct) is { } model) models.Add(model);
            }
            return models.ToArray();
        }

        /// <summary>
        /// Whether the node the transform runs for holds the first of <paramref name="attributes"/> on
        /// <paramref name="symbol"/> (a partial declaration's parts each match on their own): exactly one node builds the model.
        /// </summary>
        public static bool HoldsFirst(GeneratorAttributeSyntaxContext ctx, ISymbol symbol, string[] attributes)
        {
            foreach (var attribute in symbol.GetAttributes())
                if (attributes.Any(n => Symbols.Named(attribute.AttributeClass, n)))
                    return attribute.ApplicationSyntaxReference is { } at && at.SyntaxTree == ctx.TargetNode.SyntaxTree && ctx.TargetNode.Span.Contains(at.Span);
            return false;
        }
    }

    /// <summary>A hook of a system: its kind ("Create", "Update", "Destroy"), its method and its parameters ('W' the World, 'S' the SystemHandle).</summary>
    private sealed record HookModel(string Kind, string Name, string Arguments);

    /// <summary>
    /// A system the generator writes code for, from its declaration alone: its model (<see cref="Update"/>: its
    /// [ForEach] / [Drain] methods, its valid hooks (EECS077 otherwise), its valid [UpdateInterval(n, Phase = p)] (an
    /// invalid one is EECS083's, and the system runs every update)) and where it is declared, for pairing
    /// (<see cref="Place"/>, null for a generic or partial system). One transform reads both; each consumer
    /// selects its part, so a system moved in its file changes no code of its own.
    /// </summary>
    private sealed record SystemDeclaration(UpdateModel Update, SystemPlace? Place)
    {
        private static readonly string[] Attribute = [Symbols.EcsSystemAttribute];

        public static SystemDeclaration? Create(GeneratorAttributeSyntaxContext ctx, System.Threading.CancellationToken ct)
        {
            var type = (INamedTypeSymbol)ctx.TargetSymbol;
            if (!Symbols.GeneratesSystem(type) || !UpdateModel.HoldsFirst(ctx, type, Attribute)) return null; // a partial type: one attribute (AllowMultiple = false)
            var (interval, phase) = Symbols.ScheduleProblem(type) == null && Symbols.Schedule(type) is var (i, p, _) ? (i, p) : (0, 0);
            var hooks = new List<HookModel>();
            foreach (var method in type.GetMembers().OfType<IMethodSymbol>())
                if (Symbols.Hook(method) is var kind and not Symbols.HookKind.None && Symbols.HookProblem(method) == null)
                    hooks.Add(new HookModel(kind.ToString(), method.Name,
                        new string(method.Parameters.Select(q => Symbols.Named(q.Type, Symbols.World) ? 'W' : 'S').ToArray())));
            var methods = UpdateModel.Declared(UpdateModel.MethodsWith(type, UpdateModel.Passes), ctx.SemanticModel.Compilation, ct);
            var update = new UpdateModel(OwnerModel.From(type), new EquatableArray<ForEachModel>(methods))
                { Interval = interval, Phase = phase, Hooks = new EquatableArray<HookModel>(hooks.ToArray()) };
            return new SystemDeclaration(update, SystemPlace.Create(type, ctx.TargetNode));
        }
    }

    /// <summary>
    /// A system of the assembly's set: its type and its code struct as C# names them. Besides the assembly's own
    /// non-generic systems, a closed type of a generic system named in this assembly in the API that takes a system type
    /// (<c>AddSystem&lt;Regen&lt;Health&gt;&gt;()</c>, <c>RemoveSystem</c>, <c>HasSystem</c>, <c>System</c>,
    /// <c>TryGetSystem</c>, <c>[UpdateBefore&lt;...&gt;]</c> / <c>[UpdateAfter&lt;...&gt;]</c>): of this assembly's
    /// systems, or of a referenced assembly's public one through the code its [GenericSystemCode] names.
    /// </summary>
    /// <summary>A pair of systems the set declares as one walk: both by name, and the code that runs it.</summary>
    private sealed record SetFusion(string First, string Second, string Code);

    private sealed record SetEntry(string System, string Code, string Hooks)
    {
        /// <summary>The hooks besides OnUpdate a system declares, as the set's switches need them: 'C' OnCreate, 'D' OnDestroy.</summary>
        public static string HooksOf(IEnumerable<string> kinds) =>
            (kinds.Contains("Create") ? "C" : "") + (kinds.Contains("Destroy") ? "D" : "");

        private static readonly HashSet<string> Takers = ["AddSystem", "RemoveSystem", "HasSystem", "System", "TryGetSystem",
            "UpdateBefore", "UpdateAfter", "UpdateBeforeAttribute", "UpdateAfterAttribute"];

        public static bool IsCandidate(SyntaxNode node)
        {
            if (node is not GenericNameSyntax name) return false;
            SyntaxNode type = name;
            while (type.Parent is QualifiedNameSyntax qualified && qualified.Right == type
                   || type.Parent is AliasQualifiedNameSyntax alias && alias.Name == type)
                type = type.Parent;
            return type.Parent is TypeArgumentListSyntax { Parent: GenericNameSyntax taker } && Takers.Contains(taker.Identifier.ValueText);
        }

        public static SetEntry? Closed(GeneratorSyntaxContext ctx)
        {
            if (Symbols.TypeNamed(ctx.SemanticModel, ctx.Node) is not INamedTypeSymbol { IsGenericType: true } type
                || !Symbols.IsValidSystem(type) || !Symbols.IsVisible(type))
                return null;
            var arguments = Symbols.ChainTypeArguments(type);
            if (arguments.Any(a => !Symbols.IsNameable(a) || Symbols.ContainsTypeParameter(a))) return null;
            string ns = type.ContainingNamespace.IsGlobalNamespace ? "" : type.ContainingNamespace.ToDisplayString() + ".";
            string code;
            if (SymbolEqualityComparer.Default.Equals(type.ContainingAssembly, ctx.SemanticModel.Compilation.Assembly))
                code = $"global::{ns}{CodeTypeName(OwnerModel.From(type.OriginalDefinition))}<{string.Join(", ", arguments.Select(a => a.ToDisplayString(Symbols.Fqn)))}>";
            else if (Symbols.GenericSystemCode(type) is { } open) // another assembly's public system, its code closed here
                code = open.Construct(arguments.ToArray()).ToDisplayString(Symbols.Fqn);
            else return null;
            var hooks = type.OriginalDefinition.GetMembers().OfType<IMethodSymbol>()
                .Where(m => Symbols.HookProblem(m) == null).Select(Symbols.Hook).Where(k => k != Symbols.HookKind.None).Select(k => k.ToString());
            return new SetEntry(type.ToDisplayString(Symbols.Fqn), code, HooksOf(hooks));
        }
    }
}
