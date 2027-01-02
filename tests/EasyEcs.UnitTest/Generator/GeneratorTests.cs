using System.Collections.Immutable;
using System.Linq;
using System.Threading.Tasks;
using EasyEcs.Benchmark;
using EasyEcs.Generator;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Diagnostics;
using NUnit.Framework;
using static EasyEcs.UnitTest.AnalyzerTests;

namespace EasyEcs.UnitTest;

/// <summary>Drives SystemGenerator and EasyEcsAnalyzer through Roslyn: output, diagnostics and incremental caching.</summary>
public class GeneratorTests
{
    /// <summary>A file of generated [ForEach] code: a system's (<c>.System.g.cs</c>) or another type's (<c>.ForEach.g.cs</c>).</summary>
    internal static bool IsCode(SyntaxTree tree) => tree.FilePath.EndsWith(".System.g.cs") || tree.FilePath.EndsWith(".ForEach.g.cs");

    /// <summary>A file of entry points (source output: declarations only, each calling its pass in the code's file).</summary>
    internal static bool IsEntryPoints(SyntaxTree tree) => tree.FilePath.EndsWith(".EntryPoints.g.cs");

    // The interceptors of lambda passes are taken from EasyEcs.Generated, as the package's build files set it (EasyEcs.props).
    internal static readonly CSharpParseOptions Parse = GeneratorHost.Parse;

    internal static CSharpCompilation Compile(params string[] sources) => CSharpCompilation.Create("Test",
        sources.Select(s => CSharpSyntaxTree.ParseText("using EasyEcs;\n" + s, Parse)),
        GeneratorHost.References,
        new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, allowUnsafe: true));

    internal static GeneratorDriver Driver() => CSharpGeneratorDriver.Create(GeneratorHost.Generators(), parseOptions: Parse,
        driverOptions: new GeneratorDriverOptions(IncrementalGeneratorOutputKind.None, trackIncrementalGeneratorSteps: true));

    internal static async Task<ImmutableArray<Diagnostic>> Analyze(string[] sources) => await Analyze(sources, []);

    /// <summary><see cref="Analyze(string[])"/> with <paramref name="references"/> (a library: <see cref="ForeignLibrary"/>).</summary>
    internal static async Task<ImmutableArray<Diagnostic>> Analyze(string[] sources, MetadataReference[] references)
    {
        Driver().RunGeneratorsAndUpdateCompilation(Compile(sources).AddReferences(references), out var output, out _);
        return await output.WithAnalyzers(EasyEcsAnalyzer.All).GetAllDiagnosticsAsync();
    }

    internal const string Components = """
        public struct P : IComponent { public int V; }
        public struct Q : IComponent { public int V; }
        public struct T : IComponent, ITracked { public int V; }
        public struct Settings : IComponent { public int V; }                                     // named like a writer
        public struct Clock : ISingletonComponent { public int Ticks; }
        public class Box { public int V; }
        public struct Holder : IComponent { public Box Box; }                                     // a class, no collection
        public struct Link : IComponent { public EntityId Target; }                               // a relation: an id
        public struct Owned : IComponent, IIndexed<EntityId> { public EntityId Owner; public EntityId Key => Owner; } // indexed
        #pragma warning disable EECS017
        public struct Handle : IComponent { public Entity Target; }                               // a handle reaches a world
        #pragma warning restore EECS017
        public struct Grid : ISingletonComponent { public System.Collections.Generic.List<int> Cells; public int[] Slots; }
        """;

    [Test]
    public async Task ValidSystemsGenerateCompilingCode()
    {
        var errors = await Diagnose(Components, """
            namespace Game;
            public struct Quests : IComponent                                    // collections are allowed (written through ref)
            {
                public System.Collections.Generic.Dictionary<int, int> Progress;
                public int[] Slots;
                public EntityId Owner;
            }
            public partial class Outer
            {
                [UpdateInterval(4, Phase = 1)]
                [EcsSystem] public ref struct S
                {
                    [ForEach, With<Q>] static void A(ref P p) => p.V++;
                    private static readonly System.Collections.Generic.List<int> _scratch = []; // readonly: allowed
                    public static int Speed => 3;                                       // computed: allowed
                    [ForEach, Without<Q>] static void B(Entity e, in P p, World w) => _scratch.Clear();
                    [ForEach] static void C(in P p, ref Clock clock, in Clock read) => clock.Ticks += read.Ticks; // singletons
                    [ForEach] static void D(System.Span<P> p, System.ReadOnlySpan<Q> q, ref Clock clock) => clock.Ticks += p.Length; // batch
                    [ForEach] static void E(Entity e, in P p, ref Clock clock) { if (e.Has<Q>()) clock.Ticks += e.Id.Index; } // read-only entity
                    [ForEach] static void F(ref Holder h, in Q q, ref Grid g) { g.Cells.Add(q.V); h.Box.V++; } // written by ref
                    [ForEach] static void G(in Holder h, ref P p, in Grid g) => p.V = g.Cells.Contains(1) ? g.Cells[0] : h.Box.V; // only read
                    [ForEach, Changed<DynamicBuffer<int>>] static void H(ref DynamicBuffer<int> items, in DynamicBuffer<long> read) => items.Add(read.Count); // buffers
                    [ForEach] static void I(Entity e, in DynamicBuffer<long> read) { ref var items = ref e.Get<DynamicBuffer<int>>(); items.Clear(); foreach (var x in read) items.Add((int)x); }
                    [ForEach, With<Q>] static void J(Entity e, World w) { e.Get<DynamicBuffer<int>>() = default; w.CreateEntity(new P(), new DynamicBuffer<int>()); }
                    [ForEach] static void K(Entity e, in Handle link) { e.Remove<Q>(); link.Target.Destroy(); } // changes structure: runs alone
                }
            }
            public static class Indexed
            {
                public static int Read(World w, Entity e)                                               // reads by Read, in, ref readonly
                {
                    int n = e.Read<Owned>().Owner.Index + e.Owned.Owner.Index;
                    foreach (var item in w.Query<Owned>()) { ref readonly var o = ref item.Component1; n += o.Owner.Index + item.Component1.Owner.Index; }
                    e.Set(new Owned { Owner = e });                                                     // writes by Set
                    return n;
                }
                public struct Count : IForEach<Owned> { public int N; public void Execute(ref Owned o) => N += o.Owner.Index; } // a job that reads
            }
            [EcsSystem] public ref struct Reparent
            {
                [ForEach] static void B(Entity e, in Owned o) => e.Set(new Owned { Owner = o.Owner });
                [ForEach] static void C(ref P p, ReadOnlyMaybe<Owned> o) { if (o.HasValue) p.V += o.Value.Owner.Index; } // reads an optional indexed component
            }
            public static class Threads
            {
                public static System.Threading.Tasks.Task Count(World w) => System.Threading.Tasks.Task.Run(() => w.Count<P>()); // reads
                public static void Owner(World w) { System.Action spawn = () => w.CreateEntity(); spawn(); } // the caller's thread
                public static void Own(World[] worlds)                                                      // a thread per world
                {
                    foreach (var world in worlds) new System.Threading.Thread(() => { while (true) world.Update(); }).Start();
                    System.Threading.Tasks.Parallel.For(0, worlds.Length, i => worlds[i].Update());
                    System.Threading.Tasks.Task.Run(() => new World().CreateEntity());
                }
            }
            """);
        Assert.That(errors, Is.Empty);
    }

    [TestCase("[ForEach] static void A(ref P p, in Q q, in Clock c) { }", "access.Write<__P>();", "access.Read<__Q>();", "access.ReadSingleton<global::Clock>();")]
    // An Entity used only as an identity (Id, Version, IsAlive, ==, an EntityId) reaches no component: scheduled by the rest.
    [TestCase("[ForEach] static void A(Entity e, in P p) { }", "access.Read<__P>();")]
    [TestCase("[ForEach] static void A(Entity e, ref P p) { if (e.IsAlive && e != default && e.Version > 0) p.V = e.Id.Index; }", "access.Write<__P>();", "INoStructuralChanges")]
    [TestCase("[ForEach] static void A(Entity e, ref P p) { EntityId id = e; p.V = Index(e) + id.Index; } static int Index(EntityId id) => id.Index;", "access.Write<__P>();", "INoStructuralChanges")]
    [TestCase("[ForEach] static void A(Entity e, ref P p) => p.V = e.Has<Q>() ? 1 : 0;", "access.RunAlone();")]           // reads another table
    [TestCase("[ForEach] static void A(Entity e, ref P p) => p.V = e.Equals(default) ? 1 : 0;", "access.RunAlone();")]     // a call on it
    [TestCase("[ForEach] static void A(Entity e, ref P p) => p.V = Look(e); static int Look(Entity e) => 0;", "access.RunAlone();")] // the handle passed on
    [TestCase("[ForEach] static void A(Entity e, ref P p) => p.V = e.World.EntityCount;", "access.RunAlone();")]
    [TestCase("[ForEach] static void A(System.Span<P> p, System.ReadOnlySpan<Q> q) { }", "access.Write<__P>();", "access.Read<__Q>();", "IForEachBatch<global::P, global::Q>")]
    [TestCase("[ForEach, Changed<DynamicBuffer<int>>] static void A(in DynamicBuffer<int> b, ref P p) { }", ".Changed<__DynamicBuffer_int>(0)", "access.Read<global::EasyEcs.DynamicBuffer<int>>();")]
    [TestCase("[ForEach, Changed<T>] static void A(ref P p) { }", "access.Read<__T>();", ".Changed<global::T>(0)", "Since(system.LastRunTick + 1)", "WriteMask => 1;")]
    [TestCase("[ForEach] static void A(ref P p, Maybe<Q> q) { if (q.HasValue) p.V = q.Value.V; }", "access.Write<__Q>();", "IForEachBatch<global::P>", "new global::EasyEcs.MaybeColumn<global::Q>(in entities, false)", "ref __Unsafe.Add(")]
    [TestCase("[ForEach] static void A(ref P p, Maybe<Q> q) { if (q.HasValue) q.Value.V++; }", "access.Write<__Q>();", "MaybeColumn<global::Q>(in entities, false)")]  // untracked: no stamp
    [TestCase("[ForEach] static void A(ref P p, ReadOnlyMaybe<Q> q) { if (q.HasValue) p.V = q.Value.V; }", "access.Read<__Q>();", "MaybeColumn<global::Q>(in entities, false)")]
    [TestCase("[ForEach] static void A(ref P p, Maybe<T> t) { if (t.HasValue) t.Value = default; }", "access.Write<__T>();", "MaybeColumn<global::T>(in entities, true)")]  // tracked: stamped
    [TestCase("[ForEach] static void A(Mut<T> t, in P p) => t.SetIfChanged(new T { V = p.V });", "access.Write<__T>();", "access.Read<__P>();",
        "IForEachBatch<global::T, global::P>", "new __Mut_T(ref __Unsafe.Add(ref r1, i), in u0, (int)i)", "var u0 = global::EasyEcs.MutColumn.Of<global::T>(in entities);",
        "WriteMask => 1;", "SelfStamped => 1;")]                                                                          // stamped by row
    [TestCase("[ForEach] static void A(Entity e, Mut<T> t) { t.Write().V = 1; e.Destroy(); }", "IForEachEntity<global::T>",
        "new __Mut_T(ref c1, entity)", "SelfStamped => 1;", "access.RunAlone();")]                 // moves: by entity
    [TestCase("[ForEach] static void A(in P p, Mut<Q> q) { if (p.V > 0) q.Write().V = p.V; }", "access.Write<__Q>();", "WriteMask => 2;", "SelfStamped => 2;")]  // untracked: a plain ref
    [TestCase("[ForEach] static void A(Mut<T> t, Maybe<Q> q) { if (q.HasValue) t.Write().V = q.Value.V; }", "IForEachBatch<global::T>",
        "new __Mut_T(ref __Unsafe.Add(ref r1, i), in u0, (int)i)", "var u0 = global::EasyEcs.MutColumn.Of<global::T>(in entities);", "SelfStamped => 1;")]
    [TestCase("[ForEach(Parallel = true)] static void A(Mut<T> t) => t.SetIfChanged(default);", "ForEachEntityParallel<__T,", "SelfStamped => 1;")]
    [TestCase("[ForEach, ChangedAny<T, T2>, ChangedAny<T2, T>] static void A(ref P p) { } public struct T2 : IComponent, ITracked { public int V; }",
        ".ChangedAny<__T, __T2>(0)", "access.Read<__T>();", "access.Read<global::S.T2>();", "Since(system.LastRunTick + 1)")]
    [TestCase("[ForEach, RemovedAny<T, T>] static void A(ref P p) { }", ".RemovedAny<__T, __T>(0)", "access.Read<__T>();", "Since(system.LastRunTick + 1)")]
    [TestCase("[ForEach] static void A(in P p, World world) { }", "access.RunAlone();")]                        // reaches the world
    [TestCase("[ForEach] static void A(in P p) { } static void OnUpdate() { }", "access.RunAlone();")]       // an OnUpdate method
    [TestCase("[ForEach] static void A(ref P p) { }", "internal static readonly global::EasyEcs.QueryFilter AFilter0 = default;",
        "world.Count<__P>(in __ForEach.AFilter0)", "(ref job0, in __ForEach.AFilter0);")]                          // no filter: no zeroed temporary
    [TestCase("[ForEach(Slices = 3)] static void A(ref P p) { }", "access.Write<__P>();", "(ref job0, __ForEach.AFilter0.Slice((int)(system.RunCount % 3), 3));")]
    [TestCase("[ForEach(Slices = 2, Parallel = true), Without<Q>] static void A(ref P p) { }", "ForEachMaskedParallel<", "AFilter0.Slice((int)(system.RunCount % 2), 2)")]
    [TestCase("[ForEach(Parallel = true, ChunkSize = 100)] static void A(ref P p) { }", "ForEachMaskedParallel<", "(ref job0, in __ForEach.AFilter0, chunkSize: 100);")]
    [TestCase("[ForEach(Slices = 4)] static void A(System.Span<P> p) { }", "ForEachBatch<", "Slice((int)(system.RunCount % 4), 4)")]
    public void AccessIsDeclaredFromParameters(string members, params string[] expected)
        => AccessOf("", members, expected);

    // A tile job keeps the neighbors in a field: a local of the inlined Execute would be zeroed on every row. The pool of
    // the cells' buffers is sized from the shape when the assembly loads.
    [TestCase("public record struct G(int Pos) : IComponent, ITile<int> { int IIndexed<int>.Key => Pos; static int ITileShape.Width => 4; static int ITileShape.Depth => 4; static int ITile<int>.Beside(int k, TileFaces f) => k + 1; }",
        "[ForEach] static void A(Tile<byte, G> t, ref P p) => p.V = t.Cells.Length;",
        "public global::EasyEcs.TileNeighbors n0;", "(k0, entity, out n0);", "h0.Around(k0, entity, out n0);", "new __Tile_byte_G(entity, in n0)",
        "file static class __TilePools\n{\n    [global::System.Runtime.CompilerServices.ModuleInitializer]\n    internal static void Pool()\n    {\n        global::EasyEcs.TileCells.SizePool<byte, global::G>();\n    }\n}")]
    // A tile a Jacobi step steps holds a second list of its cells: its pool says so, for World.ReserveBuffers. A
    // [GaussSeidel] step writes the cells in place.
    [TestCase("public record struct G(int Pos) : IComponent, ITile<int> { int IIndexed<int>.Key => Pos; static int ITileShape.Width => 16; static int ITileShape.Depth => 4; static int ITile<int>.Beside(int k, TileFaces f) => k + 1; }",
        "[ForEach] static void A(ref Tile<byte, G> t) { t.ExchangeHalo(); foreach (var row in t.Rows(TileStencil.Layer)) t.Write(row)[0] = 1; }",
        "        global::EasyEcs.TileCells.Steps<byte, global::G>();\n")]
    [TestCase("public record struct G(int Pos) : IComponent, ITile<int> { int IIndexed<int>.Key => Pos; static int ITileShape.Width => 16; static int ITileShape.Depth => 4; static int ITile<int>.Beside(int k, TileFaces f) => k + 1; }",
        "[ForEach] static void A(Cell<byte, G> c, out byte next) => next = c.Value;",
        "        global::EasyEcs.TileCells.Steps<byte, global::G>();\n")]
    [TestCase("public record struct G(int Pos) : IComponent, ITile<int> { int IIndexed<int>.Key => Pos; static int ITileShape.Width => 16; static int ITileShape.Depth => 4; static int ITile<int>.Beside(int k, TileFaces f) => k + 1; }",
        "[ForEach, GaussSeidel] static void A(ref Tile<byte, G> t) { t.ExchangeHalo(); foreach (var row in t.Rows(TileStencil.Layer)) t.Write(row)[0] = 1; }",
        "        global::EasyEcs.TileCells.SizePool<byte, global::G>();\n")]
    // A pair method: the pass orders and pairs the neighbors' tables (2 axes: by the Hilbert key; 1: by the coordinate),
    // the cutoff read from its test, a vector loop of a cluster of rows against each neighbor; with the neighbor's
    // entity, one pair at a time. The system runs alone.
    [TestCase("public struct Fp : IComponent { public float X, Y; }",
        "[ForEach] static void N(in Fp p, ref Q q, [Neighbor] in Fp o) { float dx = p.X - o.X, dy = p.Y - o.Y, d2 = dx * dx + dy * dy; if (d2 >= 4f) return; q.V++; }",
        "world.ForPairs<__Fp, ", ", 2);", "RowKeys.Hilbert(Point(row), 2, cell);", "public double CutoffSquared => (double)4f;", "public bool CutoffPerRow => false;", "Vectors(in run);", "access.RunAlone();")]
    [TestCase("public struct Fp : IComponent { public float X, Y; } public struct Rg : IComponent { public float R; }",
        "[ForEach] static void N(in Fp p, in Rg r, ref Q q, [Neighbor] in Fp o, [Neighbor] Entity e) { float dx = p.X - o.X; if (dx * dx >= r.R * r.R || e.Id.Index < 0) return; q.V++; }",
        "world.ForPairs<__Fp, ", ", 1);", "RowKeys.Morton(Point(row), 1, cell);", "public bool CutoffPerRow => true;", "Rows(in run);", "float d0 = at.X - near.X;", "if (d0 * d0 > reach2) continue;", "access.RunAlone();")]
    // Both sides written: each unordered pair once (the neighbors are the rows, a table against itself from the row after),
    // one pair at a time.
    [TestCase("public struct Fp : IComponent { public float X, Y; }",
        "[ForEach] static void N(in Fp p, ref Q q, [Neighbor] in Fp o, [Neighbor] ref Q r) { float dx = p.X - o.X; if (dx * dx >= 4f) return; q.V++; r.V++; }",
        "static bool __IPairJob.Symmetric => true;", "Rows(in run);", "NNeighbors0 = NRows0;",
        "half ? global::System.Math.Max(ranges[k], (int)i + 1) : ranges[k]", "access.RunAlone();")]
    // In parallel: the colored chunks of the core's pass (ForPairHalves), the same job.
    [TestCase("public struct Fp : IComponent { public float X, Y; }",
        "[ForEach(Parallel = true)] static void N(in Fp p, ref Q q, [Neighbor] in Fp o, [Neighbor] ref Q r) { float dx = p.X - o.X; if (dx * dx >= 4f) return; q.V++; r.V += 2; }",
        "world.ForPairsParallel<__Fp, ", "static bool __IPairJob.Symmetric => true;", "access.RunAlone();")]
    public void AccessIsDeclaredFromParametersBeside(string declarations, string members, params string[] expected)
        => AccessOf(declarations, members, expected);

    // A pair job writes only the members its pass reads: no Stamp without a component of the row by ref, no
    // CutoffsSquared without a cutoff per row (IPairJob's static defaults; a ref struct job implements every instance
    // member, so these are static and a per-row cutoff reaches the job's fields through Cutoffs).
    [TestCase("[ForEach] static void N(in Fp p, [Neighbor] in Fp o, ref Reduce<Seen> seen) { float dx = p.X - o.X; if (dx * dx >= 4f) return; seen.Value.Count++; }",
        new string[0], new[] { "Stamp(", "CutoffsSquared", "Cutoffs(" })]
    [TestCase("[ForEach] static void N(in Fp p, ref Q q, [Neighbor] in Fp o) { float dx = p.X - o.X; if (dx * dx >= 4f) return; q.V++; }",
        new[] { "static void global::EasyEcs.IPairJob.Stamp(in global::EasyEcs.PairRun run)\n        {\n            run.Stamp<global::Q>();\n        }" },
        new[] { "CutoffsSquared", "Cutoffs(" })]
    [TestCase("[ForEach] static void N(in Fp p, in Rg r, [Neighbor] in Fp o, ref Reduce<Seen> seen) { float dx = p.X - o.X; if (dx * dx >= r.R * r.R) return; seen.Value.Count++; }",
        new[] { "static void global::EasyEcs.IPairJob.CutoffsSquared<TSelf>(in TSelf job, in global::EasyEcs.PairRun table, global::System.Span<double> into) =>",
            ".Cutoffs(in table, into);", "private void Cutoffs(in global::EasyEcs.PairRun table, global::System.Span<double> into)" },
        new[] { "Stamp(" })]
    public void APairJobWritesNoEmptyMember(string members, string[] expected, string[] absent)
    {
        const string declarations = "public struct Fp : IComponent { public float X, Y; } public struct Rg : IComponent { public float R; } "
            + "public partial struct Seen : ISingletonComponent { [Sum] public long Count; }";
        Driver().RunGeneratorsAndUpdateCompilation(Compile(Components, $"{declarations} [EcsSystem] public ref struct S {{ {members} }}"),
            out var output, out _);
        Assert.That(output.GetDiagnostics().Where(d => d.Severity == DiagnosticSeverity.Error), Is.Empty);
        string generated = output.SyntaxTrees.Single(t => IsCode(t) && t.ToString().Contains("struct __S_SystemCode")).ToString();
        string unaliased = Unaliased(generated);
        foreach (var line in expected) Assert.That(unaliased, Does.Contain(line), generated);
        foreach (var line in absent) Assert.That(unaliased, Does.Not.Contain(line), generated);
        var empty = CSharpSyntaxTree.ParseText(generated).GetRoot().DescendantNodes().OfType<MethodDeclarationSyntax>()
            .Where(m => m.Body is { Statements.Count: 0 }).Select(m => m.Identifier.Text);
        Assert.That(empty, Is.Empty, generated);
    }

    // A foreach over a buffer with a vector form takes its span from the collection as written: no parentheses around a
    // name (the generated text holds no parentheses precedence does not need); an expression a member access would bind
    // into keeps them.
    [TestCase("bag", "var __span0 = bag.AsReadOnlySpan();")]
    [TestCase("bag.Count > 0 ? bag : default", "var __span0 = (bag.Count > 0 ? bag : default).AsReadOnlySpan();")]
    public void AnElementLoopOverABufferNamesItWithoutParentheses(string items, string expected)
    {
        string source = $"public static class R {{ [EntityMethod] static void Sum(in DynamicBuffer<int> bag, ref int value) {{ foreach (var x in {items}) value += x; }} }}";
        Driver().RunGeneratorsAndUpdateCompilation(Compile(Components, source), out var output, out _);
        Assert.That(output.GetDiagnostics().Where(d => d.Severity == DiagnosticSeverity.Error), Is.Empty);
        string generated = output.SyntaxTrees.Single(t => t.FilePath.EndsWith(".EntityMethod.g.cs")).ToString();
        Assert.That(generated, Does.Contain(expected), generated);
    }

    // A span whose type comes from a member the generator writes into the same project (e.WriteTile()) has no type where the
    // generator writes the loop, so a var leaves the loop scalar: EECS055 says so exactly then, and a declared type fixes it.
    [TestCase("var tiles = e.WriteTile().SetCount(64); for (int i = 0; i < tiles.Length; i++) tiles[i].Heat = f.V * i;",
        "the type of 'tiles' comes from 'e.WriteTile()', a member the generator writes into this project and cannot see here: declare it (Span<Tile> tiles = ...)")]
    [TestCase("ref var buffer = ref e.WriteTile(); var tiles = buffer.AsSpan(); foreach (ref var t in tiles) t.Heat += f.V;",
        "it walks 'tiles', whose type comes from 'e.WriteTile()', a member the generator writes into this project and cannot see here: take the span into a local that declares its type first (Span<Tile> items = tiles)")]
    [TestCase("System.Span<Tile> tiles = e.WriteTile().SetCount(64); for (int i = 0; i < tiles.Length; i++) tiles[i].Heat = f.V * i;", null)]
    [TestCase("System.Span<Tile> tiles = e.WriteTile().AsSpan(); foreach (ref var t in tiles) t.Heat += f.V;", null)]
    [TestCase("var tiles = e.Get<DynamicBuffer<Tile>>().AsSpan(); foreach (ref var t in tiles) t.Heat += f.V;", null)]
    public async Task ASpanTypedByAGeneratedMemberIsReported(string body, string reason)
    {
        const string tile = "public struct Tile { public float Heat; }";
        string source = $"[EcsSystem] public ref struct S {{ [ForEach] static void Warm(Entity e, in F f, in DynamicBuffer<Tile> had) {{ {body} }} }}";
        Driver().RunGeneratorsAndUpdateCompilation(Compile(Components, Lanes, tile, source), out var output, out _);
        Assert.That(output.GetDiagnostics().Where(d => d.Severity == DiagnosticSeverity.Error), Is.Empty);
        bool vector = output.SyntaxTrees.Any(t => IsCode(t) && t.ToString().Contains("void Warm") && t.ToString().Contains("IsHardwareAccelerated"));
        Assert.That(vector, Is.EqualTo(reason == null));
        var found = (await Analyze([Components, Lanes, tile, source])).Where(d => d.Id == "EECS055").Select(d => d.GetMessage()).ToArray();
        if (reason == null) Assert.That(found.Where(m => m.StartsWith("This loop")), Is.Empty);
        else Assert.That(found, Has.Some.EndsWith(reason), string.Join("\n", found));
    }

    private void AccessOf(string declarations, string members, string[] expected)
    {
        Driver().RunGeneratorsAndUpdateCompilation(Compile(Components, $"{declarations} [EcsSystem] public ref struct S {{ {members} }}"),
            out var output, out _);
        string generated = output.SyntaxTrees.Single(t => IsCode(t) && t.ToString().Contains("struct __S_SystemCode")).ToString();
        foreach (var line in expected) Assert.That(generated + Unaliased(generated), Does.Contain(line), generated);
        if (!expected.Contains("access.RunAlone();")) Assert.That(generated, Does.Not.Contain("RunAlone"));
    }

    /// <summary>
    /// <paramref name="generated"/> with each alias of its alias block written as the type it names: an expectation shared
    /// by several cases may name a type its file names once (written in full) or more (through an alias).
    /// </summary>
    internal static string Unaliased(string generated)
    {
        foreach (System.Text.RegularExpressions.Match alias in System.Text.RegularExpressions.Regex.Matches(generated, @"(?m)^using (__(?!ForEach\b)\w+) = (.+);$"))
            generated = System.Text.RegularExpressions.Regex.Replace(generated, $@"(?<![\w.])({alias.Groups[1].Value})(?!\w)(?! =)", alias.Groups[2].Value.Replace("$", "$$"));
        return generated;
    }

    private const string Lanes = """
        public struct F : IComponent { public float V; }
        public struct H : IComponent { public float V; }
        public struct Two : IComponent { public float A, B; }
        public record struct Duo(float A, float B) : IComponent;
        public struct Push : IComponent { public float A, B; }
        public record struct Duet(float A, float B) : IComponent;
        public struct Five : IComponent { public float A, B, C, D, E; }
        public struct Mixed : IComponent { public float A; public int B; }
        public struct D : IComponent { public double V; }
        public struct L64 : IComponent { public long V; }
        public struct B8 : IComponent { public byte V; }
        public struct C8 : IComponent { public byte V; }
        public struct S8 : IComponent { public sbyte V; }
        public struct Px : IComponent { public byte R, G; }
        public record struct Pos(System.Numerics.Vector2 Value) : IComponent;
        public record struct Vel(System.Numerics.Vector2 Value) : IComponent;
        public struct Odd : IComponent { public float X, Y; public Odd(float x, float y) { X = x; Y = x + y; } }
        public partial struct Split : IComponent { public float A; }
        public partial struct Split { public float B; }
        public partial struct Keyed : IComponent { public float V; }      // a second part without fields keeps the loop
        public partial struct Keyed { public override string ToString() => V.ToString(); }
        public struct Unit : IComponent { public float Speed; public bool Alive; public byte Team; public int Hp; }
        public struct Sixteen : IComponent { public float F0, F1, F2, F3, F4, F5, F6, F7, F8, F9, F10, F11, F12, F13, F14, F15; }
        public struct Probe : IComponent { public double X; public long Id; public double Y, P; public long Tag; public double Heat, Spin, Q; }
        public record struct G(float Pull) : ISingletonComponent;
        public struct Purse : ISingletonComponent { public long Sum; }
        public struct Count : ISingletonComponent, IReduction<Count> { public int N, Low; public static Count Identity => new() { Low = int.MaxValue }; public static Count Combine(Count a, Count b) => new() { N = a.N + b.N, Low = System.Math.Min(a.Low, b.Low) }; }
        public struct Total : ISingletonComponent, IReduction<Total> { public float V; public static Total Identity => default; public static Total Combine(Total a, Total b) => new() { V = a.V + b.V }; }
        public struct Ends : ISingletonComponent, IReduction<Ends> { public int First, Last; public static Ends Identity => default; public static Ends Combine(Ends a, Ends b) => new() { First = a.First, Last = b.Last }; }
        public struct Wide : ISingletonComponent, IReduction<Wide> { public int N; public long L; public static Wide Identity => default; public static Wide Combine(Wide a, Wide b) => new() { N = a.N + b.N, L = a.L + b.L }; }
        """;

    // Kernel.cs: a method on one lane type with vector counterparts for its operations gets a Vector<T> loop.
    [TestCase("[ForEach] static void A(ref F f, in H h) => f.V += h.V * 2;", true)]
    [TestCase("[ForEach] static void A(ref F f, in H h) { if (h.V > 0) return; f.V = h.V > 1 ? 1 : System.MathF.Sqrt(h.V); }", true)]
    [TestCase("[ForEach] static void A(ref F f, in G g) => f.V -= g.Pull;", true)]
    [TestCase("[ForEach] static void A(ref Keyed k) => k.V++;", true)]                                  // parts without fields                     // a singleton: uniform
    [TestCase("[ForEach] static void A(ref P p) => p.V = (p.V << 2) | 1;", true)]
    [TestCase("[ForEach] static void A(ref F f, in P p) => f.V = p.V;", true)]                         // int to float: one size
    [TestCase("[ForEach] static void A(ref F f, in D d) => f.V = (float)d.V;", true)]                  // a pair of double vectors, narrowed
    [TestCase("[ForEach] static void A(in F f, ref D d) { if (d.V > 1) d.V += f.V; }", true)]           // float to double, compared in halves
    [TestCase("[ForEach] static void A(ref P p, ref L64 l) { long x = (long)p.V * p.V + l.V; l.V = x; p.V = (int)(x >> 3); }", true)] // a long local
    [TestCase("[ForEach] static void A(in P p, ref Reduce<Wide> w) { w.Value.N += p.V; w.Value.L += p.V; }", true)] // an int and a long sum
    [TestCase("[ForEach(Parallel = true)] static void A(in P p, ref Reduce<Wide> w) => w.Value.L += (long)p.V * p.V;", true)]
    [TestCase("[ForEach] static void A(in B8 b, ref F f) => f.V += b.V;", false)]                     // four times as wide
    [TestCase("[ForEach] static void A(ref F f, in L64 l) => f.V = l.V;", false)]                     // long to float rounds twice
    [TestCase("[ForEach] static void A(ref F f, in G g) => f.V = System.Math.Clamp(f.V, -g.Pull, g.Pull);", true)]
    [TestCase("[ForEach] static void A(ref F f) => f.V = System.Math.Clamp(f.V, 2, 1);", false)]       // throws
    [TestCase("[ForEach] static void A(ref F f, in H h) => f.V = float.Lerp(f.V, h.V, 0.5f);", true)]
    [TestCase("[ForEach] static void A(ref F f, ref P p) { if (f.V is > 0 and < 1 || !(p.V == 3)) p.V = (int)f.V; }", true)]
    [TestCase("[ForEach] static void A(ref P p) => p.V = System.Math.Abs(p.V);", true)]                // Math.Abs(int.MinValue) runs the method
    [TestCase("[ForEach] static void A(ref P p) => p.V /= 3;", true)]                                  // integer division through doubles
    [TestCase("[ForEach] static void A(ref P p) => p.V = p.V / 8 + p.V % -16;", true)]                 // by powers of two: shifts
    [TestCase("[ForEach] static void A(ref Mixed m) => m.B = m.B / m.B + (m.B != 0 && m.B % 3 > 1 ? 1 : 0);", true)] // a divisor per row
    [TestCase("[ForEach] static void A(ref L64 l) => l.V = l.V / 8 + l.V % 4;", true)]                 // long lanes by powers of two
    [TestCase("[ForEach] static void A(ref L64 l) => l.V /= 3;", false)]                               // long lanes by 3
    [TestCase("[ForEach] static void A(ref F f) => f.V = f.V / 4 + System.MathF.Pow(f.V, 1);", true)]  // a product, the value
    // The user's own calls, inlined (Kernel.Inlining.cs): the loop of the method written without them.
    [TestCase("[ForEach] static void A(ref F f) => f.V = M(f.V); static float M(float x) => x;", true)]           // a static helper
    [TestCase("[ForEach] static void A(Entity e, ref P p, in Q q) { Hurt(ref p.V, q.V); if (IsDead(p.V)) e.SetH(1); } static bool IsDead(int hp) => hp <= 0; static void Hurt(ref int hp, int dmg) { if (dmg <= 0) return; hp -= dmg; }", true)]
    [TestCase("[ForEach] static void A(ref P p, in Q q) => p.V -= Damage(p.V, q.V); static int Damage(int a, int d) { int x = a - d; if (x < 1) return 1; return x; }", true)] // a value through statements
    [TestCase("[ForEach] static void A(ref P p, in Q q) => p.V = Pick(p.V, q.V); static int Pick(int a, int b) { if (a > b) return a - b; else if (a == b) return 0; return b; }", true)] // returns as ?:
    [TestCase("[ForEach] static void A(ref P p) { if (TryHalf(p.V, out var h)) p.V = h; } static bool TryHalf(int v, out int half) { half = v >> 1; return v > 0; }", true)] // an out parameter
    [TestCase("[ForEach] static void A(ref F f) { f.V = Twice(f.V); static float Twice(float x) => x + x; }", true)] // a local function
    [TestCase("[ForEach] static void A(ref F f, in H h) => f.V = Outer(f.V, h.V); static float Outer(float a, float b) => Inner(a) * b; static float Inner(float a) => a + 1;", true)] // nested
    [TestCase("[ForEach] static void A(ref P p) => p.V = p.Doubled(); } public static class Ext { public static int Doubled(this in P p) => p.V * 2;", true)] // an extension method
    [TestCase("[ForEach] static void A(ref P p) { if (p.Low) p.Bump(2); } } public static class Ext { extension(ref P p) { public bool Low => p.V < 3; public void Bump(int n) { p.V += n; } }", true)] // C# 14 extension members
    [TestCase("[ForEach] static void A(ref Hits h) { h.Hit(2); if (h.Dead) h.V = 0; } } public struct Hits : IComponent { public int V; public void Hit(int n) { if (n < 0) return; V -= n; } public bool Dead => V <= 0; ", true)] // a component's own members
    [TestCase("[ForEach] static void A(ref F f) => f.V = R(f.V); static float R(float x) => x <= 0 ? 0 : R(x - 1);", false)] // recursive
    [TestCase("[ForEach] static void A(ref F f) => f.V = L(f.V); static float L(float x) { for (int i = 0; i < 2; i++) x += i; return x; }", true)] // a loop of constant bounds
    [TestCase("[ForEach] static void A(ref F f) => f.V = L(f.V); static float L(float x) { while (x < 2) x += 1; return x; }", false)] // a loop of the row's own
    [TestCase("[ForEach] static void A(ref Two t) => t.A = t.B;", true)]                               // two fields: Interleaved
    [TestCase("[ForEach] static void A(ref Five t) => t.A = t.B;", false)]                             // five fields
    [TestCase("[ForEach] static void A(ref Mixed m) => m.A += m.B;", true)]                             // float and int fields
    [TestCase("[ForEach(Parallel = true)] static void A(ref F f) => f.V++;", true)]                    // parallel: in each chunk
    [TestCase("[ForEach(Parallel = true)] static void A(ref Two t, in G g) => t.A -= t.B * g.Pull;", true)]
    [TestCase("[ForEach(Parallel = true)] static void A(in P p, ref Reduce<Count> c) => c.Value.N += p.V;", true)]
    [TestCase("[ForEach] static void A(Entity e, ref F f) => f.V++;", true)] // the Entity unused: the loop needs no handle
    // A structural change of the row's entity under a condition: marked, applied in bulk after the pass.
    [TestCase("[ForEach] static void A(Entity e, in F f) { if (f.V <= 0) e.Set(new H()); }", true)]
    [TestCase("[ForEach] static void A(Entity e, in F f) { if (f.V <= 0) e.SetH(2); }", true)]          // generated: new H { V = 2 }
    [TestCase("[ForEach] static void A(Entity e, ref F f) { if (f.V > 9) e.RemoveH(); else f.V++; }", true)]
    [TestCase("[ForEach] static void A(Entity e, in F f) { if (f.V > 9 || f.V < -9) e.Remove<H>(); }", true)]
    [TestCase("[ForEach] static void A(Entity e, in F f) { if (f.V < 0) return; e.Disable<H>(); }", true)]
    [TestCase("[ForEach] static void A(Entity e, in F f) { if (f.V < 0) e.Destroy(); }", true)]
    [TestCase("[ForEach] static void A(Entity e, in F f, Emit<Hit> h) { if (f.V < 0) { e.SetH(1); h.Add(new Hit(e.Id)); } } public record struct Hit(EntityId Who);", true)]
    [TestCase("[ForEach] static void A(in F f, Emit<Score> s) { if (f.V > 1) s.Add(new Score(f.V * 2)); } public record struct Score(float V);", true)]
    [TestCase("[ForEach] static void A(Entity e, in F f, Emit<Hit> h) { if (f.V < 0) h.Add(new Hit(e.Id, f.V)); } public record struct Hit(EntityId Who, float By);", true)] // several fields, a nested struct
    [TestCase("[ForEach] static void A(Entity e, in F f, Emit<Hit> h) { if (f.V < 0) h.Add(new Hit(e.Id, f.V, (byte)1)); } public record struct Hit(EntityId Who, float By, byte Kind);", false)] // mixed sizes
    [TestCase("[ForEach] static void A(Entity e, in F f, Emit<Hit> h) { if (f.V < 0) h.Add(new Hit(e.Id, f.V, f.V, f.V)); } public record struct Hit(EntityId Who, float A, float B, float C);", false)] // five lanes
    [TestCase("[ForEach] static void A(in F f, Emit<Hit> h) { if (f.V < 0) h.Add(new Hit(null, f.V)); } public record struct Hit(string Who, float A);", false)] // a reference
    [TestCase("[ForEach] static void A(Entity e, in F f) { if (f.V <= 0) e.SetH(f.V); }", false)]      // a value per row: only on request
    [TestCase("[ForEach] static void A(Entity e, in F f) { if (f.V < 0) e.Set(new H()); else e.Remove<D>(); }", false)] // two changes under two conditions, as above
    [TestCase("[ForEach(SimdMode = SimdMode.Require)] static void A(Entity e, in F f) { if (f.V <= 0) e.SetH(f.V); }", true)] // the method runs again on the rows it marked
    [TestCase("[ForEach(SimdMode = SimdMode.Require)] static void A(Entity e, in F f) { if (f.V < 0) e.Set(new H()); else e.Remove<D>(); }", true)]
    [TestCase("[ForEach] static void A(Entity e, ref F f) { f.V--; if (f.V <= 0) e.SetH(f.V); }", false)] // it writes: running it again would write twice
    [TestCase("[ForEach] static void A(Entity e, in F f) { if (f.V < 0) { e.Set(new H()); e.Remove<D>(); } }", true)] // two changes of the same rows
    [TestCase("[ForEach] static void A(Entity e, in F f) { if (f.V < 0) { e.Remove<D>(); e.Destroy(); } }", false)] // the destroy alone does it
    [TestCase("[ForEach] static void A(Entity e, in F f) { if (f.V < 0) e.RemoveF(); }", true)]         // the component it takes, last
    [TestCase("[ForEach] static void A(Entity e, ref F f) { if (--f.V <= 0) e.RemoveF(); }", true)]     // a timer: -- as a value
    [TestCase("[ForEach] static void A(Entity e, ref F f) { if (f.V < 0) e.RemoveF(); f.V++; }", false)] // ... used after the change
    [TestCase("[ForEach] static void A(ref F f, in H h) { if (h.V > 0 && f.V++ > 3) f.V = 0; }", true)]  // ++ as a value under &&
    [TestCase("[ForEach] static void A(ref F f, in H h) => f.V = h.V > 0 ? f.V++ : --f.V;", true)]       // ... in the branches of ?:
    [TestCase("[ForEach] static void A(ref B8 b) { if (b.V-- == 0) b.V = 9; }", true)]                   // ... in byte lanes
    [TestCase("[ForEach] static void A(ref B8 b, in C8 c) => b.V = (byte)(b.V / 4 + c.V % 8);", true)]  // byte lanes: a shift, a mask
    [TestCase("public struct Tg : IComponent { } [ForEach] static void A(ref F f, in Tg z) => f.V *= 2;", true)] // a tag as a filter
    [TestCase("public struct Tg : IComponent { } [ForEach] static void A(ref F f, ReadOnlyMaybe<Tg> z) => f.V = z.HasValue ? 0 : f.V;", true)] // its presence
    [TestCase("public struct Tg : IComponent { } [ForEach] static void A(in Tg z) => System.Console.WriteLine();", false)] // tags only
    [TestCase("public struct Census : ISingletonComponent { public int N; public long Sum; public float Low; } [ForEach] static void A(in P p, ref Census c) { if (p.V > 0) c.N++; c.Sum += p.V; c.Low = System.Math.Min(c.Low, p.V); }", true)] // running totals of a singleton
    [TestCase("[ForEach] static void A(Entity e, in F f, Emit<Hit> h) { if (f.V < 0) { e.Destroy(); h.Add(new Hit(e.Id)); } } public record struct Hit(EntityId Who);", true)] // where no destroy takes another row (World.DestroysAlone)
    [TestCase("[ForEach] static void A(Entity e, in P p, ref Reduce<Count> c) { if (p.V < 0) { c.Value.N++; e.Destroy(); } }", true)]
    [TestCase("[ForEach] static void A(Entity e, in F f) { if (f.V < 0) e.SetH(1); if (f.V > 5) System.Console.WriteLine(); }", false)] // a cold branch
    // The entity, a singleton the condition reads and the statements after a return, in a cold branch (ColdBranchTests runs them).
    [TestCase("public struct Census : ISingletonComponent { public int N; } [ForEach] static void A(Entity e, in P p, ref Census c) { if (p.V < 0) c.N = e.Id.Index; }", true)]
    [TestCase("public struct Census : ISingletonComponent { public int N; } [ForEach] static void A(in P p, ref Census c) { if (p.V > (c.N & 1)) return; c.N = c.N * 3 + 1; }", true)]
    [TestCase("[ForEach(Parallel = true)] static void A(Entity e, ref P p) { if (p.V < 0) p.V = e.Id.Index; }", true)]
    [TestCase("[ForEach] static void A(Entity e, ref P p) { p.V = e.Id.Index; if (p.V < 0) p.V = 0; }", false)]              // every row reads the entity
    [TestCase("[ForEach] static void A(Entity e, ref F f) { if (f.V > 0) return; f.V = e.Read<H>().V; }", false)]           // the rest after a return, rewritten with a parameter
    [TestCase("[ForEach] static void A(Entity e, ref F f) { if (f.V < 0) e.SetH(1); if (f.V > 5) f.V = e.Id.Index; }", false)] // a structural change: no cold branch
    [TestCase("[ForEach] static void A(in P p, ref Reduce<Count> c) { c.Value.N++; c.Value.Low = System.Math.Min(c.Value.Low, p.V); }", true)] // reductions
    [TestCase("[ForEach] static void A(in P p, ref Reduce<Count> c) => c.Combine(new Count { N = p.V, Low = p.V });", true)]
    [TestCase("[ForEach(FloatMode = FloatMode.Fast)] static void A(in F f, ref Reduce<Total> t) => t.Value.V += f.V;", true)]
    [TestCase("[ForEach] static void A(in F f, ref Reduce<Total> t) => t.Value.V += f.V;", false)]  // a float sum: Exact
    [TestCase("[ForEach] static void A(in P p, ref Reduce<Ends> e) => e.Value.Last = p.V;", false)]  // not field by field
    [TestCase("[ForEach(FloatMode = FloatMode.Fast)] static void A(ref F f, in H h) => f.V = System.MathF.Sin(f.V) * System.MathF.Exp(h.V);", true)]
    [TestCase("[ForEach(FloatMode = FloatMode.Fast)] static void A(ref D d) => d.V = System.Math.Log2(d.V) + double.Hypot(d.V, 2);", true)]
    [TestCase("[ForEach] static void A(ref F f) => f.V = System.MathF.Cos(f.V);", false)]                 // approximate: Exact
    [TestCase("[ForEach] static void A(ref F f, in G g) => f.V *= System.MathF.Sin(g.Pull);", true)]      // uniform: the scalar call
    [TestCase("[ForEach] static void A(ref F f) => f.V = float.DegreesToRadians(f.V);", true)]            // the runtime's vector form: exact
    [TestCase("[ForEach] static void A(ref F f) => f.V = System.MathF.Atan2(f.V, 1);", false)]            // no vector form
    [TestCase("[ForEach] static void A(ref F f, Maybe<H> h) { if (h.HasValue) f.V += h.Value.V; else f.V = 0; }", true)] // a lane mask
    [TestCase("[ForEach] static void A(ref F f, ReadOnlyMaybe<Two> t) => f.V = t.HasValue && t.Value.A > 0 ? t.Value.B : f.V;", true)]
    [TestCase("[ForEach] static void A(ref F f, Maybe<H> h) { if (!h.HasValue) return; h.Value.V = f.V; }", true)]   // written through
    [TestCase("[ForEach] static void A(ref F f, Maybe<D> d) { if (d.HasValue) f.V++; }", false)]                    // another lane size
    [TestCase("[ForEach(Parallel = true)] static void A(ref F f, Maybe<H> h) { if (h.HasValue) f.V++; }", true)]   // in parallel
    // Switches and patterns as lane masks (Kernel.Switches.cs).
    [TestCase("[ForEach] static void A(ref P p, in Q q) => p.V = q.V switch { 1 => 2, > 5 => 4, _ => 3 };", true)]
    [TestCase("[ForEach] static void A(ref P p, in Q q) => p.V = q.V switch { 0 => 1, > 0 => 2 };", true)]                    // not exhaustive: the rows left go to the method
    [TestCase("[ForEach] static void A(ref F f, in H h) => f.V = h.V switch { float.NaN => 0, < 0 when f.V > 1 => 1, _ => f.V };", true)]
    [TestCase("[ForEach] static void A(ref P p, in Q q) { switch (q.V) { default: p.V++; break; case 1: return; case > 5 when p.V > 0: p.V = 0; break; } }", true)]
    [TestCase("[ForEach] static void A(ref F f, in Two t) => f.V = t is { A: > 0, B: < 1 } ? 1 : 0;", true)]               // a property pattern
    [TestCase("[ForEach] static void A(ref F f, in Duo d) => f.V = d switch { ( > 0, _) => d.A, _ => d.B };", true)]       // a positional one
    [TestCase("[ForEach] static void A(ref P p, in Q q) => p.V = (p.V, q.V) switch { (0, 0) => 1, (_, > 3) => 2, _ => 3 };", true)] // a tuple
    [TestCase("[ForEach] static void A(ref F f) { if (f.V is float x && x > 1) f.V = x * 2; }", true)]                     // a declaration
    [TestCase("[ForEach] static void A(ref Duo d, in F f) => d = f.V switch { > 0 => d with { A = 1 }, _ => new Duo(d.B, d.A) };", true)] // a struct's value
    [TestCase("[ForEach] static void A(ref B8 b, in C8 c) => b.V = c.V switch { 0 => 1, < 10 => (byte)(b.V + 1), _ => b.V };", true)] // narrow lanes
    [TestCase("[ForEach] static void A(ref P p, in Q q) => p.V = Pick(q.V); static int Pick(int v) { switch (v) { case 0: return 1; case > 5: return 2; } return 3; }", true)] // helpers
    [TestCase("[ForEach] static void A(ref F f) => f.V = Sign(f.V); static float Sign(float v) => v switch { < 0 => -1, > 0 => 1, _ => 0 };", true)]
    // [StructLayout(LayoutKind.Sequential)] with no Pack or Size is C#'s own layout; Explicit, Pack and Size are not.
    [TestCase("[System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)] public struct Seq : IComponent { public float X, Y; } [ForEach] static void A(ref Seq s, in F f) => s.X += s.Y * f.V;", true)]
    [TestCase("[System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential, Pack = 0)] public struct Seq : IComponent { public float V; } [ForEach] static void A(ref Seq s) => s.V++;", true)]
    [TestCase("[System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential, Pack = 2)] public struct Seq : IComponent { public float V; } [ForEach] static void A(ref Seq s) => s.V++;", false)]
    // A helper whose value is target-typed (new(...)): inlined where 'var' gives no type, it keeps its return type.
    [TestCase("public record struct Cell2(int X, int Z); static Cell2 At(float v) => new((int)v, (int)v); [ForEach] static void A(ref F f) { var c = At(f.V); f.V = c.X + c.Z; }", true)]
    public void QualifyingMethodsGetAVectorLoop(string members, bool vectorized)
    {
        Driver().RunGeneratorsAndUpdateCompilation(Compile(Components, Lanes, $"[EcsSystem] public ref struct S {{ {members} }}"),
            out var output, out _);
        string generated = output.SyntaxTrees.Single(t => t.FilePath.EndsWith("S.ForEach.g.cs") || t.FilePath.Contains("/S.") && IsCode(t)).ToString();
        Assert.That(output.GetDiagnostics().Where(d => d.Severity == DiagnosticSeverity.Error), Is.Empty, generated);
        // A flat job is one step over Core's lane kernel (SystemGenerator.Lanes.cs), its widths Core's; any other shape
        // gets its loops per width: Vector512 first where the hardware runs it, then Vector<T> for the rows left.
        // (a component of several fields used apart: the kernel on Interleaved's widths, RunInterleaved, shape 7)
        // (lanes of 1, 2 or 8 bytes: a walk per size, ILaneWalk1 / 2 / 8 and Run1 / 2 / 8, shape 8)
        bool kernel = System.Text.RegularExpressions.Regex.IsMatch(generated, @"ILaneWalk[1248]\.Walk<\w+, \w+(?:, \w+)?, M>\(nint i, nint end, ulong word\)")
            && System.Text.RegularExpressions.Regex.IsMatch(generated, @"LaneKernel\.Run(?:Inlined|Interleaved|InterleavedInlined)?[128]?\(ref __lanes, rows\)");
        Assert.That(kernel || generated.Contains("for (nint last = rows - __Vec_"), Is.EqualTo(vectorized), generated);
        if (!kernel)
        {
            Assert.That(generated.Contains("for (nint last = rows - __V512_"), Is.EqualTo(vectorized), generated);
            // (In the job's Execute: a job that marks rows also names Vector.IsHardwareAccelerated in its Vectorizes.)
            int execute = System.Math.Max(0, generated.IndexOf("public void Execute(global::EasyEcs.EntitySpan", System.StringComparison.Ordinal));
            Assert.That(generated.IndexOf("Vector512.IsHardwareAccelerated", execute, System.StringComparison.Ordinal)
                < generated.IndexOf("__Vec.IsHardwareAccelerated", execute, System.StringComparison.Ordinal), Is.EqualTo(vectorized), generated);
        }
        // A vector loop also takes words of rows of which some pass, as a lane mask (IForEachMasked); a parallel one
        // runs each chunk's runs of rows (ForEachBatchParallel).
        bool parallel = members.Contains("Parallel = true");
        Assert.That(generated.Contains("global::EasyEcs.IForEachMasked<") && generated.Contains("ulong pass, "), Is.EqualTo(vectorized), generated); // a parallel method walks masked words too (ForEachMaskedParallel)
        if (parallel && vectorized) Assert.That(generated, Does.Contain("world.ForEachMaskedParallel<"), generated);

        // Skipped means reported: the same method with SimdMode.Require is an error exactly when it got no loop, except
        // where the wide gate alone kept its rows (the Five cases): Require opens the forms the gate refuses.
        // Nor where the per-lane gate kept them (Kernel.PerLane.cs: math with no vector form in a light body).
        // Nor where a read-only method's changes differ by condition or by row (Kernel.Structural.cs: the Require cases).
        if (!vectorized && (members.Contains("ref Five ") || members.Contains("in F f)") && (members.Contains("SetH(f.V)") || members.Contains("else e.Remove<D>()")) || members.Contains("MathF.Cos(") || members.Contains("MathF.Atan2("))) return;
        string required = members.Replace("[ForEach]", "[ForEach(SimdMode = SimdMode.Require)]").Replace("[ForEach(Parallel", "[ForEach(SimdMode = SimdMode.Require, Parallel").Replace("[ForEach(FloatMode", "[ForEach(SimdMode = SimdMode.Require, FloatMode");
        var errors = Diagnose(Components, Lanes, $"[EcsSystem] public ref struct S {{ {required} }}").Result;
        Assert.That(errors.Contains("EECS056"), Is.EqualTo(!vectorized), string.Join(", ", errors));
    }

    // EECS055: the first reason a method that looks meant for a vector loop stays scalar, from Kernel.Vectorize.
    [TestCase("[ForEach] static void A(ref Five t) => t.A = t.B;", "component Five has 5 fields (a vector loop splits up to 4), and gathering the 2 fields it uses takes 11 permutes per 16 rows, for no vector operation; it uses 2 of Five's 5 fields (A, B): split them into a component of their own (a component of 2 fields gets a vector loop)", true)]
    [TestCase("[ForEach] static void A(in B8 b, ref F f) => f.V += b.V;", "lane types byte and float differ in size: a vector loop takes lanes of one size and of twice that size, not 4 times; widen the byte to 2-byte lanes, or split the method so each takes lanes of one size")]
    [TestCase("[ForEach] static void A(ref F f, in L64 l) => f.V = l.V;", "the conversion of 'l.V' from long to float is not supported")]
    [TestCase("[ForEach] static void A(ref P p, in D d) => p.V = (int)d.V;", "the conversion of 'd.V' from double to int is not supported")]
    [TestCase("[ForEach] static void A(ref L64 l, in F f) => l.V = (long)f.V;", "the conversion of 'f.V' from float to long is not supported")]
    [TestCase("[ForEach] static void A(ref F f, in D d) => f.V = (float)System.Math.Floor(d.V / 3) + (float)(d.V % 2);", "'%' of floats is not supported (no vector remainder)")] // the reason of a half
    [TestCase("[ForEach] static void A(ref P p, in L64 l) => p.V = (int)(l.V / 3);", "integer division of lanes of two sizes is not supported")]
    [TestCase("[ForEach] static void A(ref F f) => f.V = System.Math.Clamp(f.V, 2, 1);", "Math.Clamp's min is above its max, so the call throws")]
    [TestCase("[ForEach] static void A(ref F f) => f.V = System.MathF.Round(f.V, 2);", "MathF.Round is not supported")]
    [TestCase("[ForEach] static void A(ref F f) => f.V %= 2;", "'%' of floats is not supported (no vector remainder)")]
    [TestCase("[ForEach] static void A(ref Split s) => s.A++;", "component Split declares fields in several parts, so the order of its fields is not defined: declare them in one part", true)]
    [TestCase("[System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Explicit)] public struct Ex : IComponent { [System.Runtime.InteropServices.FieldOffset(0)] public float V; } [ForEach] static void A(ref Ex e) => e.V++;", "component Ex sets its layout ([StructLayout] with Explicit, Pack or Size)")]
    [TestCase("[System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential, Size = 8)] public struct Sz : IComponent { public float V; } [ForEach] static void A(ref Sz e) => e.V++;", "component Sz sets its layout ([StructLayout] with Explicit, Pack or Size)")]
    [TestCase("[ForEach] static void A(ref L64 l) => l.V %= 10;", "'%' of long lanes by 10, not a power of two, is not supported (no exact vector form for lanes of 8 bytes)")]
    [TestCase("[ForEach] static void A(ref F f) => f.V = M(f.V); static float M(float x) => x > 0 ? M(x - 1) : x;", "it calls S.M, which is recursive")]
    [TestCase("[ForEach] static void A(ref F f) => f.V = M(f.V); static float M(float x) { System.Func<float> g = () => x; return g(); }", "it calls S.M, which declares a lambda")]
    [TestCase("[ForEach] static void A(ref F f) => f.V = M(f.V); static float M(float x) { float y = 0; foreach (var (a, b) in new (float, float)[] { (x, 1) }) y += a * b; return y; }", "it calls S.M, which takes a loop's element apart in the foreach's header: name the element, and take it apart in the loop's body")]
    [TestCase("[ForEach] static void A(ref F f) => f.V = M(f.V); static float M(float x) { if (x < 0) throw new System.Exception(); return x; }", "it calls S.M, which throws or catches")]
    [TestCase("[ForEach] static void A(ref F f) => f.V = M(f.V); static float M(float x) { switch ((int)x) { case 0: goto case 1; case 1: return 1; default: return x; } }", "it calls S.M, which jumps from one switch section to another (goto case)")]
    [TestCase("[ForEach] static void A(ref F f) => f.V = M(f.V); static float M(float x) { lock (typeof(S)) { return x; } }", "it calls S.M, which has a using, lock, fixed, unsafe or checked block")]
    [TestCase("[ForEach] static void A(ref F f) => f.V = M(f.V); static float M(float x) { System.Span<float> s = stackalloc float[2]; return s[0] + x; }", "it calls S.M, which allocates on the stack")]
    [TestCase("[ForEach] static void A(ref F f) => f.V = M(f.V); static float M(float x) { while (x < 2) x++; return x; }", "it calls S.M, which has a loop")]
    [TestCase("[ForEach] static void A(ref F f) => f.V = M(f.V); static float M(float x) { for (int i = 0; i < 20; i++) x++; return x; }", "loop 'for (int __i = 0; __i < 20; __i++)' runs 20 steps: a vector loop runs a loop of the method for one row as its steps one after another, for loops of constant bounds and at most 16 steps")]
    [TestCase("[ForEach] static void A(ref F f) => f.V = M0(f.V); static float M0(float x) => M1(x); static float M1(float x) => M2(x); static float M2(float x) => M3(x); static float M3(float x) => M4(x); static float M4(float x) => M5(x); static float M5(float x) => M6(x); static float M6(float x) => M7(x); static float M7(float x) => M8(x); static float M8(float x) => x;", "it calls S.M8, more than 8 helpers deep")]
    [TestCase("[ForEach] static void A(ref F f) => f.V = Fn(f.V); static readonly System.Func<float, float> Fn = static x => x;", "it calls Func.Invoke, a delegate, whose target the vector loop cannot see")]
    [TestCase("[ForEach] static void A(ref F f) => f.V = B.K(f.V); static readonly Base B = new Base(); } public class Base { public virtual float K(float x) => x;", "it calls Base.K, which is virtual: the vector loop cannot see which override runs")]
    [TestCase("[ForEach] static void A(ref F f) => f.V = Take(ref f) + 1; static float Take(ref F f) { f.V++; return f.V; }", "it calls S.Take, which changes its arguments or its entity, inside an expression: call it in a statement of its own (var r = ...;)", true)] // and none for Take: EECS055 is for [ForEach] methods only
    [TestCase("[ForEach] static void A(ref F f) => f.V = R.Scaled(f.V); } public static class R { static float Scale = 2; public static float Scaled(float x) => x * Scale;", "it calls R.Scaled, whose body names private field 'float R.Scale' of R, which code outside its type (or file) cannot reach: make it internal", true)]
    // Kernel.Arrays.cs: an array a vector loop does not read.
    [TestCase("[ForEach] static void A(ref F f) => f.V += W[1]; static float[] W = { 1, 2 };", "it reads 'W[1]', an element of an array that is not in a static readonly field: a vector loop reads the arrays of such fields, whose references do not change during the run")]
    [TestCase("[ForEach] static void A(ref F f, in P p) => f.V += W[p.V]; static readonly float[] W = Made(); static float[] Made() => new float[4];", "it reads 'W[p.V]' at an index that varies by row, from an array whose length its declaration does not say (= new float[16], = [1, 2]): a vector loop picks lanes from a table of at most 16")]
    [TestCase("[ForEach] static void A(ref F f, in P p) => f.V += W[p.V]; static readonly float[] W = new float[17];", "it reads 'W[p.V]', a table of 17 elements, at an index that varies by row: a vector loop picks lanes from a table of at most 16")]
    [TestCase("[ForEach] static void A(ref F f) { for (int i = 0; i < W.Length; i++) f.V += W[i]; } static readonly float[] W = Made(); static float[] Made() => new float[4];", "loop 'for (int i = 0; i < W.Length; i++)' runs to the length of array 'S.W', which its declaration does not say (= new float[16], = [1, 2]): a vector loop runs a loop of the method for one row as its steps one after another, for loops of constant bounds and at most 16 steps")]
    [TestCase("[ForEach] static void A(ref F f) { foreach (float w in W) f.V += w; } static readonly float[] W = Made(); static float[] Made() => new float[4];", "loop 'foreach (float w in W)' walks array 'S.W', whose length its declaration does not say (= new float[16], = [1, 2]): a vector loop runs a loop of the method for one row as its steps one after another, for loops of constant bounds and at most 16 steps")]
    [TestCase("[ForEach] static void A(ref F f) => f.V += W[-1]; static readonly float[] W = { 1, 2 };", "it reads 'W[-1]' at -1, outside the array (which throws)")]
    [TestCase("[ForEach] static void A(ref F f) { for (int i = 0; i < W.Length; i++) f.V += W[i + 1]; } static readonly float[] W = { 1, 2 };", "it reads element 2 of array 'S.W', which its declaration gives 2 elements (such a row throws)")]
    [TestCase("[ForEach] static void A(Entity e, in P p) { if (p.V < W[1]) e.SetH(1); } static readonly int[] W = { 1, 2 };", "it reads array 'S.W' in a loop that marks rows or emits records: a run whose array is too short goes to the method, which such a loop cannot run during the pass; keep the values in an [InlineArray] of a singleton")]
    [TestCase("[ForEach] static void A(ref F f) { if (f.V > 3) f.V += Store.W[0]; } public static class Store { public static readonly float[] W = { 1, 2 }; static Store() { }", "it reads Store.W only under a condition, and Store has a static constructor, which a vector loop would run before the first row that reads it: give the field its value where it is declared", true)]
    [TestCase("[ForEach] static void A(ref P p, ref int n) { n += p.V + Store.O.N; } } public class Held { public int N; } public static class Store { public static readonly Held O = new Held();", "it takes 'n' by ref, which may lie in what a row reads through static field Store.O: each row must then see what the row before it wrote, and no test before the rows run can tell (count into a Reduce<T> or a singleton)")]
    // The private field is named by a private helper of the helper: a call of that one could not stay in the method.
    [TestCase("[ForEach] static void A(ref F f) => f.V += f.V > 0 ? new Plate(f.V).Soaked(1) : 0; } public readonly struct Plate(float guard) { private static float s_guard = 1; private readonly float _guard = guard; public float Soaked(float x) => Share(x) > 1 ? Share(x) : 0; private float Share(float x) => x * _guard * s_guard;", "it calls Plate.Soaked, whose body names private field 'float Plate.s_guard' of Plate, which code outside its type (or file) cannot reach: make it internal", true)]
    // Kernel.Deconstruction.cs: a value a vector loop does not take apart.
    [TestCase("[ForEach] static void A(ref F f, (int, int) t) { float n = 0; (n, var m) = t; f.V += n + m; }", "'(n, var m) = t' converts a int to 'n', a float: convert it in a statement of its own", true)]
    [TestCase("[ForEach] static void A(ref F f) { var (a, b) = new Two(f.V); f.V = a + b; } public readonly struct Two(float v) { public readonly float V = v; public void Deconstruct(out float a, out float b) { a = V; b = V * 2; }", "Two.Deconstruct does more than set its out parameters from Two's fields ('b = V * 2;')")]
    [TestCase("[ForEach] static void A(ref F f, in Pairs p) { foreach (var (x, y) in p.Of) f.V += x * y; } public struct Pairs : ISingletonComponent { public Two Of; } [System.Runtime.CompilerServices.InlineArray(2)] public struct Two { (float, float) _first; }", "loop 'foreach (var (x, y) in p.Of)' takes its element apart in its header: name the element, and take it apart in the loop's body", true)]
    [TestCase("[ForEach] static void A(ref F f) => f.V = Log(f.V) * 2; static float Log(float x) { System.Console.WriteLine(x); return x; }", "it calls S.Log, which calls Console.WriteLine")]
    [TestCase("[ForEach] static void A(ref F f) { for (int i = 0; i < 20; i++) f.V++; }", "loop 'for (int i = 0; i < 20; i++)' runs 20 steps: a vector loop runs a loop of the method for one row as its steps one after another, for loops of constant bounds and at most 16 steps")]
    // Kernel.Structural.cs: a record a vector loop does not write.
    [TestCase("[ForEach] static void A(Entity e, in F f, Emit<Hit> h) { if (f.V < 0) h.Add(new Hit(e.Id, 1)); } public record struct Hit(EntityId Who, byte Kind);", "it emits 'new Hit(e.Id, 1)': a vector loop emits records of one to 4 numbers of 4 bytes (an EntityId is two), and Hit.Kind is a byte; give it that size, or look it up where the records are read", true)]
    [TestCase("[ForEach] static void A(Entity e, in F f, Emit<Hit> h) { if (f.V < 0) h.Add(new Hit(e.Id, f.V, f.V, f.V)); } public record struct Hit(EntityId Who, float A, float B, float C);", "it emits 'new Hit(e.Id, f.V, f.V, f.V)': a vector loop emits records of one to 4 numbers of 4 bytes (an EntityId is two), and Hit has 5; emit fewer, and look the rest up where the records are read", true)]
    [TestCase("[ForEach] static void A(Entity e, in F f, Emit<Hit> h) { if (f.V < 0) h.Add(new Hit(null, f.V)); } public record struct Hit(string Who, float A);", "it emits 'new Hit(null, f.V)': a vector loop emits records of one to 4 numbers of 4 bytes (an EntityId is two), and Hit holds something else; emit the numbers, and look the rest up where the records are read", true)]
    // A switch over a call on a struct the loop cannot inline (VoxelServer's 'new Nearby(...).Trail(x, z) switch'): the call goes into a pass of its own.
    [TestCase("public readonly struct Near(int v) { public int Dir(int x) { int d = v; for (int i = 0; i < x; i++) d++; return d; } } [ForEach] static void A(ref P p, in Q q) => p.V = new Near(q.V).Dir(1) switch { 1 => 2, _ => 3 };",
        "it switches over a call on struct Near ('new Near(q.V).Dir(1)'), which runs row by row: call Near.Dir in a [ForEach] method of its own that stores the result in a component, and switch over that field here", true)]
    // Kernel.Switches.cs: what a pattern or switch cannot be as lane masks.
    [TestCase("static readonly string K = \"a\"; [ForEach] static void A(ref P p) => p.V = K switch { \"a\" => 1, _ => 2 };",
        "it switches over 'K', a string, which no vector lane holds: a vector loop matches numbers, enums and bools of 4 or 8 bytes, structs of them and tuples of them")]
    [TestCase("static readonly byte K = 1; [ForEach] static void A(ref P p) => p.V = K switch { 1 => 2, _ => 3 };",
        "it switches over 'K', a byte, not a lane type of 4 or 8 bytes")]
    // VoxelServer's Chase: the call gives a byte where the lanes are 4 bytes wide.
    [TestCase("public readonly struct Near(int v) { public byte Dir(int x) { int d = v; for (int i = 0; i < x; i++) d++; return (byte)d; } } [ForEach] static void A(ref P p, in Q q) => p.V = new Near(q.V).Dir(1) switch { 1 => 2, _ => 3 };",
        "it switches over a call on struct Near ('new Near(q.V).Dir(1)'), which runs row by row: call Near.Dir in a [ForEach] method of its own that stores the result in a component field of 4 or 8 bytes (not a byte), and switch over that field here", true)]
    [TestCase("static readonly int[] K = [1]; [ForEach] static void A(ref P p) => p.V = K is [1, ..] ? 1 : 2;",
        "it matches a list pattern ('[1, ..]'), which tests the elements of a list: a vector loop tests lanes, not lists")]
    [TestCase("[ForEach] static void A(ref P p) { if (p.V is object o && o.GetHashCode() > 1) p.V = 1; }",
        "pattern 'object o' declares 'o' as a object, which no vector lane holds: name the value it tests, or a field of it, instead")]
    [TestCase("[ForEach] static void A(Entity e, ref P p) { switch (p.V) { case 1: p.V = 2; goto case 2; case 2: p.V++; break; } if (p.V < 0) e.SetH(1); }",
        "it jumps from one switch section to another ('goto case 2;'): a vector loop runs each section on its own lanes, in a branch of a method that changes structure: a vector loop sends such a branch's rows to the method, which cannot change structure during the pass; move that branch into a [ForEach] method of its own", true)]
    [TestCase("[ForEach] static void A(Entity e, ref P p) { switch (p.V) { case 1: for (int i = 0; i < 20; i++) p.V++; break; } if (p.V < 0) e.SetH(1); }",
        "loop 'for (int i = 0; i < 20; i++)' runs 20 steps: a vector loop runs a loop of the method for one row as its steps one after another, for loops of constant bounds and at most 16 steps, in a branch of a method that changes structure: a vector loop sends such a branch's rows to the method, which cannot change structure during the pass; move that branch into a [ForEach] method of its own", true)]
    [TestCase("[ForEach] static void A(ref F f, in H h) => h.V.ToString();", "it calls Single.ToString, which is defined in another assembly")]
    [TestCase("[ForEach] static void A(in B8 b, ref C8 c) { float d = b.V; c.V = (byte)d; }", "local 'd' is a float, not a lane type of 1 or 2 bytes")]
    [TestCase("[ForEach] static void A(in P p, ref Purse u) => u.Sum = p.V + 1L;", "it writes 'u.Sum', which is neither a local nor the lane of a component taken by ref")] // the write, not the conversion of its value
    [TestCase("[ForEach(Parallel = true)] static void A(ref F f, ref int n) => n++;", "it takes 'n' by ref in parallel, one variable for every thread: reduce into a Reduce<T>")]
    [TestCase("[ForEach] static void A(in P p, ref int n) { n += p.V; if (n > 9) n = 0; }", "it writes 'n', the caller's by ref, other than as one reduction ('n += e' (-=, ++, *=, &=, |=, ^=) or 'n = Math.Min(n, e)' (Max)), or reads it besides: each row then needs what the rows before it left")]
    [TestCase("[ForEach] static void A(ref P p, ref int n) { n += p.V; p.V = n; }", "it writes 'n', the caller's by ref, other than as one reduction ('n += e' (-=, ++, *=, &=, |=, ^=) or 'n = Math.Min(n, e)' (Max)), or reads it besides: each row then needs what the rows before it left")] // a running prefix
    [TestCase("[ForEach] static void A(in F f, ref float sum) => sum += f.V;", "it sums floats into 'sum' in the order of the rows, which one sum per lane does not keep: set FloatMode = FloatMode.Fast to accept a sum that is not bit for bit the method's")]
    [TestCase("[ForEach] static void A(in F f, ref float all) => all *= f.V;", "it multiplies floats into 'all' in the order of the rows, which one product per lane does not keep: set FloatMode = FloatMode.Fast to accept a product that is not bit for bit the method's")]
    [TestCase("[ForEach] static void A(in F f, ref Reduce<Total> t) => t.Value.V += f.V;", "the float sum Total.V would add its rows in another order (one sum per lane): set FloatMode = FloatMode.Fast to accept a sum that is not bit for bit the method's")]
    [TestCase("[ForEach] static void A(in P p, ref Reduce<Ends> e) => e.Value.Last = p.V;", "Ends.Combine sets First to 'a.First', not one operation (+, *, &, |, ^, Min, Max) of both sides' First")]
    [TestCase("public struct Low : ISingletonComponent, IReduction<Low> { public int N { get; set => field = Math.Min(value, 9); } public static Low Identity => default; public static Low Combine(Low a, Low b) => new() { N = a.N + b.N }; } [ForEach] static void A(in P p, ref Reduce<Low> r) => r.Value.N += p.V;", "property Low.N of the reduction has an accessor with code of its own: the lanes fold into plain fields and auto-properties")]
    [TestCase("public readonly record struct Kills(int N) : ISingletonComponent, IReduction<Kills> { public static Kills Identity => default; public static Kills Combine(Kills a, Kills b) => new(a.N + b.N); } [ForEach] static void A(in P p, ref Reduce<Kills> k) => k.Combine(new Kills(p.V));", "property Kills.N of the reduction cannot be set: remove readonly from Kills", true)]
    [TestCase("public partial struct Top : ISingletonComponent { [Max] public float V; } [ForEach] static void A(in F f, ref Reduce<Top> t) { if (f.V > t.Value.V) t.Value.V = f.V; }", "'f.V > t.Value.V' skips a NaN and keeps the first of 0 and -0, which the lanes cannot follow: write t.Value.V = Math.Max(t.Value.V, f.V)", true)]
    [TestCase("[ForEach] static void A(in B8 b, ref Reduce<Wide> w) => w.Value.N += b.V;", "field Wide.N of the reduction is a int, not a lane type of 1 or 2 bytes: a vector loop only counts rows into it (+= 1)")]
    [TestCase("[ForEach] static void A(in P p, ref Reduce<Count> c) { long x = p.V; c.Value.N += x; }", "it writes 'c.Value.N += x', where Count.Combine takes the sum of N")]
    [TestCase("[ForEach] static void A(ref P p, ref Reduce<Count> c) { c.Value.N += p.V; p.V = c.Value.N; }", "it reads 'c.Value.N', a partial result the lanes of a vector loop hold in parts")]
    [TestCase("[ForEach(Parallel = true)] static void A(ref Five t) => t.A = t.B;", "component Five has 5 fields (a vector loop splits up to 4), and gathering the 2 fields it uses takes 11 permutes per 16 rows, for no vector operation; it uses 2 of Five's 5 fields (A, B): split them into a component of their own (a component of 2 fields gets a vector loop)", true)] // parallel too
    [TestCase("[ForEach] static void A(ref F f, Maybe<D> d) { if (d.HasValue) f.V++; }", "lane types float and double differ in size")]
    [TestCase("[ForEach] static void A(ref F f) => f.V = System.MathF.Sin(f.V);", "MathF.Sin has no vector form bit for bit, and the rest of the body is too light for a vector loop calling it once per lane to pay (0 vector operations, 8 per call needed): set FloatMode = FloatMode.Fast (vector forms within a few ulps), or SimdMode = SimdMode.Require")]
    [TestCase("[ForEach] static void A(ref D d) => d.V = double.Hypot(d.V, 1);", "Double.Hypot is not bit-exact in vector form: set FloatMode = FloatMode.Fast")]
    [TestCase("[ForEach(FloatMode = FloatMode.Fast)] static void A(ref F f) => f.V = System.MathF.Atan2(f.V, 1);", "MathF.Atan2 has no vector form in .NET 10, and the rest of the body is too light for a vector loop calling it once per lane to pay (0 vector operations, 8 per call needed): set SimdMode = SimdMode.Require to take the loop anyway")]
    [TestCase("[ForEach(FloatMode = FloatMode.Fast)] static void A(ref D d) => d.V = System.Math.Pow(d.V, 5);", "Math.Pow has no vector form in .NET 10, and the rest of the body is too light for a vector loop calling it once per lane to pay (0 vector operations, 8 per call needed): set SimdMode = SimdMode.Require to take the loop anyway")]
    [TestCase("[ForEach] static void A(ref F f) => f.V = System.MathF.Pow(f.V, 5);", "MathF.Pow has no vector form bit for bit, and the rest of the body is too light for a vector loop calling it once per lane to pay (0 vector operations, 8 per call needed): set FloatMode = FloatMode.Fast (vector forms within a few ulps), or SimdMode = SimdMode.Require")]
    [TestCase("[ForEach] static void A(ref F f) => f.V = System.MathF.Pow(f.V, 2);", "MathF.Pow has no vector form bit for bit, and the rest of the body is too light for a vector loop calling it once per lane to pay (0 vector operations, 8 per call needed): set FloatMode = FloatMode.Fast (vector forms within a few ulps), or SimdMode = SimdMode.Require")]
    [TestCase("[ForEach] static void A(ref F f) => f.V = System.MathF.Tanh(f.V);", "MathF.Tanh has no vector form bit for bit, and the rest of the body is too light for a vector loop calling it once per lane to pay (0 vector operations, 8 per call needed): set FloatMode = FloatMode.Fast (vector forms within a few ulps), or SimdMode = SimdMode.Require")]
    [TestCase("[ForEach(FloatMode = FloatMode.Fast)] static void A(ref D d) => d.V = System.Math.Tanh(d.V);", "Math.Tanh has no vector form in .NET 10, and the rest of the body is too light for a vector loop calling it once per lane to pay (0 vector operations, 8 per call needed): set SimdMode = SimdMode.Require to take the loop anyway")]
    [TestCase("[ForEach] static void A(ref B8 b, in C8 c) => b.V = (byte)System.Math.Min(b.V - c.V, 10);", "'(byte)System.Math.Min(b.V - c.V, 10)' keeps the low bits of an int the vector loop cannot compute in 8-bit lanes (it may leave [0, 255] and [-128, 127])")]
    [TestCase("[ForEach] static void A(ref B8 b, in C8 c) => b.V = (byte)((b.V * c.V) >> 8);", "the shift '(b.V * c.V) >> 8' needs bits of an int that 8-bit lanes do not hold")]
    [TestCase("[ForEach] static void A(ref B8 b, in C8 c) => b.V = (byte)(b.V << c.V);", "the shift 'b.V << c.V' is by a count that is not a constant")]
    [TestCase("[ForEach] static void A(ref B8 b, in C8 c) => b.V = (byte)(b.V / (c.V + 1));", "integer division ('b.V / (c.V + 1)') by a value that differs per row is not supported in 8-bit lanes (it throws on 0)")]
    [TestCase("[ForEach] static void A(ref B8 b, in S8 s) { if (b.V > s.V) b.V = 0; }", "'b.V > s.V' compares ints that 8-bit lanes do not hold")]
    [TestCase("[ForEach] static void A(ref Sixteen r, in G g) { r.F0 += r.F2 * g.Pull; r.F1 += r.F3 * g.Pull; }", "component Sixteen has 16 fields (a vector loop splits up to 4), and gathering the 4 fields it uses takes 42 permutes per 16 rows, more than its 4 vector operations gain; it uses 4 of Sixteen's 16 fields (F0, F1, F2, F3): split them into a component of their own (a component of 4 fields gets a vector loop)", true)]
    // Three or five fields of a 16-word row: AVX-512's permutes pay, but its loop would keep 16 loaded vectors and a level
    // of merges, past the IL locals a runner inlines (D135), and ARM64's table lookups do not pay.
    [TestCase("[ForEach] static void A(ref Sixteen r, in G g) { r.F0 = r.F0 - r.F7 * g.Pull; r.F15 = System.MathF.Min(r.F15 + r.F0, 10) * 0.5f + g.Pull * g.Pull; }", "component Sixteen has 16 fields (a vector loop splits up to 4), and gathering the 3 fields it uses declares 33 locals per 16 rows, past the 32 a job's loop may declare to be inlined; it uses 3 of Sixteen's 16 fields (F0, F7, F15): split them into a component of their own (a component of 3 fields gets a vector loop)", true)]
    [TestCase("[ForEach] static void A(ref Sixteen r, in G g) => r.F0 = r.F0 * g.Pull + r.F3 * r.F6 - r.F9 * r.F12 + r.F3 * g.Pull - r.F6 * r.F9 + r.F12;", "component Sixteen has 16 fields (a vector loop splits up to 4), and gathering the 5 fields it uses declares 33 locals per 16 rows, past the 32 a job's loop may declare to be inlined", false)]
    [TestCase("[ForEach] static void A(ref Unit u) { if (u.Alive) u.Hp--; }", "field Unit.Alive is a bool among 4 fields: a vector loop takes a bool in a component of its own (one byte per row)", true)]   // always the user's to fix: a Warning
    // A bool the method uses alone (VoxelServer's Body and Exposure): moving it out is the rewrite, which the split fix makes.
    [TestCase("public record struct Body(bool OnGround, bool Blocked) : IComponent; [ForEach] static void A(ref F f, in Body b) { if (b.OnGround) f.V = 0; }", "field Body.OnGround is a bool among 2 fields: a vector loop takes a bool in a component of its own (one byte per row); it uses 1 of Body's 2 fields (OnGround): move it into a component of its own (a component of one field gets a vector loop)", true)]
    [TestCase("public record struct Body(bool OnGround, bool Blocked) : IComponent; [ForEach(Parallel = true)] static void A(ref F f, in Body b, ref int k) { if (b.OnGround) k++; }", "it takes 'k' by ref in parallel, one variable for every thread: reduce into a Reduce<T>", false)]   // a later parameter's reason wins over the split
    [TestCase("public record struct Body(bool OnGround, bool Blocked) : IComponent; [ForEach] static void A(ref F f, in Body b) { if (b.OnGround && b.Blocked) f.V = 0; }", "field Body.OnGround is a bool among 2 fields: a vector loop takes a bool in a component of its own (one byte per row)", true)]   // two bools: still a bool among fields
    [TestCase("[ForEach] static void A(ref Px p, in B8 b) => p.R = (byte)(p.R + b.V);", "component Px has 2 fields of byte: a vector loop splits fields of 4 or 8 bytes, and takes narrower ones only when the method does the same to each field; it uses 1 of Px's 2 fields (R): move it into a component of its own (a component of one field gets a vector loop)", true)]
    [TestCase("[ForEach] static void A(ref Px p) => p.R = (byte)(p.R + p.G);", "component Px has 2 fields of byte: a vector loop splits fields of 4 or 8 bytes, and takes narrower ones only when the method does the same to each field")]
    [TestCase("[ForEach] static void A(ref F f, in Pos p) => f.V = System.Numerics.Vector2.Dot(p.Value, p.Value);", "Vector2.Dot adds the fields of a vector together, in an order not proven to be the scalar code's")]
    [TestCase("[ForEach] static void A(ref F f, in Pos p) => f.V = p.Value.Length();", "Vector2.Length adds the fields of a vector together, in an order not proven to be the scalar code's")]
    [TestCase("public struct Dial(float v) : IComponent { public float V = v * 2; } [ForEach] static void A(ref Dial d) => d = new Dial(d.V);", "Dial's constructor also gives 'V' its initial value ('v * 2')")]
    [TestCase("public struct Dial(float v, float w) : IComponent { public float V = v; } [ForEach] static void A(ref Dial d) => d = new Dial(d.V, 1);", "the parameter 'w' of Dial's constructor sets no field: give a field its value ('_w = w')")]
    [TestCase("public struct Dial(float v) : IComponent { public float V = v; public readonly float Twice() => v * 2; } [ForEach] static void A(ref Dial d) => d = new Dial(d.V);", "a member of Dial reads its constructor's parameter 'v': read the field 'V' instead")]
    [TestCase("[ForEach] static void A(ref Odd o) => o = new Odd(o.Y, o.X);", "Odd's constructor does more than set fields from its parameters ('Y = x + y;')")]
    [TestCase("[ForEach] static void A(ref F f, in H h) { ref var v = ref f.V; v += h.V; }", "ref local 'v' is not supported: name the parameter's fields instead", true)]
    [TestCase("[ForEach] static void A(ref F f, in H h) { float v; v = h.V; f.V = v; }", "local 'v' has no initializer: give it its value where it is declared", true)]
    [TestCase("public partial struct Low : ISingletonComponent { public EntityId Id; [MinBy] public float V; } [ForEach] static void A(Entity e, in F f, ref Reduce<Low> l) { if (f.V <= l.Value.V) l.Value = new Low { Id = e.Id, V = f.V }; }",
        "it keeps a row of Low in a form a vector loop does not read: write 'if (key < r.Value.V) r.Value = new Low { V = key, Id = entity.Id };' with nothing else in the branch", true)] // <= keeps the later row of a tie
    [TestCase("public partial struct Low : ISingletonComponent { public EntityId Id; public int N; [MinBy] public float V; } [ForEach] static void A(Entity e, in F f, ref Reduce<Low> l) { if (f.V < l.Value.V) l.Value = new Low { Id = e.Id, V = f.V }; }",
        "it reduces into Low, which keeps the row with the lowest V: a vector loop keeps the key and the row's entity, and Low holds Id, N besides its key")]
    [TestCase("public partial struct Low : ISingletonComponent { public EntityId Id; [MinBy] public long V; } [ForEach] static void A(Entity e, in L64 f, ref Reduce<Low> l) { if (f.V < l.Value.V) l.Value = new Low { Id = e.Id, V = f.V }; }",
        "it reduces into Low, which keeps the row with the lowest V, a long: a vector loop keeps a key of 4 bytes (int, uint, float) beside the row's index")]
    [TestCase("[ForEach] static void A(Entity e, ref F f) => f.V = e.Id.Index;", "it uses the Entity in 'e.Id.Index': a vector loop takes the entity's id in a record and its own Set, Remove, Disable, Enable or Destroy; read components as parameters (a tag as [With<T>] / [Without<T>], or a Maybe<T>)", true)]
    [TestCase("public record struct Wide2(int A, long B); static Wide2 At(float v) => new((int)v, 1); [ForEach] static void A(ref F f) { var c = At(f.V); f.V = c.A; }", "local 'c' is a S.Wide2, not a lane type of 4 or 8 bytes")] // the helper's new(...) keeps its type in 'var c'
    [TestCase("[System.Runtime.CompilerServices.InlineArray(4)] public struct Quad { private float _q; } public struct Held : IComponent { public float V; public Quad Q; } [ForEach] static void A(ref Held h) => h.V += 1;", "component Held holds an inline array and has 5 lanes: a vector loop splits up to 4 fields of a row, and takes more only when the method does the same to each lane (a flat loop); it uses 1 of Held's fields (V) and not the array: move it into a component of its own (a component of one field gets a vector loop)", true)] // as many values as its length, never one lane
    [TestCase("[System.Runtime.CompilerServices.InlineArray(8)] public struct Ids { private EntityId _e; } public struct Around : IComponent { public Ids Of; } public struct Seen : IComponent { public EntityId Id; } [ForEach] static void A(in Around a, ref Seen s) => s.Id = a.Of[1];", "component Around holds an inline array and has 16 lanes: a vector loop splits up to 4 fields of a row, and takes more only when the method does the same to each lane (a flat loop)", false)] // what the row loop could not read: the reason is the component's
    [TestCase("[System.Runtime.CompilerServices.InlineArray(4)] public struct Quad { private float _q; } public struct Held : IComponent { public Quad Q; } [ForEach] static void A(ref Held h, in H x) { for (int k = 0; k < (int)x.V; k++) h.Q[k] += 1; }", "loop 'for (int k = 0; k < (int)x.V; k++)' does not compare its counter 'k' with < or <= to a constant: a vector loop runs a loop of the method for one row as its steps one after another, for loops of constant bounds and at most 16 steps")]
    [TestCase("public struct Many : IComponent { public float V; } [ForEach] static void A(ref Many m) { for (int k = 0; k < 17; k++) m.V += k; }", "loop 'for (int k = 0; k < 17; k++)' runs 17 steps: a vector loop runs a loop of the method for one row as its steps one after another, for loops of constant bounds and at most 16 steps")]
    [TestCase("[System.Runtime.CompilerServices.InlineArray(4)] public struct Quad { private float _q; } public struct Held : IComponent { public Quad Q; } [ForEach] static void A(ref Held h, in P q) => h.Q[q.V] += 1;", "it reads 'h.Q[q.V]' at an index that is not a constant: a vector loop reads an inline array's elements at constants or the counter of a loop of constant bounds of at most 16 steps")]
    [TestCase("[System.Runtime.CompilerServices.InlineArray(4)] public struct Quad { private float _q; } public struct Held : IComponent { public Quad Q; } [ForEach] static void A(ref Held h) { for (int k = 0; k < 4; k++) { if (h.Q[k] > 1) break; h.Q[k] += 1; } }", "loop 'for (int k = 0; k < 4; k++)' leaves an iteration early ('break;'): a vector loop runs every step of a loop of the method for one row; write the rest of the step under an if")]
    [TestCase("[System.Runtime.CompilerServices.InlineArray(17)] public struct Long17 { private float _q; } public struct Held : IComponent { public Long17 Q; } [ForEach] static void A(ref Held h) => h.Q[0] += 1;", "field Held.Q is an inline array of 17 elements: a vector loop reads one of at most 16 as lanes")]
    [TestCase("public struct Oct { public int A, B, C, D, E, F, G, H; } public struct Stats : IComponent { public Oct V; } public struct Base : IComponent { public Oct V; } [ForEach] static void A(ref Stats s, ref P p, in Base b) { if (p.V <= 0) { s.V = b.V; p.V = 1; } }",
        "component Stats has 8 fields (a vector loop splits up to 4): a whole value of more is a flat loop, when the method does the same to each of its lanes, every statement on one lane of each whole value, and reads a component of one field as its row's value without writing it")] // a row's value written (shape 12)
    [TestCase("public struct Oct { public int A, B, C, D, E, F, G, H; } public struct Stats : IComponent { public Oct V; } public struct Base : IComponent { public Oct V; } [ForEach] static void A(ref Stats s, in Base b) { s.V = b.V; s.V.A += 1; }",
        "component Stats has 8 fields (a vector loop splits up to 4): a whole value of more is a flat loop, when the method does the same to each of its lanes, every statement on one lane of each whole value, and reads a component of one field as its row's value without writing it")] // one lane apart
    [TestCase("public struct Hex { public int A, B, C, D, E, F, G, H, I, J, K, L, M, N, O, Q; } public struct Stats : IComponent { public Hex V; } public struct Base : IComponent { public Hex V; } [ForEach] static void A(ref Stats s, in Base b, in P p) { if (p.V <= 0) s.V = b.V; }",
        "component Stats has 16 fields (a vector loop splits up to 4); it writes a whole value under a condition: a vector loop would load and store every row's value where the method copies the passing rows alone")] // a select of a whole value of a row a vector (shapes 12, 32)
    [TestCase("public struct Oct { public int A, B, C, D, E, F, G, H; } public struct Stats : IComponent { public Oct V; } public struct Base : IComponent { public Oct V; } [ForEach] static void A(ref Stats s, in Base b) => s.V = b.V;",
        "component Stats has 8 fields (a vector loop splits up to 4); it only copies whole values: the method's copy of a row is already vector moves, which a vector loop would not shorten")] // a copy of a whole value (shape 12)
    public void ScalarLoopsNameTheirReason(string members, string reason, bool fixable = false)
    {
        var diagnostics = Analyze([Components, Lanes, $"public static partial class S {{ {members} }}"]).Result.Where(d => d.Id == "EECS055").ToArray();
        Assert.That(diagnostics.Select(d => d.GetMessage()), Is.EqualTo(new[] { $"[ForEach] method 'A' runs one row at a time, without a vector loop: {reason}" }));
        // A rewrite the message names is a warning; what the method computes (a call, a conversion, a division) a suggestion.
        Assert.That(diagnostics[0].Severity, Is.EqualTo(fixable ? DiagnosticSeverity.Warning : DiagnosticSeverity.Info));
    }

    // Not meant for a vector loop (or vectorized, or opted out): no EECS055.
    [TestCase("[ForEach] static void A(ref F f, in H h) => f.V += h.V;")]                              // vectorized
    [TestCase("public struct Oct { public int A, B, C, D, E, F, G, H; } public struct Stats : IComponent { public Oct V; } public struct Base : IComponent { public Oct V; } [ForEach] static void A(ref Stats s, in Base b, in P p) { if (p.V <= 0) s.V = b.V; }")] // stored under a mask at AVX-512 (shape 32)
    [TestCase("[ForEach(SimdMode = SimdMode.Off)] static void A(ref Five t) => t.A = t.B;")]              // opted out
    [TestCase("[ForEach] static void A(ref Holder h) { }")]                                             // not numeric fields
    [TestCase("[ForEach] static void A(System.Span<F> f) { }")]                                          // a batch method
    [TestCase("[ForEach(FloatMode = FloatMode.Fast)] static void A(in F f, ref Reduce<Total> t) => t.Value.V += f.V;")] // vectorized
    [TestCase("[EntityMethod] static void A(ref F f, in H h) => f.V = h.V.GetHashCode();")]
    [TestCase("public partial struct Low : ISingletonComponent { public EntityId Id; [MinBy] public float V; } [ForEach] static void A(Entity e, in F f, ref Reduce<Low> l) { if (f.V < l.Value.V) l.Value = new Low { Id = e.Id, V = f.V }; }")] // a kept row: vectorized
    [TestCase("public partial record struct Hi(EntityId Who, [MaxBy] int V) : ISingletonComponent; [ForEach(Parallel = true)] static void A(Entity e, in P p, ref Reduce<Hi> h) { if (h.Value.V < p.V) h.Value = new Hi(e.Id, p.V); }")]                // one entity: no loop
    [TestCase("public struct Acc : ISingletonComponent { public float Sum; } [ForEach] static void A(in F f, ref Acc a) => a.Sum += f.V;")] // accumulated by hand: EECS086 when a system resets it, a running total otherwise
    public void MethodsNotMeantForAVectorLoopGetNoMessage(string members)
    {
        var ids = Analyze([Components, Lanes, $"public static partial class S {{ {members} }}"]).Result.Select(d => d.Id);
        Assert.That(ids, Has.None.EqualTo("EECS055"));
    }

    [TestCase("[ForEach(SimdMode = SimdMode.Require)] static void A(Entity e, ref F f) => f.V = e.Id.Index;", "it uses the Entity in 'e.Id.Index': a vector loop takes the entity's id in a record and its own Set, Remove, Disable, Enable or Destroy; read components as parameters (a tag as [With<T>] / [Without<T>], or a Maybe<T>)")]
    [TestCase("[ForEach(SimdMode = SimdMode.Require)] static void A(Entity e, ref F f) { f.V--; if (f.V <= 0) e.SetH(f.V); }", "'e.SetH(f.V)' sets H to a value that differs per row: a vector loop gives the rows it marks one value; set the tag here and the value in a [ForEach] method over the tag")]
    [TestCase("[ForEach(SimdMode = SimdMode.Require)] static void A(Entity e, ref F f) { f.V--; if (f.V < 0) e.Set(new H()); else e.Remove<D>(); }", "it makes two structural changes under different conditions ('e.Set(new H())' and 'e.Remove<D>()'): a vector loop gives the rows it marks the same changes; split the method into one [ForEach] method per condition")]
    [TestCase("[ForEach(SimdMode = SimdMode.Require)] static void A(Entity e, ref F f) => f.V += e.Read<H>().V;", "it uses the Entity in 'e.Read<H>()': a vector loop takes the entity's id in a record and its own Set, Remove, Disable, Enable or Destroy; read components as parameters (a tag as [With<T>] / [Without<T>], or a Maybe<T>)")]
    [TestCase("[ForEach(SimdMode = SimdMode.Require)] static void A(Entity e, ref F f) { if (e.Has<H>()) f.V++; }", "it uses the Entity in 'e.Has<H>()': a vector loop takes the entity's id in a record and its own Set, Remove, Disable, Enable or Destroy; read components as parameters (a tag as [With<T>] / [Without<T>], or a Maybe<T>)")]
    [TestCase("[ForEach(SimdMode = SimdMode.Require)] static void A(Entity e, ref F f) { if (f.V < 0) e.RemoveF(); f.V++; }", "it changes F, which it also takes as 'f', and uses 'f' after the change ('f.V'): the change would be seen at once by the method and after the pass by a vector loop; change it last, or in a [ForEach] method of its own")]
    [TestCase("[ForEach(SimdMode = SimdMode.Require)] static void A(Entity e, ref F f) { for (int i = 0; i < 2; i++) { if (f.V < 0) e.RemoveF(); } }", "it changes F, which it also takes as 'f', and uses 'f' after the change ('f.V'): the change would be seen at once by the method and after the pass by a vector loop; change it last, or in a [ForEach] method of its own")]
    [TestCase("[ForEach(SimdMode = SimdMode.Require)] static void A(ref F f, in H h) => f.V = h.V switch { > 0 => f.V++, _ => 0 };", "'f.V++' changes 'f.V' inside '> 0 => f.V++', which runs it for some rows only: write the change in a statement of its own")]
    [TestCase("[ForEach(SimdMode = SimdMode.Require)] static void A(ref F f) => f.V = f.V + f.V++;", "it reads 'f.V' before 'f.V++' changes it in one statement: write the change in a statement of its own")]
    [TestCase("[ForEach(SimdMode = SimdMode.Require)] static void A(ref B8 b, in C8 c) => b.V = (byte)(b.V / 3);", "'/' by 3 is not supported in 8-bit lanes: there a division is a shift (or a mask) only by a power of two and of a value that is never negative; 4-byte lanes divide by any constant (an int field)")]
    [TestCase("[ForEach(SimdMode = SimdMode.Require)] static void A(ref F f, in DynamicBuffer<int> items) => f.V = items.Count;", "it takes a DynamicBuffer<Int32> ('items'), a list per row, which no lane holds: the method runs row by row, and its loops over the buffer's elements get vector forms of their own")]
    [TestCase("[ForEach(SimdMode = SimdMode.Require)] static void A(Entity e, in F f) { if (f.V < 0) e.Clone(); }", "it calls 'e.Clone()': a vector loop applies one Set, Remove, Disable, Enable or Destroy of one component to the rows it marks")]
    [TestCase("[ForEach(SimdMode = SimdMode.Require)] static void A(Entity e, in F f) { if (f.V < 0) e.SetH(1); if (f.V > 5) System.Console.WriteLine(); }", "it calls Console.WriteLine, which is defined in another assembly, in a branch of a method that changes structure: a vector loop sends such a branch's rows to the method, which cannot change structure during the pass; move that branch into a [ForEach] method of its own")]
    [TestCase("[ForEach(SimdMode = SimdMode.Require, Parallel = true)] static void A(ref F f, in B8 b) => f.V++;", "lane types byte and float differ in size: a vector loop takes lanes of one size and of twice that size, not 4 times; widen the byte to 2-byte lanes, or split the method so each takes lanes of one size")]
    [TestCase("[ForEach(SimdMode = SimdMode.Require)] static void A(ref F f, Scratch<int> s) => f.V += s.Value;", "it takes a Scratch<Int32>: working memory a row at a time, not one per lane")]
    [TestCase("public struct Aim : IComponent { public EntityId Target; } [ForEach(SimdMode = SimdMode.Require)] static void A(ref F f, in Aim a, Lookup<D> d) { if (d.Has(a.Target)) f.V = 1; }", "it reads Lookup<D>, whose fields are not all lanes of 4 bytes (float, int, uint): a vector loop gathers only those")]
    [TestCase("[ForEach(SimdMode = SimdMode.Require)] static void A(ref F f, in Link l, Lookup<Owned> o) { if (o.TryFind(l.Target, out var e)) f.V = 1; }", "it probes an index ('o.TryFind(l.Target, out var e)'): a key probe has no vector form; a vector loop reads other entities only at an EntityId")]
    [TestCase("[ForEach(SimdMode = SimdMode.Require)] static void A(ref F f, in Link l, Lookup<Owned> o) { if (!o.TryFind(l.Target, out var e)) return; f.V = 1; }", "it probes an index ('o.TryFind(l.Target, out var e)'): a key probe has no vector form; a vector loop reads other entities only at an EntityId")]
    [TestCase("[ForEach(SimdMode = SimdMode.Require)] static void A(ref F f, in Link l, Lookup<Owned> o) { if (!o.TryFind(l.Target, out var e) || f.V == 0) return; f.V = 1; }", "it probes an index ('o.TryFind(l.Target, out var e)'): a key probe has no vector form; a vector loop reads other entities only at an EntityId")]
    public void ARequiredVectorLoopThatDoesNotQualifyIsAnError(string members, string reason)
    {
        var diagnostics = Analyze([Components, Lanes, $"[EcsSystem] public ref struct S {{ {members} }}"]).Result.Where(d => d.Id.StartsWith("EECS05")).ToArray();
        Assert.That(diagnostics.Select(d => d.Id + " " + d.GetMessage()),
            Is.EqualTo(new[] { $"EECS056 [ForEach(SimdMode = SimdMode.Require)] method 'A' gets no vector loop: {reason}" }));
        Assert.That(diagnostics[0].Severity, Is.EqualTo(DiagnosticSeverity.Error));
    }

    [Test]
    public void SimdOffKeepsAQualifyingMethodScalar()
    {
        Driver().RunGeneratorsAndUpdateCompilation(Compile(Components, Lanes,
            "[EcsSystem] public ref struct S { [ForEach(SimdMode = SimdMode.Off)] static void A(ref F f, in H h) => f.V += h.V; [ForEach(SimdMode = SimdMode.Require)] static void B(ref F f) => f.V++; }"),
            out var output, out _);
        string generated = output.SyntaxTrees.Single(t => IsCode(t)).ToString();
        Assert.That(output.GetDiagnostics().Where(d => d.Severity == DiagnosticSeverity.Error), Is.Empty, generated);
        Assert.That(generated, Does.Contain("internal ref struct AJob0 : __IForEach_"), generated);  // per row
        Assert.That(generated, Does.Contain("internal ref struct BJob1 : global::EasyEcs.IForEachMasked<"), generated);
        // B only: a flat job (f.V++ adds a constant of ones), its batch and masked forms one walk over the lane kernel
        Assert.That(generated, Does.Contain("LaneKernel.RunInlined(ref __lanes, rows);").And.Contain("LaneKernel.RunMasked(ref __lanes, pass, rows);"), generated);
        Assert.That(System.Text.RegularExpressions.Regex.Matches(generated, @"\.Load(Unsafe)?\(ref e").Count, Is.EqualTo(1), generated);
    }

    [Test]
    public void AVectorLoopLoadsOnlyTheColumnsItUses()
    {
        // H filters the rows (a component of the query) but the method never reads it: its column is not loaded.
        Driver().RunGeneratorsAndUpdateCompilation(Compile(Components, Lanes,
            "[EcsSystem] public ref struct S { [ForEach(SimdMode = SimdMode.Require)] static void A(ref F f, in H h) => f.V++; }"),
            out var output, out _);
        string generated = output.SyntaxTrees.Single(t => IsCode(t)).ToString();
        Assert.That(output.GetDiagnostics().Where(d => d.Severity == DiagnosticSeverity.Error), Is.Empty, generated);
        Assert.That(generated, Does.Contain("var __c1_0 = LF.Load(ref e1, i);"), generated); // a flat job: the lane kernel's walk
        Assert.That(generated, Does.Not.Contain("__c2_0").And.Not.Contain("e2 = ref"), generated);
    }

    // Each field alike (field i of every component to field i, the same operations): the columns as flat lanes.
    [TestCase("[ForEach] static void A(ref Two t, in Push u) { t.A += u.A * 2; t.B += u.B * 2; }", true)]
    [TestCase("[ForEach] static void A(ref Two t, in G g) { if (t.A > 1) t.A = 0; if (t.B > 1) t.B = 0; t.A -= g.Pull; t.B -= g.Pull; }", true)]
    [TestCase("[ForEach] static void A(ref Two t, in Push u) { t.A += u.A * 2; t.B += u.B * 3; }", false)]   // other operations
    [TestCase("[ForEach] static void A(ref Two t, in Push u) { t.A += u.B; t.B += u.A; }", false)]          // field A from B
    [TestCase("[ForEach] static void A(ref Two t, in Push u) => t.A += u.A;", true)]                       // B left alone: selected (FieldLaneTests)
    [TestCase("[ForEach] static void A(ref Two t, in Push u) { float d = u.A; t.A += d; t.B += u.B; }", false)] // a local
    [TestCase("[ForEach] static void A(ref Two t, in F f) { t.A += f.V; t.B += f.V; }", true)]             // one field spread over two (shape 32)
    [TestCase("[ForEach] static void A(ref Two t, ref F f) { t.A += f.V; t.B += f.V; f.V = 0; }", false)]  // one field spread, written
    [TestCase("[ForEach] static void A(ref Mixed m) { m.A += 1; m.B += 1; }", false)]                       // float and int
    [TestCase("[ForEach] static void A(ref Two t, in Push u) => t = new Two { A = t.A + u.A, B = t.B + u.B };", true)] // whole, field by field
    [TestCase("[ForEach] static void A(ref Duo t, in Duet u) => t = new Duo(t.A + u.A, t.B + u.B);", true)]               // a record's constructor
    [TestCase("[ForEach] static void A(ref Two t, in Push u) => t = new Two { A = t.B + u.A, B = t.A + u.B };", false)] // whole, fields swapped
    [TestCase("[ForEach] static void A(ref Two t, in Push u) => t = new Two { A = t.A + u.A, B = t.B * u.B };", false)] // whole, other operations: more work than the shuffles
    [TestCase("[ForEach] static void A(ref Two t, in Push u) => t = new Two { A = t.A + u.B, B = t.B + u.B };", false)] // whole, one field twice
    public void ComponentsWhoseFieldsMatchAreFlatLanes(string members, bool flat)
    {
        Driver().RunGeneratorsAndUpdateCompilation(Compile(Components, Lanes, $"[EcsSystem] public ref struct S {{ {members} }}"),
            out var output, out _);
        string generated = output.SyntaxTrees.Single(t => IsCode(t) && t.ToString().Contains("Name = \"A\"")).ToString();
        Assert.That(output.GetDiagnostics().Where(d => d.Severity == DiagnosticSeverity.Error), Is.Empty, generated);
        // a flat loop of straight-line arithmetic is the lane kernel's (SystemGenerator.Lanes.cs), one under a condition
        // the generator's own
        bool kernel = generated.Contains("LaneKernel.RunFlat(ref __lanes, rows * 2, 2) / 2;") || generated.Contains("LaneKernel.RunFlatInlined(ref __lanes, rows * 2, 2) / 2;");
        Assert.That(kernel || generated.Contains("lanes = rows * 2;"), Is.EqualTo(flat), generated);
        // masked words, or the loop: a component of several fields used apart is the lane kernel's walk too (shape 7)
        // (a flat loop with a row's value spread walks the interleaved step in its masked words: shape 32, and so does one
        // whose statements are of some fields: D197)
        bool spread = generated.Contains("LoadRows(") || generated.Contains("Interleaved.Fields32");
        Assert.That(generated.Contains("for (nint last = rows - __Vec_") || (!flat || spread) && generated.Contains("LaneKernel.RunInterleaved"), Is.True, generated);
        if (flat) Assert.That(generated, Does.Contain(kernel ? "LF.Load(ref e1, i)" : "i /= 2;").And.Contain(spread ? "LF.Load2(" : "Interleaved.Load2("), generated); // the masked Execute deinterleaves
    }

    private const string Wholes = """
        public struct Oct { public int A, B, C, D, E, F, G, H; }
        public struct Stats : IComponent { public Oct V; }
        public struct Base : IComponent { public Oct V; }
        public struct Hp : IComponent { public int V; }
        """;

    // Shape 12: a whole value of 5 to 16 lanes of one type is a flat loop over its lanes, a component of one field
    // beside it each row's value spread over the row's lanes (LoadRows, its index vector a constant of the walk); a
    // column only written streams past the cache and keeps the emitted loops (lanes = rows * 8). A whole value written
    // under a condition, or only copied, stays scalar (ScalarLoopsNameTheirReason).
    [TestCase("[ForEach] static void A(ref Stats s, in Base b, in Hp h) { s.V.A += b.V.A * h.V; s.V.B += b.V.B * h.V; s.V.C += b.V.C * h.V; s.V.D += b.V.D * h.V; s.V.E += b.V.E * h.V; s.V.F += b.V.F * h.V; s.V.G += b.V.G * h.V; s.V.H += b.V.H * h.V; }",
        "LaneKernel.RunFlatInlined(ref __lanes, rows * 8, 8) / 8;", "LI.LoadRows(ref e3, i, 8, __k0)")]
    [TestCase("[ForEach] static void A(ref Stats s, in Base b, in Hp h) { s.V.A = b.V.A + h.V; s.V.B = b.V.B + h.V; s.V.C = b.V.C + h.V; s.V.D = b.V.D + h.V; s.V.E = b.V.E + h.V; s.V.F = b.V.F + h.V; s.V.G = b.V.G + h.V; s.V.H = b.V.H + h.V; }", "lanes = rows * 8;", "__V512.LoadUnsafe(ref e2, (nuint)i)")]
    [TestCase("[ForEach] static void A(ref Sixteen r, in F f) { r.F0 *= f.V; r.F1 *= f.V; r.F2 *= f.V; r.F3 *= f.V; r.F4 *= f.V; r.F5 *= f.V; r.F6 *= f.V; r.F7 *= f.V; r.F8 *= f.V; r.F9 *= f.V; r.F10 *= f.V; r.F11 *= f.V; r.F12 *= f.V; r.F13 *= f.V; r.F14 *= f.V; r.F15 *= f.V; }",
        "rows * 16, 16) / 16;", "LF.LoadRows(ref e2, i, 16, __k0)")]
    public void WholeValuesAreFlatLanes(string members, string run, string load)
    {
        Driver().RunGeneratorsAndUpdateCompilation(Compile(Components, Lanes, Wholes, $"[EcsSystem] public ref struct S {{ {members} }}"),
            out var output, out _);
        string generated = output.SyntaxTrees.Single(t => IsCode(t) && t.ToString().Contains("Name = \"A\"")).ToString();
        Assert.That(output.GetDiagnostics().Where(d => d.Severity == DiagnosticSeverity.Error), Is.Empty, generated);
        Assert.That(generated, Does.Contain(run).And.Contain(load), generated);
    }

    // The emitted flat loop's row values spread over their lanes take their index vector from a local declared before
    // the loop (shape 33): read inside Interleaved.Rows, the JIT loaded the constant every vector. Each width's loop, the
    // masked words' and the streaming loop's alike.
    [Test]
    public void AnEmittedFlatLoopReadsItsSpreadBeforeTheLoop()
    {
        Driver().RunGeneratorsAndUpdateCompilation(Compile(Components, Lanes, Wholes,
            "[EcsSystem] public ref struct S { [ForEach] static void A(ref Stats s, in Base b, in Hp h) { s.V.A = b.V.A + h.V; s.V.B = b.V.B + h.V; s.V.C = b.V.C + h.V; s.V.D = b.V.D + h.V; s.V.E = b.V.E + h.V; s.V.F = b.V.F + h.V; s.V.G = b.V.G + h.V; s.V.H = b.V.H + h.V; } }"),
            out var output, out _);
        string generated = output.SyntaxTrees.Single(t => IsCode(t) && t.ToString().Contains("Name = \"A\"")).ToString();
        Assert.That(output.GetDiagnostics().Where(d => d.Severity == DiagnosticSeverity.Error), Is.Empty, generated);
        Assert.That(generated, Does.Not.Match(@"Rows(In512)?\(ref e3, i, 8\)"), generated);
        foreach (var (spread, rows) in new[] { ("var __sp3 = __Interleaved.SpreadIn512<int>(8);", "__Interleaved.RowsIn512(ref e3, i, 8, __sp3)"),
                     ("var __sp3 = __Interleaved.Spread<int>(8);", "__Interleaved.Rows(ref e3, i, 8, __sp3)") })
        {
            int at = 0, loops = 0;
            while ((at = generated.IndexOf(spread, at, System.StringComparison.Ordinal)) >= 0)
            {
                // the local, then the loop, then the load in its body
                int loop = generated.IndexOf("for (nint end", at, System.StringComparison.Ordinal);
                Assert.That(loop, Is.GreaterThan(at).And.LessThan(generated.IndexOf(rows, at, System.StringComparison.Ordinal)), generated);
                at = loop;
                loops++;
            }
            Assert.That(loops, Is.EqualTo(3), generated); // the whole run's loop, the masked words', the streaming loop's
            Assert.That(System.Text.RegularExpressions.Regex.Matches(generated, System.Text.RegularExpressions.Regex.Escape(rows)).Count, Is.EqualTo(3), generated);
        }
    }

    // A whole value's masked words take its flat loop (shape 30): a vector of several rows (8 int lanes a row, two a
    // Vector512) skips on the word's bits of its rows and keeps the stores of the others under their lane mask; a
    // vector of one row or a part of one (16 lanes a row, or Vector<T>) skips on the row's bit and stores as computed.
    [TestCase("[ForEach] static void A(ref Stats s, in Base b, in Hp h) { s.V.A = b.V.A + h.V; s.V.B = b.V.B + h.V; s.V.C = b.V.C + h.V; s.V.D = b.V.D + h.V; s.V.E = b.V.E + h.V; s.V.F = b.V.F + h.V; s.V.G = b.V.G + h.V; s.V.H = b.V.H + h.V; }",
        "var __rb = __Interleaved.RowBits32In512(8);", "if (((pass >> (int)(i >> 3)) & 3) == 0) continue; // the vector's rows",
        "__V512.StoreUnsafe(__V512.ConditionalSelect(__Interleaved.RowLanes32In512(pass, i, 8, __rb), __c1_0, __V512.LoadUnsafe(ref e1, (nuint)i)), ref e1, (nuint)i);")]
    [TestCase("[ForEach] static void A(ref Sixteen r, in F f) { r.F0 *= f.V; r.F1 *= f.V; r.F2 *= f.V; r.F3 *= f.V; r.F4 *= f.V; r.F5 *= f.V; r.F6 *= f.V; r.F7 *= f.V; r.F8 *= f.V; r.F9 *= f.V; r.F10 *= f.V; r.F11 *= f.V; r.F12 *= f.V; r.F13 *= f.V; r.F14 *= f.V; r.F15 *= f.V; }",
        "if (((pass >> (int)(i >> 4)) & 1) == 0) continue; // the vector's row", "__V512.StoreUnsafe(__c1_0, ref e1, (nuint)i);",
        "__Vec.IsHardwareAccelerated && lanes - i >= __Vec_float.Count * 16 && __Vec_float.Count <= 16")]
    public void AWholeValuesMaskedWordsTakeItsFlatLoop(string members, string first, string second, string third)
    {
        Driver().RunGeneratorsAndUpdateCompilation(Compile(Components, Lanes, Wholes, $"[EcsSystem] public ref struct S {{ {members} }}"),
            out var output, out _);
        string generated = output.SyntaxTrees.Single(t => IsCode(t) && t.ToString().Contains("Name = \"A\"")).ToString();
        Assert.That(output.GetDiagnostics().Where(d => d.Severity == DiagnosticSeverity.Error), Is.Empty, generated);
        string masked = generated[generated.IndexOf("ulong pass", System.StringComparison.Ordinal)..];
        Assert.That(masked, Does.Contain(first).And.Contain(second).And.Contain(third), generated);
    }

    // A parallel method's vector loop runs in each chunk's batch job: its singletons are the job's SingletonRefs, its
    // reductions the run's locals, combined per chunk.
    [Test]
    public void AParallelVectorLoopRunsInEachChunk()
    {
        Driver().RunGeneratorsAndUpdateCompilation(Compile(Components, Lanes,
            "[EcsSystem] public ref struct S { [ForEach(Parallel = true, SimdMode = SimdMode.Require)] static void A(ref F f, in G g, ref Reduce<Count> c) { f.V -= g.Pull; c.Value.N++; } }"),
            out var output, out _);
        string generated = output.SyntaxTrees.Single(t => IsCode(t) && t.ToString().Contains("Name = \"A\"")).ToString();
        Assert.That(output.GetDiagnostics().Where(d => d.Severity == DiagnosticSeverity.Error), Is.Empty, generated);
        Assert.That(generated, Does.Contain("internal struct AJob0 : global::EasyEcs.IForEachMasked<__F>, global::EasyEcs.INoStructuralChanges")
            .And.Contain("var __u0 = __Vec.Create<float>(s1.Value.Pull);")
            .And.Contain("var l2 = a2;")
            .And.Contain("l2.Value.N = unchecked((int)(l2.Value.N + __Vec.Sum(__a2_0)));")
            .And.Contain("static bool __IForEachBatch_F.Merges => true;")
            .And.Contain("world.ForEachMaskedParallel<__F, __ForEach.AJob0>(ref job0, in __ForEach.AFilter0);")
            .And.Contain("ulong pass"), generated); // each chunk's masked words
    }

    [Test]
    public void MakingAVectorLoopParallelReemitsOnlyItsSystem()
    {
        const string other = "[EcsSystem] public ref struct O { [ForEach] static void B(ref F f) => f.V++; }";
        var tree = CSharpSyntaxTree.ParseText("using EasyEcs;\n" + Components + Lanes + "[EcsSystem] public ref struct S { [ForEach] static void A(ref F f) => f.V++; }", Parse);
        var compilation = Compile().AddSyntaxTrees(tree, CSharpSyntaxTree.ParseText("using EasyEcs;\n" + other, Parse));
        var driver = Driver().RunGenerators(compilation);
        driver = driver.RunGenerators(compilation.ReplaceSyntaxTree(tree, CSharpSyntaxTree.ParseText(
            tree.ToString().Replace("[ForEach] static void A", "[ForEach(Parallel = true)] static void A"), Parse)));

        var reasons = Steps(driver)["SystemCode"].SelectMany(s => s.Outputs).Select(o => o.Reason).ToArray();
        Assert.That(reasons.Count(r => r is IncrementalStepRunReason.Cached or IncrementalStepRunReason.Unchanged), Is.EqualTo(1)); // O
        Assert.That(reasons.Count(r => r == IncrementalStepRunReason.Modified), Is.EqualTo(1));                                      // S
        string generated = driver.GetRunResult().GeneratedTrees.Select(t => t.ToString()).Single(t => t.Contains("Name = \"A\""));
        Assert.That(generated, Does.Contain("ForEachMaskedParallel<").And.Contain("LaneKernel.RunInlined(ref __lanes, rows)"));
    }

    // Maybe<T>: HasValue is a lane mask of the presence bits, Value's fields are lanes of the run's optional column; a
    // read of Value where lanes are not proven to have it checks them (a lane without it sends the vector's rows to the
    // method, which throws), one proven by HasValue does not.
    [Test]
    public void AMaybeIsALaneMask()
    {
        Driver().RunGeneratorsAndUpdateCompilation(Compile(Components, Lanes,
            "[EcsSystem] public ref struct S { [ForEach(SimdMode = SimdMode.Require)] static void A(ref F f, Maybe<H> h) { if (h.HasValue) f.V += h.Value.V; f.V -= h.Value.V; } }"),
            out var output, out _);
        string generated = output.SyntaxTrees.Single(t => IsCode(t) && t.ToString().Contains("Name = \"A\"")).ToString();
        Assert.That(output.GetDiagnostics().Where(d => d.Severity == DiagnosticSeverity.Error), Is.Empty, generated);
        Assert.That(generated + Unaliased(generated), Does.Contain("ref float __r1 = ref __Unsafe.As<__H, float>(ref m1.Lanes);")
            .And.Contain("var __has1 = __Interleaved.Lanes32(m1.Present(__at), 0);")
            .And.Contain("var __has1 = __Interleaved.Lanes32In512(m1.Present(__at), 0);")
            .And.Contain("var __q1_0 = __Vec.LoadUnsafe(ref __r1, (nuint)__at & __z1);")
            .And.Not.Contain("__live"), generated);
        // One check, for the read outside the branch; none for the one under h.HasValue.
        Assert.That(System.Text.RegularExpressions.Regex.Matches(generated, @"__bail \|= \(__Vec_int.AllBitsSet & ~__has1\) != __Vec_int.Zero;").Count, Is.EqualTo(1), generated);
        Assert.That(System.Text.RegularExpressions.Regex.Matches(generated, @"__bail \|= \(__pass & ~__has1\) != __Vec_int.Zero;").Count, Is.EqualTo(1), generated);
        Assert.That(generated, Does.Not.Contain("__bail |= (__pass & __m"), generated);
    }

    // A static readonly field a helper reads is a uniform value of the loop: read once per run, in the setup before the
    // loop, never per vector (Native AOT checks the class's initialization at each read).
    [Test]
    public void AStaticReadonlyFieldAHelperReadsIsReadOncePerRun()
    {
        Driver().RunGeneratorsAndUpdateCompilation(Compile(Components, Lanes,
            "[EcsSystem] public ref struct S { [ForEach(SimdMode = SimdMode.Require)] static void A(ref F f) => f.V = Rates.Scaled(f.V); } " +
            "public static class Rates { internal static readonly float Scale = 2.5f; public static float Scaled(float x) => x * Scale; }"),
            out var output, out _);
        string generated = output.SyntaxTrees.Single(t => IsCode(t) && t.ToString().Contains("Name = \"A\"")).ToString();
        Assert.That(output.GetDiagnostics().Where(d => d.Severity == DiagnosticSeverity.Error), Is.Empty, generated);
        var reads = generated.Split('\n').Where(l => l.Contains("Rates.Scale")).ToArray();
        Assert.That(reads, Is.Not.Empty, generated);
        Assert.That(reads, Has.All.Match(@"^\s*var __\w+ = "), generated); // setup locals only
    }

    // A call under an if the loop computes: a cold branch, whose lanes send the vector's rows to the method.
    [Test]
    public void ACallUnderAConditionIsAColdBranch()
    {
        Driver().RunGeneratorsAndUpdateCompilation(Compile(Components, Lanes,
            "[EcsSystem] public ref struct S { static void Log(float v) => System.Console.WriteLine(v); [ForEach(SimdMode = SimdMode.Require)] static void A(ref F f) { f.V -= 1; if (f.V < 0) { Log(f.V); f.V = 0; } } }"),
            out var output, out _);
        string generated = output.SyntaxTrees.Single(t => IsCode(t) && t.ToString().Contains("Name = \"A\"")).ToString();
        Assert.That(output.GetDiagnostics().Where(d => d.Severity == DiagnosticSeverity.Error), Is.Empty, generated);
        Assert.That(generated, Does.Contain("__bail |= __m1 != __Vec_int.Zero; // a cold branch: the method runs these rows")
            .And.Contain("__bail |= (__pass & __m1) != __Vec_int.Zero; // a cold branch: the method runs these rows")
            .And.Not.Contain("Log("), generated);
    }

    // The rows of a vector that goes to the method run after the loop over vectors, which holds no call and reads nothing
    // kept over one: the row index is what the call returns, and the values of the run are read again, as the method may
    // have written them (a cold branch; a Math.Clamp that may throw takes the same text). Kept, the JIT held them in the
    // frame and loaded them there every vector.
    [TestCase("if (p.V > (c.N & 1)) return; c.N = c.N * 3 + e.Id.Index;")]
    [TestCase("p.V = System.Math.Clamp(p.V, c.N, 5);")]
    public void ALoopWhoseVectorsMayGoToTheMethodKeepsNothingOverTheCall(string body)
    {
        Driver().RunGeneratorsAndUpdateCompilation(Compile(Components, Lanes,
            "public struct Census : ISingletonComponent { public int N; } [EcsSystem] public ref struct S { [ForEach(SimdMode = SimdMode.Require)] static void A(Entity e, ref P p, ref Census c) { " + body + " } }"),
            out var output, out _);
        string generated = output.SyntaxTrees.Single(t => IsCode(t) && t.ToString().Contains("Name = \"A\"")).ToString();
        Assert.That(output.GetDiagnostics().Where(d => d.Severity == DiagnosticSeverity.Error), Is.Empty, generated);
        Assert.That(generated, Does.Match(@"__end = -__Vec_int\.Count;\s+goto __rows;"), generated);
        Assert.That(generated, Does.Match(@"__at = __Rows\([^\n]*, __at, __end, rows\);\n\s+__u\d+ = [^\n]*s2\.N[^\n]*;\n\s+\}\n\s+i = __at;"), generated); // each width's index is its own
        Assert.That(generated, Does.Match(@"nint i = 0;\n\s+if \(__cold\.Rests\(ref r1, rows\)\)[^\n]*\n\s+\{\n\s+__Rows\([^\n]*, i, rows, rows\);\n\s+return;\n\s+\}\n\s+if \(__V512\."), generated); // rows that rest, before any vector is made: no index lives over that call
        Assert.That(generated, Does.Contain("for (ulong left = (pass & ulong.MaxValue >> -(int)end) >> (int)i << (int)i; left != 0; left &= left - 1)"), generated); // a word's rows: from one that passes to the next
        Assert.That(generated, Does.Match(@"for \(nint at = i; at < rows; at\+\+\)[^\n]*\n[^\n]*, at\)"), generated); // the last rows' calls: an index of their own
    }

    // A batch method whose loop with a cold branch walks a whole span of its parameters: which form runs is asked before the
    // method, so a short span or one whose rows rest runs the method itself. Any other loop asks where it stands.
    [TestCase("for (int i = 0; i < f.Length; i++) if (f[i].V < 0) Log(f[i].V);", true)]
    [TestCase("foreach (ref var x in f) if (x.V < 0) Log(x.V);", true)]
    [TestCase("for (int i = 1; i < f.Length; i++) if (f[i].V < 0) Log(f[i].V);", false)]
    [TestCase("var g = f; for (int i = 0; i < g.Length; i++) if (g[i].V < 0) Log(g[i].V);", false)]
    [TestCase("f = f.Slice(1); for (int i = 0; i < f.Length; i++) if (f[i].V < 0) Log(f[i].V);", false)]
    [TestCase("if (f.Length > 9) for (int i = 0; i < f.Length; i++) if (f[i].V < 0) Log(f[i].V);", false)]
    [TestCase("for (int i = 0; i < f.Length; i++) if (f[i].V < 0) Log(f[i].V); for (int i = 0; i < f.Length; i++) if (f[i].V > 9) Log(f[i].V);", false)]
    public void ABatchLoopWithNothingForItsVectorFormRunsAsWritten(string body, bool asked)
    {
        Driver().RunGeneratorsAndUpdateCompilation(Compile(Components, Lanes,
            "[EcsSystem] public ref struct S { static void Log(float v) => System.Console.WriteLine(v); [ForEach] static void A(System.Span<F> f) { " + body + " } }"),
            out var output, out _);
        string generated = output.SyntaxTrees.Single(t => IsCode(t) && t.ToString().Contains("Name = \"Log\"")).ToString();
        Assert.That(output.GetDiagnostics().Where(d => d.Severity == DiagnosticSeverity.Error), Is.Empty, generated);
        Assert.That(generated, Does.Contain("static nint __Elements0("), generated);
        Assert.That(generated, Does.Match(asked
            ? @"if \(f\.Length >= [^\n]*Rests\([^\n]*, f\.Length\)\) A_0__Vectors\(owner, f\);\n\s+else A_0__Method\(owner, f\);"
            : @"if \([^\n]*Rests\([^\n]*\)\)\n\s*\{\n\s*while \(__at0 < "), generated);
        Assert.That(generated.Contains("__Vectors("), Is.EqualTo(asked), generated);
    }

    // A component of a Vector2 assigned whole: one statement per lane, and as each lane is computed alike, the flat loop:
    // the lane kernel's walk over rows * 2 lanes, the singleton's value read in Execute and broadcast before its loop.
    [Test]
    public void AWholeComponentOfAVector2IsOneStatementPerLane()
    {
        Driver().RunGeneratorsAndUpdateCompilation(Compile(Components, Lanes,
            "[EcsSystem] public ref struct S { [ForEach(SimdMode = SimdMode.Require)] static void A(ref Pos p, in Vel v, in G g) => p = new Pos(p.Value + v.Value * g.Pull); }"),
            out var output, out _);
        string generated = output.SyntaxTrees.Single(t => IsCode(t) && t.ToString().Contains("Name = \"A\"")).ToString();
        Assert.That(output.GetDiagnostics().Where(d => d.Severity == DiagnosticSeverity.Error), Is.Empty, generated);
        Assert.That(generated, Does.Contain("RunFlatInlined(ref __lanes, rows * 2, 2) / 2;").And.Contain("var __u0 = LF.Create(this.__u0);")
            .And.Contain("__c1_0 = __c1_0 + __c2_0 * __u0;")
            .And.Contain("__c1_1 = __V512.ConditionalSelect(__passF, __c1_1 + __c2_1 * __u0, __c1_1);"), generated); // the flat loop, then the masked one per lane
    }

    // A parameter's value is a local of the setup (var __p2 = x2;) its broadcast reads: the walk's uniform reads the job's
    // field in Execute, as the emitted loop's broadcast does, for a method outside systems and a lambda pass alike.
    [Test]
    public void AValueOfTheRunIsALaneWalksUniform()
    {
        Driver().RunGeneratorsAndUpdateCompilation(Compile(Components, Lanes,
            "public static class Passes { [ForEach(SimdMode = SimdMode.Require)] static void A(ref F f, in H h, float x) => f.V = f.V * x + h.V; }",
            "public static class Calls { public static void Run(World w, float y) => w.ForEach(y, static (ref F f, in H h, float x) => f.V = f.V * x + h.V); }"),
            out var output, out _);
        var generated = output.SyntaxTrees.Where(t => IsCode(t) || t.FilePath.EndsWith(".Lambdas.g.cs")).Select(t => t.ToString()).Where(t => t.Contains("ILaneWalk4.Walk<LF, LI, LL, M>")).ToArray();
        Assert.That(output.GetDiagnostics().Where(d => d.Severity == DiagnosticSeverity.Error), Is.Empty, string.Join("\n", generated));
        Assert.That(generated, Has.Length.EqualTo(2), string.Join("\n", output.SyntaxTrees.Where(IsCode)));
        foreach (string text in generated)
            Assert.That(text, Does.Match(@"__Lanes \{ [^}]*__u0 = x2 \}").And.Contain("LaneKernel.RunInlined(ref __lanes, rows);")
                .And.Contain("var __u0 = LF.Create(this.__u0);").And.Not.Contain("__p2"), text);
    }

    // A lane job's constants are locals of its walk, broadcast before its loop: written in place, the JIT's CSE may leave
    // one in memory, a load per vector (Haul's walk under SSE4.1, lane-kernel.md package F).
    [Test]
    public void ALaneWalksConstantsAreBroadcastBeforeItsLoop()
    {
        Driver().RunGeneratorsAndUpdateCompilation(Compile(Components, Lanes,
            "[EcsSystem] public ref struct S { [ForEach(SimdMode = SimdMode.Require)] static void A(ref F f) => f.V = f.V * 0.5f + 0.25f * f.V + 0.5f; }"),
            out var output, out _);
        string generated = output.SyntaxTrees.Single(t => IsCode(t) && t.ToString().Contains("Name = \"A\"")).ToString();
        Assert.That(output.GetDiagnostics().Where(d => d.Severity == DiagnosticSeverity.Error), Is.Empty, generated);
        string walk = generated.Substring(generated.IndexOf("ILaneWalk4.Walk<LF, LI, LL, M>", System.StringComparison.Ordinal));
        int loop = walk.IndexOf("for (; i < end; i += LF.Count)", System.StringComparison.Ordinal);
        Assert.That(loop, Is.GreaterThan(0), generated);
        Assert.That(walk.Substring(0, loop), Does.Contain("var __k0 = LF.Create(0.5f);").And.Contain("var __k1 = LF.Create(0.25f);"), generated);
        Assert.That(walk.Substring(loop), Does.Contain("__k0").And.Contain("__k1").And.Not.Contain("LF.Create("), generated); // each constant once
    }

    // A select under one comparison is the lane types' fused member (its mask stays a mask register at AVX-512); a mask
    // local used twice is the comparison again at each use, an operand written before its last use copied first; Min /
    // Max against a float literal are x86's minps / maxps with its broadcast first (MinConstant); masks combined are a tree
    // of those selects at 512 bits (mask registers) and the kernel's masks as vectors at the other widths, a method of the
    // walk per form (shape 6), unless a comparison stands at two leaves of the tree; a float >= (not the negation of a <
    // where a lane is NaN) keeps the emitted loops (lane-kernel.md, shapes 4 and 6). A Maybe's presence is the fused
    // member over the vector's presence bits, a sum where it is present the masked add.
    [TestCase("[ForEach] static void A(ref P p) => p.V = p.V > 0 ? p.V - 1 : 30;", "LI.Keep<M>(pass, word, i, LI.SelectGreaterThan(__c1_0, __k0, __c1_0 - __k1, __k2), __c1_0);")]
    [TestCase("[ForEach] static void A(ref F f, in H h) => f.V = f.V < h.V ? 0f : f.V;", "LF.Keep<M>(passF, word, i, LF.SelectGreaterThan(__c2_0, __c1_0, __k0, __c1_0), __c1_0);")]
    [TestCase("[ForEach] static void A(ref P p, in Q q) { if (p.V != q.V) p.V = q.V; }", "__c1_0 = LI.Keep<M>(pass, word, i, LI.SelectEqual(__c1_0, __c2_0, __c1_0, __c2_0), __c1_0);")]
    [TestCase("[ForEach] static void A(ref P p, ref F f) { p.V--; if (p.V <= 0) { p.V = 3; f.V *= 0.5f; } }", "__c2_0 = LI.As<LF, float>(LI.SelectGreaterThan(__m0o0, __k1, LF.As<LI, int>(__c2_0), LF.As<LI, int>(__c2_0 * __k3)));")]
    [TestCase("[ForEach] static void A(ref P p, ref F f) { if (p.V <= 0) { p.V = 100; f.V += 1f; } }", "var __m0o0 = __c1_0;\n                    __c1_0 = LI.SelectGreaterThan(__m0o0, __k0, __c1_0, __k1);")]
    [TestCase("[ForEach] static void A(ref F f, in H h) => f.V = System.Math.Max(System.Math.Min(f.V + h.V, 10f), -10f);", "LF.MaxConstant(LF.MinConstant(__c1_0 + __c2_0, __k0), __k1)")]
    [TestCase("[ForEach] static void A(ref F f) => f.V = System.MathF.Sqrt(f.V);", "LF.Sqrt(__c1_0)")]
    [TestCase("[ForEach] static void A(ref F f, in H h) { if (f.V < 0f || f.V > 10f) f.V = h.V; }",
        "__c1_0 = LF.Keep<M>(passF, word, i, LF.SelectGreaterThan(__k0, __c1_0, __c2_0, LF.SelectGreaterThan(__c1_0, __k1, __c2_0, __c1_0)), __c1_0);")]
    [TestCase("[ForEach] static void A(ref F f, in H h) { bool hot = f.V > 1f; bool slow = h.V > 2f; if (hot && !slow) f.V = h.V * 2f; }",
        "LF.Keep<M>(passF, word, i, LF.SelectGreaterThan(__c1_0, __k0, LF.SelectGreaterThan(__c2_0, __k1, __c1_0, __c2_0 * __k1), __c1_0), __c1_0);")]
    [TestCase("[ForEach] static void A(ref F f, in H h) { bool hot = f.V > 1f || f.V < -1f; if (hot && h.V > 0f) f.V = 0f; else if (!hot) f.V = h.V; }", null)]
    [TestCase("[ForEach] static void A(ref F f, ReadOnlyMaybe<H> h) => f.V = h.HasValue ? f.V * h.Value.V : f.V * 0.5f;",
        "LF.Keep<M>(passF, word, i, LF.SelectPassing(m1.Present(i), __c1_0 * __q1_0, __c1_0 * __k0), __c1_0);")]
    [TestCase("[ForEach] static void A(ref P p, ReadOnlyMaybe<Q> q) { if (q.HasValue) p.V += 3; }", "LI.AddWherePassing(__c1_0, __k0, m1.Present(i))")]
    [TestCase("[ForEach] static void A(ref F f, in H h) => f.V = f.V >= h.V ? 0f : f.V;", null)]
    public void ASelectUnderOneComparisonIsTheFusedMember(string members, string step)
    {
        Driver().RunGeneratorsAndUpdateCompilation(Compile(Components, Lanes, $"[EcsSystem] public ref struct S {{ {members} }}"), out var output, out _);
        string generated = output.SyntaxTrees.Single(t => IsCode(t) && t.ToString().Contains("Name = \"A\"")).ToString();
        Assert.That(output.GetDiagnostics().Where(d => d.Severity == DiagnosticSeverity.Error), Is.Empty, generated);
        if (step == null)
            Assert.That(generated, Does.Not.Contain("ILaneWalk4.Walk<LF, LI, LL, M>").And.Contain("ConditionalSelect("), generated);
        else
            Assert.That(generated, Does.Contain("ILaneWalk4.Walk<LF, LI, LL, M>").And.Contain(step), generated);
    }

    // The runner inlines a whole run's walk (LaneKernel.RunInlined) of at most 16 lane operations over at most 6 components,
    // and calls the larger ones once per run (LaneKernel.Run): its three call sites of Execute take three widths of the
    // walk each, and past that edge the runner reaches the JIT's 512 locals (lane-kernel.md, package F, "The call per run").
    // The first walk: a load, a store, the write kept (masked words take the step), four multiplies, three adds, two
    // subtractions and four constants (16); the second two subtractions more (18: with one, 17, the masked step would cost
    // the whole run of 16 its inlined walk, so its masked words keep their loops: AMaskedStepNeverCostsTheWholeRunItsInlinedWalk);
    // then a small walk over seven components.
    [TestCase("[ForEach] static void A(ref F f) => f.V = f.V * 0.5f + f.V * 0.25f + f.V * 0.125f + f.V * 2f - f.V - f.V;", 16, true)]
    [TestCase("[ForEach] static void A(ref F f) => f.V = f.V * 0.5f + f.V * 0.25f + f.V * 0.125f + f.V * 2f - f.V - f.V - f.V - f.V;", 18, false)]
    [TestCase("[ForEach] static void A(ref F f, in H h) => f.V += h.V * 0.5f;", 7, true)]
    [TestCase("[ForEach] static void A(ref F f, in H h, in C1 a, in C2 b, in C3 c, in C4 d, in C5 e) => f.V += h.V + a.V + b.V + c.V + d.V + e.V;", 15, false)]
    [TestCase("[ForEach] static void A(ref F f, in H h, in C1 a, in C2 b, in C3 c, in C4 d) => f.V += h.V + a.V + b.V + c.V + d.V;", 13, true)]
    public void ARunnerInlinesOnlyASmallWalk(string members, int operations, bool inlined)
    {
        const string more = "public struct C1 : IComponent { public float V; } public struct C2 : IComponent { public float V; } "
            + "public struct C3 : IComponent { public float V; } public struct C4 : IComponent { public float V; } public struct C5 : IComponent { public float V; }";
        Driver().RunGeneratorsAndUpdateCompilation(Compile(Components, Lanes, more, $"[EcsSystem] public ref struct S {{ {members} }}"),
            out var output, out _);
        string generated = output.SyntaxTrees.Single(t => IsCode(t) && t.ToString().Contains("Name = \"A\"")).ToString();
        Assert.That(output.GetDiagnostics().Where(d => d.Severity == DiagnosticSeverity.Error), Is.Empty, generated);
        string walk = generated.Substring(generated.IndexOf("ILaneWalk4.Walk<LF, LI, LL, M>", System.StringComparison.Ordinal));
        walk = walk.Substring(0, walk.IndexOf("\n            }\n", System.StringComparison.Ordinal));
        // the step's lines: the loop's own (its header, a masked word's passing lanes) aside
        var step = walk.Substring(walk.IndexOf("for (; i < end; i += LF.Count)", System.StringComparison.Ordinal)).Split('\n').Skip(1)
            .Where(l => !l.Contains("LaneKernel.Lanes<") && !l.Contains("LI.As<"));
        int counted = step.Sum(l => System.Text.RegularExpressions.Regex.Matches(l, @"\bL[FI]\.\w+|[+\-*/&|^~]").Count)
            + System.Text.RegularExpressions.Regex.Matches(walk, @"var __[uk]\d+ = ").Count; // the broadcasts before the loop
        Assert.That(counted, Is.EqualTo(operations), walk);
        Assert.That(generated, Does.Contain(inlined ? "LaneKernel.RunInlined(ref __lanes, rows)" : "LaneKernel.Run(ref __lanes, rows)"), generated);
    }

    // A whole run walks the masked step (its Keep<EveryRow> the value), so a masked step's Keep counts in the whole run's
    // lane operations: KernelBenchmark's Cool has 16 and 17 with its Keep, which would cost the whole run its inlined walk
    // (a call per run, 1.06x at 1,000 rows); its masked words keep their loops instead (lane-kernel.md, shape 6).
    [Test]
    public void AMaskedStepNeverCostsTheWholeRunItsInlinedWalk()
    {
        Driver().RunGeneratorsAndUpdateCompilation(Compile(Components, Lanes,
            "[EcsSystem] public ref struct S { [ForEach] static void A(ref P p, ref F f) { if (--p.V <= 0) p.V = 3; f.V = System.MathF.Sqrt(f.V * f.V + 1f) * 0.5f; } }"),
            out var output, out _);
        string generated = output.SyntaxTrees.Single(t => IsCode(t) && t.ToString().Contains("Name = \"A\"")).ToString();
        Assert.That(output.GetDiagnostics().Where(d => d.Severity == DiagnosticSeverity.Error), Is.Empty, generated);
        Assert.That(generated, Does.Contain("LaneKernel.RunInlined(ref __lanes, rows)").And.Not.Contain("LaneKernel.RunMasked("), generated);
    }

    // A wide component (a float, a bool, a byte and an int a row): the float lane gathered from 3 words per row by
    // permutes on AVX-512 and by table lookups on ARM64 (4 rows of 3 words: 3 vectors), each behind its hardware and the
    // job's check of the layout; the masked words run the method.
    [Test]
    public void AWideComponentsLanesAreGatheredByPermutesAndTableLookups()
    {
        Driver().RunGeneratorsAndUpdateCompilation(Compile(Components, Lanes,
            "[EcsSystem] public ref struct S { [ForEach] static void A(ref Unit u) => u.Speed = System.MathF.Max(u.Speed * 0.5f - 1, 0); }"),
            out var output, out _);
        string generated = output.SyntaxTrees.Single(t => IsCode(t) && t.ToString().Contains("Name = \"A\"")).ToString();
        Assert.That(output.GetDiagnostics().Where(d => d.Severity == DiagnosticSeverity.Error), Is.Empty, generated);
        Assert.That(generated, Does.Contain("private static readonly bool __layout1 = __Layout1();")
            .And.Contain("t = t with { Speed = global::System.BitConverter.Int32BitsToSingle(1) };")
            .And.Contain("__Avx512F.IsSupported && __layout1 && rows >=")
            .And.Contain("__V512.LoadUnsafe(ref e1, (nuint)i * 3 + 32);")
            .And.Contain("__Avx512F.PermuteVar16x32x2(")
            .And.Contain("__Vec.IsHardwareAccelerated && __AdvSimd.Arm64.IsSupported && __Interleaved.IsWideAccelerated && __layout1 && rows - i >=")
            .And.Contain("var __c1_0 = __Interleaved.Pick(__v1_0, __v1_1, __v1_2, __y0);")
            .And.Contain("__v1_1 = __Interleaved.PickInto(__v1_1, __c1_0, __y2);")
            .And.Contain("__V128.Create((byte)0, 1, 2, 3, 12, 13, 14, 15, 24, 25, 26, 27, 36, 37, 38, 39);")
            .And.Contain("A: vector (Vector512 or Vector<float> of 128 bits), wide component (permutes, table lookups), masked words vector")
            .And.Not.Contain("IsWide256").And.Not.Contain("Permute256"), generated); // light math: AVX2's permutes cost more than its lanes gain
    }

    // Heavy math (a square root) pays for AVX2's permutes too: a Vector<T> loop of its own behind Interleaved.IsWide256,
    // left to the AVX-512 form where that runs, each two-source permute two VPERMD and a VPBLENDD.
    [Test]
    public void AWideComponentsHeavyMathTakesAvx2sPermutes()
    {
        Driver().RunGeneratorsAndUpdateCompilation(Compile(Components, Lanes,
            "[EcsSystem] public ref struct S { [ForEach] static void A(ref Unit u) => u.Speed = System.MathF.Sqrt(System.MathF.Abs(u.Speed * 0.5f - 1)); }"),
            out var output, out _);
        string generated = output.SyntaxTrees.Single(t => IsCode(t) && t.ToString().Contains("Name = \"A\"")).ToString();
        Assert.That(output.GetDiagnostics().Where(d => d.Severity == DiagnosticSeverity.Error), Is.Empty, generated);
        Assert.That(generated, Does.Contain("__Vec.IsHardwareAccelerated && __Avx2.IsSupported && __Interleaved.IsWide256 && !__Avx512F.IsSupported && __layout1 && rows - i >=")
            .And.Contain("__Interleaved.Permute256(__v1_0, __v1_1, __V256.Create(")
            .And.Contain("__Interleaved.Merge256(")
            .And.Contain("__Avx512F.PermuteVar16x32x2(")
            .And.Contain("A: vector (Vector512 or Vector<float> of 256 or 128 bits), wide component (permutes, table lookups), masked words vector"), generated);
    }

    // 8-byte words (doubles beside longs): the layout checked in longs, AVX-512's 8-lane permutes, and AVX2's permutes
    // of each double as two 32-bit words.
    [Test]
    public void AWideComponentOfEightByteWordsIsGatheredByEightLanePermutes()
    {
        Driver().RunGeneratorsAndUpdateCompilation(Compile(Components, Lanes,
            "[EcsSystem] public ref struct S { [ForEach] static void A(ref Probe p) { p.X = p.X - p.P * 0.25 + System.Math.Sqrt(System.Math.Abs(p.Q)); p.Q = System.Math.Min(p.Q + p.X * p.P, 10) * 0.5 - p.Q / 3; } }"),
            out var output, out _);
        string generated = output.SyntaxTrees.Single(t => IsCode(t) && t.ToString().Contains("Name = \"A\"")).ToString();
        Assert.That(output.GetDiagnostics().Where(d => d.Severity == DiagnosticSeverity.Error), Is.Empty, generated);
        Assert.That(generated, Does.Contain("t = t with { X = __BitConverter.Int64BitsToDouble(1) };")
            .And.Contain("ref long w = ref __Unsafe.As<__Probe, long>(ref t);")
            .And.Contain("__Avx512F.PermuteVar8x64x2(")
            .And.Contain("__Interleaved.Permute256(")
            .And.Contain("A: vector (Vector512 or Vector<double> of 256 bits)"), generated);
    }

    // SimdMode.Require opens the wide forms the gate refuses (as it asks for a Lookup's gathers, D131): the gate's
    // reason under Auto, every form under Require, which KernelBenchmark's Brake pair measures.
    [Test]
    public void ARequiredWideComponentTakesTheFormsTheGateRefuses()
    {
        string Generated(string attribute)
        {
            Driver().RunGeneratorsAndUpdateCompilation(Compile(Components, Lanes,
                $"[EcsSystem] public ref struct S {{ {attribute} static void A(ref Five t) => t.A++; }}"), out var output, out _);
            Assert.That(output.GetDiagnostics().Where(d => d.Severity == DiagnosticSeverity.Error), Is.Empty);
            return output.SyntaxTrees.Single(t => IsCode(t) && t.ToString().Contains("Name = \"A\"")).ToString();
        }
        Assert.That(Analyze([Components, Lanes, "[EcsSystem] public ref struct S { [ForEach] static void A(ref Five t) => t.A++; }"]).Result
            .Where(d => d.Id == "EECS055").Select(d => d.GetMessage()).Single(), Does.EndWith("component Five has 5 fields (a vector loop splits up to 4), and gathering the 1 field it uses takes 9 permutes per 16 rows, more than its 1 vector operation gains; it uses 1 of Five's 5 fields (A): move it into a component of its own (a component of one field gets a vector loop)"));
        Assert.That(Generated("[ForEach]"), Does.Not.Contain("PermuteVar16x32x2(").And.Not.Contain("IsWideAccelerated"));
        Assert.That(Generated("[ForEach(SimdMode = SimdMode.Require)]"), Does.Contain("PermuteVar16x32x2(")
            .And.Contain("__Interleaved.IsWideAccelerated"));
    }

    // Where a wide component's form does not pay, the rows after the last whole vector are every row of the pass: they read a
    // light `in` singleton from a copy made once per run, as the vector loops do, and step the column by ref. A singleton of
    // more than four values, or one the method writes, stays behind its ref; a loop with every form keeps its short tail.
    [TestCase("Light", "in", true)]
    [TestCase("Heavy", "in", false)]
    [TestCase("Light", "ref", false)]
    public void RowsWhereNoWideFormPaysHoldTheirSingletons(string singleton, string modifier, bool held)
    {
        Driver().RunGeneratorsAndUpdateCompilation(Compile(Components, Lanes, $$"""
            public struct Light : ISingletonComponent { public float Value, B, C, D; }
            public struct Heavy : ISingletonComponent { public float Value, B, C, D, E; }
            public struct Eight : IComponent { public float X, A1, A2, P, A4, A5, A6, Q; }
            [EcsSystem] public ref struct S { [ForEach] static void A(ref Eight r, {{modifier}} Light l) { r.X = r.X - r.P * l.Value; r.Q = System.MathF.Min(r.Q + r.X, 10) * 0.5f + l.Value * l.Value; } }
            """.Replace(modifier + " Light l", modifier + " " + singleton + " l")), out var output, out _);
        string generated = output.SyntaxTrees.Single(t => IsCode(t) && t.ToString().Contains("Name = \"A\"")).ToString();
        Assert.That(output.GetDiagnostics().Where(d => d.Severity == DiagnosticSeverity.Error), Is.Empty, generated);
        Assert.That(generated, Does.Contain("PermuteVar16x32x2(").And.Not.Contain("IsWideAccelerated"), generated); // AVX-512's form pays, ARM64's does not
        Assert.That(generated, Does.Contain("t1 = ref __Unsafe.Add(ref t1, 1);"), generated);
        Assert.That(generated.Contains("var __s1 = s1;"), Is.EqualTo(held), generated);
        Assert.That(generated.Contains("ref t1, in __s1)"), Is.EqualTo(held), generated);
    }

    // A form that does not pay is not written: 16 words a row put each field of a 128-bit vector's 4 rows in 4 vectors,
    // and the table lookups cost more than the method's operations gain at 4 lanes, while AVX-512's permutes pay (two
    // fields: a third would take its loop past the locals a runner inlines, ScalarLoopsNameTheirReason; its masked words,
    // which also hold the passing lanes, would pass them too and run the method).
    [Test]
    public void AWideFormThatDoesNotPayIsLeftOut()
    {
        Driver().RunGeneratorsAndUpdateCompilation(Compile(Components, Lanes,
            "[EcsSystem] public ref struct S { [ForEach] static void A(ref Sixteen r, in G g) { r.F0 = r.F0 - r.F15 * g.Pull; r.F15 = System.MathF.Min(r.F15 + r.F0, 10) * 0.5f + g.Pull * g.Pull; } }"),
            out var output, out _);
        string generated = output.SyntaxTrees.Single(t => IsCode(t) && t.ToString().Contains("Name = \"A\"")).ToString();
        Assert.That(output.GetDiagnostics().Where(d => d.Severity == DiagnosticSeverity.Error), Is.Empty, generated);
        Assert.That(generated, Does.Contain("__Avx512F.PermuteVar16x32x2(")
            .And.Contain("A: vector (Vector512 only), wide component (permutes), masked words scalar")
            .And.Not.Contain("Interleaved.Pick").And.Not.Contain("Vector128<byte>").And.Not.Contain("IsWideAccelerated"), generated);
    }

    // Narrow lanes: a byte sum brought back into range by Math.Min is AddSaturate, a difference raised to 0 by Math.Max is
    // SubtractSaturate, a wrapping sum stays the lanes' own +, over the lane kernel's byte lanes (shape 8), the masked
    // words' passing lanes a word's bits as byte lanes (LaneKernel.LanesOf).
    [Test]
    public void ByteSaturationIdiomsAreTheSaturatingForms()
    {
        Driver().RunGeneratorsAndUpdateCompilation(Compile(Components, Lanes,
            "[EcsSystem] public ref struct S { [ForEach(SimdMode = SimdMode.Require)] static void A(ref B8 b, in C8 c) { b.V = (byte)System.Math.Max(b.V - c.V, 0); b.V = (byte)System.Math.Min(b.V + c.V, 255); b.V += c.V; } }"),
            out var output, out _);
        string generated = output.SyntaxTrees.Single(t => IsCode(t) && t.ToString().Contains("Name = \"A\"")).ToString();
        Assert.That(output.GetDiagnostics().Where(d => d.Severity == DiagnosticSeverity.Error), Is.Empty, generated);
        Assert.That(generated, Does.Contain("ILaneWalk1.Walk<LB, LSB, M>")
            .And.Contain("LB.SubtractSaturate(__c1_0, __c2_0)")
            .And.Contain("LB.AddSaturate(__c1_0, __c2_0)")
            .And.Contain("__c1_0 + __c2_0")
            .And.Contain("LaneKernel.LanesOf<LSB, sbyte, M>(word, i, out var pass)")
            .And.Contain("LaneKernel.RunMasked1(ref __lanes, pass, rows)"), generated); // masked words of byte lanes: a word's bits as lanes
    }

    // Negated masks over byte lanes (shape 11): m & ~n is the lane member AndNot (the and-not the JIT forms only within
    // one tree, not across the lane structs' temporaries), ~a & ~b & m two of them, so the job takes the lane kernel. A
    // select under nots alone (shape 13) swaps its arms over the mask without them: ~a & ~b as a | b, ~a | ~b as a & b,
    // in the vectors' form a mask local of nots that only selects read rewritten so (the trees' form swaps per leaf); a
    // not no select takes (a value's) keeps the loops.
    [Test]
    public void NegatedMasksAreAndNotsOfTheLaneKernel()
    {
        Driver().RunGeneratorsAndUpdateCompilation(Compile(Components, Lanes,
            "[EcsSystem] public ref struct S { [ForEach(SimdMode = SimdMode.Require)] static void A(ref B8 b, in C8 c) { b.V = (byte)(b.V > 3 && c.V != 0 ? 1 : b.V); if (c.V != 1 && c.V != 2 && b.V < 9) b.V = 7; }"
            + " [ForEach(SimdMode = SimdMode.Require)] static void N(ref B8 b, in C8 c) { if (!(b.V > 3) && !(c.V > 3)) b.V = 7; }"
            + " [ForEach(SimdMode = SimdMode.Require)] static void O(ref B8 b, in C8 c) { if (!(b.V > 3) || !(c.V > 3)) b.V = 7; }"
            + " [ForEach(SimdMode = SimdMode.Require)] static void K(ref B8 b, in C8 c) => b.V = (byte)~(b.V ^ c.V); }"),
            out var output, out _);
        string generated = output.SyntaxTrees.Single(t => IsCode(t) && t.ToString().Contains("Name = \"A\"")).ToString();
        Assert.That(output.GetDiagnostics().Where(d => d.Severity == DiagnosticSeverity.Error), Is.Empty, generated);
        Assert.That(generated, Does.Contain("LSB.AndNot(LSB.AndNot(").And.Contain("A: vector (lane kernel")
            .And.Contain("N: vector (lane kernel").And.Contain("O: vector (lane kernel")
            .And.Contain("K: vector (").And.Not.Contain("K: vector (lane kernel"), generated);
        // the vectors' form: each mask local without its nots, the select's value where the mask holds the row's own
        string Vectors(string job) => generated.Substring(generated.IndexOf($"struct {job}", System.StringComparison.Ordinal)) is var rest
            ? rest.Substring(rest.IndexOf("Vectors<LB, LSB, M>", System.StringComparison.Ordinal), 900) : "";
        // (shape 26: a mask local only selects read is held in the lanes it selects, no cast to its integer lanes and back)
        Assert.That(Vectors("NJob1"), Does.Match(@"var __m0 = LB\.GreaterThan\([^;]*\) \| LB\.GreaterThan\(")
            .And.Contain("LB.Select(__m0, __c1_0, ").And.Not.Contain("~").And.Not.Contain("LSB.As<LB, byte>(__m0)"), generated);
        Assert.That(Vectors("OJob2"), Does.Match(@"var __m0 = LB\.GreaterThan\([^;]*\) & LB\.GreaterThan\(")
            .And.Contain("LB.Select(__m0, __c1_0, ").And.Not.Contain("~").And.Not.Contain("LSB.As<LB, byte>(__m0)"), generated);
    }

    // A select against +0 bits (shape 14): where its mask is a vector (the vectors' form) Select(m, x, 0) is x & m and
    // Select(m, 0, x) is AndNot(x, m), one instruction where a blend against a zero the JIT cannot see was up to three; an
    // enum's zero Kernel.Narrow hoists as a uniform (Calm's (byte)0) is that zero too, in the trees' fused members its
    // constant's broadcast (which the JIT folds), and the uniform goes. -0f keeps its select (its sign bit), and so does a
    // select of no zero arm.
    [Test]
    public void SelectsAgainstZeroAreAndsOfTheirMasks()
    {
        Driver().RunGeneratorsAndUpdateCompilation(Compile(Components, Lanes,
            "public enum Mood : byte { Calm, Wary } public struct E8 : IComponent { public Mood V; }",
            "[EcsSystem] public ref struct S { [ForEach(SimdMode = SimdMode.Require)] static void Z(ref F f, in H h) { if (h.V < -1f || h.V > 1f) f.V = 0f; }"
            + " [ForEach(SimdMode = SimdMode.Require)] static void K(ref F f, in H h) => f.V = h.V < -1f || h.V > 1f ? f.V : 0f;"
            + " [ForEach(SimdMode = SimdMode.Require)] static void M(ref F f, in H h) { if (h.V < -1f || h.V > 1f) f.V = -0f; }"
            + " [ForEach(SimdMode = SimdMode.Require)] static void Y(ref F f, in H h) { if (h.V < -1f || h.V > 1f) f.V = 2f; }"
            + " [ForEach(SimdMode = SimdMode.Require)] static void C(ref E8 e, in B8 b, in C8 c) { if (!(b.V > 0) && !(c.V > 0)) e.V = Mood.Calm; } }"),
            out var output, out _);
        string generated = output.SyntaxTrees.Single(t => IsCode(t) && t.ToString().Contains("Name = \"Z\"")).ToString();
        Assert.That(output.GetDiagnostics().Where(d => d.Severity == DiagnosticSeverity.Error), Is.Empty, generated);
        foreach (var job in new[] { "Z", "K", "M", "Y", "C" }) Assert.That(generated, Does.Contain($"{job}: vector (lane kernel"), generated);
        string Job(string job) => generated.Substring(generated.IndexOf($"struct {job}", System.StringComparison.Ordinal)) is var rest
            ? rest.Substring(0, rest.IndexOf("WriteMask", System.StringComparison.Ordinal)) : "";
        string Vectors(string job) => Job(job).Substring(Job(job).IndexOf(".Vectors<", System.StringComparison.Ordinal));
        Assert.That(Vectors("ZJob0"), Does.Contain("LF.AndNot(__c1_0, ").And.Not.Contain("LF.Select("), generated);
        Assert.That(Vectors("KJob1"), Does.Contain(" & __c1_0, __c1_0)").And.Not.Contain("LF.Select("), generated);
        Assert.That(Vectors("MJob2"), Does.Contain("LF.Select(").And.Not.Contain("AndNot"), generated);
        Assert.That(Vectors("YJob3"), Does.Contain("LF.Select(").And.Not.Contain("AndNot"), generated);
        // Calm: the mask's and with the value at 256 and 128 bits, the zero a constant of the trees, no uniform left
        Assert.That(Vectors("CJob4"), Does.Contain(" & __c1_0, __c1_0)").And.Not.Contain("LB.Select("), generated);
        Assert.That(Job("CJob4"), Does.Contain("LB.Create((byte)0)").And.Not.Contain("__u1"), generated);
    }

    // Shapes 16 and 19: a narrow literal hoisted as a uniform is a constant of the walk however it is spelled: an enum's
    // member and a switch arm's value (`(byte)2`) as Kernel.Narrow's `unchecked((byte)(0))` already were, written as the
    // narrow zero is (`(byte)0`), so a zero the step names twice is one constant; a negative one (`(sbyte)-3`, Kernel.Narrow's
    // `unchecked((byte)(-3))`, `-(sbyte)3`, -128, -32768) as its value in the lanes' range, its sign in parentheses; all
    // bits set (-1) stays a uniform (lane-kernel.md "Shape 19").
    [Test]
    public void NarrowLiteralUniformsAreConstantsOfTheWalk()
    {
        Driver().RunGeneratorsAndUpdateCompilation(Compile(Components, Lanes,
            "public enum Mood : byte { Calm, Wary, Angry } public struct E8 : IComponent { public Mood V; } public struct W8 : IComponent { public bool V; }"
            + " public struct K16 : IComponent { public short V; }",
            "[EcsSystem] public ref struct S { [ForEach(SimdMode = SimdMode.Require)] static void R(ref E8 e, in B8 b, in C8 c) { if (b.V > c.V) e.V = Mood.Angry; else if (e.V == Mood.Angry) e.V = Mood.Wary; }"
            + " [ForEach(SimdMode = SimdMode.Require)] static void T(ref B8 b) => b.V = b.V switch { 0 => 1, 255 => 0, < 100 => (byte)(b.V + 2), _ => (byte)(b.V - 1) };"
            + " [ForEach(SimdMode = SimdMode.Require)] static void W(ref W8 w, in B8 b, in C8 c) => w.V = b.V > c.V || w.V && c.V != 0;"
            + " [ForEach(SimdMode = SimdMode.Require)] static void N(ref S8 s) => s.V = s.V > -3 ? (sbyte)-3 : s.V;"
            + " [ForEach(SimdMode = SimdMode.Require)] static void Q(ref S8 s) { if (s.V == -128) s.V = (sbyte)-(sbyte)2; }"
            + " [ForEach(SimdMode = SimdMode.Require)] static void P(ref K16 k) { if (k.V < -2) k.V = (short)(-32768); }"
            + " [ForEach(SimdMode = SimdMode.Require)] static void U(ref S8 s) => s.V = s.V == -1 ? (sbyte)3 : s.V; }"),
            out var output, out _);
        string generated = output.SyntaxTrees.Single(t => IsCode(t) && t.ToString().Contains("Name = \"R\"")).ToString();
        Assert.That(output.GetDiagnostics().Where(d => d.Severity == DiagnosticSeverity.Error), Is.Empty, generated);
        foreach (var job in new[] { "R", "T", "W", "N", "Q", "P", "U" }) Assert.That(generated, Does.Contain($"{job}: vector (lane kernel"), generated);
        string Job(string job) => generated.Substring(generated.IndexOf($"struct {job}", System.StringComparison.Ordinal)) is var rest
            ? rest.Substring(0, rest.IndexOf("WriteMask", System.StringComparison.Ordinal)) : "";
        int Count(string text, string part) => (text.Length - text.Replace(part, "").Length) / part.Length;
        // Rage: Angry and Wary as constants, no field of the walk read in Execute
        Assert.That(Job("RJob0"), Does.Contain("LB.Create((byte)2)").And.Contain("LB.Create((byte)1)").And.Not.Contain("public byte __u"), generated);
        // Tint: the arms' literals constants, the zero of the comparison and of the arm one constant; 255, all bits set,
        // the one uniform
        Assert.That(Job("TJob1"), Does.Contain("LB.Create((byte)100)").And.Not.Contain("LB.Create((byte)255)"), generated);
        Assert.That(Count(Job("TJob1"), "public byte __u"), Is.EqualTo(1), generated);
        Assert.That(Count(Job("TJob1"), "LB.Create((byte)0)"), Is.EqualTo(1), generated);
        // Wake: the test against false and Kernel.Narrow's zero one constant (of each form: shape 21), never unchecked
        Assert.That(Count(Job("WJob2"), "LB.Create((byte)0)"), Is.EqualTo(2), generated);
        Assert.That(Job("WJob2"), Does.Not.Contain("unchecked((byte)0)"), generated);
        // negative literals: Kernel.Narrow's compare against -3 in byte lanes (253), the arm's (sbyte)-3, -128 and -32768
        // (their compares in unsigned lanes), a minus over a cast; never a uniform, never unchecked
        foreach (var job in new[] { "NJob3", "QJob4", "PJob5" })
            Assert.That(Job(job), Does.Not.Contain(" __u").And.Not.Contain("unchecked"), generated);
        Assert.That(Job("NJob3"), Does.Contain("LB.Create((byte)253)").And.Contain("LSB.Create((sbyte)(-3))"), generated);
        Assert.That(Job("QJob4"), Does.Contain("LB.Create((byte)128)").And.Contain("LSB.Create((sbyte)(-2))"), generated);
        Assert.That(Job("PJob5"), Does.Contain("LS.Create((short)(-32768))"), generated);
        // all bits set (-1) stays a uniform: the JIT rematerializes an all-ones constant in the loop under AVX2 and SSE
        Assert.That(Job("UJob6"), Does.Contain(" __u").And.Not.Contain("Create((byte)255)").And.Not.Contain("Create((sbyte)(-1))"), generated);
    }

    // Shape 21: a bool column the step writes once from masks combined, read only in them (Wake), is its bytes in the
    // 512-bit form: loaded and stored as they are, the masks a tree of fused selects of 1 and 0, each comparison in a mask
    // register (the column's read a comparison of its load like any other leaf), the write kept against the loaded bytes.
    // The other widths keep the masks as vectors (the bool a mask, stored negated). A column read after its write
    // (Echo, shape 26) reads the written bytes: each read after the write a comparison of them, in the trees a fused
    // select under it. A signed step (G, Steady's) and one of as many unsigned as other comparisons (R, Rage's) keep
    // Forms1, where a step comparing unsigned lanes mostly takes UnsignedForms1 (shape 26).
    [Test]
    public void ABoolWrittenFromMasksCombinedIsItsBytesAtFiveTwelveBits()
    {
        Driver().RunGeneratorsAndUpdateCompilation(Compile(Components, Lanes, "public struct W8 : IComponent { public bool V; }",
            "[EcsSystem] public ref struct S { [ForEach(SimdMode = SimdMode.Require)] static void W(ref W8 w, in B8 b, in C8 c) => w.V = b.V > c.V || w.V && c.V != 0;"
            + " [ForEach(SimdMode = SimdMode.Require)] static void E(ref W8 w, ref B8 b, in C8 c) { w.V = c.V > 3 && b.V != 5; if (w.V) b.V = 1; }"
            + " [ForEach(SimdMode = SimdMode.Require)] static void G(ref S8 s, in C8 c) { if (s.V == -1) s.V = -128; else if (s.V < -3) s.V = (sbyte)(s.V + (sbyte)(c.V & 3)); }"
            + " [ForEach(SimdMode = SimdMode.Require)] static void R(ref B8 m, in C8 f) { if (f.V > m.V) m.V = 2; else if (m.V == 2) m.V = 1; } }"),
            out var output, out _);
        string generated = output.SyntaxTrees.Single(t => IsCode(t) && t.ToString().Contains("Name = \"W\"")).ToString();
        Assert.That(output.GetDiagnostics().Where(d => d.Severity == DiagnosticSeverity.Error), Is.Empty, generated);
        string Part(string from, string to) => generated.Substring(generated.IndexOf(from, System.StringComparison.Ordinal)) is var rest
            ? rest.Substring(0, rest.IndexOf(to, System.StringComparison.Ordinal)) : "";
        string wake = Part("struct WJob0", "WriteMask");
        int split = wake.IndexOf("__ILaneForms1.Vectors", System.StringComparison.Ordinal);
        Assert.That(split, Is.GreaterThan(0), generated);
        string trees = wake.Substring(0, split), vectors = wake.Substring(split);
        Assert.That(trees, Does.Contain("var __c1_0 = LB.Load(ref e1, i);")
            .And.Contain("__c1_0 = LB.Keep<M>(passB, word, i, LB.SelectGreaterThan(__c2_0, __c3_0, __k0, LB.SelectGreaterThan(__c1_0, __k1, LB.SelectEqual(__c3_0, __k1, __k1, __k0), __k1)), __c1_0);")
            .And.Contain("LB.Store(__c1_0, ref e1, i);"), generated);
        Assert.That(vectors, Does.Contain("LB.Store(LSB.As<LB, byte>(-__c1_0), ref e1, i);").And.Not.Contain("SelectGreaterThan"), generated);
        string echo = Part("struct EJob1", "WriteMask");
        Assert.That(echo, Does.Contain("__ILaneForms1.Trees").And.Contain("LB.Store(__c1_0, ref e1, i);")
            .And.Match(@"__c2_0 = LB\.Keep<M>\(passB, word, i, LB\.SelectGreaterThan\(__c1_0, __k\d+, "), generated);
        // shape 27: the bool's one and the ++'s one are one constant, spelled as a narrow literal (two registers of 01h before)
        Assert.That(echo, Does.Contain("LB.Create((byte)1)").And.Not.Contain("LB.Create(1)"), generated);
        Assert.That(System.Text.RegularExpressions.Regex.Matches(echo.Substring(0, echo.IndexOf("__ILaneForms1.Vectors", System.StringComparison.Ordinal)),
            @"= LB\.Create\(\(byte\)1\);").Count, Is.EqualTo(1), generated);
        // shape 26: a step comparing unsigned lanes in order takes the trees wherever AVX512VL serves the width (its
        // compares a mask register at every width); one of signed and equality compares (VEX forms) keeps the vectors
        Assert.That(wake, Does.Contain("LaneKernel.UnsignedForms1<__Lanes, LB, LSB, M>"), generated);
        Assert.That(echo, Does.Contain("LaneKernel.UnsignedForms1<__Lanes, LB, LSB, M>"), generated);
        string signed = Part("struct GJob2", "WriteMask");
        Assert.That(signed, Does.Contain("LaneKernel.Forms1<__Lanes, LB, LSB, M>").And.Contain("LSB.SelectGreaterThan(")
            .And.Not.Contain("UnsignedForms1"), generated);
        // one unsigned and one equality comparison (Rage's): as many VEX compares as mask registers, the vectors kept
        string even = Part("struct RJob3", "WriteMask");
        Assert.That(even, Does.Contain("LaneKernel.Forms1<__Lanes, LB, LSB, M>").And.Contain("LB.SelectEqual(")
            .And.Not.Contain("UnsignedForms1"), generated);
        // shape 26: each form reads its column refs once before its loop, not through the walk's struct each vector
        Assert.That(even, Does.Contain("ref var e1 = ref this.e1;").And.Contain("ref var e2 = ref this.e2;"), generated);
    }

    // A loop's rare calls come where no vector lives over them (the JIT keeps such a vector in the frame every iteration):
    // the records and the mark after the stores, the totals of integers folded and started again beside each call, the mark's
    // bits taken before the records' call. A total of floats would depend on when the list grew, so it stays as it was.
    [Test]
    public void ALoopsRareCallsComeAfterItsVectors()
    {
        string Loop(string type)
        {
            Driver().RunGeneratorsAndUpdateCompilation(Compile(Components, "public struct Hp : IComponent { public int V; } public record struct Gone(EntityId Id, int V);"
                + " public partial struct Tally : ISingletonComponent { [Sum] public long Rows; [Sum] public " + type + " Lost; }",
                "[EcsSystem] public ref struct S { [ForEach(SimdMode = SimdMode.Require, FloatMode = FloatMode.Fast)] static void M(Entity e, ref Hp hp, ref Reduce<Tally> tally, Emit<Gone> gone)"
                + " { hp.V--; if (hp.V > 0) return; tally.Value.Rows++; tally.Value.Lost += hp.V; gone.Add(new Gone(e.Id, hp.V)); e.Destroy(); } }"), out var output, out _);
            string generated = output.SyntaxTrees.Single(t => IsCode(t) && t.ToString().Contains("Name = \"M\"")).ToString();
            Assert.That(output.GetDiagnostics().Where(d => d.Severity == DiagnosticSeverity.Error), Is.Empty, generated);
            generated = generated.Substring(generated.IndexOf(" __Loop512(in __EntitySpan", System.StringComparison.Ordinal));
            return generated.Substring(0, generated.IndexOf("return i;", System.StringComparison.Ordinal));
        }

        string loop = Loop("int");
        Assert.That(System.Text.RegularExpressions.Regex.IsMatch(loop, @"StoreUnsafe\(.*ulong __bits = __Lanes\.Ballot\(.*\.AddLanes\(ref .* = __V512\.Create<int>\(__id2\.Lost\);.*\.AddLast\(ref .*if \(__bits is var __marked and not 0\).* = __V512\.Create<int>\(__id2\.Lost\);.*d0\.Mark\(in entities, \(int\)i, __marked\);",
            System.Text.RegularExpressions.RegexOptions.Singleline), loop);
        Assert.That(loop.Split(".Rows = unchecked(").Length - 1, Is.EqualTo(3), loop); // beside each call, and after the loop

        loop = Loop("float");
        Assert.That(loop, Does.Contain("d0.Mark(in entities, (int)i, __bits);").And.Not.Contain("__marked"), loop);
        Assert.That(loop.IndexOf("StoreUnsafe(", System.StringComparison.Ordinal), Is.LessThan(loop.IndexOf(".AddLanes(", System.StringComparison.Ordinal)), loop);
    }

    // Shape 27: a change's mark takes its mask in the ballot's own expression (a mask local read only there written into
    // it, a masked word's passing lanes anded as the word's bits after it), so with AVX-512 the mask register is the bits;
    // a mask whose inputs are written between its line and the mark stays a local, and a change on every row marks the
    // word's bits alone.
    [Test]
    public void AMarksMaskIsInItsBallot()
    {
        Driver().RunGeneratorsAndUpdateCompilation(Compile(Components, Lanes, "public struct T8 : IComponent { }",
            "[EcsSystem] public ref struct S { [ForEach(SimdMode = SimdMode.Require), Without<T8>] static void M(Entity e, in B8 b, in C8 c) { if (b.V > 250 && c.V < 128) e.Set(new T8()); }"
            + " [ForEach(SimdMode = SimdMode.Require), Without<T8>] static void L(Entity e, ref B8 b) { bool hit = b.V > 9; b.V = 0; if (hit) e.Set(new T8()); }"
            + " [ForEach(SimdMode = SimdMode.Require), Without<T8>] static void A(Entity e, in B8 b) => e.Set(new T8());"
            + " [ForEach(SimdMode = SimdMode.Require), Without<T8>] static void K(Entity e, in B8 b) { bool hit = b.V > 9; if (hit) e.Set(new T8()); } }"),
            out var output, out _);
        string generated = output.SyntaxTrees.Single(t => IsCode(t) && t.ToString().Contains("Name = \"M\"")).ToString();
        Assert.That(output.GetDiagnostics().Where(d => d.Severity == DiagnosticSeverity.Error), Is.Empty, generated);
        string Part(string from, string to) => generated.Substring(generated.IndexOf(from, System.StringComparison.Ordinal)) is var rest
            ? rest.Substring(0, rest.IndexOf(to, System.StringComparison.Ordinal)) : "";
        string m = Part("struct MJob0 ", "WriteMask"), l = Part("struct LJob1 ", "WriteMask"), a = Part("struct AJob2 ", "WriteMask"), k = Part("struct KJob3 ", "WriteMask");
        Assert.That(m, Does.Contain("d0.Mark(in entities, (int)i, __Lanes.Ballot(__V512.As<byte, sbyte>(__V512.LessThan<byte>(__u1, __c1_0)) & __V512.As<byte, sbyte>(__V512.LessThan<byte>(__c2_0, __u2))) & (pass >> (int)i));")
            .And.Contain("d0.Mark(in entities, (int)i, __Lanes.Ballot(__V512.As<byte, sbyte>(__V512.LessThan<byte>(__u1, __c1_0)) & __V512.As<byte, sbyte>(__V512.LessThan<byte>(__c2_0, __u2))));")
            .And.Contain(" & (pass >> (int)__at));").And.Contain(" & (ulong.MaxValue >> (64 - __n)));")
            .And.Not.Contain("var __l0").And.Not.Contain("var __d0").And.Not.Contain("Lanes8(ulong.MaxValue"), generated);
        Assert.That(l, Does.Contain("var __l0 = ").And.Contain("Ballot(__l0)"), generated);
        Assert.That(a, Does.Contain("d0.Mark(in entities, (int)i, pass >> (int)i);").And.Contain("d0.Mark(in entities, (int)__at, ulong.MaxValue >> (64 - __n));"), generated);
        // a bool local read only by the mark is written into it as a mask local is
        Assert.That(k, Does.Not.Contain("var __l0").And.Contain(" & (pass >> (int)i));"), generated);
        // shape 28: where the mark takes the passing lanes' bits nothing reads the lanes, so a vector without a passing row
        // is skipped by the word's bits, no lanes built; a select reading them keeps the vector test (L writes b on every row
        // that passes)
        foreach (string job in new[] { m, a, k })
            Assert.That(job, Does.Contain("if (((pass >> (int)i) & (ulong.MaxValue >> (64 - __V512_byte.Count))) == 0) continue;")
                .And.Contain("if (((pass >> (int)i) & (ulong.MaxValue >> (64 - __Vec_byte.Count))) == 0) continue;")
                .And.Not.Contain("var __pass = ").And.Not.Contain("__pass =="), generated);
        Assert.That(l, Does.Contain("if (__pass == "), generated);
    }

    // Shape 25: a masked word's rows after its last whole vector run the method out of line (__Rest, from the first of
    // them), so no column ref or row count is live across the method's call in the walk over words; a method taking its
    // entity keeps the loop inline (the run's EntitySpan would be five more values passed per word). Lanes of 4 bytes
    // take it only where 256-bit vectors run (at 128 bits the call on nearly every word cost more than it saved); a
    // lane kernel of narrower lanes takes it at every width.
    [Test]
    public void AMaskedWordsRowsAfterItsVectorsRunOutOfLine()
    {
        Driver().RunGeneratorsAndUpdateCompilation(Compile(Components, Lanes,
            "[EcsSystem] public ref struct S { [ForEach(SimdMode = SimdMode.Require)] static void A(ref B8 b, in C8 c) => b.V = (byte)(b.V + c.V);"
            + " [ForEach(SimdMode = SimdMode.Require)] static void E(Entity e, ref B8 b, in C8 c) => b.V = (byte)(b.V + c.V);"
            + " [ForEach(SimdMode = SimdMode.Require)] static void W(ref F f, in H h) => f.V = f.V * 0.5f + h.V; }"),
            out var output, out _);
        string generated = output.SyntaxTrees.Single(t => IsCode(t) && t.ToString().Contains("Name = \"A\"")).ToString();
        Assert.That(output.GetDiagnostics().Where(d => d.Severity == DiagnosticSeverity.Error), Is.Empty, generated);
        string Part(string from, string to) => generated.Substring(generated.IndexOf(from, System.StringComparison.Ordinal)) is var rest
            ? rest.Substring(0, rest.IndexOf(to, System.StringComparison.Ordinal)) : "";
        string a = Part("struct AJob0", "WriteMask"), e = Part("struct EJob1", "WriteMask"), w = Part("struct WJob2", "WriteMask");
        Assert.That(w, Does.Contain("if (__V256.IsHardwareAccelerated) { if (i < rows) __Rest(pass >> (int)i, ref __Unsafe.Add(ref r1, i), ref __Unsafe.Add(ref r2, i), rows - i); }")
            .And.Contain("else for (; i < rows; i++)\n"), generated);
        Assert.That(a, Does.Contain("if (i < rows) __Rest(pass >> (int)i, ref __Unsafe.Add(ref r1, i), ref __Unsafe.Add(ref r2, i), rows - i);")
            .And.Not.Contain("IsHardwareAccelerated) { if (i < rows) __Rest").And.Not.Contain("else for (; i < rows; i++)")
            .And.Contain("[__MethodImpl(__MethodImplOptions.NoInlining)]\n        private void __Rest(ulong pass, ")
            .And.Contain("for (nint i = 0; i < rows; i++)\n                if (((pass >> (int)i) & 1) != 0) "), generated);
        Assert.That(e, Does.Not.Contain("__Rest").And.Contain("for (; i < rows; i++) // the rows after the last whole vector that pass"), generated);
    }

    // The masked runner's walk over words (lane-kernel.md, "Shape 22"): the filter by reference (no copy stored per word),
    // the loop over each word's first row (no second register for the word's row), and a tick skip asked only after a
    // word without a passing row (RowWords.NextPassing), not before every word. The table by reference to the walk's cold
    // calls and the stamp tested by the type at the call (shape 25): the table lives in its frame home, never in a
    // register stored and reloaded per word.
    [Test]
    public void TheMaskedRunnerWalksWordsByTheirFirstRow()
    {
        CSharpGeneratorDriver.Create([new ArityGenerator().AsSourceGenerator()], parseOptions: Parse)
            .RunGeneratorsAndUpdateCompilation(CSharpCompilation.Create("EasyEcs.Core"), out var output, out _);
        string queries = output.SyntaxTrees.Single(t => t.FilePath.EndsWith("World.Queries.g.cs")).ToString();
        string runs = queries.Substring(queries.IndexOf("private void MaskedRuns<T1, TJob>", System.StringComparison.Ordinal));
        runs = runs.Substring(0, runs.IndexOf("private void MaskedRun<", System.StringComparison.Ordinal));
        Assert.That(runs, Does.Contain("var passes = new RowWords(in rows, archetype);")
            .And.Contain("for (int row = first & -64; row < count; row += 64)")
            .And.Contain("ulong range = RowFilter.RowMask(0, count - row) & (ulong.MaxValue << at);")
            .And.Contain("ulong bits = passes.Word(in rows, in archetype, w) & range;")
            .And.Contain("row = (passes.NextPassing(in rows, in archetype, w + 1, (count + 63) >> 6) - 1) << 6;")
            .And.Contain("MaskedRun<T1, TJob>(ref job, in archetype, start, end - start, b1);")
            .And.Contain("if ((TJob.WriteMask & ~TJob.SelfStamped & 1) != 0 && default(T1) is ITracked) archetype.StampWord<T1>(w, bits, _changeTick);")
            .And.Not.Contain("NextWord").And.Not.Contain("w << 6"), runs);
    }

    // A count of byte neighbors compared with constants (the Game of Life) is a chain of saturating adds: the wrapping
    // sum beside it is read by nothing and is not written (Body.Prune). A cell step that takes nothing besides its cell
    // computes the cells of its blank rows once per system, in static readonly fields Tier1 folds, not once per tile.
    [Test]
    public void ACellStepKeepsOnlyWhatItReadsAndItsBlankRowsOncePerSystem()
    {
        Driver().RunGeneratorsAndUpdateCompilation(Compile(Components, AnalyzerTests.TileParts,
            "[EcsSystem] public ref struct S { [ForEach] static void A(Cell<byte, G> c, out byte next) { int n = c[-1, 0, 0] + c[1, 0, 0] + c[0, 0, -1] + c[0, 0, 1]; next = (byte)(n == 3 || n == 2 && c.Value == 1 ? 1 : 0); } }"),
            out var output, out _);
        string generated = output.SyntaxTrees.Single(t => IsCode(t) && t.ToString().Contains("Name = \"A\"")).ToString();
        Assert.That(output.GetDiagnostics().Where(d => d.Severity == DiagnosticSeverity.Error), Is.Empty, generated);
        Assert.That(generated + Unaliased(generated), Does.Contain("AddSaturate(__c1_0, __c2_0)").And.Not.Contain("__c1_0 + __c2_0")
            .And.Contain("__Blank.Nonzero").And.Contain("internal static readonly byte F0;")
            .And.Not.Contain("bool __blank").And.Not.Contain("bool __nonzero"), generated);
        // What keeps the pass within the inliner's budget: the exchange out of line, the walk as plain loops over the
        // words of rows, the stepped buffer checked once per tile, the shape's constants and offsets read once.
        Assert.That(generated + Unaliased(generated), Does.Contain("A_0__Exchange0(ref __tile0);").And.Contain("MethodImplOptions.NoInlining)]\n    private static void A_0__Exchange0(")
            .And.Contain("__walk.RowsOf(__l)").And.Not.Contain("foreach (var __row")
            .And.Contain("__tile0.JacobiNext(out ulong[] __written)").And.Not.Contain("Write(__row)")
            .And.Contain("int __width = global::EasyEcs.Cell<byte, ").And.Contain("nint __d0 = global::EasyEcs.Cell<byte, ").And.Contain(">.Offset(-1, 0, 0);")
            .And.Contain("rows = __width"), generated);
    }

    // A layer under a ground cell (Layer<TCell, TTile, TLayer>): its tile's exchange copies that layer alone, its row is the
    // tall tile's at (TLayer.Index, z), its offsets streams of the ground's vector loop, and the cells the loop leaves get a
    // Layer built over the row's cell.
    [Test]
    public void ALayerIsOneLayersExchangeAndAStreamOfTheGroundsRows()
    {
        Driver().RunGeneratorsAndUpdateCompilation(Compile(Components, AnalyzerTests.TileParts,
            "public record struct T3(int Pos) : IComponent, ITile<int> { int IIndexed<int>.Key => Pos; static int ITileShape.Width => 4; static int ITileShape.Depth => 4; static int ITileShape.Height => 4; static int ITile<int>.Beside(int k, TileFaces f) => k + 1; }"
            + " public struct L3 : ILayer { public static int Index => 3; }",
            "[EcsSystem] public ref struct S { [ForEach] static void A(Cell<float, Ground<T3>> c, Layer<int, T3, L3> r, out float next) => next = r.Value != 0 ? 0 : c[-1, 0, 0] + r[1, 0, 0]; }"),
            out var output, out _);
        string generated = output.SyntaxTrees.Single(t => IsCode(t) && t.ToString().Contains("Name = \"A\"")).ToString();
        string text = generated + Unaliased(generated);
        Assert.That(output.GetDiagnostics().Where(d => d.Severity == DiagnosticSeverity.Error), Is.Empty, generated);
        Assert.That(text, Does.Contain("tile.ExchangeLayer(global::EasyEcs.Layer<int, ").And.Contain(">.Index);")
            .And.Contain(".At(new global::EasyEcs.TileRow<").And.Contain(">.Index, __row.Z))[0, 0, 0]")
            .And.Contain(">.Offset(1, 0, 0);").And.Contain("in __Unsafe.Add(ref __c1, __x))")
            .And.Contain("cells of 'c', 'r': vector (").And.Contain("offsets r(0,0,0) c(-1,0,0) r(1,0,0)")
            .And.Not.Contain("ExchangeHalo(0, global::EasyEcs.Layer"), generated);
    }

    // A result per tile keeps its lanes across the tile's rows: each width's accumulators start before the walk and fold
    // once after it (a row of a voxel chunk is one vector, and a fold per row cost more than the row's arithmetic).
    [Test]
    public void ACellResultFoldsOncePerTile()
    {
        Driver().RunGeneratorsAndUpdateCompilation(Compile(Components, AnalyzerTests.TileParts,
            "public partial struct Tally : IComponent { [Sum] public ushort Wet; [Max] public short Top; }",
            "[EcsSystem] public ref struct S { [ForEach] static void A(Cell<byte, G> c, out byte next, ref Reduce<Tally> t) { int v = System.Math.Max(c[-1, 0, 0], c[1, 0, 0]); next = (byte)v; t.Value.Wet += v != 0 ? (ushort)1 : (ushort)0; t.Value.Top = System.Math.Max(t.Value.Top, v != 0 ? (short)c.Y : short.MinValue); } }"),
            out var output, out _);
        string generated = output.SyntaxTrees.Single(t => IsCode(t) && t.ToString().Contains("Name = \"A\"")).ToString();
        Assert.That(output.GetDiagnostics().Where(d => d.Severity == DiagnosticSeverity.Error), Is.Empty, generated);
        int walk = generated.IndexOf("var __walk =", System.StringComparison.Ordinal), result = generated.IndexOf("__res0.Write() =", System.StringComparison.Ordinal);
        // Wet counts the lanes of a condition: a scalar counter of their popcounts, no vector of 0 / 1 (Kernel.Counts).
        int start = generated.IndexOf("var __a3q_0c = 0;", System.StringComparison.Ordinal);
        int fold = generated.IndexOf("x3.Value.Wet = unchecked((ushort)(x3.Value.Wet + __a3q_0c));", System.StringComparison.Ordinal);
        Assert.That(generated, Does.Contain("__a3q_0c += __V128.CountWhereAllBitsSet(").And.Not.Contain("__a3q_0_0"), generated);
        Assert.That(walk, Is.GreaterThan(0), generated);
        Assert.That(start, Is.GreaterThan(0).And.LessThan(walk), generated);  // started once, before the walk
        Assert.That(fold, Is.GreaterThan(walk).And.LessThan(result), generated); // folded once, after it
        // one fold per pass (the halo read in place and the texture's: two passes in the text)
        Assert.That(System.Text.RegularExpressions.Regex.Matches(generated, @"\+ __a3q_0c\)").Count,
            Is.EqualTo(System.Text.RegularExpressions.Regex.Matches(generated, @"__res0\.Write\(\) =").Count), generated);
        // Top (a short of byte lanes, two halves) is one tree of both halves' Max: a fold per half took a job of three
        // widths to the JIT's 512 locals, the folds past it calls (TileTally under SSE; lane-kernel.md, "Shape 29")
        Assert.That(generated, Does.Contain("x3.Value.Top = __Math.Max(x3.Value.Top, __LaneKernel.MaxAcross(__V128.Max(__a3q_1_0, __a3q_1_1)));")
            .And.Not.Contain("__LaneKernel.MaxAcross(__a3q_1_0)"), generated);
    }

    // FloatMode.Fast: the vector approximations of .NET (Vector.Sin, Vector512.Sin) in both loops; degrees to radians as
    // the runtime's vector form, which rounds as its scalar call does; a uniform call computed once by the scalar function.
    [Test]
    public void FastMathCallsTheVectorForms()
    {
        Driver().RunGeneratorsAndUpdateCompilation(Compile(Components, Lanes,
            "[EcsSystem] public ref struct S { [ForEach(FloatMode = FloatMode.Fast, SimdMode = SimdMode.Require)] static void A(ref F f, in G g) => f.V = System.MathF.Sin(f.V) + System.MathF.Cos(g.Pull) * float.DegreesToRadians(f.V); }"),
            out var output, out _);
        string generated = output.SyntaxTrees.Single(t => IsCode(t) && t.ToString().Contains("Name = \"A\"")).ToString();
        Assert.That(output.GetDiagnostics().Where(d => d.Severity == DiagnosticSeverity.Error), Is.Empty, generated);
        Assert.That(generated, Does.Contain("__Vec.Sin(__c1_0)").And.Contain("__V512.Sin(__c1_0)")
            .And.Contain("__Vec.Create<float>(__MathF.Cos(s1.Pull))")
            .And.Contain("__Vec.DegreesToRadians(__c1_0)").And.Contain("__V512.DegreesToRadians(__c1_0)"), generated);
    }

    // The Vector512 loop is the Vector<T> loop's text with the vector type's token replaced: user types named
    // Vector-something in the setup (a context value, a singleton's field) stay as written, in the loops and in the
    // uniforms a lane kernel's walk reads in Execute.
    [TestCase("public static partial class R { [ForEach(SimdMode = SimdMode.Require)] public static void A(ref F f, in System.Numerics.Vector3 wind) => f.V += wind.X * wind.Y; }")]
    [TestCase("public static partial class R { [ForEach(SimdMode = SimdMode.Require)] public static void A(ref F f, in System.Numerics.Vector<float> bias, float gain) => f.V *= gain; }")]
    [TestCase("public struct Wind : ISingletonComponent { public System.Numerics.Vector3 V; } [EcsSystem] public ref struct S { [ForEach(SimdMode = SimdMode.Require)] static void A(ref F f, in Wind w) => f.V += w.V.X; }")]
    public void UserTypesNamedVectorStayAsWritten(string source)
    {
        Driver().RunGeneratorsAndUpdateCompilation(Compile(Components, Lanes, source), out var output, out _);
        string generated = string.Join("\n", output.SyntaxTrees.Where(t => IsCode(t)).Select(t => t.ToString()));
        Assert.That(output.GetDiagnostics().Where(d => d.Severity == DiagnosticSeverity.Error), Is.Empty, generated);
        Assert.That(generated.Contains("for (nint last = rows - __V512_float.Count;") || generated.Contains("ILaneWalk4.Walk<LF, LI, LL, M>"), generated);
        Assert.That(generated, Does.Not.Contain("Vector5123").And.Not.Contain("Intrinsics.Vector512<float> __p").And.Not.Contain("Intrinsics.Vector512<float> x"), generated);
        Assert.That(generated.IndexOf('\u0001'), Is.EqualTo(-1), "a token left in the loop"); // ordinal: culture comparison ignores U+0001
    }

    // Kernel.Switches.cs: a switch expression as selects from the last arm up, each arm's mask (its guard and-ed in, read
    // under the lanes no arm above took) held once; a switch statement's sections as masked writes. Both walk the lane
    // kernel, each mask a tree of selects under one comparison at 512 bits, the masks as vectors at the other widths
    // (shape 6; lane-kernel.md): a guard and-ed in is a select inside its arm's, the default first, and a label of two
    // values (an | of two equalities) one select under either (SelectEqualEither: korw and one blend, shape 29); a masked
    // word keeps the select by its passing lanes.
    [TestCase("[ForEach] static void A(ref F f, in H h) => f.V = h.V switch { < 0 => 0, > 10 when f.V > 1 => 1, _ => f.V };",
        "__c1_0 = LF.Keep<M>(passF, word, i, LF.SelectGreaterThan(__k0, __c2_0, __k0, LF.SelectGreaterThan(__c2_0, __k1, LF.SelectGreaterThan(__c1_0, __k2, __k2, __c1_0), __c1_0)), __c1_0);")]
    [TestCase("[ForEach] static void A(ref P p, in Q q) { switch (q.V) { default: p.V++; break; case 1: case 2: p.V = 0; break; } }",
        "__c1_0 = LI.Keep<M>(pass, word, i, LI.SelectEqualEither(__c2_0, __k0, __c2_0, __k1, __k2, __c1_0 + __k0), __c1_0);",
        "__LaneKernel.Forms<__Lanes, LF, LI, LL, M>(ref this, i, end, word);")]
    public void ASwitchIsMasksOfItsArms(string method, params string[] lines)
    {
        Driver().RunGeneratorsAndUpdateCompilation(Compile(Components, Lanes, $"[EcsSystem] public ref struct S {{ {method} }}"), out var output, out _);
        string generated = output.SyntaxTrees.Single(t => IsCode(t) && t.ToString().Contains("Name = \"A\"")).ToString();
        Assert.That(output.GetDiagnostics().Where(d => d.Severity == DiagnosticSeverity.Error), Is.Empty, generated);
        foreach (var line in lines) Assert.That(generated, Does.Contain(line), generated);
    }

    // A reduction: one accumulator per lane and field from T.Identity, each field folded on its own into the run's
    // partial result (T.Combine combines field by field): a sum as the lanes' horizontal sum, a Min / Max as
    // LaneKernel.MinAcross / MaxAcross's tree of halves (no lane read at a variable index), with no call of Combine per lane. A whole run walks the lane kernel (the sum under a comparison the masked add,
    // AddWhereGreaterThan); a masked word keeps its loops.
    [Test]
    public void AReductionFoldsEachFieldOnItsOwn()
    {
        Driver().RunGeneratorsAndUpdateCompilation(Compile(Components, Lanes,
            "[EcsSystem] public ref struct S { [ForEach] static void A(in P p, ref Reduce<Count> c) { if (p.V > 0) c.Value.N += p.V; c.Value.Low = System.Math.Min(c.Value.Low, p.V); } }"),
            out var output, out _);
        string generated = output.SyntaxTrees.Single(t => IsCode(t) && t.ToString().Contains("Name = \"A\"")).ToString();
        Assert.That(output.GetDiagnostics().Where(d => d.Severity == DiagnosticSeverity.Error), Is.Empty, generated);
        Assert.That(generated, Does.Contain("var __id1 = __Count.Identity;")
            .And.Contain("var __a1_0 = LI.Create(__id1.N);")
            .And.Contain("var __a1_1 = LI.Create(__id1.Low);")
            .And.Contain("__a1_0 = LI.AddWhereGreaterThan(__a1_0, __c1_0, __c1_0, __k0);")
            .And.Contain("__a1_1 = LI.Min(__a1_1, __c1_0);")
            .And.Contain("l1.Value.N = unchecked((int)(l1.Value.N + LI.Sum(__a1_0)));")
            .And.Contain("l1.Value.Low = __Math.Min(l1.Value.Low, LI.MinAcross(__a1_1));")
            .And.Contain("l1.Value.Low = __Math.Min(l1.Value.Low, __LaneKernel.MinAcross(__carried.__w1_1In512));")
            .And.Not.Contain("__j").And.Not.Contain("Combine(__v)"), generated);
        // In a masked word each write of an accumulator leaves the lanes that do not pass as they were: no select after.
        Assert.That(generated, Does.Contain("__a1_0 = __Vec.ConditionalSelect(__m0 & __pass, __a1_0 + __c1_0, __a1_0);")
            .And.Contain("__a1_1 = __Vec.ConditionalSelect(__pass, __Vec.Min(__a1_1, __c1_0), __a1_1);")
            .And.Not.Contain("var __h1_0 = __a1_0;"), generated);
    }

    // A masked word's reduction (shape 31): each word's lanes start at the identity and go after its loop into the thread's
    // object of the job's type (__Carried, taken by the fold the runner calls before a table's first word) with one
    // operation of the fold's, the job's first word copied (its flag, a field: the lanes in the job would be zeroed by
    // every pass's new); the runner folds them once per table or chunk (FoldWords), the
    // fold the loop had after each word, then the width starts again.
    [Test]
    public void AMaskedWordsReductionCarriesItsLanesAcrossWords()
    {
        Driver().RunGeneratorsAndUpdateCompilation(Compile(Components, Lanes,
            "[EcsSystem] public ref struct S { [ForEach] static void A(in P p, ref Reduce<Count> c) { if (p.V > 0) c.Value.N += p.V; c.Value.Low = System.Math.Min(c.Value.Low, p.V); } }"),
            out var output, out _);
        string generated = output.SyntaxTrees.Single(t => IsCode(t) && t.ToString().Contains("Name = \"A\"")).ToString();
        Assert.That(output.GetDiagnostics().Where(d => d.Severity == DiagnosticSeverity.Error), Is.Empty, generated);
        foreach (var (form, vector) in new[] { ("In512", "__V512"), ("", "__Vec") })
            Assert.That(generated, Does.Contain($"if (__words{form})\n                {{\n                    __carried.__w1_0{form} += __a1_0;\n                    __carried.__w1_1{form} = {vector}.Min(__carried.__w1_1{form}, __a1_1);\n                }}\n")
                .And.Contain($"else\n                {{\n                    __carried.__w1_0{form} = __a1_0;\n                    __carried.__w1_1{form} = __a1_1;\n                    __words{form} = true;\n                }}\n")
                .And.Contain($"var __a1_0 = {vector}.Create<int>(__id1.N);")
                .And.Contain($"            if (__words{form})\n            {{\n                l1.Value.N = unchecked((int)(l1.Value.N + {vector}.Sum(__carried.__w1_0{form})));")
                .And.Contain($"                __words{form} = false;"), generated);
        Assert.That(generated, Does.Contain("ref var l1 = ref a1;")
            .And.Contain("private bool __wordsIn512;\n")
            .And.Contain("private __Carried __carried;\n")
            .And.Contain("            public __V512_int __w1_0In512;\n")
            .And.Contain("[__ThreadStatic] private static __Carried __thread;\n")
            .And.Contain("            __carried = __Carried.OfThread();\n") // before a table's first word too
            .And.Contain("static void __IForEachMasked_P.FoldWords<TSelf>(ref TSelf job) => __Unsafe.As<TSelf, AJob0>(ref job).__FoldWords();")
            .And.Not.Contain("l1.Value.N = unchecked((int)(l1.Value.N + __Vec.Sum(__a1_0)));"), generated);
    }

    // A Vector4's != is the or of its fields' inequalities (shape 32), and a method whose every write is under its last
    // if (nothing written before it) skips a vector whose rows none passes before its stores, in whole runs and masked
    // words; a write before the if keeps every vector's stores. The skip tunes itself (shape 34): where the method
    // writes several lanes a row every vector is tested, after the loads the mask reads alone; where it writes one (C) a
    // whole run tests in a loop of its own, then runs a block untested, and masked words test none.
    [Test]
    public void AVectorWhoseRowsNonePassStoresNothing()
    {
        Driver().RunGeneratorsAndUpdateCompilation(Compile(Components, Lanes,
            "public struct Face : IComponent { public System.Numerics.Vector4 V; } public struct Sent : IComponent { public System.Numerics.Vector4 V; }"
            + " public struct Dirty : IComponent { public int V; }"
            + "[EcsSystem] public ref struct S { [ForEach] static void A(ref Sent s, ref Dirty d, in Face f) { var g = f.V; if (g != s.V) { s.V = g; d.V = 1; } }"
            + " [ForEach] static void B(ref Sent s, ref Dirty d, in Face f) { d.V = 0; if (f.V != s.V) { s.V = f.V; d.V = 1; } }"
            + " [ForEach] static void C(ref Dirty d, in Face f) { if (f.V.X > 1 && f.V.Y > 2) d.V = 1; }"
            + " [ForEach] static void D(in Sent s, ref Dirty d, in Face f) { if (f.V != s.V) d.V++; } }"),
            out var output, out _);
        Assert.That(output.GetDiagnostics().Where(d => d.Severity == DiagnosticSeverity.Error), Is.Empty);
        string generated = output.SyntaxTrees.Single(t => IsCode(t) && t.ToString().Contains("Name = \"A\"")).ToString();
        int at = generated.IndexOf("struct BJob1", System.StringComparison.Ordinal);
        Assert.That(at, Is.GreaterThan(0), generated);
        string a = generated.Substring(0, at), b = generated.Substring(at, generated.IndexOf("struct CJob2", System.StringComparison.Ordinal) - at);
        foreach (var vector in new[] { "__V512", "__Vec" })
            Assert.That(a, Does.Contain($"~{vector}.As<float, int>({vector}.Equals<float>(__l0, __c1_0)) | ~{vector}.As<float, int>({vector}.Equals<float>(__l1, __c1_1))")
                .And.Contain($"if ((__m4 & __pass) == {vector}_int.Zero) continue;"), a);
        // whole runs at 512 bits alone (Code.Whole512): a row's compare is one instruction of the method's; the flag's
        // column, which the mask does not read, loads after the test
        Assert.That(a, Does.Match(@"if \(__m4 == __V512_int\.Zero\) continue;\s*var __c2_0 = __V512\.LoadUnsafe\(").And.Not.Contain("if (__m4 == __Vec_int.Zero) continue;")
            .And.Not.Contain("NextBlock(")
            .And.Contain("ref var t1 = ref __Unsafe.Add(ref r1, i);").And.Contain("t1 = ref __Unsafe.Add(ref t1, 1);"), a); // the method's rows stepped by ref
        Assert.That(b, Does.Contain("__V512.Equals<float>(").And.Not.Match(@"if \(\(?__m\d+").And.Not.Contain("__tested"), b);
        int next = generated.IndexOf("struct DJob3", System.StringComparison.Ordinal);
        string c = generated.Substring(generated.IndexOf("struct CJob2", System.StringComparison.Ordinal), next - generated.IndexOf("struct CJob2", System.StringComparison.Ordinal));
        Assert.That(c, Does.Match(@"__block = __LaneKernel\.NextBlock\(__block, \(i - __tested\) / __V512_\w+\.Count\);\s*nint __stop = __Math\.Min\(last, i \+ \(__block - 1\) \* __V512_\w+\.Count\);")
            .And.Match(@"if \(__m\d+ != __V512_int\.Zero\) break;").And.Contain("if (__m0 != __Vec_int.Zero) break;")
            .And.Not.Match(@"& __pass\) == \w+\.Zero\) continue;"), c);
        int test = c.IndexOf("// the next vector with a row that passes", System.StringComparison.Ordinal);
        Assert.That(c.Substring(test, c.IndexOf("break;", test, System.StringComparison.Ordinal) - test), Does.Contain("ref e2,").And.Not.Contain("ref e1,"), c); // not the written column
        // the row test's locals count with the loops' (Execute stays within the 32 the JIT inlines): the loop its own method
        Assert.That(generated.Substring(next), Does.Contain("__blocks.Next(").And.Contain("i = __Loop512("), generated);
    }

    // A lane walk whose every write is under one comparison (shape 34) also finds the next vector that writes, loading the
    // comparison's operands alone, and a long run takes Core's walk between the two; the walk's step is unchanged. A less
    // than swaps its operands, a not equal asks whether every lane is equal; a write before the if, two comparisons, an else
    // and a reduction have none.
    [TestCase("ref Q q, in P p", "if (p.V > 0) q.V += 1;", "if (LI.AnyGreaterThan(")]
    [TestCase("ref Q q, in P p", "if (p.V < 3) q.V += 1;", "if (LI.AnyGreaterThan(__k")]
    [TestCase("ref Q q, in P p", "if (p.V >= 3) q.V = 1;", "if (LI.AnyGreaterThan")]
    [TestCase("ref Q q, in P p", "if (p.V == 3) q.V = 1;", "if (LI.AnyEqual(")]
    [TestCase("ref Q q, in P p", "if (p.V != q.V) q.V = p.V;", "if (!LI.AllEqual(")]
    [TestCase("ref Q q, in P p", "q.V++; if (p.V > 0) q.V += 1;", null)]
    [TestCase("ref Q q, in P p", "if (p.V > 0 && q.V < 9) q.V += 1;", null)]
    [TestCase("ref Q q, in P p", "if (p.V > 0) q.V += 1; else q.V = 0;", null)]
    [TestCase("ref Q q, in P p, ref Reduce<Count> c", "if (p.V > 0) { q.V += 1; c.Value.N += 1; }", null)]
    public void ALongRunOfWritesUnderOneComparisonTestsBetweenBlocks(string parameters, string body, string test)
    {
        Driver().RunGeneratorsAndUpdateCompilation(Compile(Components, Lanes,
            $"[EcsSystem] public ref struct S {{ [ForEach] static void A({parameters}) {{ {body} }} }}"), out var output, out _);
        string generated = output.SyntaxTrees.Single(t => IsCode(t) && t.ToString().Contains("Name = \"A\"")).ToString();
        Assert.That(output.GetDiagnostics().Where(d => d.Severity == DiagnosticSeverity.Error), Is.Empty, generated);
        if (test == null)
        {
            Assert.That(generated, Does.Not.Contain("RunSkipping").And.Not.Contain("ILaneSkips4"), generated);
            return;
        }

        Assert.That(generated, Does.Contain("LaneKernel.Skips(rows) ? __LaneKernel.RunSkipping(ref __lanes, rows, 1) : __LaneKernel.Run")
            .And.Contain("nint __ILaneSkips4.Passing<LF, LI, LL>(nint i, nint end)").And.Contain(test), generated);
    }

    // A vector type's equality in a pass of its own (shape 32): the masked job where Vector512 runs, else the method's own
    // job (Job0Rows), per row; a != of two whole columns also where Vector256 runs, its whole runs comparing the rows as
    // they lie below the Vector512 loop (shape 33: two rows of a Vector4 a vector, four of a Vector2; from a vector whose
    // rows differ a block of rows untested, RowBlocks): the method, or, once blocks have grown and their
    // rows mix (shape 35), the Vector<T> loop, every row computed and none tested.
    [TestCase("f.V != s.V", 4, true)]
    [TestCase("f.V == s.V", 4, false)]
    [TestCase("f.W != s.W", 2, true)]
    [TestCase("f.V != s.V && f.V.X > 0", 4, false)]
    public void AVectorEqualityPassBelowAvx512RunsTheMethodsOwnJob(string condition, int lanes, bool compared)
    {
        Driver().RunGeneratorsAndUpdateCompilation(Compile(Components, Lanes,
            "public struct Face : IComponent { public System.Numerics.Vector4 V; } public struct Sent : IComponent { public System.Numerics.Vector4 V; }"
            + " public struct FaceW : IComponent { public System.Numerics.Vector2 W; } public struct SentW : IComponent { public System.Numerics.Vector2 W; }"
            + (lanes == 4
                ? $" public static class R {{ [ForEach] public static void A(ref Sent s, in Face f) {{ if ({condition}) s.V = f.V; }} }}"
                : $" public static class R {{ [ForEach] public static void A(ref SentW s, in FaceW f) {{ if ({condition}) s.W = f.W; }} }}")),
            out var output, out _);
        string generated = output.SyntaxTrees.Single(t => IsCode(t) && t.ToString().Contains("Name = \"A\"")).ToString();
        Assert.That(output.GetDiagnostics().Where(d => d.Severity == DiagnosticSeverity.Error), Is.Empty, generated);
        Assert.That(generated, Does.Contain("if (__ForEach.AJob0.Vectorizes)").And.Contain("__ForEach.AJob0Rows>(").And.Contain("internal ref struct AJob0Rows :"), generated);
        if (!compared)
        {
            Assert.That(generated, Does.Contain("internal static bool Vectorizes => __V512.IsHardwareAccelerated && __Interleaved.IsAccelerated512;")
                .And.Not.Contain("EqualsAll"), generated);
            return;
        }
        Assert.That(generated, Does.Contain("internal static bool Vectorizes => (__V512.IsHardwareAccelerated && __Interleaved.IsAccelerated512) || __V256.IsHardwareAccelerated;")
            .And.Contain("if (__V256.IsHardwareAccelerated && !__V512.IsHardwareAccelerated)")
            .And.Contain($"var __blocks = new global::EasyEcs.RowBlocks(ref __l, ref __r, {lanes}, wide: true, i, rows);").And.Contain("while (__blocks.Next(ref i, out nint stop, out bool mixed))")
            .And.Contain("if (mixed && __Interleaved.IsAccelerated) i = __Mixed(ref r1, ref r2, stop, i);")
            .And.Contain("__Block(ref __Unsafe.Add(ref r1, i), ref __Unsafe.Add(ref r2, i), stop - i);")
            .And.Contain("private void __Block(ref ").And.Contain("t1 = ref __Unsafe.Add(ref t1, 1);"), generated);
        int mixed = generated.IndexOf("private nint __Mixed(", System.StringComparison.Ordinal);
        Assert.That(generated.Substring(mixed, generated.IndexOf("return i;", mixed, System.StringComparison.Ordinal) - mixed),
            Does.Contain("for (nint last = rows - __Vec_float.Count; i <= last; i += __Vec_float.Count)").And.Contain("ConditionalSelect(__Vec.As<int, float>(__m0), ")
                .And.Not.Contain("continue;").And.Not.Contain("break;").And.Not.Contain("__pass"), generated);
    }

    // The row test's blocks (shapes 33 and 35) are methods of the job: what the method takes besides its columns reaches
    // them, and the generated code compiles.
    [TestCase("ref Hit h, in Face f, in Sent s, int by", "h.N += by;")]
    [TestCase("ref Hit h, in Face f, in Sent s, in Step step", "h.N += step.N;")]
    [TestCase("ref Hit h, in Face f, in Sent s, Maybe<More> more", "h.N += more.HasValue ? 2 : 1;")]
    public void ARowTestsBlocksReachWhatTheMethodTakes(string parameters, string write)
    {
        Driver().RunGeneratorsAndUpdateCompilation(Compile(Components, Lanes,
            "public struct Face : IComponent { public System.Numerics.Vector4 V; } public struct Sent : IComponent { public System.Numerics.Vector4 V; }"
            + " public struct Hit : IComponent, ITracked { public int N; } public struct More : IComponent { public int N; } public struct Step : ISingletonComponent { public int N; }"
            + $" public static class R {{ [ForEach] public static void A({parameters}) {{ if (f.V != s.V) {write} }} }}"), out var output, out _);
        string generated = output.SyntaxTrees.Single(t => IsCode(t) && t.ToString().Contains("Name = \"A\"")).ToString();
        Assert.That(output.GetDiagnostics().Where(d => d.Severity == DiagnosticSeverity.Error), Is.Empty, generated);
        Assert.That(generated, Does.Match(@"private (nint|void) __Block\(").And.Contain("private nint __Mixed(").And.Contain("4, wide: false, i, rows);"), generated);
    }

    // A flat loop of 4 fields beside a row's value (shape 32: Turn) walks the flat step in whole runs, a row's weight
    // spread over its lanes, and its masked words the interleaved step, a walk struct of their own.
    [Test]
    public void ASpreadFlatLoopsMaskedWordsWalkTheInterleavedStep()
    {
        Driver().RunGeneratorsAndUpdateCompilation(Compile(Components, Lanes,
            "public struct Spin : IComponent { public System.Numerics.Vector4 V; } public struct Goal : IComponent { public System.Numerics.Vector4 V; }"
            + " public struct W : IComponent { public float V; }"
            + "[EcsSystem] public ref struct S { [ForEach] static void A(ref Spin s, in Goal g, in W w) { if (w.V > 0.5f) s.V = g.V; } }"),
            out var output, out _);
        string generated = output.SyntaxTrees.Single(t => IsCode(t) && t.ToString().Contains("Name = \"A\"")).ToString();
        Assert.That(output.GetDiagnostics().Where(d => d.Severity == DiagnosticSeverity.Error), Is.Empty, generated);
        Assert.That(generated, Does.Contain("var __lanes = new __Lanes {").And.Contain("RunFlatInlined(ref __lanes, rows * 4, 4) / 4;")
            .And.Contain("LF.LoadRows(ref e3, i, 4, __k0);")
            .And.Contain("var __lanes = new __MaskedLanes {").And.Contain("RunInterleavedMasked(ref __lanes, pass, rows);")
            .And.Contain("private ref struct __MaskedLanes : __ILaneWalk4")
            .And.Contain("LF.Load4(ref e1, i, __k0, __k1, __k2, __k3, out var __c1_0, out var __c1_1, out var __c1_2, out var __c1_3);"), generated);
    }

    // A kept row ([MinBy] / [MaxBy]) is a lane walk: per lane a compare and the fused selects of the key and of the row
    // (a running vector of each lane's row, started at the run's row plus the lanes' indices and stepped by the lanes'
    // count), the lanes folded by LaneKernel.KeptRow's tree of halves into the key of the partial result and the row
    // Execute holds (wN), whose holder Execute reads from the run's entities once the vectors are done, before the
    // method's rows; two sets of the key and row, over the run's halves, the second half assigning the first half's
    // locals. A float key over a component of several fields and the run's values (FindNearest's form) walks the
    // interleaved widths with two sets too; masked words keep their loops, as every reduction's, and fold by KeptRow.
    [Test]
    public void AKeptRowWalksTheLaneKernel()
    {
        Driver().RunGeneratorsAndUpdateCompilation(Compile(Components, Lanes,
            "public partial record struct Lo(EntityId Who, [MinBy] int Hp) : ISingletonComponent;"
            + " public partial struct Far : ISingletonComponent { public Entity Who; [MaxBy] public float D; }"
            + " public partial record struct Near(EntityId Who, [MinBy] float D) : ISingletonComponent;"
            + "[EcsSystem] public ref struct S { [ForEach] static void A(Entity e, in P p, ref Reduce<Lo> l) { if (p.V < l.Value.Hp) l.Value = new Lo(e.Id, p.V); }"
            + " [ForEach] static void B(Entity e, in F f, ref Reduce<Far> r) { if (r.Value.D < f.V) r.Value = new Far { Who = e, D = f.V }; } }"
            + " public static class R { [ForEach] public static void C(Entity e, in Two t, ref Reduce<Near> n, float x, float y) { float dx = t.A - x, dy = t.B - y, d = dx * dx + dy * dy; if (d < n.Value.D) n.Value = new Near(e.Id, d); } }"),
            out var output, out _);
        Assert.That(output.GetDiagnostics().Where(d => d.Severity == DiagnosticSeverity.Error), Is.Empty);
        string Of(string name) => output.SyntaxTrees.Single(t => IsCode(t) && t.ToString().Contains($"Name = \"{name}\"")).ToString();
        string a = Of("A"), b = Of("B"), c = Of("C");
        // the walk keeps each lane's best key and row and writes the row it keeps into Execute's local; Execute reads
        // the holder once the vectors are done
        Assert.That(a, Does.Contain("w2 = ref __w2")
            .And.Contain("var __k0 = LI.Indices;")
            .And.Contain("var __rowStep = LI.Create(LF.Count);")
            .And.Contain("if (__best >= 0 && __key < l2.Value.Hp) { l2.Value.Hp = __key; w2 = __best; }")
            .And.Contain("public ref int w2;")
            .And.Contain("if (__w2 >= 0) l2.Value.Who = entities[__w2].Id;")
            .And.Contain("__LaneKernel.Run(ref __lanes, rows)")
            .And.Not.Contain("FoldWords"), a); // a kept row's masked words fold per word: a whole run between two would win a tie (shape 31)
        // the key and the row are one chain of a comparison and its blend: two sets of them, the second over the run's
        // odd vector and first half, the first over its second half, each with its running row (no loop after the pairs:
        // its selects took XMM0 under SSE4.1, the running row's register), folded together by the
        // two-set KeptRow (the sets combined lane by lane, the lower row kept on a tie)
        Assert.That(a, Does.Contain("var __a2_0b = __a2_0;")
            .And.Contain("var __rowb = LI.Create((int)i) + __k0;")
            .And.Contain("if (((end - i) / LF.Count & 1) != 0)")
            .And.Contain("nint __h = i + (end - i) / 2;")
            .And.Contain("var __row = LI.Create((int)__h) + __k0;")
            .And.Contain("for (nint __half = __h; i < __half; i += LF.Count, __h += LF.Count)")
            .And.Contain("__a2_1b = LI.SelectGreaterThan(__t0o0, __c1_0, __rowb, __a2_1b);")
            .And.Contain("__c1_0 = LI.Load(ref e1, __h);")
            .And.Contain("__a2_1 = LI.SelectGreaterThan(__t0o0, __c1_0, __row, __a2_1);")
            .And.Contain("__rowb += __rowStep;")
            .And.Contain("__row += __rowStep;")
            .And.Contain("int __best = LI.KeptRow(__a2_0, __a2_1, __a2_0b, __a2_1b, true, out int __key);"), a);
        Assert.That(a, Does.Not.Contain("var __c1_0 = LI.Load(ref e1, __h);").And.Not.Contain("Element(").And.Not.Contain("__kept")
            .And.Not.Contain("for (; i < end;"), a); // shared locals, no lane read, no loop after the pairs
        // a Max of float keys: the rows' int lanes of both sets as float lanes
        Assert.That(b, Does.Contain("int __best = LF.KeptRow(__a2_0, LI.As<LF, float>(__a2_1), __a2_0b, LI.As<LF, float>(__a2_1b), false, out float __key);"), b);
        // an Entity holder, a float key: the rows' int lanes selected under the float comparison, folded as float lanes
        Assert.That(b, Does.Contain("if (__w2 >= 0) l2.Value.Who = entities[__w2];")
            .And.Contain("LI.As<LF, float>(__rowb)")
            .And.Contain("if (__best >= 0 && __key > l2.Value.D) { l2.Value.D = __key; w2 = __best; }"), b);
        // the interleaved walk takes the two sets too: its second half declares no local of its own
        Assert.That(c, Does.Contain("__LaneKernel.RunInterleaved(ref __lanes, rows)")
            .And.Contain("var __a2_1b = __a2_1;")
            .And.Contain("LF.Load2(ref e1, __h, __k0, __k1, out __c1_0, out __c1_1);")
            .And.Contain("if (__w2 >= 0) l2.Value.Who = entities[__w2].Id;"), c);
        // masked words keep their emitted loops, folded by the same tree; at 512 bits each select's mask is the comparison
        // and the word's lanes written inline (a k-mask blend: a local held them as a vector, vpmovm2d), the row first,
        // since the key's select changes what the comparison reads; the other widths keep the mask local
        foreach (string job in new[] { a, b, c })
            Assert.That(job, Does.Contain("ConditionalSelect(__t").And.Contain(" & __pass, __Vec.Create<int>((int)i) + __Vec_int.Indices")
                .And.Contain("& __Interleaved.Lanes32In512(pass, (int)i), __V512.Create<int>((int)i) + __V512_int.Indices, __a2_1);")
                .And.Not.Contain(" & __pass, __V512.Create<int>((int)i)")
                .And.Contain("int __best = __LaneKernel.KeptRow(__a2_0, __a2_1, "), job);
    }

    // A floating-point Min, Max or Fast sum is a chain of 3-4 cycles per vector: the loop over whole vectors runs two
    // vectors per iteration into two sets of those accumulators, folded after it; the loop after it takes the vector
    // left. A whole run is the lane kernel's walk with that paired loop (where the emitted loops pair it), a float sum
    // on the emitted loops' widths (RunVectorT: their order); integer accumulators (a 1-cycle chain) and masked words
    // keep one set.
    [TestCase("[ForEach(FloatMode = FloatMode.Fast)] static void A(in F f, ref Reduce<Total> t) => t.Value.V += f.V;", "__a1_0 = __a1_0 + __a1_0b;", true)]
    [TestCase("[ForEach] static void A(in F f, ref Reduce<Low> l) => l.Value.V = System.MathF.Min(l.Value.V, f.V);", "__a1_0 = LF.Min(__a1_0, __a1_0b);", true)]
    [TestCase("[ForEach] static void A(in P p, ref Reduce<Count> c) { c.Value.N++; c.Value.Low = System.Math.Min(c.Value.Low, p.V); }", null, false)]
    public void AFloatReductionRunsTwoVectorsPerIteration(string method, string fold, bool paired)
    {
        Driver().RunGeneratorsAndUpdateCompilation(Compile(Components, Lanes,
            "public struct Low : ISingletonComponent, IReduction<Low> { public float V; public static Low Identity => new() { V = float.PositiveInfinity }; public static Low Combine(Low a, Low b) => new() { V = System.MathF.Min(a.V, b.V) }; }",
            $"[EcsSystem] public ref struct S {{ {method} }}"), out var output, out _);
        string generated = output.SyntaxTrees.Single(t => IsCode(t) && t.ToString().Contains("Name = \"A\"")).ToString();
        Assert.That(output.GetDiagnostics().Where(d => d.Severity == DiagnosticSeverity.Error), Is.Empty, generated);
        if (!paired)
        {
            Assert.That(generated, Does.Not.Contain("2 * global::").And.Not.Contain("2 * LF.Count"), generated);
            return;
        }
        Assert.That(generated, Does.Contain("var __a1_0b = __a1_0;")
            .And.Contain("for (nint last = end - 2 * LF.Count; i <= last; i += LF.Count)")
            .And.Contain("__a1_0b = ")
            .And.Contain(fold), generated);
        Assert.That(generated, fold.Contains('+') ? Does.Contain("__LaneKernel.RunVectorT") : Does.Not.Contain("RunVectorT"), generated);
        // the masked words' loop keeps one set
        Assert.That(System.Text.RegularExpressions.Regex.Matches(generated, "var __a1_0b").Count, Is.EqualTo(1), generated);
    }

    // T.Combine is part of the loop: an edit of it in another file re-emits the method (here: no longer field by field).
    [Test]
    public void AnEditOfCombineReemitsTheLoopsThatFoldWithIt()
    {
        var reduction = CSharpSyntaxTree.ParseText("using EasyEcs;\npublic struct P : IComponent { public int V; } " +
            "public struct Sum : ISingletonComponent, IReduction<Sum> { public int N; public static Sum Identity => default; public static Sum Combine(Sum a, Sum b) => new() { N = a.N + b.N }; }", Parse);
        var systems = CSharpSyntaxTree.ParseText("using EasyEcs;\n[EcsSystem] public ref struct S { [ForEach] static void A(in P p, ref Reduce<Sum> s) => s.Value.N += p.V; }", Parse);
        var compilation = Compile().AddSyntaxTrees(reduction, systems);
        var driver = Driver().RunGenerators(compilation);
        string Generated() => driver.GetRunResult().GeneratedTrees.Select(t => t.ToString()).Single(t => t.Contains("Name = \"A\""));
        Assert.That(Generated(), Does.Contain("l1.Value.N = unchecked((int)(l1.Value.N + __Vec.Sum(__a1_0)));")
            .And.Not.Contain("FoldWords")); // one sum folds per word: as cheap as carrying it (shape 31)
        driver = driver.RunGenerators(compilation.ReplaceSyntaxTree(reduction, CSharpSyntaxTree.ParseText(
            reduction.ToString().Replace("N = a.N + b.N", "N = a.N"), Parse)));
        Assert.That(Steps(driver)["SystemCode"].SelectMany(s => s.Outputs).Select(o => o.Reason), Has.Some.EqualTo(IncrementalStepRunReason.Modified));
        Assert.That(Generated(), Does.Not.Contain("__Vec.Sum(__a1_0)").And.Not.Contain("__Vec.IsHardwareAccelerated"));
    }

    [Test]
    public void AFieldAddedToAComponentReemitsTheLoopsThatSplitIt()
    {
        var components = CSharpSyntaxTree.ParseText("using EasyEcs;\npublic struct Pos : IComponent { public float X, Y; } public struct Other : IComponent { public float V; }", Parse);
        var systems = CSharpSyntaxTree.ParseText("using EasyEcs;\n[EcsSystem] public ref struct S { [ForEach] static void A(ref Pos p) => p.X += p.Y; } " +
            "[EcsSystem] public ref struct O { [ForEach] static void B(ref Other o) => o.V++; }", Parse);
        var compilation = Compile().AddSyntaxTrees(components, systems);
        var driver = Driver().RunGenerators(compilation);
        Assert.That(driver.GetRunResult().GeneratedTrees.Select(t => t.ToString()).Single(t => t.Contains("Name = \"A\"")), Does.Contain("LF.Load2("));
        driver = driver.RunGenerators(compilation.ReplaceSyntaxTree(components, CSharpSyntaxTree.ParseText(
            components.ToString().Replace("public float X, Y;", "public float X, Y, Z;"), Parse)));

        var reasons = Steps(driver)["SystemCode"].SelectMany(s => s.Outputs).Select(o => o.Reason).ToArray();
        Assert.That(reasons.Count(r => r is IncrementalStepRunReason.Cached or IncrementalStepRunReason.Unchanged), Is.EqualTo(1)); // O
        Assert.That(reasons.Count(r => r == IncrementalStepRunReason.Modified), Is.EqualTo(1));                                      // S
        string generated = driver.GetRunResult().GeneratedTrees.Select(t => t.ToString()).Single(t => t.Contains("Name = \"A\""));
        Assert.That(generated, Does.Contain("LF.Load3(").And.Contain("LF.Store3("), generated); // the lane kernel's walk (shape 7)
    }

    [Test]
    public void TurningSimdOffReemitsOnlyItsSystem()
    {
        const string other = "[EcsSystem] public ref struct O { [ForEach] static void B(ref F f) => f.V++; }";
        var tree = CSharpSyntaxTree.ParseText("using EasyEcs;\n" + Components + Lanes + "[EcsSystem] public ref struct S { [ForEach] static void A(ref F f) => f.V++; }", Parse);
        var compilation = Compile().AddSyntaxTrees(tree, CSharpSyntaxTree.ParseText("using EasyEcs;\n" + other, Parse));
        var driver = Driver().RunGenerators(compilation);
        driver = driver.RunGenerators(compilation.ReplaceSyntaxTree(tree, CSharpSyntaxTree.ParseText(
            tree.ToString().Replace("[ForEach] static void A", "[ForEach(SimdMode = SimdMode.Off)] static void A"), Parse)));

        var reasons = Steps(driver)["SystemCode"].SelectMany(s => s.Outputs).Select(o => o.Reason).ToArray();
        Assert.That(reasons.Count(r => r is IncrementalStepRunReason.Cached or IncrementalStepRunReason.Unchanged), Is.EqualTo(1)); // O
        Assert.That(reasons.Count(r => r == IncrementalStepRunReason.Modified), Is.EqualTo(1));                                      // S
        // Not the walk of O and S (.Fusion.g.cs): two trees without a path read as one file, S declared after O.
        string generated = driver.GetRunResult().GeneratedTrees.Where(t => !t.FilePath.EndsWith(".Fusion.g.cs"))
            .Select(t => t.ToString()).Single(t => t.Contains("Name = \"A\""));
        Assert.That(generated, Does.Not.Contain("__Vec.LoadUnsafe"));
    }

    [TestCase("[EcsSystem] public ref struct G<T> where T : struct, IComponent { [ForEach] static void A(ref T t, in P p) { } } "
              + "public static class U { public static void F(World w) { w.AddSystem<G<P>>(); w.HasSystem<G<Q>>(); } }",
        "file static class __ForEach<T> where T : struct, __IComponent", "(global::G<T> owner, ref T t, in global::P p)",
        "public readonly struct __G_1_SystemCode<T> : global::EasyEcs.ISystemCode where T : struct, __IComponent",
        "access.Write<T>();", "[assembly: global::EasyEcs.GenericSystemCode(typeof(global::G<>), typeof(global::__G_1_SystemCode<>))]",
        "systems.Add<global::G<global::P>, global::__G_1_SystemCode<global::P>>();", "systems.Add<global::G<global::Q>, global::__G_1_SystemCode<global::Q>>();")]
    // Every API that names a system closes it: the set registers the closed type's code (no reflection, AOT-safe).
    [TestCase("[EcsSystem] public ref struct G<T> where T : struct, IComponent { [ForEach] static void A(ref T t) { } } "
              + "[UpdateAfter<G<P>>] [EcsSystem] public ref struct After { } "
              + "public static class U { public static void F(World w) { w.System<G<Q>>(); w.TryGetSystem<G<Settings>>(out _); w.RemoveSystem<global::G<T>>(); } }",
        "systems.Add<global::G<global::P>, global::__G_1_SystemCode<global::P>>();", "systems.Add<global::G<global::Q>, global::__G_1_SystemCode<global::Q>>();",
        "systems.Add<global::G<global::Settings>, global::__G_1_SystemCode<global::Settings>>();", "systems.Add<global::G<global::T>, global::__G_1_SystemCode<global::T>>();",
        "systems.Add<global::After, global::__After_SystemCode>();")]
    [TestCase("public static class R { [ForEach] static void A<T>(in T t, ref int n) where T : struct, IComponent { } }",
        "public static void A<T>(global::EasyEcs.World world, ref int n) where T : struct, global::EasyEcs.IComponent",
        "internal ref struct AJob0<T> : global::EasyEcs.IForEachBatch<T> where T : struct, __IComponent",
        "internal static extern void A_0<T>([global::System.Runtime.CompilerServices.UnsafeAccessorType(\"R\")] object owner, in T t, ref int n) where T : struct, global::EasyEcs.IComponent;")]
    [TestCase("[Without<Q>, WithAny<T, P>] public struct G : ISystemGroup; [UpdateInGroup<G>] [EcsSystem] public ref struct S { [ForEach, Without<Q>] static void A(ref P p) { } [ForEach, With<P>] static void B() { } }",
        "AFilter0 = __QueryFilter.Create().Without<__Q>().WithAny<__T, __P>();", // once, though both name it
        "BFilter1 = global::EasyEcs.QueryFilter.Create().Without<global::Q>().WithAny<global::T, global::P>();", 
        "world.ForEachMasked<__P, __ForEach.A_B_Fused0>(ref fused0, in __ForEach.A_B_Fused0Filter)")] // the same rows: one walk
    [TestCase("public record struct In<T>(int X) : IComponent; public interface IActor<TSelf> : ISystemGroupWith<In<TSelf>>, ISystemGroupWithout<Q> where TSelf : struct; "
        + "public struct Map : IActor<Map>; [UpdateInGroup<Map>] [EcsSystem] public ref struct S { [ForEach] static void A(ref P p) { } }",
        ".With<global::In<global::Map>>()", ".Without<global::Q>()")] // the group's filters through a generic interface
    [TestCase("public static class R<T> where T : struct, IComponent { [ForEach] static void A(in T t, ref int n) { } }",
        "extension<T>(global::R<T>) where T : struct, global::EasyEcs.IComponent", "new __ForEach<T>.AJob0 { x1 = ref n }", "public static partial class R_1ForEach")]
    public void GenericSystemsAndRunnersAreGenerated(string source, params string[] expected)
    {
        Driver().RunGeneratorsAndUpdateCompilation(Compile(Components, source), out var output, out _);
        Assert.That(output.GetDiagnostics().Where(d => d.Severity == DiagnosticSeverity.Error), Is.Empty);
        string generated = string.Concat(output.SyntaxTrees.Where(t => IsCode(t) || IsEntryPoints(t) || t.FilePath.EndsWith("SystemCode.g.cs") || t.FilePath.EndsWith("__EasyEcsSystems.g.cs"))
            .Select(t => t.ToString()));
        foreach (var line in expected) Assert.That(generated + Unaliased(generated), Does.Contain(line), generated);
    }

    [Test]
    public void AGenericComponentOfAnotherAssemblyFiltersAGroupThroughItsInterface()
    {
        // A framework assembly defines a generic tag and a group interface over it; a user assembly closes both per
        // actor type: In<Map> through the generic API, IActor<Map> as the group whose systems see only In<Map>.
        var framework = CSharpCompilation.Create("Framework",
            [CSharpSyntaxTree.ParseText("""
                using EasyEcs;
                namespace Framework;
                public struct In<TActor> : IComponent;
                public interface IActor<TSelf> : IComponent, IIndexed<TSelf>, ISystemGroup, ISystemGroupWith<In<TSelf>>
                    where TSelf : struct, IActor<TSelf>, System.IEquatable<TSelf>;
                """, Parse)],
            GeneratorHost.References,
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
        Driver().RunGeneratorsAndUpdateCompilation(framework, out var built, out _);
        using var image = new System.IO.MemoryStream();
        Assert.That(built.Emit(image).Success, Is.True);

        var user = Compile("""
            using Framework;
            public record struct Tiles(int Count) : IComponent;
            public readonly partial record struct Map(long Id) : IActor<Map> { Map IIndexed<Map>.Key => this; }
            [UpdateInGroup<Map>]
            [EcsSystem] public ref struct Grow { [ForEach] static void A(ref Tiles t) => t.Count++; }
            public static class Spawn
            {
                public static void Add(World world) => world.AddSystem<Grow>();

                public static long Activate(World world)
                {
                    var map = world.CreateEntity(new Tiles(1), new Map(7));
                    map.Set(new In<Map>());
                    world.Update<Map>();
                    map.SetMap(8);
                    foreach (var e in world.MapIndex.Find(new Map(8))) return e.Map.Id * 10 + e.Read<Tiles>().Count;
                    return -1;
                }
            }
            """).AddReferences(MetadataReference.CreateFromImage(image.ToArray()));
        Driver().RunGeneratorsAndUpdateCompilation(user, out var output, out _);
        Assert.That(output.GetDiagnostics().Where(d => d.Severity >= DiagnosticSeverity.Warning), Is.Empty);
        string generated = string.Concat(output.SyntaxTrees.Where(t => IsCode(t)).Select(t => t.ToString()));
        Assert.That(generated, Does.Contain(".With<global::Framework.In<global::Map>>()"), generated);
        string members = string.Concat(output.SyntaxTrees.Where(t => t.ToString().Contains("MapIndex")).Select(t => t.ToString()));
        Assert.That(members, Does.Contain("ValueIndex<__Map, __Map> MapIndex"), members);

        // Run it: the group sees the actor, the key component keeps its index.
        using var userImage = new System.IO.MemoryStream();
        Assert.That(output.Emit(userImage).Success, Is.True);
        var context = new System.Runtime.Loader.AssemblyLoadContext("actors", isCollectible: true);
        try
        {
            context.LoadFromStream(new System.IO.MemoryStream(image.ToArray()));
            var spawn = context.LoadFromStream(new System.IO.MemoryStream(userImage.ToArray())).GetType("Spawn")!;
            using var world = new World();
            spawn.GetMethod("Add")!.Invoke(null, [world]);
            Assert.That(spawn.GetMethod("Activate")!.Invoke(null, [world]), Is.EqualTo(82L));   // key 8, Tiles grown once
        }
        finally { context.Unload(); }
    }

    [Test]
    public void AGenericSystemOfAnotherAssemblyIsRegisteredWhereItIsClosed()
    {
        // A library's public generic system, closed over a component of the user's assembly: the library cannot name the
        // closed type, the user's generator registers its code (no MakeGenericMethod at run time: Native AOT, WebAssembly).
        // The user compiles against the reference assembly, where the private [ForEach] method is gone.
        var library = CSharpCompilation.Create("Library",
            [CSharpSyntaxTree.ParseText("""
                using EasyEcs;
                namespace Library;
                public interface ILife : IComponent { int Value { get; set; } }
                [UpdateInterval(2)]
                [EcsSystem] public ref struct Regen<T> where T : struct, ILife { [ForEach] static void Heal(ref T t) => t.Value++; }
                """, Parse)],
            GeneratorHost.References,
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
        Driver().RunGeneratorsAndUpdateCompilation(library, out var built, out _);
        Assert.That(built.GetDiagnostics().Where(d => d.Severity >= DiagnosticSeverity.Warning), Is.Empty);
        using var image = new System.IO.MemoryStream();
        using var reference = new System.IO.MemoryStream();
        Assert.That(built.Emit(image, metadataPEStream: reference).Success, Is.True);

        var user = Compile("""
            using Library;
            public record struct Hp(int Value) : ILife { public int Value { get; set; } = Value; }
            public static class Game
            {
                public static int Run(World world)
                {
                    world.AddSystem<Regen<Hp>>();
                    var e = world.CreateEntity(new Hp(0));
                    for (int i = 0; i < 4; i++) world.Update();
                    return e.Read<Hp>().Value;
                }
            }
            """).AddReferences(MetadataReference.CreateFromImage(reference.ToArray()));
        Driver().RunGeneratorsAndUpdateCompilation(user, out var output, out _);
        Assert.That(output.GetDiagnostics().Where(d => d.Severity >= DiagnosticSeverity.Warning), Is.Empty);
        string registration = string.Concat(output.SyntaxTrees.Where(t => t.FilePath.EndsWith("__EasyEcsSystems.g.cs")).Select(t => t.ToString()));
        Assert.That(registration, Does.Contain("systems.Add<global::Library.Regen<global::Hp>, global::Library.__Regen_1_SystemCode<global::Hp>>();"), registration);

        using var userImage = new System.IO.MemoryStream();
        Assert.That(output.Emit(userImage).Success, Is.True);
        var context = new System.Runtime.Loader.AssemblyLoadContext("library", isCollectible: true);
        try
        {
            context.LoadFromStream(new System.IO.MemoryStream(image.ToArray()));
            var game = context.LoadFromStream(new System.IO.MemoryStream(userImage.ToArray())).GetType("Game")!;
            using var world = new World();
            Assert.That(game.GetMethod("Run")!.Invoke(null, [world]), Is.EqualTo(2));   // every 2nd of 4 updates
        }
        finally { context.Unload(); }
    }

    [TestCase("[ForEach] static void A(ref P p, ref int n, in int floor, int add) { }",
        "public static void A(global::EasyEcs.World world, ref int n, in int floor, int add)", "x1 = ref n, x2 = ref floor, x3 = add")]
    [TestCase("[ForEach, Changed<T>] static void A(ref P p, ref Clock c, int world) { }",
        "public static void A(global::EasyEcs.World _world, ulong since, int world)", "__ForEach.AFilter0.Since(since)", "s1 = ref _world.SingletonRef")]
    [TestCase("[ForEach(Parallel = true)] static void A(ref P p, in int k) { }", "public int x1;", "x1 = k }", "ForEachMaskedParallel<")]
    [TestCase("[ForEach(Slices = 3), Without<Q>] static void A(ref P p, int slice) { }",
        "public static void A(global::EasyEcs.World world, int _slice, int slice)", "__ForEach.AFilter0.Slice(_slice, 3)")]
    public void RunnersGetAnEntryPoint(string members, params string[] expected)
    {
        Driver().RunGeneratorsAndUpdateCompilation(Compile(Components, $"public static partial class R {{ {members} }}"),
            out var output, out _);
        Assert.That(output.GetDiagnostics().Where(d => d.Severity == DiagnosticSeverity.Error), Is.Empty);
        string generated = output.SyntaxTrees.Single(t => IsEntryPoints(t)) + "\n" + output.SyntaxTrees.Single(t => IsCode(t));
        foreach (var line in expected) Assert.That(generated, Does.Contain(line), generated);
        Assert.That(generated, Does.Not.Contain("GeneratedUpdate").And.Not.Contain("GeneratedAccess"));
    }

    // A using alias names the type, so the entry point (an extension member of the type) binds through it wherever the
    // type's namespace is in scope, as through the type's name; an alias alone does not bring the namespace (EECS122).
    internal const string Runners = """
        namespace Game
        {
            public static partial class R
            {
                [ForEach] public static void A(ref P p) { }
                [ForEach] static void B(ref P p) { }
                [ForEach] public static void C(in P p, ref Q q, Lookup<P> ps) { }
                [EntityMethod] public static void D(ref P p, int by) => p.V += by;
                public static class Inner { [ForEach] public static void E(ref Q q) { } }
            }
            public static class G<X> { [ForEach] public static void F(ref P p) { } }
        }
        """;

    [TestCase("using Game; using Alias = Game.R; namespace Other; public static class Use { public static void Run(World w) => Alias.A(w); }")]
    [TestCase("using Game; namespace Other { using Alias = Game.R; public static class Use { public static void Run(World w) => Alias.C(w); } }")]
    [TestCase("using Game; using Alias = Game.R; namespace Other; public static class Use { public static bool Run(Entity e) => Alias.D(e, 2); }")]
    [TestCase("using Game; using Alias = Game.R.Inner; namespace Other; public static class Use { public static void Run(World w) => Alias.E(w); }")]
    [TestCase("using Game; using Alias = Game.G<int>; namespace Other; public static class Use { public static void Run(World w) => Alias.F(w); }")]
    [TestCase("using Alias = Game.R; namespace Game.Sub { public static class Use { public static void Run(World w) => Alias.A(w); } }")] // the namespace encloses the call
    [TestCase("using Game; using Alias = Game.R; namespace Other; public static class Use { public static void Run(World w) => Alias.A(w); } public static class Near { [ForEach] public static void A(ref Q q) { } }")] // a namesake's entry point nearer
    public void UsingAliasesBindEntryPoints(string use)
    {
        Driver().RunGeneratorsAndUpdateCompilation(Compile(Components, Runners, use), out var output, out _);
        Assert.That(output.GetDiagnostics().Where(d => d.Severity == DiagnosticSeverity.Error).Select(d => d.ToString()), Is.Empty);
    }

    /// <summary>
    /// GeneratorBenchmark's corpus (the battle server and 40 modules) compiles with the generators' output, every module
    /// gets its generated files, and the analyzer has nothing to say about it: its code is written as users should, so a
    /// rule that starts reporting it is a false positive or the corpus needs fixing (never a filter). Checked here once
    /// instead of in each of the benchmark's processes.
    /// </summary>
    [TestCase(false), TestCase(true)]
    public void TheBenchmarkCorpusIsClean(bool oneNamespace)
    {
        var trees = GeneratorCorpus.Sources(oneNamespace).Select((s, i) => CSharpSyntaxTree.ParseText(s, GeneratorCorpus.Parse, path: $"File{i}.cs"));
        var compilation = GeneratorCorpus.Compilation([.. trees], GeneratorCorpus.References());
        var driver = GeneratorCorpus.Driver().RunGeneratorsAndUpdateCompilation(compilation, out var generated, out _);
        Assert.That(driver.GetRunResult().GeneratedTrees.Length, Is.GreaterThanOrEqualTo(GeneratorCorpus.Modules * 15), "every module generated");
        Assert.That(generated.GetDiagnostics().Where(d => d.Severity == DiagnosticSeverity.Error).Select(d => d.ToString()), Is.Empty);
        Assert.That(GeneratorCorpus.Findings(generated).Select(d => d.ToString()), Is.Empty);
    }

    /// <summary>
    /// The samples, the template and the live demo compile with the generators' output, and the analyzer has nothing to
    /// say about them, Info included (a build shows no Info): they are what users copy, so they are written as users
    /// should. The projects are compiled as their .csproj builds them (implicit usings, nullable, a referenced project
    /// as a reference); the Godot sample is left out, its code needs the Godot SDK.
    /// </summary>
    [TestCase("samples/HelloWorld"), TestCase("samples/GameLoop"), TestCase("samples/SaveLoad"), TestCase("samples/MultiWorld")]
    [TestCase("samples/Actors"), TestCase("samples/VoxelServer"), TestCase("samples/HotReload/HotReload.Contracts")]
    [TestCase("samples/HotReload/HotReload.Plugin", "samples/HotReload/HotReload.Contracts")]
    [TestCase("samples/HotReload/HotReload.Host", "samples/HotReload/HotReload.Contracts")]
    [TestCase("templates/EasyEcs.Templates/content/easyecs"), TestCase("demo/EasyEcs.Demo")]
    public void SamplesAreClean(string project, params string[] references)
    {
        var findings = SampleFindings(project, [], references);
        var known = KnownSampleFindings.Where(k => k.File.StartsWith(project + "/", System.StringComparison.Ordinal)).ToArray();
        bool Known(string finding, (string File, string Id, string Item) k) => finding.StartsWith(k.File + "(", System.StringComparison.Ordinal) && finding.Contains(" " + k.Id + ":");
        Assert.That(findings.Where(f => !known.Any(k => Known(f, k))), Is.Empty);
        foreach (var k in known)
            Assert.That(findings.Any(f => Known(f, k)), $"{k.File} no longer reports {k.Id}: remove it from KnownSampleFindings ({k.Item})");
    }

    // The tracked exceptions, each with the backlog item that removes it (audit-analyzer: never a filter exception but a
    // tracked, temporary one). The test fails when one stops reporting, so the list cannot go stale.
    static readonly (string File, string Id, string Item)[] KnownSampleFindings =
    [
        ("samples/VoxelServer/Systems/Zombies.cs", "EECS107", "A2's exemplar pass: Pick as a pair method"),
    ];

    // The negative control: a method the analyzer reports, put into a sample, is found (the walk of the sample's files,
    // the generators and the analyzer all ran).
    [Test]
    public void SamplesAreCleanFindsAMistake() =>
        Assert.That(SampleFindings("samples/HelloWorld", ["""
            public struct Dent : EasyEcs.IComponent { public int V; }
            [EasyEcs.EcsSystem] public ref struct DentSystem { [EasyEcs.ForEach] static void Read(ref Dent d) { _ = d.V; } }
            """], []), Has.Some.StartsWith("File").And.Some.Contains("EECS025"));

    /// <summary>The analyzer's findings over the project at <paramref name="project"/> (a path from the repository's root) and <paramref name="extra"/> sources.</summary>
    static string[] SampleFindings(string project, string[] extra, string[] references)
    {
        var refs = SampleReferences.AddRange(references.Select(r => SampleCompilation(r, [], SampleReferences).ToMetadataReference()));
        var compilation = SampleCompilation(project, extra, refs);
        CSharpGeneratorDriver.Create([new ArityGenerator().AsSourceGenerator(), new SystemGenerator().AsSourceGenerator(), new ComponentGenerator().AsSourceGenerator(),
                new PartGenerator().AsSourceGenerator(), new ViewGenerator().AsSourceGenerator(), new PrefabGenerator().AsSourceGenerator()], parseOptions: Parse)
            .RunGeneratorsAndUpdateCompilation(compilation, out var generated, out _);
        return [.. generated.GetDiagnostics().Where(d => d.Severity == DiagnosticSeverity.Error).Select(d => d.ToString()),
            .. GeneratorCorpus.Findings(generated).Select(d => d.ToString())];
    }

    // The framework, EasyEcs.Core and what it brings to a project that references it (Nino, for saves).
    static readonly ImmutableArray<MetadataReference> SampleReferences = GeneratorCorpus.References().AddRange(
        System.IO.Directory.GetFiles(System.IO.Path.GetDirectoryName(typeof(World).Assembly.Location)!, "Nino*.dll")
            .Select(p => (MetadataReference)MetadataReference.CreateFromFile(p)));

    // A sample project's files as its .csproj compiles them: every .cs below it but obj/, bin/ and the folders of
    // projects of their own (a .csproj below it), the implicit usings of the SDK, an executable when it has Program.cs.
    static CSharpCompilation SampleCompilation(string project, string[] extra, ImmutableArray<MetadataReference> references)
    {
        var root = new System.IO.DirectoryInfo(TestContext.CurrentContext.TestDirectory);
        while (!System.IO.File.Exists(System.IO.Path.Combine(root.FullName, "EasyEcs.slnx"))) root = root.Parent!;
        string dir = System.IO.Path.Combine(root.FullName, project);
        var nested = System.IO.Directory.GetFiles(dir, "*.csproj", System.IO.SearchOption.AllDirectories)
            .Select(System.IO.Path.GetDirectoryName).Where(d => d != dir).ToArray();
        var files = System.IO.Directory.GetFiles(dir, "*.cs", System.IO.SearchOption.AllDirectories)
            .Where(f => !f.Contains($"{System.IO.Path.DirectorySeparatorChar}obj{System.IO.Path.DirectorySeparatorChar}")
                && !f.Contains($"{System.IO.Path.DirectorySeparatorChar}bin{System.IO.Path.DirectorySeparatorChar}")
                && !nested.Any(n => f.StartsWith(n + System.IO.Path.DirectorySeparatorChar)))
            .OrderBy(f => f, System.StringComparer.Ordinal).ToArray();
        const string usings = "global using System; global using System.Collections.Generic; global using System.IO; global using System.Linq;"
            + " global using System.Net.Http; global using System.Threading; global using System.Threading.Tasks;";
        var trees = files.Select(f => CSharpSyntaxTree.ParseText(System.IO.File.ReadAllText(f), Parse, path: System.IO.Path.GetRelativePath(root.FullName, f)))
            .Append(CSharpSyntaxTree.ParseText(usings, Parse, path: "GlobalUsings.g.cs"))
            .Concat(extra.Select((s, i) => CSharpSyntaxTree.ParseText(s, Parse, path: $"File{i}.cs")));
        bool exe = files.Any(f => System.IO.Path.GetFileName(f) == "Program.cs");
        return CSharpCompilation.Create(System.IO.Path.GetFileName(dir), trees, references,
            new CSharpCompilationOptions(exe ? OutputKind.ConsoleApplication : OutputKind.DynamicallyLinkedLibrary, allowUnsafe: true,
                nullableContextOptions: NullableContextOptions.Enable));
    }

    // Skipped by the generator == reported: a method the analyzer rejects gets no job.
    [TestCase("[ForEach(Slices = 0)] static void A(ref P p) { }")]                                    // EECS035
    [TestCase("[ForEach(ChunkSize = 64)] static void A(ref P p) { }")]                                // EECS054: not parallel
    [TestCase("[ForEach(Parallel = true, ChunkSize = -1)] static void A(ref P p) { }")]               // EECS054: below 0
    public void RejectedMethodsGetNoJob(string members)
    {
        Driver().RunGeneratorsAndUpdateCompilation(Compile(Components, $"[EcsSystem] public ref struct S {{ {members} }}"), out var output, out _);
        Assert.That(string.Concat(output.SyntaxTrees.Where(t => IsCode(t)).Select(t => t.ToString())), Does.Not.Contain("Job0"));
    }

    [TestCase("[ForEach] static void A(Entity e, in P p) { if (e.Has<Q>()) _ = e.Id; }", true, "")]
    [TestCase("[ForEach] static void A(Entity e, ref P p, in Q q) => e.Remove<Q>();", false, "WriteMask => 1;")]
    [TestCase("[ForEach] static void A(Entity e, in P p) => Use(e); static void Use(Entity e) { }", false, "WriteMask => 0;")]
    [TestCase("[ForEach] static void A(in P p, World w) { }", false, "WriteMask => 0;")]
    public void StructuralChangesAreDetectedFromTheMethodBody(string members, bool noStructuralChanges, string writes)
    {
        Driver().RunGeneratorsAndUpdateCompilation(Compile(Components, $"[EcsSystem] public ref struct S {{ {members} }}"),
            out var output, out _);
        string generated = output.SyntaxTrees.Single(t => IsCode(t)).ToString();
        Assert.That(generated.Contains("INoStructuralChanges"), Is.EqualTo(noStructuralChanges));
        Assert.That(generated, Does.Contain(writes));
    }

    [Test]
    public void TheModuleTellsWorldsHowToIndexItsUniqueComponents()
    {
        Driver().RunGeneratorsAndUpdateCompilation(Compile(Components, """
            public record struct Account(int Id) : IComponent, IUniqueIndexed<int> { public int Key => Id; }
            public record struct Mount(EntityId Rider) : IComponent, IUniqueIndexed<EntityId> { public EntityId Key => Rider; }
            """), out var output, out _);
        var source = output.SyntaxTrees.Single(t => t.FilePath.EndsWith("EasyEcs.TypeRegistry.g.cs")).ToString();
        Assert.That(source, Does.Contain("global::EasyEcs.TypeRegistry.Component<global::Account>()"));
        Assert.That(source, Does.Contain("global::EasyEcs.TypeRegistry.UniqueIndex<global::Account, int>()"));
        Assert.That(source, Does.Not.Contain("UniqueIndex<global::Mount"));            // an EntityId key cannot be unique (EECS036)
        Assert.That(source, Does.Not.Contain("UniqueIndex<global::Owned"));            // IIndexed only
        Assert.That(output.GetDiagnostics().Where(d => d.Severity == DiagnosticSeverity.Error), Is.Empty);
    }

    [Test]
    public void TheModuleRegistersTheWorldSetupItsTypesDeclare()
    {
        Driver().RunGeneratorsAndUpdateCompilation(Compile(Components, """
            public partial record struct Zone([GroupBy] int Id) : IComponent;
            public record struct Room(int Id) : IComponent, IGroup { [GroupBy] public int Group => Id; }
            public partial struct Hall : IComponent { [GroupBy] public int Floor; }
            public partial record struct Match([Group] int Id) : IComponent;
            [WhenTargetDestroyed(TargetPolicy.Destroy)] public partial record struct Summon([LookupKey] EntityId Owner) : IComponent;
            [WhenTargetDestroyed(TargetPolicy.Remove)] public record struct Ally(EntityId Target) : IRelation;
            [NotSaved] public record struct Link2(object Socket) : IComponent;
            [NotSaved] public record struct Pool(object Handle) : ISingletonComponent;
            public partial record struct Spot(float X, float Y) : IComponent { [OrderBy(nameof(X), nameof(Y), Interval = 4, Margin = 0.5f)] public readonly uint Cell => (uint)X; }
            public partial record struct Rank([OrderBy] long Score) : IComponent;
            """), out var output, out _);
        var source = output.SyntaxTrees.Single(t => t.FilePath.EndsWith("EasyEcs.TypeRegistry.g.cs")).ToString();
        foreach (var call in new[] { "GroupBy<global::Zone>()", "GroupBy<global::Room>()", "GroupBy<global::Hall>()", "WhenTargetDestroyed<global::Summon>((global::EasyEcs.TargetPolicy)2)",
                     "RelationWhenTargetDestroyed<global::Ally>((global::EasyEcs.TargetPolicy)1)", "NotSaved<global::Link2>()", "NotSaved<global::Pool>()",
                     "OrderBy<global::Spot, uint>(2, 4, 0.5f)", "OrderBy<global::Rank, long>(0, 10, 0f)" })
            Assert.That(source, Does.Contain("global::EasyEcs.TypeRegistry." + call + ";"), call);
        Assert.That(source, Does.Not.Contain("GroupBy<global::Match>"));                // [Group]: only worlds that call GroupBy
        Assert.That(output.GetDiagnostics().Where(d => d.Severity == DiagnosticSeverity.Error), Is.Empty);
    }

    [Test]
    public void TheModuleRegistersItsComponentsSingletonsAndBuffersForLoading()
    {
        Driver().RunGeneratorsAndUpdateCompilation(Compile(Components,
            "[EcsSystem] public ref struct S { [ForEach] static void A(in DynamicBuffer<P> b) { } }"), out var output, out _);
        var source = output.SyntaxTrees.Single(t => t.FilePath.EndsWith("EasyEcs.TypeRegistry.g.cs")).ToString();
        Assert.That(source, Does.Contain("[global::System.Runtime.CompilerServices.ModuleInitializer]"));
        foreach (var call in new[] { "Component<global::P>()", "Component<global::T>()", "Singleton<global::Clock>()",
                     "Component<global::EasyEcs.DynamicBuffer<global::P>>()" })
            Assert.That(source, Does.Contain("global::EasyEcs.TypeRegistry." + call), call);
        // Link's id is a public field, Owned's an auto-property's backing field: both are reached through UnsafeAccessor.
        Assert.That(source, Does.Contain("global::EasyEcs.TypeRegistry.EntityIds<global::Link>(static (ref value) => ref Field"));
        Assert.That(source, Does.Contain("Name = \"Target\""));
        Assert.That(source, Does.Contain("Name = \"<Owner>k__BackingField\"").Or.Contain("Name = \"Owner\""));
        Assert.That(source, Does.Not.Contain("EntityIds<global::Handle>"));  // an Entity handle is not an id
        Assert.That(output.GetDiagnostics().Where(d => d.Severity == DiagnosticSeverity.Error), Is.Empty);
    }

    [Test]
    public void UnmanagedComponentsAreWrittenCanonicallyWithAHashOfTheirFields()
    {
        string Registration(string fields)
        {
            Driver().RunGeneratorsAndUpdateCompilation(Compile("public struct R : IComponent { " + fields + " }"), out var output, out _);
            var source = output.SyntaxTrees.Single(t => t.FilePath.EndsWith("EasyEcs.TypeRegistry.g.cs")).ToString();
            return source.Split('\n').Single(l => l.Contains("TypeRegistry.Raw<global::R>")).Trim();
        }

        var original = Registration("public int A; public float B;");
        Assert.That(Registration("public int A; public float B;"), Is.EqualTo(original));
        Assert.That(Registration("public float A; public int B;"), Is.Not.EqualTo(original));   // same size, other fields
        Assert.That(Registration("public int B; public float A;"), Is.Not.EqualTo(original));   // renamed
        Driver().RunGeneratorsAndUpdateCompilation(Compile("public struct M : IComponent { public string S; }"), out var managed, out _);
        Assert.That(managed.SyntaxTrees.Single(t => t.FilePath.EndsWith("EasyEcs.TypeRegistry.g.cs")).ToString(), Does.Not.Contain("Raw<"));
    }

    // Every tracked stage of ComponentGenerator and SystemGenerator: a new stage is added here (the test fails until it is).
    private static readonly string[] TrackedStages =
    [
        "ForEachMethods", "DrainMethods", "Systems", "SystemUpdates", "ClosedSystems", "SystemSet", "Components", "ExtensionMembers", "BufferUses",
        "BufferElements", "QueryShapes", "SavedComponents", "SavedBuffers", "ModuleInitializers", "Parts",
        "GroupBy", "TargetPolicies", "NotSaved", "EntityMethods", "LambdaPasses", "LambdaFiles", "TileLoads", "TileLoadFiles", "Views", "Prefabs",
        "SystemPlaces", "SystemFusions", "SetFusions", "ForEachBodies", "DrainBodies", "EntityMethodBodies", "SystemCode", "ForEachCode", "DrainCode",
        "EntityMethodCode", "RecordedTypes", "TileParts", "ReservedNames", "ExportWorlds", "ExportWorld", "ExportDeclarations", "Exports", "BindingsModel",
        "IsEasyEcsCore", // ArityGenerator's one stage: the package ships it, idle outside EasyEcs.Core
    ];

    // An edit that changes no model, as the IDE sees one per keystroke: every stage's outputs come from the cache (or
    // equal it), so no file is emitted again.
    [TestCase("public class Unrelated { }", "public class Unrelated { int x; }")]                  // another file
    [TestCase("i.P.V++;", "i.P.V += 2;")]                                                          // a body in the systems' file
    [TestCase("{ [ForEach] static void A(ref P p, in DynamicBuffer<L> b) { }", "{ [ForEach] static void A(ref P p, in DynamicBuffer<L> b) { p.V++; }")] // a [ForEach] body
    [TestCase("for (int i = 0; i < 2; i++) q.V += ++s.Value;", "for (int i = 0; i < 3; i++) q.V += ++s.Value;")] // a looping Scratch method's body
    [TestCase("static void U(World w) { _ = w.EntityCount; }", "static void U(World w) { _ = w.EntityCount + 1; }")] // a hook's body: the set stays
    [TestCase("public P P = new() { V = 3 };", "public P P = new() { V = 3 }; ")] // a prefab declaration's trivia
    [TestCase("q.V += 2 + e.Id.Index;", "q.V += 3 + e.Id.Index;")]                       // a fused (scalar) method's body: its pair stays
    [TestCase("if (d2 >= 4f) return; q.V++;", "if (d2 >= 4f) return;  q.V++;")]                  // a pair method's trivia: its kernel and cutoff stay
    [TestCase("c.Ticks += h.V;", "c.Ticks += h.V + 1;")]                                 // a [Drain] method's body
    [TestCase("q.V switch { 0 => 1, > 4 => q.V, _ => 2 }", "q.V switch { 0 => 1,  > 4 => q.V, _ => 2 }")] // a vector loop's switch: trivia
    [TestCase("t.Value.N++; e.Destroy();", "t.Value.N++;  e.Destroy();")]                     // a counted destroy: trivia
    public void EditsThatChangeNoModelHitTheCache(string before, string after)
    {
        string code = "using EasyEcs;\n[assembly: EasyEcs.Native.ExportComponent<Clock>]\n" + Components +
            "public struct L; [EcsSystem] public ref struct S { [ForEach] static void A(ref P p, in DynamicBuffer<L> b) { } [ForEach(Slices = 4)] static void D(ref Q q) { } [ForEach] static void W(ref Q q) => q.V = q.V switch { 0 => 1, > 4 => q.V, _ => 2 }; " +
            "[ForEach] static void E(ref Q q, Scratch<int> s) { for (int i = 0; i < 2; i++) q.V += ++s.Value; } }" +
            "[EcsSystem] public ref struct G<T> where T : struct, IComponent { [ForEach] static void B(ref T t) { } } public static class H { static void F(World w) => w.AddSystem<G<P>>(); }" +
            "public static class U { static void C(World w) { foreach (var i in w.Query<P>()) i.P.V++; } }" +
            "public partial struct Census : ISingletonComponent { [Sum] public int N; [Min] public float L; }" +
            "public partial record struct Zn([GroupBy] int Id) : IComponent; [WhenTargetDestroyed(TargetPolicy.Remove)] public record struct Tether(EntityId Target) : IRelation;" +
            "[NotSaved] public record struct Wire(object O) : IComponent;" +
            "[UpdateInterval(3, Phase = 1)] [EcsSystem] public ref struct Sch { static void OnUpdate(World w) { _ = w.EntityCount; } } public static class FE { [EntityMethod, Without<Q>] static void E(ref P p, int n) { } }" +
            "[View] public ref struct Vw { public ref P P; public ref readonly Q Q; public void Add(int n) { P.V += Q.V + n; } }" +
            "[EcsSystem] public ref struct VS { [ForEach] static void M(Vw v) => v.Add(1); }" +
            "[Prefab] public partial struct Kind { public P P = new() { V = 3 }; public Q Q; }" +
            "[EcsSystem] public ref struct F1 { [ForEach] static void Fa(ref Q q, Entity e) => q.V += e.Id.Index; [ForEach] static void Fb(ref Q q, Entity e) => q.V += 2 + e.Id.Index; } [EcsSystem] public ref struct F2 { [ForEach] static void Fc(ref Q q) => q.V++; }" +
            "public struct Fp : IComponent { public float X, Y; } [EcsSystem] public ref struct Pr { [ForEach] static void N(in Fp p, ref Q q, [Neighbor] in Fp o) { float dx = p.X - o.X, dy = p.Y - o.Y, d2 = dx * dx + dy * dy; if (d2 >= 4f) return; q.V++; } }" +
            "[Accumulate, Sum] public partial struct Tot : ISingletonComponent { public long N; } [EcsSystem] public ref struct Ac { [ForEach] static void T(in P p, ref Reduce<Tot> t) => t.Value.N += p.V; }" +
            "[EcsSystem] public ref struct Dy { [ForEach] static void D(Entity e, in P p, ref Reduce<Tot> t) { if (p.V < 0) { t.Value.N++; e.Destroy(); } } }" +
            "public record struct Hit(int V); [EcsSystem] public ref struct Rc { [Drain] static void H(in Hit h, ref Clock c) => c.Ticks += h.V; }" +
            "public static class Rn { [ForEach] static void R(ref P p) => p.V++; } public static class Rd { [Drain] static void H(in Hit h, ref Clock c) => c.Ticks -= h.V; }" +
            "public record struct Tp(int X, int Z); [Tile(Width = 4, Depth = 4)] public partial record struct Tl([UniqueKey(SlotsPerAxis = 8)] Tp Pos) : IComponent;" +
            "public partial record struct Td(Tp Pos) : IComponent, ITile<Tp> { readonly Tp IIndexed<Tp>.Key => Pos; static int ITileShape.Width => 2; static int ITileShape.Depth => 2; }" +
            "public partial record struct Lo(EntityId Who, [MinBy] int Hp) : ISingletonComponent;" +
            "public static class Xw { [EasyEcs.Native.ExportWorld] static World Make() => new World(); }";
        var system = CSharpSyntaxTree.ParseText(code, Parse);
        var other = CSharpSyntaxTree.ParseText("public class Unrelated { }", Parse);
        // A lambda pass in a file of its own: its interceptor names the file's checksum, so an edit there is a new model.
        var lambdas = CSharpSyntaxTree.ParseText("using EasyEcs;\npublic static class Lp { static void F(World w, int n) => w.ForEach(n, static (ref P p, int n) => p.V += n); }", Parse);
        // A tile load in a file of its own, for the same reason.
        var tiles = CSharpSyntaxTree.ParseText(TileLoadsFile, Parse);
        var edited = code.Contains(before) ? system : other;
        var compilation = Compile().AddReferences(NativeGeneratorTests.Native).AddSyntaxTrees(system, other, lambdas, tiles);

        var driver = Driver().RunGenerators(compilation);
        driver = driver.RunGenerators(compilation.ReplaceSyntaxTree(edited,
            CSharpSyntaxTree.ParseText(edited.ToString().Replace(before, after), Parse)));

        var steps = Steps(driver);
        // Roslyn's own steps: its providers, FAWMN's internals (name_ForAttribute...) and the two outputs.
        string[] roslyn = ["Compilation", "CompilationOptions", "ParseOptions", "SourceOutput", "ImplementationSourceOutput"];
        Assert.That(steps.Keys.Where(k => !k.Contains('_') && !roslyn.Contains(k)), Is.EquivalentTo(TrackedStages), "every tracked stage is asserted");
        foreach (var name in TrackedStages.Append("SourceOutput").Append("ImplementationSourceOutput")) // and nothing is emitted again
            Assert.That(steps[name].SelectMany(s => s.Outputs).Select(o => o.Reason),
                Is.All.AnyOf(IncrementalStepRunReason.Cached, IncrementalStepRunReason.Unchanged), name);
    }

    // [Accumulate]: the pass's result is combined into the world's total (added at Identity), the total first; a
    // singleton without it is replaced.
    [Test]
    public void AnAccumulatedReductionCombinesIntoItsTotal()
    {
        string source = "using EasyEcs;\n" + Components +
            "[Accumulate, Sum] public partial struct Tot : ISingletonComponent { public long N; } public partial struct Last : ISingletonComponent { [Sum] public long N; }" +
            "[EcsSystem] public ref struct Ac { [ForEach] static void T(in P p, ref Reduce<Tot> t, ref Reduce<Last> l) { t.Value.N += p.V; l.Value.N += p.V; } }" +
            "public static class R { [ForEach(Parallel = true)] public static void U(in P p, ref Reduce<Tot> t) => t.Value.N += p.V; }";
        Driver().RunGeneratorsAndUpdateCompilation(Compile(source), out var output, out _);
        Assert.That(output.GetDiagnostics().Where(d => d.Severity == DiagnosticSeverity.Error), Is.Empty);
        string text = string.Join("\n", output.SyntaxTrees.Select(t => t.ToString()));
        Assert.That(text, Does.Contain("ref var job_total1 = ref world.GetOrAddSingleton(global::Tot.Identity); // [Accumulate]: the total, then this pass\n"
                                      + "        job_total1 = global::Tot.Combine(job_total1, job.a1.Value);").Or.Match(@"ref var \w+_total\d = ref \w+\.GetOrAddSingleton\((?:global::|__)Tot\.Identity\)"));
        Assert.That(System.Text.RegularExpressions.Regex.Matches(text, @"= (?:global::|__)Tot\.Combine\(\w+_total\d, ").Count, Is.EqualTo(2), "the system and the runner");
        Assert.That(text, Does.Match(@"GetOrAddSingleton<(?:global::|__)Last>\(\) = \w+\.a2\.Value;"));
    }

    // Realistic keystrokes, in a build (every output) and as the IDE runs the generators while typing (implementation
    // outputs skipped: the steps only they read never run). A tracked step, and each of the two outputs, either takes
    // every output from the cache or is one the edit really changes. Unchanged is not a cache hit: the step ran again
    // and returned an equal value, so a step the edit does not change must not report it. Allowed: in a step the edit
    // changes, the other outputs of a Collect it regroups; IsEasyEcsCore, a narrow Select of the compilation, which
    // reruns per compilation by design (a string compare) so that its consumers stay cached. A stage listed with '~'
    // regroups what the edit changed and may find it equal (SystemFusions pairs the systems' code again). An edit inside
    // a body changes no source output: what a body decides is read only by implementation output
    // (SystemGenerator.Kernels.cs).
    private const string IncrementalComponents = "using EasyEcs;\npublic struct P : IComponent { public int V; }\npublic struct Q : IComponent { public int V; }\n" +
        "public struct L;\npublic struct Clock : ISingletonComponent { public int Ticks; }\n";
    private const string IncrementalSystems = "using EasyEcs;\n" +
        "[EcsSystem] public ref struct Move { [ForEach] static void A(ref P p, in Q q) { p.V += q.V; } }\n" +
        "[EcsSystem] public ref struct Turn { [ForEach] static void C(ref Q q) { q.V--; } }\n" +
        "public static class Free { [ForEach] static void B(ref Q q) { q.V++; } }\n" +
        "public static class Heal { [EntityMethod] static void H(ref P p, int n) { p.V += n; } }\n" +
        "public static class Report { public static int Sum(World w) { int s = 0; foreach (var i in w.Read<P, Q>()) s += i.P.V; return s; } static int N(DynamicBuffer<L> b) => b.Count; }\n";

    private const string TileLoadsFile = "using EasyEcs;\npublic struct Sh : ITileShape { public static int Width => 16; public static int Depth => 16; }\n" +
        "public static class Tl { static int F(TileCursor<int, Sh> c) { int s = 0; for (int x = 0; x < 16; x += 4) s += c.Load128<int>(x - 1)[0]; return s; } }";

    private static readonly string[] ImplementationOnlyStages =
    [
        "LambdaPasses", "LambdaFiles", "TileLoads", "TileLoadFiles", "ClosedSystems", "SystemSet", "SystemPlaces", "SystemFusions", "SetFusions",
        "SavedComponents", "SavedBuffers", "GroupBy", "TargetPolicies", "NotSaved", "ModuleInitializers", "ForEachBodies", "DrainBodies", "EntityMethodBodies",
        "SystemCode", "ForEachCode", "DrainCode", "EntityMethodCode", "ImplementationSourceOutput",
    ];

    [TestCase("a [ForEach] body", "p.V += q.V;", "p.V += 2 * q.V;", "ForEachBodies SystemCode ~SystemFusions ImplementationSourceOutput")]
    [TestCase("a switch in a [ForEach] body", "p.V += q.V;", "p.V = q.V switch { 0 => 1, > 3 => q.V, _ => p.V };", "ForEachBodies SystemCode ~SystemFusions ImplementationSourceOutput")]
    [TestCase("a runner's [ForEach] body", "q.V++;", "q.V += 2;", "ForEachBodies ForEachCode ImplementationSourceOutput")]
    [TestCase("an [EntityMethod] body", "p.V += n;", "p.V += 2 * n;", "")]
    [TestCase("an unrelated file", "public class Unrelated { }", "public class Unrelated { int x; }", "")]
    [TestCase("whitespace", "\npublic static class Free", "\n\npublic static class Free", "")]
    [TestCase("a new component field", "P : IComponent { public int V; }", "P : IComponent { public int V; public int W; }",
        "Components SavedComponents ForEachBodies SystemCode ~SystemFusions LambdaPasses LambdaFiles SourceOutput ImplementationSourceOutput")]
    [TestCase("a new query shape", "return s;", "foreach (var i in w.Query<Q>()) i.Q.V++; return s;", "QueryShapes SourceOutput")]
    public void AnEditRerunsOnlyTheStepsItChanges(string edit, string before, string after, string changes)
    {
        var components = CSharpSyntaxTree.ParseText(IncrementalComponents, Parse, path: "Components.cs");
        var systems = CSharpSyntaxTree.ParseText(IncrementalSystems, Parse, path: "Systems.cs");
        var lambdas = CSharpSyntaxTree.ParseText("using EasyEcs;\npublic static class Lp { static void F(World w, int n) => w.ForEach(n, static (ref P p, int n) => p.V += n); }", Parse, path: "Lambdas.cs");
        var other = CSharpSyntaxTree.ParseText("public class Unrelated { }", Parse, path: "Unrelated.cs");
        var tiles = CSharpSyntaxTree.ParseText(TileLoadsFile, Parse, path: "Tiles.cs");
        var compilation = Compile().AddSyntaxTrees(components, systems, lambdas, tiles, other);
        var edited = new[] { components, systems, other }.Single(t => t.ToString().Contains(before));
        var next = compilation.ReplaceSyntaxTree(edited, CSharpSyntaxTree.ParseText(edited.ToString().Replace(before, after), Parse, path: edited.FilePath));
        var listed = changes.Split(' ', System.StringSplitOptions.RemoveEmptyEntries);
        var changed = listed.Where(n => n[0] != '~').ToArray();
        var regrouped = listed.Where(n => n[0] == '~').Select(n => n.Substring(1)).ToArray();
        // RecordedTypes: a syntax provider over compilation units, rerun for an edited file (their bodies filtered by
        // size and syntax before any is bound); its facts compare equal, so nothing is emitted again. LambdaPasses and
        // TileLoads bind their calls in a build on every compilation (SystemGenerator.BoundLater: in the IDE they do
        // not run, asserted below); their models compare equal, so their files stay cached.
        string[] tolerated = ["IsEasyEcsCore", "RecordedTypes", "LambdaPasses", "TileLoads"];

        foreach (bool ide in new[] { false, true })
        {
            var driver = CSharpGeneratorDriver.Create(
                [new SystemGenerator().AsSourceGenerator(), new ComponentGenerator().AsSourceGenerator(), new PartGenerator().AsSourceGenerator(),
                    new ViewGenerator().AsSourceGenerator(), new PrefabGenerator().AsSourceGenerator(), new ArityGenerator().AsSourceGenerator()],
                parseOptions: Parse, driverOptions: new GeneratorDriverOptions(
                    ide ? IncrementalGeneratorOutputKind.Implementation : IncrementalGeneratorOutputKind.None, trackIncrementalGeneratorSteps: true))
                .RunGenerators(compilation).RunGenerators(next);
            var steps = Steps(driver);
            string mode = ide ? " (IDE)" : " (build)";
            foreach (var (name, runs) in steps)
            {
                if (name.Contains('_') || name is "Compilation" or "CompilationOptions" or "ParseOptions") continue; // Roslyn's own
                if (changed.Contains(name) || tolerated.Contains(name)) continue; // asserted below
                if (regrouped.Contains(name) && !ide)
                {
                    Assert.That(runs.SelectMany(s => s.Outputs).Select(o => o.Reason), Is.All.AnyOf(IncrementalStepRunReason.Cached, IncrementalStepRunReason.Unchanged),
                        $"{name} after {edit}{mode}");
                    continue;
                }
                Assert.That(runs.SelectMany(s => s.Outputs).Select(o => o.Reason), Is.All.EqualTo(IncrementalStepRunReason.Cached),
                    $"{name} after {edit}{mode}");
            }
            foreach (var name in changed.Where(n => !ide || !ImplementationOnlyStages.Contains(n)))
                Assert.That(steps[name].SelectMany(s => s.Outputs).Select(o => o.Reason),
                    Has.Some.AnyOf(IncrementalStepRunReason.New, IncrementalStepRunReason.Modified), $"{edit} changes {name}{mode}");
            if (ide) // implementation outputs skipped: the steps only they read do not run at all
                Assert.That(steps.Keys.Intersect(ImplementationOnlyStages.Where(n => n != "ImplementationSourceOutput")), Is.Empty, edit);
        }
    }

    // While typing, a generator transform runs again on every compilation for every node it matches, in every file.
    // One that binds a member body to read a call (GetSymbolInfo on a node inside it) binds the whole body and runs its
    // nullable analysis on every keystroke anywhere. The body here takes seconds to bind (nested lambdas, each bound
    // for both overloads of M): an edit elsewhere must not pay for it. Its Read of one component is the call
    // QueryShapes once bound to tell an entity's from a World's.
    [Test]
    public void AnEditElsewhereBindsNoBody()
    {
        string nested = "x17.GetHashCode()";
        for (int i = 17; i >= 0; i--) nested = $"M(x{i} => {nested})";
        var slow = CSharpSyntaxTree.ParseText("using EasyEcs;\npublic static class Slow { static int M(System.Func<int, int> f) => 0; static int M(System.Func<string, int> f) => 0; " +
            "static int F(Entity e) { int v = e.Read<P>().V; return v + " + nested + "; } }", Parse, path: "Slow.cs");
        var other = CSharpSyntaxTree.ParseText("public class Unrelated { }", Parse, path: "Unrelated.cs");
        // Nullable on, as projects set it: a node's binding then runs the nullable analysis of its whole member.
        var compilation = Compile(Components).AddSyntaxTrees(slow, other);
        compilation = compilation.WithOptions(compilation.Options.WithNullableContextOptions(NullableContextOptions.Enable));
        GeneratorDriver driver = CSharpGeneratorDriver.Create(
            [new SystemGenerator().AsSourceGenerator(), new ComponentGenerator().AsSourceGenerator(), new PartGenerator().AsSourceGenerator(),
                new ViewGenerator().AsSourceGenerator(), new PrefabGenerator().AsSourceGenerator()],
            parseOptions: Parse, driverOptions: new GeneratorDriverOptions(IncrementalGeneratorOutputKind.Implementation));
        driver = driver.RunGenerators(compilation);

        var watch = System.Diagnostics.Stopwatch.StartNew();
        driver.RunGenerators(compilation.ReplaceSyntaxTree(other, CSharpSyntaxTree.ParseText("public class Unrelated { int x; }", Parse, path: "Unrelated.cs")));
        Assert.That(watch.Elapsed.TotalSeconds, Is.LessThan(3), "binding the body takes over 10 s; the generators alone take milliseconds");
    }

    // A lambda pass and a tile load are bound only for implementation output, which an IDE skips while typing: Roslyn
    // runs every syntax provider's transform whenever any step reads syntax, so the binding must come in a later step
    // (SystemGenerator.BoundLater), or each keystroke anywhere binds the body around every such call.
    [TestCase("w.ForEach(static (ref P p) => p.V++);")]
    [TestCase("int s = 0; for (int x = 0; x < 16; x += 4) s += c.Load128<int>(x)[0];")]
    public void AnEditElsewhereInTheIdeBindsNoImplementationOnlyCall(string call)
    {
        string nested = "x17.GetHashCode()";
        for (int i = 17; i >= 0; i--) nested = $"M(x{i} => {nested})";
        var slow = CSharpSyntaxTree.ParseText("using EasyEcs;\npublic static class Slow { static int M(System.Func<int, int> f) => 0; static int M(System.Func<string, int> f) => 0; " +
            "static int F(World w, TileCursor<int, Sh> c) { " + call + " return " + nested + "; } }", Parse, path: "Slow.cs");
        var other = CSharpSyntaxTree.ParseText("public class Unrelated { }", Parse, path: "Unrelated.cs");
        var compilation = Compile(Components + TileShape).AddSyntaxTrees(slow, other);
        compilation = compilation.WithOptions(compilation.Options.WithNullableContextOptions(NullableContextOptions.Enable));
        GeneratorDriver driver = CSharpGeneratorDriver.Create([new SystemGenerator().AsSourceGenerator(), new ComponentGenerator().AsSourceGenerator()],
            parseOptions: Parse, driverOptions: new GeneratorDriverOptions(IncrementalGeneratorOutputKind.Implementation));
        driver = driver.RunGenerators(compilation);

        var watch = System.Diagnostics.Stopwatch.StartNew();
        driver.RunGenerators(compilation.ReplaceSyntaxTree(other, CSharpSyntaxTree.ParseText("public class Unrelated { int x; }", Parse, path: "Unrelated.cs")));
        Assert.That(watch.Elapsed.TotalSeconds, Is.LessThan(3), "binding the body takes over 10 s; the generators alone take milliseconds");
    }

    // The assembly's set: one Add per system (generic ones per closed type), a switch per hook over the systems'
    // numbers, which follow the order of their names (stable between builds), and a module initializer.
    [Test]
    public void TheSetCallsEverySystemOfTheAssembly()
    {
        Driver().RunGeneratorsAndUpdateCompilation(Compile(Components, """
            [EcsSystem] public ref struct Zeta { static void OnCreate(SystemHandle s, World w) { } }
            namespace N { [EcsSystem] public ref struct Alpha { [ForEach] static void A(ref P p) => p.V++; } }
            [EcsSystem] public ref struct G<X> where X : struct, IComponent { [ForEach] static void B(ref X x) { } }
            public static class Use { public static void F(World w) => w.AddSystem<G<Q>>(); }
            """), out var output, out _);
        Assert.That(output.GetDiagnostics().Where(d => d.Severity == DiagnosticSeverity.Error), Is.Empty);
        string set = output.SyntaxTrees.Single(t => t.FilePath.EndsWith("__EasyEcsSystems.g.cs")).ToString();
        Assert.That(set, Does.Contain("file readonly struct __EasyEcsSystems : global::EasyEcs.ISystemSet")
            .And.Contain("[global::System.Runtime.CompilerServices.ModuleInitializer]")
            .And.Contain("systems.Add<global::G<global::Q>, global::__G_1_SystemCode<global::Q>>();")
            .And.Contain("systems.Add<global::N.Alpha, global::N.__Alpha_SystemCode>();")
            .And.Contain("systems.Add<global::Zeta, global::__Zeta_SystemCode>();"), set);
        Assert.That(set.IndexOf("Add<global::G<"), Is.LessThan(set.IndexOf("Add<global::N.Alpha")).And.LessThan(set.IndexOf("Add<global::Zeta")), set);
        Assert.That(set, Does.Contain("case 2: global::__Zeta_SystemCode.Create(world, handle); return;"), set);
        string zeta = output.SyntaxTrees.Single(t => t.FilePath.Contains("Zeta.") && t.FilePath.EndsWith(".System.g.cs")).ToString();
        Assert.That(zeta, Does.Contain("__ForEach.OnCreate_Create(default, system, world);"), zeta);   // the hook takes its arguments in its own order
    }

    [Test]
    public void AnEditedScheduleReemitsOnlyItsSystem()
    {
        var tree = CSharpSyntaxTree.ParseText("using EasyEcs;\n" + Components + "[UpdateInterval(3)] [EcsSystem] public ref struct S { }", Parse);
        var other = CSharpSyntaxTree.ParseText("using EasyEcs;\n[EcsSystem] public ref struct O { [ForEach] static void B(ref Q q) => q.V++; } public static class E { [EntityMethod] static void C(ref P p) { } }", Parse);
        var compilation = Compile().AddSyntaxTrees(tree, other);
        var driver = Driver().RunGenerators(compilation);
        driver = driver.RunGenerators(compilation.ReplaceSyntaxTree(tree, CSharpSyntaxTree.ParseText(tree.ToString().Replace("UpdateInterval(3)", "UpdateInterval(5, Phase = 2)"), Parse)));

        var reasons = Steps(driver)["SystemCode"].SelectMany(s => s.Outputs).Select(o => o.Reason).ToArray();
        Assert.That(reasons.Count(r => r is IncrementalStepRunReason.Cached or IncrementalStepRunReason.Unchanged), Is.EqualTo(1)); // O
        Assert.That(reasons.Count(r => r == IncrementalStepRunReason.Modified), Is.EqualTo(1));                                      // S
        Assert.That(Steps(driver)["EntityMethods"].SelectMany(s => s.Outputs).Select(o => o.Reason),
            Is.All.AnyOf(IncrementalStepRunReason.Cached, IncrementalStepRunReason.Unchanged));
        Assert.That(driver.GetRunResult().GeneratedTrees.Select(t => t.ToString()).Single(t => t.Contains("struct __S_SystemCode")), Does.Contain("public static int Interval => 5;\n\n    public static int Phase => 2;"));
    }

    [Test]
    public void ConsumeEntityMethodAndSchedulesAreGenerated()
    {
        Driver().RunGeneratorsAndUpdateCompilation(Compile(Components, """
            [EcsSystem] public ref struct S
            {
                [ForEach, Consume, Without<Q>] static void A(in P p) { }               // stable: in bulk after the pass
                [ForEach, Consume] static void B(Entity e, ref P p) => e.Set(new Q()); // may change structure: per row
            }
            [UpdateInterval(4, Phase = 3)] [EcsSystem] public ref struct Slow { static void OnUpdate() { } }
            [UpdateInterval(2)] [EcsSystem] public ref struct G<X> where X : struct, IComponent { }
            public static class H { static void F(World w) => w.AddSystem<G<P>>(); }
            public static class O { [EntityMethod, Changed<T>] static void C(Entity e, ref P p, in Clock c, int n) { } }
            public static class R { [ForEach, Consume] static void D(in Q q, ref int n) => n++; }
            """), out var output, out _);
        string all = string.Join("\n", output.SyntaxTrees.Skip(2).Select(t => t.ToString()));
        Assert.That(all + Unaliased(all), Does.Contain("world.DestroyAll<__P>(in __ForEach.AFilter0); // [Consume]"));
        Assert.That(all + Unaliased(all), Does.Contain("__ForEach.B_1(default, entity, ref c1);\n            entity.Destroy();"));
        Assert.That(all + Unaliased(all), Does.Contain("world.DestroyAll<__Q>(in __ForEach.DFilter0); // [Consume]"));          // a runner's
        Assert.That(all + Unaliased(all), Does.Contain("public static int Interval => 4;\n\n    public static int Phase => 3;").And.Contain("public static int Interval => 2;\n\n    public static int Phase => 0;"));
        Assert.That(all + Unaliased(all), Does.Contain("systems.Add<global::G<global::P>, global::__G_1_SystemCode<global::P>>();"));
        Assert.That(all + Unaliased(all), Does.Contain("public static bool C(global::EasyEcs.Entity e, ulong since, int n)"));
        Assert.That(all + Unaliased(all), Does.Contain("bool ran = false;\n            OEntityMethods.__C_0(e, since, n, ref ran);\n            return ran;"));  // the entry point calls its pass
        Assert.That(all + Unaliased(all), Does.Contain("if (e.World is not { } world) return;"));
        Assert.That(all + Unaliased(all), Does.Contain("ran = e.Run<__P, __ForEach.CJob0>(ref job, in __ForEach.CFilter0, since);"));
        Assert.That(output.GetDiagnostics().Where(d => d.Severity == DiagnosticSeverity.Error), Is.Empty, all);
    }

    [Test]
    public void GeneratedNamesNeverCollide()
    {
        Driver().RunGeneratorsAndUpdateCompilation(Compile(Components, """
            [EcsSystem] public ref struct S
            {
                [ForEach] static void A(ref P p) { }
                [ForEach] static void A(ref Q q) { }      // an overload
                [ForEach] static void Code(ref P p) { }   // the generated class's name
                [ForEach] static void world(ref P p) { }  // the generated local's name
            }
            public static class R { [ForEach] static void Count(in P p, ref int job) => job++; }
            namespace N { public struct A_B : IComponent { public int V; } public static class A { public struct B : IComponent { public int V; } } }
            public struct HP : IComponent { public int V; }
            public struct Hp : IComponent { public int V; }                           // file names ignore case
            namespace Shared
            {
                // Members two types of a namespace would both get: each gives them up, and keeps the others.
                public struct Dead : IComponent;                                       // entity.IsDead
                public struct IsDead : IComponent { public bool V; }                   // entity.IsDead
                public struct Target : IComponent { public int V; }                    // entity.HasTarget
                public struct HasTarget : IComponent { public int V; }                 // entity.HasTarget
                public struct Shield : IComponent { public int V; }                    // entity.IsShieldDisabled
                public struct ShieldDisabled : IComponent;                             // entity.IsShieldDisabled
                public struct Zone : IComponent, IIndexed<int> { public int V; public int Key => V; }  // world.ZoneIndex
                public struct ZoneIndex : ISingletonComponent { public int V; }        // world.ZoneIndex
                public struct Loot { public int V; }                                    // LootEcsPrefabBufferExtensions
                public struct LootPrefab { public int V; }                              // LootPrefabEcsBufferExtensions
                public static class Use
                {
                    public static bool F(Entity e, World w, ref DynamicBuffer<Loot> a, ref DynamicBuffer<LootPrefab> b) =>
                        e.Has<Dead>() && e.Has<IsDead>() && e.SetDead().HasIsDead && e.Has<Target>() && e.Get<HasTarget>().V > 0 && e.Target.V > 0
                        && e.IsDisabled<Shield>() && e.SetShieldDisabled().HasShield && w.Index<Zone, int>().Count(1) > 0
                        && w.HasZoneIndex && e.HasLoot && e.HasLootPrefab;
                }
            }
            """), out var output, out var problems);
        Assert.That(problems, Is.Empty);
        Assert.That(output.GetDiagnostics().Where(d => d.Severity == DiagnosticSeverity.Error).Select(d => d.ToString()), Is.Empty);
        string generated = string.Join("\n", output.SyntaxTrees.Where(t => t.FilePath.Contains("Shared.")).Select(t => t.ToString()));
        foreach (var member in new[] { "bool IsDead\n", "bool HasTarget\n", " ZoneIndex\n" })
            Assert.That(generated, Does.Not.Contain(member), member);
        // A prefab and a list's element have IsShieldDisabled once (the tag's), so they keep it; the entity would have it twice.
        var classes = System.Text.RegularExpressions.Regex.Split(generated, @"\[(?:global::System\.CodeDom\.Compiler\.|__)GeneratedCode\(");
        Assert.That(classes.Where(c => c.Contains("bool IsShieldDisabled")).Select(c => c.Split('"')[1]), Is.EqualTo(new[] { "EasyEcs.Generator", "EasyEcs.Generator.Prefab" }));
        var receivers = System.Text.RegularExpressions.Regex.Split(generated, @"\bextension\(").Where(c => c.Contains("bool IsShieldDisabled")).Select(c => c[..c.IndexOf(')')].Split('.', ' ')[^2].TrimStart('_'));
        Assert.That(receivers, Is.EquivalentTo(new[] { "ListedEntity", "Prefab" }));
        Assert.That(generated, Does.Contain("class LootEcsPrefabBufferExtensions").And.Contain("class LootPrefabEcsBufferExtensions"));
    }

    [Test]
    public void EdgeInputsCompile()
    {
        Driver().RunGeneratorsAndUpdateCompilation(Compile(Components, """
            using System.Diagnostics.CodeAnalysis;
            public enum Color { Red, Blue }
            public struct @class : IComponent { public int V; }                                    // a keyword name
            public struct @event : ISingletonComponent { public int V; }
            public struct Defaults : IComponent
            {
                public float F; public Color C; public double D; public decimal M; public long L;
                public Defaults(float f = 1.5f, Color c = Color.Blue, double d = double.NaN, decimal m = 2.5m, long l = -3, string? s = null,
                    ulong u = ulong.MaxValue, uint i = 3, double e = double.NegativeInfinity, float g = -0f, string t = "a\"b", char q = (char)39, Color? n = null) { F = f; C = c; D = d; M = m; L = l; }
            }
            public struct This : IComponent { public int this_; public This(int @this) => this_ = @this; }   // a parameter named this
            public struct Self : IComponent { public int This; }
            public struct Twice : IComponent { public int X; public int x; }                        // X and x
            public unsafe struct Fixed : IComponent { public fixed int A[4]; }
            public unsafe struct Pointer : IComponent { public int* P; }
            public struct Required : IComponent { public required int A; public int B; public Required(int b) => B = b; }
            public struct Sets : IComponent { public required int A; [SetsRequiredMembers] public Sets(int a) => A = a; }
            file struct Secret : IComponent { public int V; }
            public static class O1 { public struct State : IComponent { public int V; } }
            public static class O2 { public struct State : IComponent { public int V; } }
            public struct Unsafe : IComponent { public int V; }                                     // a CompilerServices name
            internal struct Cfg { public int V; }
            public struct Buffer : IComponent { public int V; }                                     // Prefab.SetBuffer takes SetBuffer
            public struct Props : IComponent { public int Hp { get; set; } public float Speed { get; init; } }  // auto-properties
            public struct Locked : IComponent { public int Hp { get; private set; } }              // not settable: no SetLocked
            public struct Ally : IRelation { public EntityId Target { get; init; } public int Weight; }
            public record struct Bag : IRelation { public EntityId Target { get; set; } public string Name { get; set; } }  // a record's own members
            public static class R
            {
                [ForEach] static void @default(ref P p) { }
                [ForEach] static void Uses(ref P p, Cfg cfg) { }                                    // internal context: internal entry point
                [ForEach] static void Typed<world>(ref P p, world w) where world : struct { }       // a type parameter named world
                [ForEach] static void Span(ref P p, System.ReadOnlySpan<int> table) { }
            }
            [EcsSystem] public ref struct S
            {
                [ForEach] static ref int Bump(ref P p) => ref p.V;                                  // a ref return
                [ForEach] static void @default(ref Q q) { }
                [ForEach] static void Owned(Entity owner, ref P p) { }                              // the accessor's instance name
                [ForEach] static void Mine(ref P p, in Q owner, in Q _owner) { }
            }
            public static class U
            {
                public static void Use(Entity e, World w)
                {
                    e.SetDefaults(); e.SetDefaults(2f, Color.Red); e.SetThis(1); e.SetSelf(2); e.SetSets(3); _ = e.@class; _ = w.@event;
                    e.Set(new O1.State()); e.Set(new O2.State());
                    e.SetBuffer(1).SetProps(hp: 1, speed: 2f).LinkAlly(e, 3).LinkBag(e, "bag").Set(new Locked());
                    _ = new Prefab().SetProps(1, 2f).Set(new Buffer { V = 5 }).HasBuffer;
                }
                static void Links(in DynamicBuffer<Ally> allies, in DynamicBuffer<Bag> bags) { }
            }
            """), out var output, out var problems);
        Assert.That(problems, Is.Empty);
        Assert.That(output.GetDiagnostics().Where(d => d.Severity == DiagnosticSeverity.Error).Select(d => d.ToString()), Is.Empty);
        string generated = string.Join("\n", output.SyntaxTrees.Where(t => t.FilePath.Contains(".g.cs")).Select(t => t.ToString()));
        Assert.That(generated, Does.Contain("Entity SetBuffer(int v)").And.Not.Contain("Prefab SetBuffer("));   // the prefab's own SetBuffer<T> would win
        Assert.That(generated, Does.Contain("SetProps(int hp, float speed) => @this.Set(new __Props { Hp = hp, Speed = speed })")
            .And.Contain("LinkAlly(__EntityId target, int weight) => @this.Link(new __Ally { Target = target, Weight = weight })")
            .And.Not.Contain("SetLocked("));
    }

    // Components of another assembly, as a game's systems take a shared library's: positional record structs (their
    // fields are compiler-generated backing fields, which metadata does not tie to their properties), a plain field, a
    // Vector3, a relation.
    private const string ForeignComponents = """
        using System.Numerics;
        namespace Shared;
        public record struct Position(Vector3 Value) : IComponent, ITracked;
        public record struct Velocity(Vector3 Value) : IComponent;
        public record struct Target(EntityId Player) : IComponent;
        public record struct Vision(float Range) : IComponent;
        public record struct Hp(int Value) : IComponent;
        public struct Speed : IComponent { public float Value; }
        public struct Zombie : IComponent;
        """;

    // Methods over them that name the components' properties, read lanes of a Vector3 through a local, gather other
    // entities' positions, and VoxelServer's old straight chase (which crashed the generator: backlog 8b).
    private const string ForeignMethods = """
        using System.Numerics;
        using Shared;
        [EcsSystem] public ref struct Foreign
        {
            [ForEach, With<Zombie>]
            static void Chase(in Position position, in Target target, in Vision vision, ref Velocity velocity, Lookup<Position> positions)
            {
                var v = velocity.Value;
                v.X = v.Z = 0;
                var player = positions[target.Player];
                if (player.HasValue)
                {
                    var to = player.Value.Value - position.Value;
                    var flat = new Vector2(to.X, to.Z);
                    float distance = flat.Length();
                    if (distance > 0.1f && distance <= vision.Range)
                    {
                        flat /= distance;
                        v.X = flat.X * 2.4f;
                        v.Z = flat.Y * 2.4f;
                    }
                }
                velocity = velocity with { Value = v };
            }
            [ForEach] static void Stop(ref Velocity velocity) { var v = velocity.Value; v.X = v.Z = 0; velocity.Value = v; }
            [ForEach] static void Move(ref Position position, in Velocity velocity, in Speed speed) => position = position with { Value = position.Value + velocity.Value * speed.Value };
            [ForEach] static void Bleed(ref Hp hp) { if (hp.Value > 0) hp.Value--; }
            [ForEach(SimdMode = SimdMode.Require)] static void Pull(ref Velocity velocity, in Target target, Lookup<Position> positions)
            {
                var player = positions[target.Player];
                if (player.HasValue) velocity.Value += player.Value.Value;
            }
        }
        """;

    /// <summary>
    /// A library (<see cref="ForeignComponents"/> by default), built with its generated members, as a reference: with what
    /// its generator records (Recorder.cs) or, <paramref name="recorded"/> false, as an assembly built without it; as its
    /// reference assembly (<paramref name="reference"/>: bodies <c>throw null</c>, private fields of structs kept), as a
    /// ProjectReference compiles against it.
    /// </summary>
    internal static MetadataReference ForeignLibrary(bool recorded = true, bool reference = false, string source = ForeignComponents)
    {
        var library = CSharpCompilation.Create("Shared", [CSharpSyntaxTree.ParseText("using EasyEcs;\n" + source, Parse)],
            GeneratorHost.References,
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
        var driver = recorded ? Driver() : CSharpGeneratorDriver.Create([new ComponentGenerator().AsSourceGenerator()], parseOptions: Parse);
        driver.RunGeneratorsAndUpdateCompilation(library, out var built, out _);
        Assert.That(built.GetDiagnostics().Where(d => d.Severity == DiagnosticSeverity.Error), Is.Empty);
        using var image = new System.IO.MemoryStream();
        Assert.That(built.Emit(image, options: reference ? new Microsoft.CodeAnalysis.Emit.EmitOptions(metadataOnly: true) : null).Success, Is.True);
        return MetadataReference.CreateFromImage(image.ToArray());
    }

    [Test]
    public void ComponentsOfAnotherAssemblyGetTheLoopsOfTheirOwn()
    {
        // The same methods over the same components, declared in the user's assembly and in a referenced one: the
        // generator runs without an exception, its output compiles, and the system's code is the same text both ways.
        static string Run(CSharpCompilation compilation)
        {
            var run = Driver().RunGeneratorsAndUpdateCompilation(compilation, out var output, out _).GetRunResult();
            Assert.That(run.Results.Select(r => r.Exception), Has.All.Null);
            string code = output.SyntaxTrees.Single(t => IsCode(t)).ToString();
            Assert.That(output.GetDiagnostics().Where(d => d.Severity == DiagnosticSeverity.Error), Is.Empty, code);
            return code;
        }

        string local = Run(Compile(ForeignComponents, ForeignMethods));
        string foreign = Run(Compile(ForeignMethods).AddReferences(ForeignLibrary()));
        Assert.That(foreign, Is.EqualTo(local));
        Assert.That(foreign, Does.Contain("internal ref struct ChaseJob0 : __IForEach_"), foreign); // a call that adds lanes: rows
        Assert.That(foreign, Does.Contain("for (nint last = rows - __Vec_"), foreign);
    }

    [TestCase(false)]
    [TestCase(true)]
    public async Task AConstructorOfAnotherAssemblyIsReadFromWhatItsGeneratorRecorded(bool reference)
    {
        // The library's generator recorded what new Velocity(v) sets ([assembly: ConstructorFields], kept by its
        // reference assembly): the method gets the loop it gets in source, and no EECS055.
        const string built = """
            using Shared;
            [EcsSystem] public ref struct Push
            {
                [ForEach] static void A(ref Velocity velocity) => velocity = new Velocity(velocity.Value * 2);
            }
            """;
        Driver().RunGeneratorsAndUpdateCompilation(Compile(built).AddReferences(ForeignLibrary(reference: reference)), out var output, out _);
        Assert.That((await output.WithAnalyzers(EasyEcsAnalyzer.All).GetAllDiagnosticsAsync()).Select(d => d.Id), Has.None.EqualTo("EECS055"));
        Assert.That(output.GetDiagnostics().Where(d => d.Severity == DiagnosticSeverity.Error), Is.Empty);
        Driver().RunGeneratorsAndUpdateCompilation(Compile(ForeignComponents, built), out var local, out _);
        Assert.That(output.SyntaxTrees.Single(IsCode).ToString(), Is.EqualTo(local.SyntaxTrees.Single(IsCode).ToString()));
    }

    [Test]
    public async Task AConstructorOfAnAssemblyBuiltWithoutRecordsKeepsTheMethodScalarWithItsFix()
    {
        // Metadata holds no constructor body: built without EasyEcs's generator, the library says nothing of what
        // new Velocity(v) sets, while the record's own assembly reads its positional constructor. The fix the message
        // names compiles to the same loop.
        const string built = """
            using Shared;
            [EcsSystem] public ref struct Push
            {
                [ForEach] static void A(ref Velocity velocity) => velocity = new Velocity(velocity.Value * 2);
                [ForEach] static void B(ref Velocity velocity) => velocity = new Velocity { Value = velocity.Value * 2 };
            }
            """;
        Driver().RunGeneratorsAndUpdateCompilation(Compile(built).AddReferences(ForeignLibrary(recorded: false)), out var output, out _);
        var reasons = (await output.WithAnalyzers(EasyEcsAnalyzer.All).GetAllDiagnosticsAsync()).Where(d => d.Id == "EECS055").ToArray();
        Assert.That(reasons.Select(d => d.GetMessage()), Is.EqualTo(new[]
        {
            "[ForEach] method 'A' runs one row at a time, without a vector loop: it calls Velocity's constructor, which is declared in another "
            + "assembly, so the fields it sets are not known: set them by name instead ('new Velocity { Value = ... }', or 'with { Value = ... }')",
        }));
        Assert.That(reasons[0].Severity, Is.EqualTo(DiagnosticSeverity.Warning));
        Assert.That(await Diagnose(ForeignComponents, built), Has.None.EqualTo("EECS055"));   // in source: both vectorized
    }

    [Test]
    public async Task AnAccessorThatComputesInAnAssemblyBuiltWithoutRecordsIsNotItsField()
    {
        // The metadata of Doubled.V has a backing field like Plain.V's: only [CompilerGenerated] on an accessor says
        // that it returns the field as it is. A vector loop over Doubled's field would write half of what the method does.
        const string library = """
            namespace Lib;
            public struct Plain : IComponent { public int V { get; set; } }
            public struct Doubled : IComponent { public int V { get => field * 2; set; } }
            """;
        const string built = """
            using Lib;
            public record struct Out(int V) : IComponent;
            [EcsSystem] public ref struct Copy
            {
                [ForEach] static void Field(ref Out o, in Plain p) => o.V = p.V;
                [ForEach] static void Computed(ref Out o, in Doubled d) => o.V = d.V;
            }
            """;
        Driver().RunGeneratorsAndUpdateCompilation(Compile(built).AddReferences(ForeignLibrary(recorded: false, source: library)), out var output, out _);
        var reasons = (await output.WithAnalyzers(EasyEcsAnalyzer.All).GetAllDiagnosticsAsync()).Where(d => d.Id is "EECS055" or "EECS056").Select(d => d.GetMessage()).ToArray();
        Assert.That(reasons, Has.Length.EqualTo(1));
        Assert.That(reasons[0], Does.Contain("'Computed'"));
    }

    // Helpers and constructors of a library its generator records: hidden fields (an instance field of a component, a
    // static readonly field of an internal type), a private helper, an extension, and those it records with a reason.
    private const string ForeignHelpers = """
        namespace Lib;
        public record struct Spot(float X, float Y) : IComponent;
        public struct Heat : IComponent
        {
            private float _degrees;
            public Heat(float degrees) => _degrees = degrees;
            public readonly float Degrees => _degrees;
            public void Warm(float by) => _degrees += by * Tables.Gain;
        }
        public static class Physics
        {
            private static readonly float s_scale = 0.5f;
            public static float Scaled(float v) => Clamp01(v * s_scale);
            private static float Clamp01(float v) => v < 0 ? 0 : v > 1 ? 1 : v;
            public static float Cool(this float v, float by) => v - by * Tables.Gain;
            public static float Steps(float n) { float s = 0; for (int i = 0; i < n; i++) s += i; return s; }
            public static float Noise(float v) { Hidden h = default; return v + h.Bias; }
            public static float Band(float v) => v switch { < -5 => -1, > 5 => 1, _ => v * s_scale };
            public static float Damp(float v, int mode) { switch (mode) { case 0: return v; case 1: return v * s_scale; default: return 0; } }
            public static float Draft(Phase phase) => phase switch { Phase.Cold => 0, Phase.Warm => 0.25f, _ => Tables.Gain };
        }
        public enum Phase { Cold, Warm, Hot }
        public record struct Kiln(Phase Phase, float Heat) : IComponent;
        internal static class Tables { public static readonly float Gain = 2f; }
        internal struct Hidden { public float Bias; }
        public struct Gauge(float level) : IComponent { private float _level = level; public readonly float Level => _level; }
        public struct Warmth : IComponent { public float Value; public Warmth(float value) => Value = value * 2; }
        public record struct Shifted(float X) : IComponent { public float X { get; set; } = X + 1; }
        public record struct Biased(float X) : IComponent { public float Bias = 1; }
        """;

    [TestCase(false)]
    [TestCase(true)]
    public async Task HelpersOfAnotherAssemblyAreInlinedFromWhatItsGeneratorRecorded(bool reference)
    {
        const string built = """
            using Lib;
            [EcsSystem] public ref struct Glow
            {
                [ForEach] static void A(ref Heat h, ref Spot s) { s.X = Physics.Scaled(h.Degrees); h.Warm(0.25f); }
                [ForEach] static void B(ref Spot s) => s.Y = s.Y.Cool(0.5f);
                [ForEach] static void C(ref Spot s) => s = new Spot(s.X + 1, s.Y);
                [ForEach] static void D(ref Spot s) => s.X = Physics.Steps(s.Y);
                [ForEach] static void E(ref Warmth w) => w = new Warmth(w.Value);
                [ForEach] static void F(ref Shifted w) => w = new Shifted(w.X);
                [ForEach] static void G(ref Biased w) => w = new Biased(w.X);
                [ForEach] static void H(ref Gauge g) => g = new Gauge(g.Level * 2);
            }
            """;
        Driver().RunGeneratorsAndUpdateCompilation(Compile(built).AddReferences(ForeignLibrary(reference: reference, source: ForeignHelpers)), out var output, out _);
        string code = output.SyntaxTrees.Single(IsCode).ToString();
        Assert.That(output.GetDiagnostics().Where(d => d.Severity == DiagnosticSeverity.Error), Is.Empty, code);
        // The private field is a lane like any other; the internal type's static readonly field is read once per run.
        Assert.That(code, Does.Contain("UnsafeAccessorKind.StaticField, Name = \"Gain\")").And.Contain("UnsafeAccessorType(\"Lib.Tables, Shared\")")
            .And.Contain("UnsafeAccessorKind.StaticField, Name = \"s_scale\")"), code);
        var reasons = (await output.WithAnalyzers(EasyEcsAnalyzer.All).GetAllDiagnosticsAsync()).Where(d => d.Id == "EECS055").Select(d => d.GetMessage()).ToArray();
        Assert.That(reasons, Is.EquivalentTo(new[]
        {
            "[ForEach] method 'D' runs one row at a time, without a vector loop: it calls Physics.Steps, which has a loop",
            "[ForEach] method 'E' runs one row at a time, without a vector loop: Warmth's constructor does more than set fields from its parameters ('Value = value * 2')",
            "[ForEach] method 'G' runs one row at a time, without a vector loop: Biased's constructor also gives 'Bias' its initial value ('1')",
            "[ForEach] method 'F' runs one row at a time, without a vector loop: the parameter 'X' of Shifted's constructor sets no positional property",
        }), string.Join("\n", reasons));
    }

    [Test]
    public void ARecordNamesOnlyWhatOtherAssembliesReach()
    {
        // What the library's generator writes: positional members, a body with every name qualified and its placeholders,
        // and the reasons of what it does not record (an internal type named by a helper).
        Driver().RunGeneratorsAndUpdateCompilation(Compile(ForeignHelpers), out var output, out _);
        string records = string.Join("\n", output.SyntaxTrees.Where(t => t.FilePath.EndsWith(".Recorded.g.cs")).Select(t => t.ToString()));
        Assert.That(output.GetDiagnostics().Where(d => d.Severity == DiagnosticSeverity.Error), Is.Empty, records);
        Assert.That(records, Does.Contain("[assembly: global::EasyEcs.ConstructorFields(\"M:Lib.Spot.#ctor(System.Single,System.Single)\", \"X\", \"Y\")]"), records);
        Assert.That(records, Does.Contain("[assembly: global::EasyEcs.ConstructorFields(\"M:Lib.Heat.#ctor(System.Single)\", \"_degrees\")]"), records);
        Assert.That(records, Does.Contain("[assembly: global::EasyEcs.ConstructorFields(\"M:Lib.Gauge.#ctor(System.Single)\", \"_level\")]"), records);
        Assert.That(records, Does.Contain("\"M:Lib.Shifted.#ctor(System.Single)\", Reason = \"the parameter 'X' of Shifted's constructor sets no positional property\""), records);
        Assert.That(records, Does.Contain("\"M:Lib.Physics.Scaled(System.Single)\"").And.Contain("__EasyEcsHelper0").And.Contain("static readonly field|Lib.Physics|s_scale"), records);
        Assert.That(records, Does.Contain("\"M:Lib.Heat.Warm(System.Single)\"").And.Contain("ref global::Lib.Heat @this").And.Contain("field|Lib.Heat|_degrees"), records);
        Assert.That(records, Does.Contain("\"M:Lib.Physics.Noise(System.Single)\", \"\", Reason = \"it names Hidden, which other assemblies cannot name\""), records);
        Assert.That(records, Does.Not.Contain("Lib.Tables.Gain"), records); // internal: a placeholder, never its name
        // Switches: an expression of relational patterns, a statement whose sections return, an enum's members by value.
        foreach (var id in new[] { "M:Lib.Physics.Band(System.Single)", "M:Lib.Physics.Damp(System.Single,System.Int32)", "M:Lib.Physics.Draft(Lib.Phase)" })
            Assert.That(records, Does.Contain($"\"{id}\"").And.Not.Contain($"\"{id}\", \"\", Reason"), records);
    }

    [TestCase(false)]
    [TestCase(true)]
    public async Task HelpersOfAnotherAssemblyWithSwitchesAreInlinedIntoVectorLoops(bool reference)
    {
        // The recorded bodies hold a switch expression (relational patterns; an enum's members) and a switch statement
        // whose sections return: the inliner lowers them as it lowers its own helpers', and every method gets its loop.
        const string built = """
            using Lib;
            [EcsSystem] public ref struct Bands
            {
                [ForEach] static void A(ref Spot s) => s.X = Physics.Band(s.X);
                [ForEach] static void B(ref Spot s) => s.Y = Physics.Damp(s.Y, s.X > 0 ? 1 : 0);
                [ForEach] static void C(ref Kiln k) => k.Heat += Physics.Draft(k.Phase);
            }
            """;
        Driver().RunGeneratorsAndUpdateCompilation(Compile(built).AddReferences(ForeignLibrary(reference: reference, source: ForeignHelpers)), out var output, out _);
        string code = output.SyntaxTrees.Single(IsCode).ToString();
        Assert.That(output.GetDiagnostics().Where(d => d.Severity == DiagnosticSeverity.Error), Is.Empty, code);
        var reasons = (await output.WithAnalyzers(EasyEcsAnalyzer.All).GetAllDiagnosticsAsync()).Where(d => d.Id is "EECS055" or "EECS056").Select(d => d.GetMessage());
        Assert.That(reasons, Is.Empty, code);
        const string loop = "for (nint last = rows - __Vec_";
        Assert.That((code.Length - code.Replace(loop, "").Length) / loop.Length, Is.GreaterThanOrEqualTo(3), code); // a loop per method
    }

    [Test]
    public void AMethodWhoseTranslationThrowsKeepsItsRowsAndItsReason()
    {
        // A generator bug in one method's vector loop must not drop the other methods' files: Kernel.Vectorize turns the
        // exception into the method's reason (reported by the analyzer through the same call) and the method runs per row.
        var compilation = Compile(Components, "[EcsSystem] public ref struct S { [ForEach] static void A(ref P p, in Clock c) => p.V += c.Ticks; }");
        var tree = compilation.SyntaxTrees.Last();
        var syntax = tree.GetRoot().DescendantNodes().OfType<Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax>().Single();
        var model = compilation.GetSemanticModel(tree);
        var method = model.GetDeclaredSymbol(syntax)!;
        var vectorize = typeof(SystemGenerator).Assembly.GetType("EasyEcs.Generator.Kernel")!.GetMethods(System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static)
            .Single(m => m.Name == "Vectorize" && m.GetParameters() is [{ ParameterType.Name: "IMethodSymbol" }, _, _, _, _, { ParameterType.Name: "String&" }]);
        // The job field of the singleton throws: (_, _) => throw new InvalidOperationException("broken"), over the internal ParamKind.
        var fieldOf = vectorize.GetParameters()[3].ParameterType;
        var broken = System.Linq.Expressions.Expression.Lambda(fieldOf,
            System.Linq.Expressions.Expression.Throw(System.Linq.Expressions.Expression.New(
                typeof(System.InvalidOperationException).GetConstructor([typeof(string)])!, System.Linq.Expressions.Expression.Constant("broken")), typeof(string)),
            System.Linq.Expressions.Expression.Parameter(typeof(int)), System.Linq.Expressions.Expression.Parameter(fieldOf.GetGenericArguments()[1])).Compile();
        object[] arguments = [method, syntax, model, broken, System.Threading.CancellationToken.None, null];
        Assert.That(vectorize.Invoke(null, arguments), Is.Null);
        Assert.That(arguments[5], Is.EqualTo("the generator failed to translate it (InvalidOperationException: broken Please report this as an EasyEcs bug)"));
    }

    // Methods the body stages threw on (backlog 8f): reads through Lookups of a local function's (and a lambda's local
    // function's) own parameters, whose ordinals the chases took for the method's (an IndexOutOfRangeException in the
    // model, and in EmitChases); a partial pair method whose cutoff names the implementing part's parameters (a
    // KeyNotFoundException in PairModel.Create). Each dropped every generated file of the project (CS8785).
    private const string ThrewOnce = """
        [EcsSystem] public ref struct LocalChase
        {
            [ForEach] static void A(ref P p, Lookup<Owned> owners, in Link link)
            {
                p.V = Count(0, 0, 0, 0, owners, link);
                static int Count(int a, int b, int c, int d, Lookup<Owned> at, in Link by) => at.Count(by.Target);
            }
            [ForEach] static void B(ref Q q, Lookup<P> ps, in Link link)
            {
                q.V = Read(0, 0, 0, 0, ps, link);
                static int Read(int a, int b, int c, int d, Lookup<P> at, in Link by) => at[by.Target].HasValue ? 1 : 0;
            }
        }
        public static class LocalLambda
        {
            public static void Run(World w) => w.ForEach(static (ref Q q, in Link link, Lookup<P> ps) =>
            {
                q.V = Read(0, 0, 0, 0, ps, link);
                static int Read(int a, int b, int c, int d, Lookup<P> at, in Link by) => at[by.Target].HasValue ? 1 : 0;
            });
        }
        public struct Spot : IComponent { public float X, Y; }
        public struct Reach : ISingletonComponent { public float R; }
        [EcsSystem] public ref partial struct PartialPairs
        {
            [ForEach] static partial void Near(in Spot p, ref P n, [Neighbor] in Spot q, in Reach reach);
            static partial void Near(in Spot p, ref P n, in Spot q, in Reach reach)
            {
                float dx = q.X - p.X;
                if (dx * dx < reach.R * reach.R) n.V++;
            }
        }
        """;

    [Test]
    public async Task MethodsTheBodyStagesThrewOnGetTheirJobs()
    {
        // No exception, code that compiles, the plain row jobs (no prefetching twin: the local functions' reads are no
        // chase of the method) and the partial method's cutoff read once per pass; no failure for the analyzer to report
        // (the scalar methods' reasons are their lookups').
        var run = Driver().RunGeneratorsAndUpdateCompilation(Compile(Components, ThrewOnce), out var output, out _).GetRunResult();
        Assert.That(run.Results.Select(r => r.Exception), Has.All.Null);
        string code = string.Join("\n", output.SyntaxTrees.Where(t => t.FilePath.EndsWith(".g.cs")).Select(t => t.ToString()));
        Assert.That(output.GetDiagnostics().Where(d => d.Severity == DiagnosticSeverity.Error), Is.Empty, code);
        Assert.That(code, Does.Not.Contain("Chases"));
        Assert.That(code, Does.Contain("public double CutoffSquared => (double)(s3.R * s3.R);"));
        var diagnostics = (await output.WithAnalyzers(EasyEcsAnalyzer.All).GetAllDiagnosticsAsync()).Where(d => d.Id.StartsWith("EECS")).ToArray();
        Assert.That(diagnostics.Select(d => d.Id), Has.None.EqualTo("EECS106"));
        Assert.That(diagnostics.Select(d => d.GetMessage()), Has.None.Contains("the generator failed"));
    }

    /// <summary>The declaration of a method of <paramref name="source"/>, its symbol, and the same declaration parsed into
    /// a tree of no compilation, which binding refuses (ArgumentException): a stage handed it throws.</summary>
    private static (IMethodSymbol Method, Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax Elsewhere, SemanticModel Model) Unbindable(string source, string name)
    {
        var compilation = Compile(Components, source);
        var tree = compilation.SyntaxTrees.Last();
        var model = compilation.GetSemanticModel(tree);
        static Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax Find(SyntaxTree t, string name) =>
            t.GetRoot().DescendantNodes().OfType<Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax>().First(m => m.Identifier.Text == name);
        return (model.GetDeclaredSymbol(Find(tree, name))!, Find(CSharpSyntaxTree.ParseText(tree.ToString(), Parse), name), model);
    }

    private static System.Type GeneratorType(string name) => typeof(SystemGenerator).Assembly.GetType("EasyEcs.Generator." + name)!;

    [Test]
    public void ChasesThatThrowLeaveThePlainJobAndTheirReason()
    {
        // A failure reading the chases leaves the row job without its prefetching twin, with the reason EECS055 (EECS097
        // for a lambda) reports through the same call.
        var (method, elsewhere, model) = Unbindable("[EcsSystem] public ref struct S { [ForEach] static void A(ref P p, in Link l, Lookup<Q> q) => p.V = q[l.Target].HasValue ? 1 : 0; }", "A");
        var of = GeneratorType("Chases").GetMethods().Single(m => m.Name == "Of" && m.GetParameters().Length == 5);
        object[] arguments = [method, elsewhere, model, System.Threading.CancellationToken.None, null];
        Assert.That((System.Collections.IEnumerable)of.Invoke(null, arguments)!, Is.Empty);
        Assert.That(arguments[4], Does.StartWith("the generator failed to read its reads of other entities (ArgumentException: ").And.EndWith(" Please report this as an EasyEcs bug)"));
    }

    [Test]
    public void ACutoffThatThrowsRunsEveryPairWithItsReason()
    {
        // A failure reading the cutoff test: the pass runs every pair (the body's own test keeps the results), and
        // EECS106 reports the reason through the same call.
        var (method, elsewhere, model) = Unbindable("""
            public struct Spot : IComponent { public float X; }
            public static class S { [ForEach] public static void A(in Spot p, ref P n, [Neighbor] in Spot q) { float dx = q.X - p.X; if (dx * dx < 4) n.V++; } }
            """, "A");
        var read = GeneratorType("PairForm").GetMethod("ReadCutoff")!;
        object[] arguments = [method, elsewhere, model, null, System.Threading.CancellationToken.None, null];
        Assert.That(read.Invoke(null, arguments), Is.Null);
        Assert.That(arguments[5], Does.StartWith("the generator failed to read its cutoff test (ArgumentException: ").And.EndWith(" Please report this as an EasyEcs bug)"));
    }

    /// <summary>A method symbol whose parameters throw: the declaration a stage reads is broken.</summary>
    public class BrokenParameters : System.Reflection.DispatchProxy
    {
        public IMethodSymbol Real = null!;

        protected override object Invoke(System.Reflection.MethodInfo method, object[] args) =>
            method.Name == "get_Parameters" ? throw new System.InvalidOperationException("broken") : method.Invoke(Real, args);
    }

    [Test]
    public void AFusionSideThatThrowsKeepsItsOwnWalkWithItsReason()
    {
        // A failure reading a method for pass fusion: a side that fuses with nothing, whose reason (its Blocker)
        // EECS093 reports through the same call.
        var compilation = Compile(Components, "[EcsSystem] public ref struct S { [ForEach] static void A(ref P p) => p.V++; [ForEach] static void B(ref P p) => p.V--; }");
        var type = compilation.GetTypeByMetadataName("S")!;
        var a = (IMethodSymbol)type.GetMembers("A").Single();
        var b = (IMethodSymbol)type.GetMembers("B").Single();
        var broken = System.Reflection.DispatchProxy.Create<IMethodSymbol, BrokenParameters>();
        ((BrokenParameters)(object)broken).Real = b;

        var side = GeneratorType("FusionSide");
        var of = side.GetMethod("Of")!;
        object first = of.Invoke(null, [a, true, true, false])!, second = of.Invoke(null, [broken, true, true, false])!;
        const string reason = "the generator failed to read what B reads, writes and filters (InvalidOperationException: broken Please report this as an EasyEcs bug)";
        Assert.That(side.GetProperty("Failed")!.GetValue(second), Is.True);
        Assert.That(side.GetProperty("Blocker")!.GetValue(second), Is.EqualTo(reason));
        var problem = GeneratorType("Fusion").GetMethod("Problem", [side, side])!;
        Assert.That(problem.Invoke(null, [first, second]), Is.EqualTo(reason));
        Assert.That(problem.Invoke(null, [first, of.Invoke(null, [b, true, true, false])]), Is.Null); // read: one walk
    }

    [Test]
    public void AFriendAssemblyUsesTheMembersOfItsLibrary()
    {
        // A library and a friend (InternalsVisibleTo) both iterating Read<P>: one class for the shape, the library's.
        // The friend reads an internal component through its generated properties too (CS0570 on internal ones).
        var library = Compile("""
            [assembly: System.Runtime.CompilerServices.InternalsVisibleTo("Test")]
            namespace L;
            public struct P : IComponent { public int V; }
            internal struct Q : IComponent { public int V; }
            internal struct Clock : ISingletonComponent { public int Ticks; }
            internal struct Zone : IComponent, IIndexed<int> { public int V; public int Key => V; }
            internal struct Dead : IComponent;
            public static class LU { public static int F(World w) { int s = 0; foreach (var i in w.Read<P>()) s += i.P.V; foreach (var i in w.Query<Q>()) i.Q.V++; return s; } }
            """).WithAssemblyName("Lib");
        Driver().RunGeneratorsAndUpdateCompilation(library, out var built, out _);
        using var image = new System.IO.MemoryStream();
        var emitted = built.Emit(image);
        Assert.That(emitted.Diagnostics.Where(d => d.Severity == DiagnosticSeverity.Error).Select(d => d.ToString()), Is.Empty);

        var friend = Compile("""
            using L;
            public static class TU
            {
                public static int F(World w, Entity e)
                {
                    int s = 0;
                    foreach (var i in w.Read<P>()) s += i.P.V;
                    foreach (var i in w.Query<Q>()) i.Q.V++;
                    e.SetQ(1).SetZone(2).SetDead();
                    w.SetClock(3);
                    return e.HasQ && e.IsDead && e.Q.V + e.Zone.V + w.Clock.Ticks + w.ZoneIndex.Count(2) > s ? 1 : 0;
                }
            }
            """).AddReferences(MetadataReference.CreateFromImage(image.ToArray()));
        Driver().RunGeneratorsAndUpdateCompilation(friend, out var output, out var problems);
        Assert.That(problems, Is.Empty);
        Assert.That(output.GetDiagnostics().Where(d => d.Severity == DiagnosticSeverity.Error).Select(d => d.ToString()), Is.Empty);
        Assert.That(output.SyntaxTrees.Where(t => t.FilePath.Contains("EasyEcs.QueryItem.")), Is.Empty);   // both shapes are the library's
    }

    [Test]
    public void ATupleWriteThroughAMaybeIsAWrite()
    {
        Driver().RunGeneratorsAndUpdateCompilation(Compile(Components,
            "[EcsSystem] public ref struct S { [ForEach] static void A(ref P p, Maybe<Q> q) { if (q.HasValue) (q.Value.V, p.V) = (1, 2); } }"),
            out var output, out _);
        string generated = string.Join("\n", output.SyntaxTrees.Where(t => IsCode(t)).Select(t => t.ToString()));
        Assert.That(generated, Does.Contain("access.Write<__Q>();"));
    }

    [Test]
    public void ARefReturningMethodRuns()
    {
        using var world = new World();
        var e = world.CreateEntity(new Counted { V = 1 });
        world.AddSystem<RefReturning>();
        world.Update();
        Assert.That(e.Get<Counted>().V, Is.EqualTo(2));
    }

    public struct Counted : IComponent { public int V; }

    [EcsSystem] public ref struct RefReturning
    {
        [ForEach] private static ref int Bump(ref Counted c)
        {
            c.V++;
            return ref c.V;
        }
    }

    [Test]
    public void AnotherSliceCountReemitsOnlyItsSystem()
    {
        var sliced = CSharpSyntaxTree.ParseText("using EasyEcs;\n" + Components + "[EcsSystem] public ref struct S { [ForEach(Slices = 2)] static void A(ref P p) { } }", Parse);
        var other = CSharpSyntaxTree.ParseText("using EasyEcs;\n[EcsSystem] public ref struct O { [ForEach(Slices = 2)] static void B(ref Q q) { } }", Parse);
        var compilation = Compile().AddSyntaxTrees(sliced, other);
        var driver = Driver().RunGenerators(compilation);
        driver = driver.RunGenerators(compilation.ReplaceSyntaxTree(sliced, CSharpSyntaxTree.ParseText(
            "using EasyEcs;\n" + Components + "[EcsSystem] public ref struct S { [ForEach(Slices = 3)] static void A(ref P p) { } }", Parse)));

        var reasons = Steps(driver)["SystemCode"].SelectMany(s => s.Outputs).Select(o => o.Reason).ToArray();
        Assert.That(reasons.Count(r => r is IncrementalStepRunReason.Cached or IncrementalStepRunReason.Unchanged), Is.EqualTo(1)); // O
        Assert.That(reasons.Count(r => r == IncrementalStepRunReason.Modified), Is.EqualTo(1));                                      // S
        string generated = driver.GetRunResult().GeneratedTrees.Select(t => t.ToString()).Single(t => t.Contains("Name = \"A\""));
        Assert.That(generated, Does.Contain("Slice((int)(system.RunCount % 3), 3)"));
    }

    [Test]
    public void AScratchMethodThatLoopsOrCallsRunsOutOfLine()
    {
        Driver().RunGeneratorsAndUpdateCompilation(Compile(Components,
            "[EcsSystem] public ref struct S { " +
            "[ForEach(Parallel = true)] static void Loops(ref P p, Scratch<int[]> s) { s.Value ??= new int[4]; for (int i = 0; i < 4; i++) p.V += s.Value[i]; } " +
            "[ForEach] static void Calls(ref Q q, ReadOnlyMaybe<T> t, Scratch<System.Collections.Generic.List<int>> s) { (s.Value ??= new()).Clear(); q.V = s.Value.Count; } " +
            "[ForEach] static void Counts(ref P p, Scratch<int> s) => p.V = ++s.Value; " +                    // small: inlined
            "[ForEach] static void Plain(ref Q q) { for (int i = 0; i < 4; i++) q.V++; } }"),                // no Scratch: inlined
            out var output, out _);
        string generated = output.SyntaxTrees.Single(t => IsCode(t)).ToString();
        Assert.That(output.GetDiagnostics().Where(d => d.Severity == DiagnosticSeverity.Error), Is.Empty, generated);
        const string noInlining = "__MethodImpl(__MethodImplOptions.NoInlining)]";
        Assert.That(generated, Does.Contain($"Name = \"Loops\"), {noInlining}"), generated);
        Assert.That(generated, Does.Contain($"Name = \"Calls\"), {noInlining}"), generated);   // a run of rows calls it too
        Assert.That(generated, Does.Contain("internal ref struct CallsJob1 : __IForEachBatch_"), generated);
        Assert.That(generated, Does.Contain("Name = \"Counts\")]"), generated);
        Assert.That(generated, Does.Contain("Name = \"Plain\")]"), generated);
    }

    [Test]
    public void ALoopAddedToAScratchMethodReemitsOnlyItsSystem()
    {
        var tree = CSharpSyntaxTree.ParseText("using EasyEcs;\n" + Components + "[EcsSystem] public ref struct S { [ForEach] static void A(ref P p, Scratch<int> s) => p.V = ++s.Value; }", Parse);
        var other = CSharpSyntaxTree.ParseText("using EasyEcs;\n[EcsSystem] public ref struct O { [ForEach] static void B(ref Q q, Scratch<int> s) { for (int i = 0; i < 2; i++) q.V += ++s.Value; } }", Parse);
        var compilation = Compile().AddSyntaxTrees(tree, other);
        var driver = Driver().RunGenerators(compilation);
        driver = driver.RunGenerators(compilation.ReplaceSyntaxTree(tree, CSharpSyntaxTree.ParseText(
            tree.ToString().Replace("=> p.V = ++s.Value;", "{ for (int i = 0; i < 2; i++) p.V += ++s.Value; }"), Parse)));

        var reasons = Steps(driver)["SystemCode"].SelectMany(s => s.Outputs).Select(o => o.Reason).ToArray();
        Assert.That(reasons.Count(r => r is IncrementalStepRunReason.Cached or IncrementalStepRunReason.Unchanged), Is.EqualTo(1)); // O
        Assert.That(reasons.Count(r => r == IncrementalStepRunReason.Modified), Is.EqualTo(1));                                      // S
        string generated = driver.GetRunResult().GeneratedTrees.Select(t => t.ToString()).Single(t => t.Contains("Name = \"A\""));
        Assert.That(generated, Does.Contain("MethodImplOptions.NoInlining"), generated);
    }

    [Test]
    public void AnEditAboveAMethodKeepsItsCode()
    {
        const string system = "[EcsSystem] public ref struct S { [ForEach] static void A(ref P p) { } [ForEach] static void B(in P p) { } }";
        var tree = CSharpSyntaxTree.ParseText("using EasyEcs;\n" + Components + system, Parse);
        var compilation = Compile().AddSyntaxTrees(tree);
        var driver = Driver().RunGenerators(compilation);
        driver = driver.RunGenerators(compilation.ReplaceSyntaxTree(tree,
            CSharpSyntaxTree.ParseText("using EasyEcs;\n// a comment moves every method\n" + Components + system, Parse)));

        var steps = Steps(driver);
        foreach (var name in new[] { "Systems", "SystemUpdates", "SystemSet" })
            Assert.That(steps[name].SelectMany(s => s.Outputs).Select(o => o.Reason),
                Is.All.AnyOf(IncrementalStepRunReason.Cached, IncrementalStepRunReason.Unchanged), name);
    }

    // An edit in a file of lambda passes changes its checksum, so its interceptors are written again; another file's stay.
    [Test]
    public void AnEditInALambdasFileLeavesTheOtherFilesCached()
    {
        var first = CSharpSyntaxTree.ParseText("using EasyEcs;\npublic static class A { static void F(World w) => w.ForEach(static (ref P p) => p.V++); }", Parse, path: "A.cs");
        var second = CSharpSyntaxTree.ParseText("using EasyEcs;\npublic static class B { static void F(World w, EntityList l) { w.ForEach(static (ref Q q) => q.V++); l.ForEach(static (ref Q q) => q.V++); } }", Parse, path: "B.cs");
        var compilation = Compile(Components).AddSyntaxTrees(first, second);
        var driver = Driver().RunGenerators(compilation);
        driver = driver.RunGenerators(compilation.ReplaceSyntaxTree(first,
            CSharpSyntaxTree.ParseText(first.ToString().Replace("p.V++", "p.V += 2"), Parse, path: "A.cs")));

        var reasons = Steps(driver)["LambdaFiles"].SelectMany(s => s.Outputs).Select(o => o.Reason).ToArray();
        Assert.That(reasons.Count(r => r is IncrementalStepRunReason.Cached or IncrementalStepRunReason.Unchanged), Is.EqualTo(1));
        Assert.That(reasons.Count(r => r is IncrementalStepRunReason.Modified or IncrementalStepRunReason.New), Is.EqualTo(1));
    }

    // A file per source file is named after it, and a hint name takes fewer characters than a file name.
    [TestCase("C#Helpers.cs")]
    [TestCase("page.mdx#12.cs")]
    [TestCase("a b (2) [x]+{y},é~!@$%^&=;'.cs")]
    public void ASourceFileOfAnyNameGetsItsCode(string path)
    {
        var tree = CSharpSyntaxTree.ParseText("using EasyEcs;\n" + TileShape + """
            public static class A
            {
                static void F(World w) => w.ForEach(static (ref P p) => p.V++);
                static float G(TileCursor<float, Sh> c) { float s = 0; for (int x = 0; x < 16; x += 4) s += System.Runtime.Intrinsics.Vector128.GetElement(c.Load128<float>(x), 0); return s; }
            }
            """, Parse, path: path);
        Driver().RunGeneratorsAndUpdateCompilation(Compile(Components).AddSyntaxTrees(tree), out var output, out var failures);
        Assert.That(failures, Is.Empty);
        Assert.That(output.SyntaxTrees.Count(t => t.FilePath.EndsWith(".Lambdas.g.cs") || t.FilePath.EndsWith(".TileLoads.g.cs")), Is.EqualTo(2));
        Assert.That(output.GetDiagnostics().Where(d => d.Severity == DiagnosticSeverity.Error), Is.Empty);
    }

    // Tile loads checked once per loop (SystemGenerator.TileLoads.cs): a load at the loop's variable plus a constant is
    // intercepted when the loop is proven (declares an int from a constant, a bound of a constant or the cursor's shape,
    // a positive step, nothing else writes the variable, the call in its body); every other load keeps the cursor's check.
    private const string TileShape = "public struct Sh : ITileShape { public static int Width => 16; public static int Depth => 16; }\n";

    private static (string Text, int Intercepted) TileLoads(string body)
    {
        Driver().RunGeneratorsAndUpdateCompilation(Compile("using System.Runtime.Intrinsics;\n" + TileShape + "public static class U { " + body + " }"), out var output, out _);
        Assert.That(output.GetDiagnostics().Where(d => d.Severity == DiagnosticSeverity.Error), Is.Empty, body);
        string text = string.Join("\n", output.SyntaxTrees.Where(t => t.FilePath.EndsWith(".TileLoads.g.cs")).Select(t => t.ToString()));
        return (text, System.Text.RegularExpressions.Regex.Matches(text, @"InterceptsLocation\(").Count);
    }

    [TestCase("static float F(TileCursor<float, Sh> c) { float s = 0; for (int x = 0; x < 16; x += 4) s += c.Load128<float>(x - 1).GetElement(0) + c.Load128<float>(x + 1, 0, 1).GetElement(0); return s; }", 2,
        "Fits<TCell, TTile>(-1, 11, 16)")]
    [TestCase("static float F<T>(TileCursor<float, T> c) where T : struct, ITileShape { float s = 0; for (int x = 0; x < T.Width; x++) { s += c.Load256<float>(1 + x).GetElement(0); } return s; }", 1,
        "Covers<TCell, TTile>(0, TTile.Width, 1, 1, 32)")]
    [TestCase("static float F(TileCursor<float, Sh> c) { float s = 0; for (int x = 0; x < 16; x += 16) s += c.Load512<float>(x).GetElement(0); return s; }", 1,
        "Fits<TCell, TTile>(0, 0, 64)")]
    [TestCase("static int F(TileCursor<int, Sh> c) { int s = 0; for (int x = -1; x <= 12; x = x + 4) s += c.LoadVector<int>(x)[0]; return s; }", 1,
        "Fits<TCell, TTile>(-1, 11, global::System.Numerics.Vector<byte>.Count)")]
    [TestCase("static int F(TileCursor<int, Sh> c, int dy) { int s = 0; for (int x = 0; x < 16; ++x) s += c.Load128<int>(x, dy, 0).GetElement(0); return s; }", 1,
        "c.Load128<TLane>(dx, dy, dz)")]
    public void TileLoadsInAProvenLoopAreIntercepted(string body, int calls, string expected)
    {
        var (text, intercepted) = TileLoads(body);
        Assert.That(intercepted, Is.EqualTo(calls), text);
        Assert.That(text, Does.Contain(expected).And.Contain("this in global::EasyEcs.TileCursor<TCell, TTile> c").And.Contain("AggressiveInlining"));
    }

    // A loop from 0 or later takes its column back out of dx and loads at it zero-extended plus the constant (Column: one
    // index per column, the constant in each load's displacement); a loop from a negative column keeps dx + r zero-extended (At).
    [TestCase("for (int x = 0; x < 16; x += 4) s += c.Load128<float>(x - 2).GetElement(0) + c.Load128<float>(x + 1, 0, 1).GetElement(0);",
        "int x = dx + 2;", "ref Column(in c, x, -2, dy, dz)", "int x = dx - 1;", "ref Column(in c, x, 1, dy, dz)")]
    [TestCase("for (int x = 0; x < 16; x += 4) s += c.Load128<float>(x, 0, 1).GetElement(0);", null, "ref Column(in c, dx, 0, dy, dz)", null, null)]
    [TestCase("for (int x = -1; x < 12; x += 4) s += c.Load128<float>(x + 1).GetElement(0);", null, "ref At(in c, dx, dy, dz)", null, null)]
    [TestCase("for (int x = 0; x < 0; x += 4) s += c.Load128<float>(x + 100).GetElement(0);", "return true", "ref Column(in c, x, 100, dy, dz)", null, null)]
    public void ALoopFromZeroLoadsAtItsColumnPlusAConstant(string loop, string firstColumn, string first, string secondColumn, string second)
    {
        var (text, intercepted) = TileLoads($"static float F(TileCursor<float, Sh> c) {{ float s = 0; {loop} return s; }}");
        Assert.That(intercepted, Is.EqualTo(second == null ? 1 : 2), text);
        Assert.That(text, Does.Contain(first), text);
        if (second != null) Assert.That(text, Does.Contain(firstColumn).And.Contain(secondColumn).And.Contain(second), text);
        else if (firstColumn != null) Assert.That(text, Does.Contain(firstColumn), text); // a loop that never runs: no check
        else Assert.That(text, Does.Not.Contain("int x = "), text);
    }

    [TestCase("static int F(TileCursor<int, Sh> c) { int s = 0; for (int x = 0; x < 16; x += 4) { s += c.Load128<int>(x).GetElement(0); x--; } return s; }")]          // written in the body
    [TestCase("static int F(TileCursor<int, Sh> c) { int s = 0; for (int x = 0; x < 16; x += 4) s += c.Load128<int>(x).GetElement(0) + G(ref x); return s; } static int G(ref int x) => 0;")] // by ref
    [TestCase("static int F(TileCursor<int, Sh> c) { int s = 0; int x = 0; while (x < 16) { s += c.Load128<int>(x).GetElement(0); x += 4; } return s; }")]                // no for
    [TestCase("static int F(TileCursor<int, Sh> c, int n) { int s = 0; for (int x = 0; x < n; x += 4) s += c.Load128<int>(x).GetElement(0); return s; }")]                // a bound it cannot read
    [TestCase("static int F(TileCursor<int, Sh> c, int a) { int s = 0; for (int x = a; x < 16; x += 4) s += c.Load128<int>(x).GetElement(0); return s; }")]               // a first it cannot read
    [TestCase("static int F(TileCursor<int, Sh> c) { int s = 0; for (int x = 16; x > 0; x -= 4) s += c.Load128<int>(x).GetElement(0); return s; }")]                     // downwards
    [TestCase("static int F(TileCursor<int, Sh> c) { int s = 0; for (int x = 0; x < 16; x += 4) s += c.Load128<int>(2 * x).GetElement(0); return s; }")]                  // not x + k
    [TestCase("static int F(TileCursor<int, Sh> c) { int s = 0; for (int x = 0, y = 0; x < 16; x += 4) s += c.Load128<int>(x).GetElement(0); return s; }")]              // two variables
    [TestCase("static System.Func<int> F(TileCursor<int, Sh> c) { System.Func<int> f = null; for (int x = 0; x < 16; x += 4) { int v = c.Load128<int>(x).GetElement(0); f = () => v; } return f; }", 1)] // a lambda beside it: still proven
    [TestCase("static int F(TileCursor<int, Sh> c) { int s = 0; for (int x = 0; x < 16; x += 4) s += c.Load128<int>(0).GetElement(0); return s; }")]                      // a constant column: folded already
    public void TileLoadsTheGeneratorCannotProveKeepTheirCheck(string body, int calls = 0)
    {
        var (text, intercepted) = TileLoads(body);
        Assert.That(intercepted, Is.EqualTo(calls), text);
    }

    [Test]
    public void TileLoadsInALocalFunctionOrLambdaInsideTheLoopKeepTheirCheck()
    {
        // The function could run after the loop, with x past its bound: the load inside it is not the loop's.
        var (text, intercepted) = TileLoads("delegate int D(TileCursor<int, Sh> c); static int F(TileCursor<int, Sh> c) { int s = 0; for (int x = 0; x < 16; x += 4) { D d = k => k.Load128<int>(x).GetElement(0); s += d(c); int L(TileCursor<int, Sh> k) => k.Load128<int>(x + 1).GetElement(0); s += L(c); } return s; }");
        Assert.That(intercepted, Is.Zero, text);
    }

    // An edit in a file of tile loads changes its checksum, so its interceptors are written again; another file's stay.
    [Test]
    public void AnEditInATileLoadsFileLeavesTheOtherFilesCached()
    {
        string Loop(string name) => $"using EasyEcs;\npublic static class {name} {{ static int F(TileCursor<int, Sh> c) {{ int s = 0; for (int x = 0; x < 16; x += 4) s += c.Load128<int>(x).GetElement(0); return s; }} }}";
        var first = CSharpSyntaxTree.ParseText(Loop("A"), Parse, path: "A.cs");
        var second = CSharpSyntaxTree.ParseText(Loop("B"), Parse, path: "B.cs");
        var compilation = Compile(TileShape).AddSyntaxTrees(first, second);
        var driver = Driver().RunGenerators(compilation);
        driver = driver.RunGenerators(compilation.ReplaceSyntaxTree(first,
            CSharpSyntaxTree.ParseText(first.ToString().Replace("int s = 0;", "int s = 1;"), Parse, path: "A.cs")));

        var reasons = Steps(driver)["TileLoadFiles"].SelectMany(s => s.Outputs).Select(o => o.Reason).ToArray();
        Assert.That(reasons.Count(r => r is IncrementalStepRunReason.Cached or IncrementalStepRunReason.Unchanged), Is.EqualTo(1));
        Assert.That(reasons.Count(r => r is IncrementalStepRunReason.Modified or IncrementalStepRunReason.New), Is.EqualTo(1));
    }

    [Test]
    public void ANewBufferElementLeavesTheOthersCached()
    {
        var first = CSharpSyntaxTree.ParseText("using EasyEcs;\npublic struct L1; public struct L2; public static class U { static DynamicBuffer<L1> a; static DynamicBuffer<L2> b; }", Parse);
        var compilation = Compile().AddSyntaxTrees(first);
        var driver = Driver().RunGenerators(compilation);
        driver = driver.RunGenerators(compilation.AddSyntaxTrees(
            CSharpSyntaxTree.ParseText("using EasyEcs;\npublic struct L3; public static class V { static DynamicBuffer<L3> c; }", Parse)));

        var reasons = Steps(driver)["BufferElements"].SelectMany(s => s.Outputs).Select(o => o.Reason).ToArray();
        Assert.That(reasons.Count(r => r is IncrementalStepRunReason.Cached or IncrementalStepRunReason.Unchanged), Is.EqualTo(2));
        Assert.That(reasons.Count(r => r == IncrementalStepRunReason.New), Is.EqualTo(1));
    }

    [Test]
    public void TheArityGeneratorIsCachedBetweenEdits()
    {
        var other = CSharpSyntaxTree.ParseText("public class Unrelated { }", Parse);
        var compilation = CSharpCompilation.Create("EasyEcs.Core", [other], GeneratorHost.Framework, new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
        GeneratorDriver driver = CSharpGeneratorDriver.Create([new ArityGenerator().AsSourceGenerator()], parseOptions: Parse,
            driverOptions: new GeneratorDriverOptions(IncrementalGeneratorOutputKind.None, trackIncrementalGeneratorSteps: true));
        driver = driver.RunGenerators(compilation);
        driver = driver.RunGenerators(compilation.ReplaceSyntaxTree(other, CSharpSyntaxTree.ParseText("public class Unrelated { int x; }", Parse)));

        Assert.That(Steps(driver)["IsEasyEcsCore"].SelectMany(s => s.Outputs).Select(o => o.Reason),
            Is.All.AnyOf(IncrementalStepRunReason.Cached, IncrementalStepRunReason.Unchanged));
    }

    internal static System.Collections.Generic.Dictionary<string, System.Collections.Generic.IEnumerable<IncrementalGeneratorRunStep>> Steps(GeneratorDriver driver) =>
        driver.GetRunResult().Results.SelectMany(r => r.TrackedSteps).GroupBy(p => p.Key).ToDictionary(g => g.Key, g => g.SelectMany(p => p.Value));

    [Test]
    public void AMaybeOfAStructuralMethodIsLookedUpPerEntity()
    {
        Driver().RunGeneratorsAndUpdateCompilation(Compile(Components,
            "[EcsSystem] public ref struct S { [ForEach] static void A(Entity e, ref P p, ReadOnlyMaybe<Q> q) { if (q.HasValue) e.Destroy(); } }"),
            out var output, out _);
        string generated = string.Join("\n", output.SyntaxTrees.Where(t => IsCode(t)).Select(t => t.ToString()));
        Assert.That(generated, Does.Contain("IForEachEntity<global::P>").And.Contain("global::EasyEcs.Maybe<__Q>.ForRead(entity)"));
    }

    [Test]
    public void ARunnerKeepsTheCallersRefValuesInLocalsPerRun()
    {
        Driver().RunGeneratorsAndUpdateCompilation(Compile(Components, """
            public static class R
            {
                [ForEach] static void Sum(in P p, ref int total, ref int last) => last = total += p.V;
                [ForEach] static void Kill(Entity e, in P p, ref int killed) { killed++; e.Destroy(); }
            }
            """), out var output, out _);
        string generated = string.Join("\n", output.SyntaxTrees.Where(t => IsCode(t)).Select(t => t.ToString()));
        Assert.That(generated + Unaliased(generated), Does.Contain("SumJob0 : __IForEachBatch_P")
            .And.Contain("var l1 = x1;").And.Contain("var l2 = x2;").And.Contain("ref l1, ref l2")
            .And.Contain("x1 = l1;").And.Contain("x2 = l2;"));
        Assert.That(generated + Unaliased(generated), Does.Contain("KillJob1 : global::EasyEcs.IForEachEntity<global::P>"));   // a structural method keeps the ref
    }

    [Test]
    public void GeneratedReadsKeepMethodsStable()
    {
        Driver().RunGeneratorsAndUpdateCompilation(Compile(Components, """
            [EcsSystem] public ref struct S
            {
                [ForEach] static void Read(Entity e, ref Q q) { if (e.HasP && e.TryGetT(out var t)) q.V = e.P.V + t.V; }
                [ForEach] static void Write(Entity e, ref Q q) => e.RemoveP();
                [ForEach] static void Grow(Entity e, ref Q q) => e.GetOrAddP().V = q.V;
                [ForEach] static void Check(Entity e, ref Q q) { if (e.IsPDisabled || e.IsDisabled<T>()) q.V = 0; }
                [ForEach] static void Off(Entity e, ref Q q) => e.DisableP();
                [ForEach] static void On(Entity e, ref Q q) => e.Enable<T>();
                [ForEach] static void Fill(Entity e, ref Q q) { if (e.HasItem && e.Item.Count < 4) e.WriteItem().Add(new Item(q.V)); e.WriteT().V++; }
                [ForEach] static void Drop(Entity e, ref Q q) => e.RemoveItem();
            }
            public record struct Item(int V);
            public static class U { public static void Use(Entity e) => e.GetOrAdd<DynamicBuffer<Item>>(); }
            """), out var output, out _);
        string generated = string.Join("\n", output.SyntaxTrees.Where(t => IsCode(t)).Select(t => t.ToString()));
        Assert.That(generated, Does.Match(@"struct ReadJob\d+[^\n]*INoStructuralChanges"));
        Assert.That(generated, Does.Not.Match(@"struct WriteJob\d+[^\n]*INoStructuralChanges"));
        Assert.That(generated, Does.Not.Match(@"struct GrowJob\d+[^\n]*INoStructuralChanges"));
        Assert.That(generated, Does.Match(@"struct CheckJob\d+[^\n]*INoStructuralChanges"));
        Assert.That(generated, Does.Not.Match(@"struct OffJob\d+[^\n]*INoStructuralChanges"));
        Assert.That(generated, Does.Not.Match(@"struct OnJob\d+[^\n]*INoStructuralChanges"));
        Assert.That(generated, Does.Match(@"struct FillJob\d+[^\n]*INoStructuralChanges"));                // buffer and tracked writes
        Assert.That(generated, Does.Not.Match(@"struct DropJob\d+[^\n]*INoStructuralChanges"));
        Assert.That(output.GetDiagnostics().Where(d => d.Severity == DiagnosticSeverity.Error), Is.Empty);
    }

    [Test]
    public void ComponentsGetNamedMembers()
    {
        Driver().RunGeneratorsAndUpdateCompilation(Compile(Components, """
            namespace Game { public record struct Speed(float V) : IComponent; internal struct Hidden : IComponent { public int V; } }
            public struct World : IComponent { public int V; }           // an Entity member takes the name
            public struct Tagged : IComponent;                              // a tag
            public struct Fixed : IComponent { public readonly int V; }    // no public constructor, a read-only field: no setter
            public class Outer { private struct Secret : IComponent { public int V; } }
            public partial struct Split : IComponent { public int V; }      // two parts with a base list: one file
            public partial struct Split : System.IEquatable<Split> { public bool Equals(Split other) => V == other.V; }
            #nullable enable
            public struct Named : IComponent { public string? Name; }
            """), out var output, out var diagnostics);
        Assert.That(diagnostics, Is.Empty);
        Assert.That(output.GetDiagnostics().Where(d => d.Severity == DiagnosticSeverity.Error), Is.Empty);
        string generated = string.Join("\n", output.SyntaxTrees.Where(t => t.FilePath.EndsWith(".Component.g.cs")).Select(t => t.ToString()));
        Assert.That(generated + Unaliased(generated), Does.Contain("public ref __P P"));
        Assert.That(generated + Unaliased(generated), Does.Contain("public bool HasP"));
        Assert.That(generated + Unaliased(generated), Does.Contain("public bool TryGetP(out global::P value)"));
        Assert.That(generated + Unaliased(generated), Does.Contain("public ref __P GetOrAddP()"));
        Assert.That(generated, Does.Not.Contain("GetOrAddOwned"));                                         // indexed: Set only
        Assert.That(generated + Unaliased(generated), Does.Contain("[global::System.CodeDom.Compiler.GeneratedCode(\"EasyEcs.Generator\""));
        Assert.That(generated + Unaliased(generated), Does.Contain("SetNamed(string? name)"));
        Assert.That(output.SyntaxTrees.Count(t => t.FilePath.Contains("Split.") && t.FilePath.EndsWith(".Component.g.cs")), Is.EqualTo(1));
        Assert.That(generated + Unaliased(generated), Does.Contain("SetP(int v) => @this.Set(new __P { V = v })"));          // from the fields
        Assert.That(generated + Unaliased(generated), Does.Contain("public __Entity RemoveP()"));
        Assert.That(generated + Unaliased(generated), Does.Contain("public ref readonly __T T"));                            // tracked: read-only
        Assert.That(generated + Unaliased(generated), Does.Contain("public ref __T WriteT()"));                              // and a ref write
        Assert.That(generated + Unaliased(generated), Does.Contain("public bool SetTIfChanged(int v) => @this.SetIfChanged(new __T { V = v })")); // only a new value
        Assert.That(generated + Unaliased(generated), Does.Contain("public bool SetOwnedIfChanged("));                              // indexed: no index update when equal
        Assert.That(generated, Does.Not.Contain("SetPIfChanged"));                                         // not watched: a plain write is as cheap
        Assert.That(generated, Does.Not.Contain("WriteOwned"));                                            // indexed: Set only
        Assert.That(generated + Unaliased(generated), Does.Contain("public ref readonly __Owned Owned"));                    // indexed: read-only
        Assert.That(generated + Unaliased(generated), Does.Contain("ValueIndex<__Owned, __EntityId> OwnedIndex"));
        Assert.That(generated + Unaliased(generated), Does.Contain("public ref __Clock Clock"));                             // a singleton
        Assert.That(generated + Unaliased(generated), Does.Contain("public void SetClock(int ticks)"));
        Assert.That(generated + Unaliased(generated), Does.Contain("public ref __Clock GetOrAddClock()"));
        Assert.That(generated + Unaliased(generated), Does.Contain("SetSpeed(float V) => @this.Set(new __Speed(V))"));  // from the constructor
        Assert.That(generated + Unaliased(generated), Does.Contain("public bool IsTagged"));
        Assert.That(generated + Unaliased(generated), Does.Contain("SetTagged() => @this.Set(default(__Tagged))"));
        // An internal component's class is internal, its members public: an internal extension property is unusable
        // from a friend assembly (AFriendAssemblyUsesTheMembersOfItsLibrary).
        Assert.That(generated + Unaliased(generated), Does.Contain("internal static class HiddenEcsExtensions").And.Contain("public ref __Hidden Hidden")
            .And.Not.Contain("internal ref"));
        Assert.That(generated, Does.Not.Contain("public ref global::World World").And.Contain("public ref readonly __World World")); // Entity.World; a prefab has none
        Assert.That(generated + Unaliased(generated), Does.Contain("public bool HasWorld"));
        Assert.That(generated, Does.Not.Contain("SetFixed"));
        Assert.That(generated, Does.Not.Contain("Secret"));
    }

    [Test]
    public void NestedNamesakesGetNoMembers()
    {
        // Nested structs named like another struct of their namespace: entity.DisableHealth(), QueryFilter.InHealth,
        // world.HealthIndex, entity.HasLoot... would be ambiguous (CS0121) wherever the namespace is imported.
        const string source = """
            namespace N
            {
                public static class O1 { public struct Health : IComponent, IGroup { public int V; public int Group => V; } }
                public static class O2 { public struct Health : IComponent, IIndexed<int> { public int V; public int Key => V; } }
                public static class O3 { public record struct Loot(EntityId Target) : IRelation; }
                public static class O4 { public record struct Loot(EntityId Target) : IRelation; }
                public record struct Mark(int V);                                    // a buffer's element
                public static class O5 { public struct Mark : IComponent { public int V; } }
                public static class O6 { public record struct Health(int V); }      // an element named like components
                public static class U
                {
                    static DynamicBuffer<O3.Loot> a; static DynamicBuffer<O4.Loot> b; static DynamicBuffer<Mark> c; static DynamicBuffer<O6.Health> d;
                    public static bool Use(Entity e, World w) => e.Disable<O1.Health>() && e.Has<O2.Health>() && e.HasMark
                        && w.Index<O2.Health, int>().Count(1) > 0 && QueryFilter.Create().InGroup<O1.Health>(1).Equals(default);
                }
            }
            """;
        Driver().RunGeneratorsAndUpdateCompilation(Compile(Components, source), out var output, out var diagnostics);
        Assert.That(diagnostics, Is.Empty);
        Assert.That(output.GetDiagnostics().Where(d => d.Severity == DiagnosticSeverity.Error).Select(d => d.ToString()), Is.Empty);
        string generated = string.Join("\n", output.SyntaxTrees.Where(t => t.FilePath.EndsWith(".Component.g.cs") || t.FilePath.EndsWith(".Buffer.g.cs")).Select(t => t.ToString()));
        foreach (var member in new[] { "Health\n", "HasHealth", "DisableHealth", "EnableHealth", "IsHealthDisabled", "InHealth", "HealthIndex", "SetHealth",
                     "HasLoot", "LinksLoot", "LinkLoot", "RemoveLoot", "LootIndex", "global::N.O5.Mark Mark", "SetMark(int" })
            Assert.That(generated, Does.Not.Contain(member), member);
        Assert.That(generated, Does.Contain("public bool HasMark"));                        // the top-level element keeps its own
    }

    [Test]
    public void ANamesakeNoOtherFileCanNameTakesNoMembers()
    {
        // A private or file-local namesake gets no members of its own: the nested type it shares a name with keeps them.
        Driver().RunGeneratorsAndUpdateCompilation(Compile(Components, """
            namespace N
            {
                public class Tests { private struct Census : ISingletonComponent { public int Players; } }
                file struct Health { public int V; }
                public class Server
                {
                    public struct Census : ISingletonComponent { public int Players; }
                    public struct Health : IComponent { public int V; }
                    public static int Use(World w, Entity e) => w.Census.Players + e.Health.V;
                }
            }
            """), out var output, out var diagnostics);
        Assert.That(diagnostics, Is.Empty);
        Assert.That(output.GetDiagnostics().Where(d => d.Severity == DiagnosticSeverity.Error).Select(d => d.ToString()), Is.Empty);
    }

    [Test]
    public void ARelationNamedLikeAnEntityMemberKeepsItsOtherMembers()
    {
        // Entity.Id takes Id: LinksId is another name, still generated.
        Driver().RunGeneratorsAndUpdateCompilation(Compile(Components, """
            public record struct Id(EntityId Target) : IRelation;
            public static class U { static DynamicBuffer<Id> r; public static bool Use(Entity e, Entity f) => e.LinkId(f).LinksId(f); }
            """), out var output, out var diagnostics);
        Assert.That(diagnostics, Is.Empty);
        Assert.That(output.GetDiagnostics().Where(d => d.Severity == DiagnosticSeverity.Error).Select(d => d.ToString()), Is.Empty);
        string generated = string.Join("\n", output.SyntaxTrees.Where(t => t.FilePath.EndsWith(".Buffer.g.cs")).Select(t => t.ToString()));
        Assert.That(generated, Does.Contain("public bool LinksId(__EntityId target)").And.Contain("public bool HasId"));
        Assert.That(generated, Does.Not.Contain("DynamicBuffer<global::Id> Id"));
    }

    [Test]
    public void EasyEcsOwnComponentsHaveTheirMembers()
    {
        // Generated in EasyEcs itself: every referencing assembly has them, with no generated file of its own.
        Driver().RunGeneratorsAndUpdateCompilation(Compile(Components, """
            public static class U
            {
                public static int Use(World w, Entity e, Entity parent)
                {
                    e.SetChildOf(parent);
                    int n = e.HasChildOf && e.TryGetChildOf(out var link) && link.Parent == e.ChildOf.Parent ? w.ChildOfIndex.Count(parent) : 0;
                    if (e.SetChildOfIfChanged(parent) || e.IsRetired) n++;
                    var recipe = new Prefab().SetChildOf(parent);
                    return recipe.HasChildOf && recipe.ChildOf.Parent == parent.Id && e.RemoveChildOf().IsAlive ? n : -1;
                }
            }
            """), out var output, out var diagnostics);
        Assert.That(diagnostics, Is.Empty);
        Assert.That(output.GetDiagnostics().Where(d => d.Severity == DiagnosticSeverity.Error).Select(d => d.ToString()), Is.Empty);
        Assert.That(output.SyntaxTrees.Where(t => t.FilePath.Contains("ChildOf") || t.FilePath.Contains("Retired")), Is.Empty);

        // What the world refuses is not offered: ChildOf is never disabled, Retired is the world's to add and remove.
        var extensions = typeof(World).Assembly.GetExportedTypes().Where(t => t.Name is "ChildOfEcsExtensions" or "RetiredEcsExtensions"
            or "ChildOfEcsPrefabExtensions" or "RetiredEcsPrefabExtensions").ToArray();
        Assert.That(extensions.Select(t => t.Name), Is.EquivalentTo(new[] { "ChildOfEcsExtensions", "ChildOfEcsPrefabExtensions", "RetiredEcsExtensions" }));
        var names = extensions.SelectMany(t => t.GetMethods()).Select(m => m.Name).ToArray();
        Assert.That(names, Has.None.Contains("DisableChildOf").And.None.Contains("EnableChildOf").And.None.Contains("IsChildOfDisabled")
            .And.None.Contains("SetRetired").And.None.Contains("RemoveRetired"));
    }

    [Test]
    public void GroupsGetANamedFilter()
    {
        Driver().RunGeneratorsAndUpdateCompilation(Compile(Components, """
            public record struct Zone(int Id) : IComponent, IGroup { public int Group => Id; }
            public static class U { public static QueryFilter North => QueryFilter.Create().InZone(1); }
            """), out var output, out var diagnostics);
        Assert.That(diagnostics, Is.Empty);
        Assert.That(output.GetDiagnostics().Where(d => d.Severity == DiagnosticSeverity.Error), Is.Empty);
        string generated = string.Join("\n", output.SyntaxTrees.Select(t => t.ToString()));
        Assert.That(generated, Does.Contain("public __QueryFilter InZone(int group) => @this.InGroup<__Zone>(group);"));
    }

    [Test]
    public async Task BufferElementsGetNamedMembers()
    {
        const string source = """
            namespace Game;                                                  // members live beside the element
            public struct Q2 : IComponent, ITracked { public int V; }
            public record struct Loot(int Item);
            internal struct Note { public int V; }
            public enum Block : byte { Air, Stone }                          // an enum element: the same members
            public record struct Friend(EntityId Target) : IRelation;
            public static class U
            {
                public static Block Dig(Entity e)
                {
                    e.GetOrAddBlock().Add(Block.Stone);
                    var was = e.Block[0];
                    e.WriteBlock().AsSpan()[0] = Block.Air;
                    return e.HasBlock && e.RemoveBlock().IsAlive ? was : Block.Air;
                }
                public static Prefab Column() => new Prefab().SetBlock(Block.Stone, Block.Air);
                public static int Use(Entity e)
                {
                    e.GetOrAddLoot().Add(new Game.Loot(1));
                    e.WriteLoot().Add(new Game.Loot(2));
                    e.WriteQ2().V = e.Loot.Count;
                    int sum = 0;
                    foreach (var loot in e.Loot) sum += loot.Item;
                    return e.HasLoot && e.RemoveLoot().IsAlive ? sum : 0;
                }
                public static Entity Spawn(World w) => w.CreateEntity(new DynamicBuffer<Loot>());   // names the buffer
                public static Prefab Chest() => new Prefab().SetLoot(new Loot(1), new Loot(2)).RemoveLoot().SetLoot(new Loot(3));
                public static int ChestSize(Prefab chest) => chest.HasLoot ? chest.Loot.Count : 0;
                public static bool Friends(Entity e) => e.HasFriend && e.Friend.Count > 0 && e.RemoveFriend().IsAlive;
                public static int Befriend(World w, Entity e, Entity f) =>
                    e.LinkFriend(f).LinksFriend(f) ? w.FriendIndex.Count(f) + e.UnlinkFriend(f) : 0;
                static void Links(in DynamicBuffer<Friend> friends, in DynamicBuffer<Block> blocks) { }
                static void Notes(ref DynamicBuffer<Note> notes, in DynamicBuffer<int> ints, in DynamicBuffer<P> components) { }
            }
            """;
        Driver().RunGeneratorsAndUpdateCompilation(Compile(Components, source), out var output, out var diagnostics);
        Assert.That(diagnostics, Is.Empty);
        Assert.That(output.GetDiagnostics().Where(d => d.Severity == DiagnosticSeverity.Error), Is.Empty);
        string generated = string.Join("\n", output.SyntaxTrees.Where(t => t.FilePath.EndsWith(".Buffer.g.cs")).Select(t => t.ToString()));
        Assert.That(generated, Does.Contain("public ref readonly __DynamicBuffer_Loot Loot"));
        Assert.That(generated, Does.Contain("public ref __DynamicBuffer_Block WriteBlock()"));
        Assert.That(generated, Does.Contain("internal static class NoteEcsBufferExtensions").And.Contain("public ref __DynamicBuffer_Note WriteNote()"));
        Assert.That(Unaliased(generated), Does.Contain("public global::EasyEcs.Entity LinkFriend(global::EasyEcs.EntityId Target) => @this.Link(new global::Game.Friend(Target));")
            .And.Contain("public int UnlinkFriend(global::EasyEcs.EntityId target)").And.Contain("public bool LinksFriend(global::EasyEcs.EntityId target)")
            .And.Contain("public global::EasyEcs.RelationIndex<global::Game.Friend> FriendIndex"));
        Assert.That(output.SyntaxTrees.Count(t => t.FilePath.EndsWith(".Buffer.g.cs")), Is.EqualTo(4)); // Loot, Note, Block, Friend: not int, not a component
        Assert.That(generated, Does.Not.Contain("WriteFriend").And.Not.Contain("int RemoveFriend(")); // links: LinkFriend / UnlinkFriend
        Assert.That(Unaliased(generated), Does.Contain("public global::EasyEcs.Prefab SetLoot(params global::System.ReadOnlySpan<global::Game.Loot> items)")
            .And.Not.Contain("Prefab SetFriend"));                                                     // a recipe holds no links
        Assert.That(await Diagnose(Components, source), Is.Empty);                                    // no EECS012 on the members
    }

    [Test]
    public async Task QueryItemsGetNamedMembers()
    {
        const string source = """
            namespace Game { public struct P : IComponent { public int V; } }
            public static class U
            {
                public static int Sum(World w)
                {
                    int sum = 0;
                    foreach (var item in w.Query<P, Q>()) { item.P.V += item.Q.V; sum += item.P.V; }        // refs
                    foreach (var item in w.Query<Owned>()) sum += item.Owned.Owner.Index;                     // read-only
                    foreach (var item in w.Query<P, Game.P>()) sum += item.Component1.V + item.Component2.V;  // one name, two types
                    foreach (var item in w.Query<P, Q>(QueryFilter.Create().With<T>())) sum += item.Q.V;       // the same shape
                    foreach (var item in w.Read<P, Q>()) sum += item.P.V + item.Q.V;                         // read-only, stamps nothing
                    return sum;
                }
            }
            """;
        Driver().RunGeneratorsAndUpdateCompilation(Compile(Components, source), out var output, out var diagnostics);
        Assert.That(diagnostics, Is.Empty);
        Assert.That(output.GetDiagnostics().Where(d => d.Severity == DiagnosticSeverity.Error), Is.Empty);
        var files = output.SyntaxTrees.Where(t => t.FilePath.Contains("EasyEcs.QueryItem.")).Select(t => t.ToString()).ToArray();
        Assert.That(files, Has.Length.EqualTo(3), "one file per shape; P with Game.P has no names to give");
        string generated = string.Join("\n", files);
        Assert.That(generated, Does.Contain("public ref __P P").And.Contain("get => ref @this.Component2;")
            .And.Contain("public ref readonly __Owned Owned"));
        string read = files.Select(Unaliased).Single(f => f.Contains("extension(global::EasyEcs.ReadItem<global::P, global::Q> @this)"));
        Assert.That(read, Does.Contain("public ref readonly global::P P").And.Not.Contain("public ref global::"));
        Assert.That(await Diagnose(Components, source), Is.Empty);
    }

    [Test]
    public void ANewQueryShapeLeavesTheOthersCached()
    {
        var first = CSharpSyntaxTree.ParseText("using EasyEcs;\npublic static class U { static void A(World w) { foreach (var i in w.Query<P>()) i.P.V++; foreach (var i in w.Query<Q>()) i.Q.V++; } }", Parse);
        var compilation = Compile(Components).AddSyntaxTrees(first);
        var driver = Driver().RunGenerators(compilation);
        driver = driver.RunGenerators(compilation.AddSyntaxTrees(
            CSharpSyntaxTree.ParseText("using EasyEcs;\npublic static class V { static void B(World w) { foreach (var i in w.Query<P, Q>()) i.P.V++; } }", Parse)));

        var reasons = Steps(driver)["QueryShapes"].SelectMany(s => s.Outputs).Select(o => o.Reason).ToArray();
        Assert.That(reasons.Count(r => r is IncrementalStepRunReason.Cached or IncrementalStepRunReason.Unchanged), Is.EqualTo(2));
        Assert.That(reasons.Count(r => r == IncrementalStepRunReason.New), Is.EqualTo(1));
    }

    // The JIT inlines no method of more than 32 IL locals (MAX_INL_LCLS, "too many locals"), AggressiveInlining or not:
    // a job's Execute past it is called by the runner per run, and per 64-row word in a masked table, instead of being
    // part of its loop. The generator moves the loops of an Execute past it into methods of the job, one per width
    // (SystemGenerator.Loops.cs); the deinterleaved loads name each field once (a copy per field put Move3's masked job
    // at 36 locals).
    [Test]
    public void LargeJobsStayWithinTheInlinersLocals()
    {
        var compilation = Compile("""
            public struct P3 : IComponent { public float X, Y, Z; }
            public struct V3 : IComponent { public float X, Y, Z; }
            public struct P4 : IComponent { public float X, Y, Z, W; }
            public struct V4 : IComponent { public float X, Y, Z, W; }
            public struct Q4 : IComponent { public float X, Y, Z, W; }
            public struct R4 : IComponent { public float X, Y, Z, W; }
            public struct Mixed : IComponent { public int Count; public float Weight; }
            public struct Heat : IComponent { public float Value; }
            public struct Speed : IComponent { public float Value; }
            public struct Mass : IComponent { public float Value; }
            public struct Pull : IComponent { public float Value; }
            public struct Ticks : IComponent { public int Value; }
            public struct Den : IComponent { public int Value; }
            public struct Dead : IComponent { }
            public struct Rig16 : IComponent { public float X, A1, A2, A3, A4, P, A6, A7, A8, A9, A10, A11, A12, A13, A14, Q; }
            public partial struct Tally : ISingletonComponent { [Sum] public int Count; [Sum] public int Sum; [Min] public int Low; [Max] public int High; }
            [EcsSystem] public ref struct Moves
            {
                [ForEach] static void Move3(ref P3 p, in V3 v) => p = new P3 { X = p.X + v.X, Y = p.Y + v.Y, Z = p.Z + v.Z };
                [ForEach] static void Move4(ref P4 p, in V4 v) { p.X += v.X; p.Y += v.Y; p.Z += v.Z; p.W += v.W; }
                [ForEach] static void Weigh(ref Mixed m) => m.Weight += m.Count;
                [ForEach] static void Blend(ref P4 p, ref V4 v, in Q4 q, in R4 r) // 16 fields per width: past 32 locals
                {
                    p.X += v.Y * q.Z - r.W; p.Y += v.Z * q.W - r.X; p.Z += v.W * q.X - r.Y; p.W += v.X * q.Y - r.Z;
                    v.X = p.W; v.Y = p.Z; v.Z = p.Y; v.W = p.X;
                }
                [ForEach] static void Haul(ref Rig16 r, in Heat h) // 16 words a row, 3 used: 16 loads and a permute tree per 16 rows
                {
                    r.X = r.X - r.P * h.Value + System.MathF.Sqrt(System.MathF.Abs(r.Q));
                    r.Q = System.MathF.Min(r.Q + r.X * r.P, 10) * 0.5f - System.MathF.Max(r.P - h.Value, 0) * h.Value + h.Value * h.Value;
                }
                [ForEach] static void Seek(ref P3 p, ref V3 v)
                {
                    float dx = 1 - p.X, dy = 2 - p.Y, dz = 3 - p.Z;
                    float scale = 4 / System.MathF.Max(System.MathF.Sqrt(dx * dx + dy * dy + dz * dz), 1e-6f);
                    v.X = dx * scale; v.Y = dy * scale; v.Z = dz * scale;
                    p.X += v.X; p.Y += v.Y; p.Z += v.Z;
                }
            }
            [EcsSystem] public ref struct Heats
            {
                [ForEach] static void Step(ref Heat heat, ref Speed speed, in Mass mass, in Pull pull)
                {
                    float force = heat.Value * 0.5f - mass.Value * pull.Value;
                    speed.Value = System.MathF.Max(System.MathF.Min(speed.Value + force - 0.1f, 4f), -4f);
                    if (heat.Value > 100f) heat.Value = 100f;
                    else heat.Value += speed.Value * 0.125f;
                }
                [ForEach] static void Cycle(ref Heat heat, in Mass mass, ref Reduce<Tally> tally)
                {
                    if (heat.Value > 50f) { heat.Value -= 100f + mass.Value; tally.Value.Count++; }
                    else heat.Value += 30f;
                }
                [ForEach] static void Gate(ref Heat heat, in Speed speed, in Mass mass)
                {
                    bool fast = speed.Value > 2 || speed.Value < -2;
                    bool heavy = mass.Value > 2.5f;
                    if (fast && !heavy) heat.Value = System.Math.Clamp(heat.Value, -5f, 5f);
                    else if (!fast || heat.Value is > 50 and < 100) heat.Value = System.MathF.Max(heat.Value - 1, -50);
                }
                [ForEach] static void Share(ref Ticks ticks, in Den den) => ticks.Value = ticks.Value / den.Value + ticks.Value % den.Value * 1000 + 7919;
                [ForEach, Without<Dead>] static void Die(Entity entity, in Heat heat) { if (heat.Value > 1000f) entity.Set(new Dead()); }
                [ForEach(Parallel = true)] static void StepParallel(ref Heat heat, ref Speed speed, in Mass mass, in Pull pull)
                {
                    float force = heat.Value * 0.5f - mass.Value * pull.Value;
                    speed.Value = System.MathF.Max(System.MathF.Min(speed.Value + force - 0.1f, 4f), -4f);
                    if (heat.Value > 100f) heat.Value = 100f;
                    else heat.Value += speed.Value * 0.125f;
                }
            }
            """).WithOptions(new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, allowUnsafe: true,
                optimizationLevel: OptimizationLevel.Release));
        Driver().RunGeneratorsAndUpdateCompilation(compilation, out var output, out _);
        using var image = new System.IO.MemoryStream();
        var emitted = output.Emit(image);
        Assert.That(emitted.Diagnostics.Where(d => d.Severity == DiagnosticSeverity.Error).Select(d => d.ToString()), Is.Empty);
        image.Position = 0;
        using var pe = new System.Reflection.PortableExecutable.PEReader(image);
        var locals = InlinedLocals(pe);
        // each method's whole and masked forms (Blend, fields used apart: the lane kernel's walk, shape 7, its Execute no
        // longer split into loops)
        Assert.That(locals.Count(l => l.Method.StartsWith("Move") && l.Method.Contains("::Execute")), Is.EqualTo(4));
        Assert.That(locals.Count(l => l.Method.StartsWith("Blend") && l.Method.Contains("::Execute")), Is.EqualTo(2), "Blend's Execute is not split");
        Assert.That(locals.Any(l => l.Method.StartsWith("Haul") && l.Method.Contains("Loop512")), "Haul gets its AVX-512 form");
        Assert.That(locals.Where(l => l.Locals > 32), Is.Empty);
    }

    // The same over every job this assembly's generators wrote: the corpora of KernelTests, KernelLookupTests,
    // FusionTests, LambdaPassTests, StructuralLoopTests, HelperLoopTests, ReduceTests, ViewTests and the battle server.
    // Only an optimized build counts: a Debug build keeps a local per temporary (WakeJob0 38, HealJob0 44) and tells
    // the JIT to optimize nothing, so it inlines no method of it at any count. LargeJobsStayWithinTheInlinersLocals
    // compiles its corpus optimized and checks in every configuration.
    [Test]
    public void GeneratedJobsOfTheTestsStayWithinTheInlinersLocals()
    {
        if (typeof(GeneratorTests).Assembly.GetCustomAttributes(typeof(System.Diagnostics.DebuggableAttribute), false)
            is [System.Diagnostics.DebuggableAttribute { IsJITOptimizerDisabled: true }])
            Assert.Ignore("a Debug build: the JIT inlines none of its methods; run the Release configuration (CI does)");
        using var file = System.IO.File.OpenRead(typeof(GeneratorTests).Assembly.Location);
        using var pe = new System.Reflection.PortableExecutable.PEReader(file);
        var locals = InlinedLocals(pe);
        Assert.That(locals.Count, Is.GreaterThan(500));
        Assert.That(locals.Where(l => l.Locals > 32), Is.Empty);
    }

    /// <summary>
    /// The IL locals of every AggressiveInlining method of the generated jobs in <paramref name="pe"/> (the types of
    /// the generated <c>__ForEach</c> classes): what a runner inlines.
    /// </summary>
    private static System.Collections.Generic.List<(string Method, int Locals)> InlinedLocals(System.Reflection.PortableExecutable.PEReader pe)
    {
        var metadata = System.Reflection.Metadata.PEReaderExtensions.GetMetadataReader(pe);
        var locals = new System.Collections.Generic.List<(string Method, int Locals)>();
        foreach (var handle in metadata.TypeDefinitions)
        {
            var type = metadata.GetTypeDefinition(handle);
            var owner = type.GetDeclaringType();
            if (owner.IsNil || metadata.GetString(metadata.GetTypeDefinition(owner).Name) is not { } name || !(name.EndsWith("__ForEach") || name.EndsWith("_Jobs"))) continue;
            foreach (var m in type.GetMethods())
            {
                var method = metadata.GetMethodDefinition(m);
                if ((method.ImplAttributes & System.Reflection.MethodImplAttributes.AggressiveInlining) == 0 || method.RelativeVirtualAddress == 0) continue;
                var body = System.Reflection.Metadata.PEReaderExtensions.GetMethodBody(pe, method.RelativeVirtualAddress);
                int count = 0;
                if (!body.LocalSignature.IsNil)
                {
                    var signature = metadata.GetBlobReader(metadata.GetStandaloneSignature(body.LocalSignature).Signature);
                    signature.ReadSignatureHeader();
                    count = signature.ReadCompressedInteger();
                }
                locals.Add(($"{metadata.GetString(type.Name)}::{metadata.GetString(method.Name)}", count));
            }
        }
        return locals;
    }
}
