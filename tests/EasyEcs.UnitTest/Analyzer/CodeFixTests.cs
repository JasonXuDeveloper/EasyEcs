using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using EasyEcs.CodeFixes;
using EasyEcs.Generator;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CodeActions;
using Microsoft.CodeAnalysis.CodeFixes;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Text;
using NUnit.Framework;

namespace EasyEcs.UnitTest;

/// <summary>Applies EasyEcsCodeFixes to the diagnostics of EasyEcsAnalyzer in a workspace: the fixed code compiles clean.</summary>
public class CodeFixTests
{
    private const string Data = """
        using EasyEcs;
        using RO = System.ReadOnlySpan<Holder>;
        public struct P : IComponent { public int V; }
        public struct Clock : ISingletonComponent { public int Ticks; }
        public class Box { public int V; }
        public struct Holder : IComponent { public System.Collections.Generic.List<int> Items; }
        public struct Q : IComponent { public int V; }
        public struct T : IComponent, ITracked { public int V; }
        public struct Boss : IComponent;

        """;

    [TestCase("EECS002", "Take it by 'in' (read)",
        "[EcsSystem] public ref struct S { [ForEach] static void A(P p, ref Clock c) => c.Ticks += p.V; }",
        "static void A(in P p, ref Clock c)")]
    [TestCase("EECS002", "Take it by 'ref' (write)",
        "[EcsSystem] public ref struct S { [ForEach] static void A(P p) => p.V++; }",
        "static void A(ref P p)")]
    [TestCase("EECS090", "Rename it to OnUpdate",
        "[EcsSystem] public ref struct S { static void OnUpate(World world) => world.GetSingleton<Clock>().Ticks++; }",
        "{ static void OnUpdate(World world) =>")]
    [TestCase("EECS005", "Make it static",
        "public class Runner { [ForEach] void A(ref P p) => p.V++; }",
        "[ForEach] static void A(ref P p)")]
    [TestCase("EECS005", "Make it static",
        "public class Runner { [ForEach] public void A(ref P p) => p.V++; }",
        "[ForEach] public static void A(ref P p)")]
    [TestCase("EECS006", "Make it a struct",
        "public sealed class R : IComponent { public int V; }",
        "public struct R : IComponent { public int V; }")]
    [TestCase("EECS006", "Make it a struct",
        "public record R(int V) : IComponent;",
        "public record struct R(int V) : IComponent;")]
    [TestCase("EECS010", "Run it on one thread",
        "[EcsSystem] public ref struct S { [ForEach(Parallel = true)] static void A(ref P p, ref Clock c) => c.Ticks += p.V; }",
        "[ForEach] static void A")]
    [TestCase("EECS011", "Take it by 'ref'",
        "[EcsSystem] public ref struct S { [ForEach] static void A(in Holder h) => h.Items.Add(1); }",
        "static void A(ref Holder h)")]
    [TestCase("EECS011", "Take it by 'ref'",
        "[EcsSystem] public ref struct S { [ForEach] static void A(System.ReadOnlySpan<Holder> h) => h[0].Items.Add(1); }",
        "static void A(System.Span<Holder> h)")]
    [TestCase("EECS012", "Take it by 'in' (read)",
        "public static class Use { public static int Count(DynamicBuffer<int> items) => items.Count; }",
        "Count(in DynamicBuffer<int> items)")]
    [TestCase("EECS022", "Make it internal",
        "[EcsSystem] public ref struct S { private struct Hidden : IComponent { public int V; } [ForEach] static void A(ref Hidden h) => h.V++; }",
        "internal struct Hidden")]
    [TestCase("EECS022", "Make it internal",
        "[EcsSystem] public ref struct S {\n    struct Hidden : IComponent { public int V; }\n    [ForEach] static void A(ref Hidden h) => h.V++; }",
        "\n    internal struct Hidden")]
    [TestCase("EECS002", "Take it by 'in' (read)",
        "[EcsSystem] public ref struct S { [ForEach] static void A(\n        P p, ref Clock c) => c.Ticks += p.V; }",
        "(\n        in P p, ref Clock c)")]
    [TestCase("EECS005", "Make it static",
        "public class Runner { static int x = 1; [ForEach] void A(ref P p) => p.V += x; }",
        "[ForEach] static void A(ref P p)")]
    [TestCase("EECS011", "Take it by 'ref'",
        "[EcsSystem] public ref struct S { [ForEach] static void A(RO h) => h[0].Items.Add(1); }",
        "static void A(System.Span<Holder> h)")]
    [TestCase("EECS011", "Take it by 'ref'",
        "public struct Grid : ISingletonComponent { public System.Collections.Generic.List<int> Cells; }\n"
        + "[EcsSystem] public ref struct S { [ForEach(Parallel = true)] static void A(ref P p, in Holder h) => h.Items.Add(p.V); }",
        "ref Holder h) => h.Items.Add(p.V); }")] // a component's ref is fine in parallel: each row is one thread's
    [TestCase("EECS012", "Take it by 'ref' (write)",
        "public static class Use { public static int Count(DynamicBuffer<int> items) => items.Count;\n"
        + "  public static int Call(Entity e) { ref var b = ref e.Get<DynamicBuffer<int>>(); return Count(b); } }",
        "return Count(ref b);")]
    [TestCase("EECS022", "Make it internal",
        "[EcsSystem] public ref struct S { private class Outer { public struct C : IComponent { public int V; } } [ForEach] static void A(ref Outer.C c) => c.V++; }",
        "internal class Outer")]
    [TestCase("EECS022", "Make it internal",
        "[EcsSystem] public ref partial struct S { private partial class Outer { internal struct C : IComponent { public int V; } } [ForEach] static void A(ref Outer.C c) => c.V++; }\n"
        + "public ref partial struct S { private partial class Outer { } }",
        "internal partial class Outer { } }")]
    [TestCase("EECS023", "Remove the filter",
        "[With<P>] public struct R : IComponent { public int V; }",
        "public struct R : IComponent")]
    [TestCase("EECS023", "Remove the filter",
        "[System.Serializable, With<P>] public struct R : IComponent { public int V; }",
        "[System.Serializable] public struct R")]
    [TestCase("EECS025", "Take it by 'in'",
        "[EcsSystem] public ref struct S { [ForEach] static void A(ref P p, ref Clock c) => c.Ticks += p.V; }",
        "static void A(in P p, ref Clock c)")]
    [TestCase("EECS025", "Take it by 'in'",                                                                               // a neighbor's component only read
        AnalyzerTests.PairParts + "\n[EcsSystem] public ref struct S { [ForEach] static void A(in Spot p, ref Near n, [Neighbor] in Spot q, [Neighbor] ref Drift d) { float dx = p.X - q.X; if (dx * dx >= 1) return; n.Value += (int)d.X; } }",
        "static void A(in Spot p, ref Near n, [Neighbor] in Spot q, [Neighbor] in Drift d)")]
    [TestCase("EECS025", "Take it as a ReadOnlyMaybe<Q>",
        "[EcsSystem] public ref struct S { [ForEach] static void A(ref P p, Maybe<Q> q) { if (q.HasValue) p.V = q.Value.V; } }",
        "static void A(ref P p, ReadOnlyMaybe<Q> q)")]
    [TestCase("EECS015", "Take it as a ReadOnlyMaybe<Owned>",
        "public struct Owned : IComponent, IIndexed<int> { public int K; public readonly int Key => K; } [EcsSystem] public ref struct S { [ForEach] static void A(ref P p, Maybe<Owned> o) { if (o.HasValue) p.V = o.Value.K; } }",
        "static void A(ref P p, ReadOnlyMaybe<Owned> o)")]
    [TestCase("EECS025", "Take it as a ReadOnlySpan",
        "[EcsSystem] public ref struct S { [ForEach] static void A(System.Span<P> p, ref Clock c) { for (int i = 0; i < p.Length; i++) c.Ticks += p[i].V; } }",
        "static void A(System.ReadOnlySpan<P> p, ref Clock c)")]
    [TestCase("EECS025", "Read it with .T",
        "public static class U { public static int F(Entity e) => e.Get<T>().V; }",
        "=> e.T.V;")]                                                                                    // the generated member, not Read<T>() (EECS033)
    [TestCase("EECS025", "Read it with Read<T>()",
        "public struct Tr<X> : IComponent, ITracked { public int V; } public static class U { public static int F(Entity e) => e.Get<Tr<int>>().V; }",
        "=> e.Read<Tr<int>>().V;")]                                                                      // no generated member
    [TestCase("EECS025", "Read it with .T",
        "public static class U { public static int F(Entity e) => e.WriteT().V; }",
        "=> e.T.V;")]
    [TestCase("EECS026", "Require it with [With<P>]",
        "[EcsSystem] public ref struct S { [ForEach] static void A(in P p, ref Clock c) => c.Ticks++; }",
        "[ForEach, With<P>] static void A(ref Clock c)")]
    [TestCase("EECS026", "Remove the parameter",
        "[EcsSystem] public ref struct S { [ForEach] static void A(Entity e, ref P p) => p.V++; }",
        "[ForEach] static void A(ref P p)")]
    [TestCase("EECS026", "Remove the parameter",
        "[EcsSystem] public ref struct S { [ForEach, Changed<T>] static void A(in T t, ref P p) => p.V++; }",
        "[ForEach, Changed<T>] static void A(ref P p)")]
    [TestCase("EECS030", "Make it one bulk call",
        "public static class U { public static void F(World w) { foreach (var item in w.Query<P>()) item.Entity.Destroy(); } }",
        "{ w.DestroyAll<P>(); }")]
    [TestCase("EECS030", "Make it one bulk call",
        "public static class U { public static void F(World w, QueryFilter f) { foreach (var item in w.Query<P>(f)) item.Entity.Set(new Q { V = 1 }); } }",
        "{ w.SetAll(new Q { V = 1 }, (f).With<P>()); }")]
    [TestCase("EECS030", "Make it one bulk call",
        "public static class U { public static void F(World w) { foreach (var item in w.Query<P, Q>()) item.Entity.RemoveQ(); } }",
        "{ w.RemoveAll<Q>(QueryFilter.Create().With<P>().With<Q>()); }")]
    [TestCase("EECS031", "Create them in one call",
        "public static class U { public static void F(World w, Entity[] all) { for (int i = 0; i < all.Length; i++) all[i] = w.CreateEntity(new P()); } }",
        "{ w.CreateEntities(all, new P()); }")]
    [TestCase("EECS031", "Create them in one call",
        "public static class U { public static void F(World w, Prefab p, Entity[] all) { for (int i = 0; i < all.Length; i++) all[i] = w.Instantiate(p, new P(), new Q { V = 1 }); } }",
        "{ w.Instantiate(p, all, new P(), new Q { V = 1 }); }")]
    [TestCase("EECS031", "Create them in one call",
        "public static class U { public static void F(World w, int n) { for (int i = 0; i < n; i++) w.CreateEntity(new P()); } }",
        "{ w.CreateEntities(n, new P()); }")]                                                           // nobody reads the handles
    [TestCase("EECS031", "Create them in one call",
        "public static class U { public static void F(World w, Prefab p) { for (int i = 0; i < 10_000; i++) _ = w.Instantiate(p); } }",
        "{ w.Instantiate(p, 10_000); }")]
    [TestCase("EECS031", "Create them in one call",
        "public static class U { public static void F(World w, Prefab p, int n) { for (int i = 0; i < n; i++) w.Instantiate(p, new P(), new Q { V = 1 }); } }",
        "{ w.Instantiate(p, n, new P(), new Q { V = 1 }); }")]
    [TestCase("EECS031", "Reserve room first",
        "public static class U { public static void F(World w, int n)\n    {\n        for (int i = 0; i < n; i++) w.CreateEntity(new P { V = i });\n    }\n}",
        "    {\n        w.Reserve<P>(n);\n        for (int i = 0; i < n; i++)")]
    [TestCase("EECS031", "Reserve room first",
        "public static class U { public static void F(World w, int side)\n    {\n        for (int x = 0; x < side; x++)\n            for (int y = 0; y < side; y++) w.CreateEntity(new P { V = x + y });\n    }\n}",
        "    {\n        w.Reserve<P>(side * side);\n        for (int x = 0; x < side; x++)")]                  // nested: the product, before the outer loop
    [TestCase("EECS031", "Reserve room first",
        "public static class U { const int Side = 100; public static void F(World w)\n    {\n        for (int x = 0; x < Side; x++) { for (int y = 0; y < Side; y++) w.CreateEntity(new P()); }\n    }\n}",
        "    {\n        w.Reserve<P>(Side * Side);\n        for (int x = 0;")]                                     // constant bounds whose product is large
    [TestCase("EECS031", "Reserve room first",
        "public static class U { public static void F(World w, Prefab p, int d, int h, int n)\n    {\n        for (int z = 1; z < d; z++)\n            for (int y = 0; y < h; y++)\n                for (int x = 0; x < n + 1; x++) w.Instantiate(p);\n    }\n}",
        "    {\n        w.Reserve(p, (d - 1) * h * (n + 1));\n        for (int z = 1;")]                              // three levels, a start and a sum as factors
    [TestCase("EECS122", "Add 'using Game;'",
        "namespace Game { public static class R { [ForEach] public static void A(ref P p) => p.V++; } }\nnamespace Other { using Alias = Game.R; public static class Use { public static void Run(World w) => Alias.A(w); } }",
        "using RO = System.ReadOnlySpan<Holder>;\nusing Game;\n")]                                                   // the entry point binds through the alias
    [TestCase("EECS032", "Use Any",
        "public static class U { public static bool F(World w) => w.Count<P>() > 0; }",
        "=> w.Any<P>();")]
    [TestCase("EECS032", "Use Any",
        "public static class U { public static bool F(World w) => w.Count<P>() == 0; }",
        "=> !w.Any<P>();")]
    [TestCase("EECS032", "Count them with Count",
        "public static class U { public static int F(World w) { int n = 0; foreach (var item in w.Query<P>()) n++; return n; } }",
        "{ int n = 0; n += w.Count<P>(); return n; }")]
    [TestCase("EECS033", "Use .P",
        "public static class U { public static void F(Entity e) => e.Get<P>().V = 1; }",
        "=> e.P.V = 1;")]
    [TestCase("EECS033", "Use .WriteT",
        "public static class U { public static void F(Entity e) => e.Get<T>().V = 1; }",
        "=> e.WriteT().V = 1;")]
    [TestCase("EECS033", "Use .SetTIfChanged",
        "public static class U { public static void F(Entity e, int v) { if (e.T.V != v) e.SetT(v); } }",
        "{ e.SetTIfChanged(v); }")]
    [TestCase("EECS033", "Use .GetOrAddHp",
        "public record struct Hp(int V) : IComponent; public static class U { public static int F(Entity e) => e.GetOrAdd(new Hp(3)).V; }",
        "=> e.GetOrAddHp(3).V;")]
    [TestCase("EECS033", "Use .T",
        "public static class U { public static int F(Entity e) => e.Read<T>().V; }",
        "=> e.T.V;")]
    [TestCase("EECS033", "Use .HasP",
        "public static class U { public static bool F(Entity e) => e.Has<P>(); }",
        "=> e.HasP;")]
    [TestCase("EECS033", "Use .SetBoss",
        "public static class U { public static void F(Entity e) => e.Set(new Boss()); }",
        "=> e.SetBoss();")]
    [TestCase("EECS033", "Use .SetHpIfChanged",
        "public record struct Hp(int V) : IComponent, ITracked; public static class U { public static bool F(Entity e) => e.SetIfChanged(new Hp(3)); }",
        "=> e.SetHpIfChanged(3);")]
    [TestCase("EECS033", "Use .Clock",
        "public static class U { public static int F(World w) => w.GetSingleton<Clock>().Ticks; }",
        "=> w.Clock.Ticks;")]
    [TestCase("EECS033", "Use .P",
        "public static class U { public static int F(World w) { int n = 0; foreach (var item in w.Query<P>()) n += item.Component1.V; return n; } }",
        "n += item.P.V;")]
    [TestCase("EECS037", "Declare WriteMask => 0",
        "public struct J : IForEach<T> { public int N; public void Execute(ref T t) => N += t.V; }",
        "public struct J : IForEach<T> { public static int WriteMask => 0; public int N;")]
    [TestCase("EECS037", "Declare WriteMask => 0b1",
        "public struct J : IForEach<T>\n{\n    public void Execute(ref T t) => t.V++;\n    public static int WriteMask => 0;\n}",
        "    public static int WriteMask => 0b1;\n}")]
    [TestCase("EECS038", "Keep the ref",
        "public static class U { public static void F(Entity e) { var p = e.Get<P>(); p.V = 1; } }",
        "{ ref var p = ref e.P; p.V = 1; }")]                                                         // the generated member (EECS033)
    [TestCase("EECS038", "Keep the ref",
        "public struct Gc<X> : IComponent { public int V; } public static class U { public static void F(Entity e) { var g = e.Get<Gc<int>>(); g.V = 1; } }",
        "{ ref var g = ref e.Get<Gc<int>>(); g.V = 1; }")]                                            // none generated
    [TestCase("EECS038", "Keep the ref",
        "public static class U { public static void F(Entity e) { T t = e.Read<T>(); t.V = 1; } }",
        "{ ref T t = ref e.WriteT(); t.V = 1; }")]
    [TestCase("EECS038", "Keep the ref",
        "public static class U { public static void F(Entity e) { var t = e.T; t.V++; } }",
        "{ ref var t = ref e.WriteT(); t.V++; }")]
    [TestCase("EECS046", "Read without stamping",
        "public static class U { public static int F(World w) { int n = 0; foreach (var item in w.Query<T>()) n += item.T.V; return n; } }",
        "foreach (var item in w.Read<T>()) n += item.T.V;")]
    [TestCase("EECS039", "Take it by 'ref'",
        "[EcsSystem] public ref struct S { [ForEach] static void A(Mut<P> p, in Q q) { if (q.V > p.Value.V) p.Write().V = q.V; } }",
        "static void A(ref P p, in Q q) { if (q.V > p.V) p.V = q.V; }")]
    [TestCase("EECS025", "Take it by 'in'",
        "[EcsSystem] public ref struct S { [ForEach] static void A(Mut<T> t, ref P p) => p.V = t.Value.V; }",
        "static void A(in T t, ref P p) => p.V = t.V;")]
    [TestCase("EECS015", "Read it with Read<T>()",
        "public struct Owned : IComponent, IIndexed<int> { public int K; public readonly int Key => K; } public static class U { public static int F(Entity e) => e.Get<Owned>().K; }",
        "=> e.Read<Owned>().K;")]
    [TestCase("EECS015", "Bind it 'ref readonly'",
        "public struct Owned : IComponent, IIndexed<int> { public int K; public readonly int Key => K; } public static class U { public static int F(World w) { int n = 0; foreach (var item in w.Query<Owned>()) { ref var o = ref item.Component1; n += o.K; } return n; } }",
        "ref readonly var o = ref item.Component1;")]
    [TestCase("EECS015", "Take it by 'in'",
        "public struct Owned : IComponent, IIndexed<int> { public int K; public readonly int Key => K; } [EcsSystem] public ref struct S { [ForEach] static void A(ref Owned o, ref Clock c) => c.Ticks += o.K; }",
        "static void A(in Owned o, ref Clock c)")]
    [TestCase("EECS015", "Take it as a ReadOnlySpan",
        "public struct Owned : IComponent, IIndexed<int> { public int K; public readonly int Key => K; } [EcsSystem] public ref struct S { [ForEach] static void A(System.Span<Owned> o, ref Clock c) => c.Ticks += o[0].K; }",
        "static void A(System.ReadOnlySpan<Owned> o, ref Clock c)")]
    [TestCase("EECS007", "Make it readonly",
        "[EcsSystem] public ref struct S { private static System.Collections.Generic.List<int> _scratch = new(); public static int Count => _scratch.Count; }",
        "private static readonly System.Collections.Generic.List<int> _scratch = new();")]
    [TestCase("EECS007", "Make it readonly",
        "[EcsSystem] public ref struct S { private static int _limit; static S() { _limit = 3; } public static int Limit => _limit; }",
        "private static readonly int _limit;")]
    [TestCase("EECS080", "Write it as an [EntityMethod] method",
        "public struct Closed : IComponent;\npublic struct Buy : IForEachEntity<P, Q>\n{\n    public int Quantity;\n    public static int WriteMask => 0b01;\n\n    // Sells and closes the shop when it runs out.\n    public void Execute(Entity shop, ref P p, ref Q q)\n    {\n        p.V -= Quantity;\n        if (p.V == 0) shop.Set(new Closed());\n    }\n}\n"
        + "public static class Mailman\n{\n    private static readonly QueryFilter Open = QueryFilter.Create().Without<Closed>();\n\n    public static bool Send(Entity shop, int quantity)\n    {\n        var buy = new Buy { Quantity = quantity };\n        return shop.Run<P, Q, Buy>(ref buy, Open);\n    }\n}",
        "public static class Buy\n{\n    // Sells and closes the shop when it runs out.\n    [EntityMethod, With<Q>, Without<Closed>]\n    static void Run(Entity shop, ref P p, int quantity)\n    {\n        p.V -= quantity;\n        if (p.V == 0) shop.Set(new Closed());\n    }\n}\npublic static class Mailman\n{\n    public static bool Send(Entity shop, int quantity)\n    {\n        return Buy.Run(shop, quantity);\n    }\n}")]
    [TestCase("EECS080", "Write it as an [EntityMethod] method",
        "public struct Read : IForEachEntity<P> { public int Scale; public static int WriteMask => 0; public void Execute(Entity e, ref P p) => System.Console.WriteLine(p.V * Scale); }\n"
        + "public static class U { public static void F(Entity a, Entity b) { var r = new Read { Scale = 2 }; a.Run<P, Read>(ref r); var s = new Read(); b.Run<P, Read>(ref s); } }",
        "static void Run(in P p, int scale) => System.Console.WriteLine(p.V * scale);")]
    [TestCase("EECS081", "Make it static",
        "public static class R { [EntityMethod] void A(ref P p) => p.V++; }",
        "[EntityMethod] static void A(ref P p)")]
    [TestCase("EECS084", "Consume its rows with [Consume]",
        "public struct Hit : IComponent { public int Amount; }\n[EcsSystem] public ref struct S\n{\n    [ForEach]\n    static void A(Entity e, in Hit hit, ref P p)\n    {\n        p.V -= hit.Amount;\n        e.Destroy();\n    }\n}",
        "    [ForEach, Consume]\n    static void A(in Hit hit, ref P p)\n    {\n        p.V -= hit.Amount;\n    }")]
    [TestCase("EECS084", "Consume its rows with [Consume]",
        "public struct Hit : IComponent { public int Amount; }\n[EcsSystem] public ref struct S\n{\n    [ForEach]\n    static void A(Entity e, in Hit hit, ref P p)\n    {\n        if (e.Has<Q>()) p.V = 0;\n        e.Destroy();\n    }\n}",
        "    [ForEach, Consume]\n    static void A(Entity e, in Hit hit, ref P p)\n    {\n        if (e.Has<Q>()) p.V = 0;\n    }")]
    [TestCase("EECS117", "Settle each tile in place with [GaussSeidel]",
        AnalyzerTests.TileParts + "\n[EcsSystem] public ref struct S\n{\n    [ForEach(Parallel = true)]\n    static void A(ref Tile<byte, G> t)\n    {\n"
        + "        t.ExchangeHalo();\n        foreach (var row in t.Rows())\n        {\n            var c = t.At(row);\n            var into = t.Write(row);\n"
        + "            for (int x = 0; x < 4; x++) into[x] = (byte)System.Math.Min(c[x, 0, 0], c[x - 1, 0, 0] + 1);\n        }\n    }\n}",
        "    [ForEach(Parallel = true), GaussSeidel]\n    static void A(ref Tile<byte, G> t)")]
    [TestCase("EECS116", "Step the tile by ref and write its rows with Write(row), deleting this commit (NB stays: other code names it)",                                         // an index at row.Index: the buffer's element through a cast
        AnalyzerTests.TileParts + "\n[EcsSystem] public ref struct Step\n{\n    [ForEach(Parallel = true)]\n    static void A(Tile<byte, G> t, Mut<DynamicBuffer<NB>> next)\n    {\n"
        + "        t.ExchangeHalo();\n        var into = next.Write().AsSpan();\n        foreach (var row in t.Rows()) into[row.Index] = new NB(t[0, 0, row.Z]);\n    }\n}" + "\n[EcsSystem] public ref struct Commit { [ForEach] static void A(in DynamicBuffer<NB> next, Mut<DynamicBuffer<byte>> cells) => next.AsReadOnlySpan().CopyTo(System.Runtime.InteropServices.MemoryMarshal.Cast<byte, NB>(cells.Write().AsSpan())); }",
        "    static void A(ref Tile<byte, G> t)\n    {\n        t.ExchangeHalo();\n        foreach (var row in t.Rows())\n        {\n            var into = System.Runtime.InteropServices.MemoryMarshal.Cast<byte, NB>(t.Write(row));\n            into[0] = new NB(t[0, 0, row.Z]);\n        }\n    }")]
    [TestCase("EECS116", "Step the tile by ref and write its rows with Write(row), deleting this commit and NB",                                                                  // cast to the cells' type, a clear, an index at row.Index + x
        AnalyzerTests.TileParts + "\n[EcsSystem] public ref struct Step\n{\n    [ForEach]\n    static void A(Tile<byte, G> t, Mut<DynamicBuffer<NB>> next)\n    {\n"
        + "        var into = System.Runtime.InteropServices.MemoryMarshal.Cast<NB, byte>(next.Write().AsSpan());\n        into.Clear();\n        t.ExchangeHalo();\n"
        + "        foreach (var row in t.Rows())\n        {\n            var c = t.At(row);\n            for (int x = 0; x < 4; x++) into[row.Index + x] = c[x, 0, 0];\n        }\n    }\n}" + "\n[EcsSystem] public ref struct Commit { [ForEach] static void A(in DynamicBuffer<NB> next, Mut<DynamicBuffer<byte>> cells) => next.AsReadOnlySpan().CopyTo(System.Runtime.InteropServices.MemoryMarshal.Cast<byte, NB>(cells.Write().AsSpan())); }",
        "            var into = t.Write(row);\n            var c = t.At(row);\n            for (int x = 0; x < 4; x++) into[x] = c[x, 0, 0];")]
    [TestCase("EECS116", "Step the tile by ref and write its rows with Write(row), deleting this commit and NB",                                                                  // a ref buffer, a slice at row.Index
        AnalyzerTests.TileParts + "\n[EcsSystem] public ref struct Step\n{\n    [ForEach]\n    static void A(in G g, Tile<byte, G> t, ref DynamicBuffer<NB> next)\n    {\n"
        + "        t.ExchangeHalo();\n        var into = System.Runtime.InteropServices.MemoryMarshal.Cast<NB, byte>(next.AsSpan());\n"
        + "        foreach (var row in t.Rows())\n        {\n            t.Cells.Slice(row.Index, 4).CopyTo(into.Slice(row.Index));\n        }\n    }\n}" + "\n[EcsSystem] public ref struct Commit { [ForEach] static void A(in DynamicBuffer<NB> next, Mut<DynamicBuffer<byte>> cells) => next.AsReadOnlySpan().CopyTo(System.Runtime.InteropServices.MemoryMarshal.Cast<byte, NB>(cells.Write().AsSpan())); }",
        "    static void A(in G g, ref Tile<byte, G> t)\n    {\n        t.ExchangeHalo();\n        foreach (var row in t.Rows())\n        {\n            var into = t.Write(row);\n            t.Cells.Slice(row.Index, 4).CopyTo(into);")]
    [TestCase("EECS116", "Step the tile by ref and write its rows with Write(row), deleting this commit and NB",                                                                  // the statements that add the commit's system go with it
        AnalyzerTests.TileParts + "\n[EcsSystem] public ref struct Step\n{\n    [ForEach]\n    static void A(Tile<byte, G> t, Mut<DynamicBuffer<NB>> next)\n    {\n        var into = System.Runtime.InteropServices.MemoryMarshal.Cast<NB, byte>(next.Write().AsSpan());\n        t.ExchangeHalo();\n        foreach (var row in t.Rows()) into[row.Index] = 0;\n    }\n}" + "\n[EcsSystem] public ref struct Commit { [ForEach] static void A(in DynamicBuffer<NB> next, Mut<DynamicBuffer<byte>> cells) => next.AsReadOnlySpan().CopyTo(System.Runtime.InteropServices.MemoryMarshal.Cast<byte, NB>(cells.Write().AsSpan())); }" + "\npublic static class Setup { public static void Add(World w) { w.AddSystem<Step>(); w.AddSystem<Commit>(); } }",
        "public static class Setup { public static void Add(World w) { w.AddSystem<Step>(); } }")]
    [TestCase("EECS116", "Step the tile by ref and write its rows with Write(row), deleting this commit and NB",                                                                  // a system that holds more keeps it
        AnalyzerTests.TileParts + "\n[EcsSystem] public ref struct Step\n{\n    [ForEach]\n    static void A(Tile<byte, G> t, Mut<DynamicBuffer<NB>> next)\n    {\n        var into = System.Runtime.InteropServices.MemoryMarshal.Cast<NB, byte>(next.Write().AsSpan());\n        t.ExchangeHalo();\n        foreach (var row in t.Rows()) into[row.Index] = 0;\n    }\n}" + "\n[EcsSystem] public ref struct Commit { [ForEach] static void A(in DynamicBuffer<NB> next, Mut<DynamicBuffer<byte>> cells) => next.AsReadOnlySpan().CopyTo(System.Runtime.InteropServices.MemoryMarshal.Cast<byte, NB>(cells.Write().AsSpan())); [ForEach] static void B(ref P p) => p.V++; }",
        "public ref struct Commit { [ForEach] static void B(ref P p) => p.V++; }")]
    [TestCase("EECS116", "Step the tile by ref and write its rows with Write(row), deleting this commit (NB stays: other code names it)",                                         // NB sized where entities are made
        AnalyzerTests.TileParts + "\n[EcsSystem] public ref struct Step\n{\n    [ForEach]\n    static void A(Tile<byte, G> t, Mut<DynamicBuffer<NB>> next)\n    {\n        var into = System.Runtime.InteropServices.MemoryMarshal.Cast<NB, byte>(next.Write().AsSpan());\n        t.ExchangeHalo();\n        foreach (var row in t.Rows()) into[row.Index] = 0;\n    }\n}" + "\n[EcsSystem] public ref struct Commit { [ForEach] static void A(in DynamicBuffer<NB> next, Mut<DynamicBuffer<byte>> cells) => next.AsReadOnlySpan().CopyTo(System.Runtime.InteropServices.MemoryMarshal.Cast<byte, NB>(cells.Write().AsSpan())); }" + "\npublic static class Made { public static void Size(Entity e) => e.GetOrAdd<DynamicBuffer<NB>>().SetCount(16); }",
        "            var into = t.Write(row);\n            into[0] = 0;")]
    [TestCase("EECS116", "Step the tile by ref and write its rows with Write(row) (then delete this commit and the buffer it copies)",                                           // the commit named elsewhere: it stays, EECS121 reports its copy
        AnalyzerTests.TileParts + "\n[EcsSystem] public ref struct Step\n{\n    [ForEach]\n    static void A(Tile<byte, G> t, Mut<DynamicBuffer<NB>> next)\n    {\n        var into = System.Runtime.InteropServices.MemoryMarshal.Cast<NB, byte>(next.Write().AsSpan());\n        t.ExchangeHalo();\n        foreach (var row in t.Rows()) into[row.Index] = 0;\n    }\n}" + "\n[EcsSystem] public ref struct Commit { [ForEach] static void A(in DynamicBuffer<NB> next, Mut<DynamicBuffer<byte>> cells) => next.AsReadOnlySpan().CopyTo(System.Runtime.InteropServices.MemoryMarshal.Cast<byte, NB>(cells.Write().AsSpan())); }" + "\npublic static class Order { public static System.Type Of => typeof(Commit); }",
        "            var into = t.Write(row);\n            into[0] = 0;")]
    [TestCase("EECS116", "Write the cell's next value as H, deleting this commit and NH",                                                                                    // a cell method: its out cell of the cell's own type
        AnalyzerTests.TileParts + "\npublic record struct H(float T);\npublic record struct NH(float T);\n[EcsSystem] public ref struct Step\n{\n    [ForEach]\n    static void A(Cell<H, G> c, out NH next) => next = new NH(c[1, 0, 0].T + c.Value.T);\n}"
        + "\n[EcsSystem] public ref struct Commit { [ForEach] static void A(in DynamicBuffer<NH> next, Mut<DynamicBuffer<H>> cells) => next.AsReadOnlySpan().CopyTo(System.Runtime.InteropServices.MemoryMarshal.Cast<H, NH>(cells.Write().AsSpan())); }",
        "    static void A(Cell<H, G> c, out H next) => next = new H(c[1, 0, 0].T + c.Value.T);")]
    [TestCase("EECS017", "Store its EntityId",
        "public struct Target : IComponent { public Entity Of; }\npublic static class U { public static bool F(Entity e, Entity other) { e.Set(new Target { Of = other }); return e.Read<Target>().Of.Id == other.Id; } }",
        "public struct Target : IComponent { public EntityId Of; }")]
    [TestCase("EECS035", "Remove Slices",
        "[EcsSystem] public ref struct S { [ForEach(Slices = 0)] static void A(ref P p) => p.V++; }",
        "[ForEach] static void A(ref P p)")]
    [TestCase("EECS035", "Remove Slices",
        "[EcsSystem] public ref struct S { [ForEach(Slices = 2), Changed<T>] static void A(in T t, ref P p) => p.V = t.V; }",
        "[ForEach, Changed<T>] static void A")]
    [TestCase("EECS118", "Remove MaxRows",
        "[EcsSystem] public ref struct S { [ForEach(MaxRows = 4, Parallel = true)] static void A(ref P p) => p.V++; }",
        "[ForEach(Parallel = true)] static void A")]
    [TestCase("EECS118", "Remove MaxRows",
        "[EcsSystem] public ref struct S { [ForEach(MaxRows = -1)] static void A(ref P p) => p.V++; }",
        "[ForEach] static void A")]
    [TestCase("EECS024", "Move it into the type as a static method",
        "[EcsSystem] public ref struct S\n{\n    static void OnUpdate(World world)\n    {\n        [ForEach] static void Grow(ref P p) => p.V++;\n    }\n}",
        "    static void OnUpdate(World world)\n    {\n    }\n    [ForEach] static void Grow(ref P p) => p.V++;\n}")]
    [TestCase("EECS024", "Move it into the type as a static method",
        "public static class U { public static void M() { [EntityMethod] void Bump(ref P p, int by) => p.V += by; } }",
        "[EntityMethod] static void Bump(ref P p, int by) => p.V += by;")]
    [TestCase("EECS129", "Take it with GetOrAddClock()",
        "public static class U { public static void F(World w) { w.AddSingleton<Clock>(); w.AddSingleton<Clock>().Ticks = 2; } }",
        "{ w.AddSingleton<Clock>(); w.GetOrAddClock().Ticks = 2; }")]
    [TestCase("EECS129", "Take it with GetOrAddClock()",
        "[EcsSystem] public ref struct S { static void OnUpdate(World world) => world.AddSingleton<Clock>(); }",
        "static void OnUpdate(World world) => world.GetOrAddClock(); }")]
    [TestCase("EECS131", "Clear it at the start of the row",
        "[EcsSystem] public ref struct S { [ForEach] static void A(ref P p, Scratch<System.Collections.Generic.List<int>> s)\n    {\n        var list = s.Value ??= new();\n        for (int i = 0; i < p.V; i++) list.Add(i);\n        p.V = list.Count;\n    }\n}",
        "        var list = s.Value ??= new();\n        list.Clear();\n        for (int i = 0; i < p.V; i++) list.Add(i);\n")]
    [TestCase("EECS131", "Clear it at the start of the row",
        "[EcsSystem] public ref struct S { [ForEach] static void A(ref P p, Scratch<System.Collections.Generic.List<int>> s)\n    {\n        s.Value ??= new();\n        s.Value.Add(p.V);\n        p.V = s.Value.Count;\n    }\n}",
        "        s.Value ??= new();\n        s.Value?.Clear();\n        s.Value.Add(p.V);\n")]
    [TestCase("EECS043", "Implement it explicitly",
        "public readonly record struct Shop(long Id) : IComponent, IIndexed<Shop> { public Shop Key => this; }",
        "{ Shop IIndexed<Shop>.Key => this; }")]
    [TestCase("EECS052", "Create it with the component",
        "public static class U { public static void F(World w) { var e = w.CreateEntity(new P()); e.Set(new Q { V = 1 }); } }",
        "{ var e = w.CreateEntity(new P(), new Q { V = 1 }); }")]
    [TestCase("EECS052", "Create it with the component",
        "public static class U { public static Entity F(World w)\n    {\n        var e = w.CreateEntity<P>(new P());\n        e.SetBoss();\n        return e;\n    }\n}",
        "        var e = w.CreateEntity(new P(), new Boss());\n        return e;\n")]
    [TestCase("EECS052", "Create it with the component",
        "public static class U { public static Entity F(World w, Prefab p) { Entity e = w.Instantiate(p); e.Set(new Q()); return e; } }",
        "{ Entity e = w.Instantiate(p, new Q()); return e; }")]
    [TestCase("EECS027", "Take it as a parameter ('in Q q')",
        "[EcsSystem] public ref struct S { [ForEach] static void A(Entity e, ref P p) => p.V = e.Get<Q>().V; }",
        "static void A(ref P p, in Q q) => p.V = q.V; }")]                                  // the Entity only looked up: it goes
    [TestCase("EECS027", "Take it as a parameter ('in Q q')",
        "[EcsSystem] public ref struct S { [ForEach] static void A(Entity e, ref P p) { p.V = e.Q.V; if (p.V > 0) p.V += e.Read<Q>().V; } }",
        "static void A(ref P p, in Q q) { p.V = q.V; if (p.V > 0) p.V += q.V; } }")]                 // every lookup of the type
    [TestCase("EECS027", "Take it as a parameter ('ref Q q')",
        "[EcsSystem] public ref struct S { [ForEach] static void A(Entity e, in P p) => e.Get<Q>().V = p.V; }",
        "static void A(in P p, ref Q q) => q.V = p.V; }")]
    [TestCase("EECS027", "Take it as a parameter ('in Clock clock')",
        "[EcsSystem] public ref struct S { [ForEach] static void A(ref P p, World w) => p.V = w.Clock.Ticks; }",
        "static void A(ref P p, in Clock clock) => p.V = clock.Ticks; }")]
    [TestCase("EECS027", "Take it as a parameter ('in Clock clock')",
        "[EcsSystem] public ref struct S { [ForEach] static void A(ref P p, World world) => p.V = world.GetSingleton<Clock>().Ticks; }",
        "static void A(ref P p, in Clock clock) => p.V = clock.Ticks; }")]
    [TestCase("EECS027", "Take it as a parameter ('in Q q')",
        "[EcsSystem] public ref struct S { [ForEach] static void A(Entity e, ref P p) { p.V = e.Get<Q>().V; if (p.V < 0) e.Destroy(); } }",
        "static void A(Entity e, ref P p, in Q q) { p.V = q.V; if (p.V < 0) e.Destroy(); } }")]                       // the Entity used otherwise: it stays
    [TestCase("EECS027", "Use parameter 'q'",
        "[EcsSystem] public ref struct S { [ForEach] static void A(Entity e, ref P p, in Q q) => p.V = e.Read<Q>().V + q.V; }",
        "static void A(ref P p, in Q q) => p.V = q.V + q.V; }")]
    [TestCase("EECS054", "Remove ChunkSize",
        "[EcsSystem] public ref struct S { [ForEach(ChunkSize = 64)] static void A(ref P p) => p.V++; }",
        "[ForEach] static void A(ref P p)")]
    [TestCase("EECS054", "Remove ChunkSize",
        "[EcsSystem] public ref struct S { [ForEach(Parallel = true, ChunkSize = -1)] static void A(ref P p) => p.V++; }",
        "[ForEach(Parallel = true)] static void A(ref P p)")]
    [TestCase("EECS061", "Run it on one thread",
        "public struct Sum : IForEach<P>, INoStructuralChanges { public int Total; public void Execute(ref P p) => Total += p.V; }\n"
        + "public static class U { public static int F(World w) { var s = new Sum(); w.ForEachParallel<P, Sum>(ref s, QueryFilter.Create().Without<Q>()); return s.Total; } }",
        "w.ForEach<P, Sum>(ref s, QueryFilter.Create().Without<Q>());")]
    [TestCase("EECS061", "Run it on one thread",
        "public struct Sum : IForEachBatch<P>, INoStructuralChanges { public int Total; public void Execute(EntitySpan e, System.Span<P> p) => Total += p.Length; }\n"
        + "public static class U { public static int F(World w) { var s = new Sum(); w.ForEachBatchParallel<P, Sum>(ref s); return s.Total; } }",
        "w.ForEachBatch<P, Sum>(ref s);")]
    [TestCase("EECS061", "Run it on one thread",
        "public struct Sum : IForEach<P>, INoStructuralChanges { public int Total; public void Execute(ref P p) => Total += p.V; public static bool Merges => false; public static void Merge<TSelf>(ref TSelf job, in TSelf chunk) where TSelf : struct { } }\n"
        + "public static class U { public static int F(World w) { var s = new Sum(); w.ForEachParallel<P, Sum>(ref s); return s.Total; } }",
        "w.ForEach<P, Sum>(ref s);")]
    [TestCase("EECS071", "Draw from EntityRandom",
        "[EcsSystem] public ref struct S { [ForEach(Parallel = true)] static void A(ref P p) => p.V = System.Random.Shared.Next(1, 7); }",
        "static void A(ref P p, Entity entity, in EntityRandom random) => p.V = random.Range(entity.Id, 0, 1, 7); }")]
    [TestCase("EECS071", "Draw from EntityRandom",
        "[EcsSystem] public ref struct S { [ForEach] static void A(ref Q q, Entity e, in EntityRandom r) => q.V = r.Range(e.Id, 0, 0, 9) + (System.Random.Shared.NextSingle() < 0.5f ? 1 : 0); }",
        "q.V = r.Range(e.Id, 0, 0, 9) + (r.Float(e.Id, 1) < 0.5f ? 1 : 0); }")]
    [TestCase("EECS088", "Give it a stream of its own",
        "[EcsSystem] public ref struct S { [ForEach] static void A(ref P p, Entity e, in EntityRandom r) => p.V = r.Range(e.Id, 0, 1, 7) + r.Range(e.Id, 0, 1, 7) * r.Range(e.Id, 1, 1, 7); }",
        "p.V = r.Range(e.Id, 0, 1, 7) + r.Range(e.Id, 2, 1, 7) * r.Range(e.Id, 1, 1, 7); }")]   // the next stream no draw uses
    [TestCase("EECS062", "Make it partial",
        "public static class Outer { internal class Mid { public struct Census : ISingletonComponent { [Sum] public int Alive; } } }",
        "public static partial class Outer { internal partial class Mid { public partial struct Census")]
    [TestCase("EECS062", "Make it partial",
        "class Outer\n{\n    [System.Serializable]\n    struct Census : ISingletonComponent { [Sum] public int Alive; }\n}",
        "partial class Outer\n{\n    [System.Serializable]\n    partial struct Census")]
    [TestCase("EECS065", "Declare it with attributes",
        "public struct C : ISingletonComponent, IReduction<C> { public int N; public float L; public static C Identity => new C { L = float.MaxValue }; public static C Combine(C a, C b) => new C { N = a.N + b.N, L = System.Math.Min(a.L, b.L) }; }",
        "public partial struct C : ISingletonComponent { [Sum] public int N; [Min] public float L; }")]
    [TestCase("EECS065", "Declare it with attributes",
        "public record struct C(int N, long M) : ISingletonComponent, IReduction<C>\n{\n    public static C Identity => new C { M = long.MinValue };\n\n    public static C Combine(C a, C b) => new C { N = a.N + b.N, M = System.Math.Max(a.M, b.M) };\n}",
        "public partial record struct C([Sum] int N, [Max] long M) : ISingletonComponent\n{\n}")]
    [TestCase("EECS065", "Declare it with attributes",                                                                     // a row kept by its key
        "public struct C : ISingletonComponent, IReduction<C> { public EntityId Id; public int H; public static C Identity => new C { H = int.MaxValue }; public static C Combine(C a, C b) => b.H < a.H ? b : a; }",
        "public partial struct C : ISingletonComponent { public EntityId Id; [MinBy] public int H; }")]
    [TestCase("EECS065", "Declare it with attributes",
        "public record struct C(EntityId Id, float W) : ISingletonComponent, IReduction<C>\n{\n    public static C Identity => new(EntityId.Null, float.NegativeInfinity);\n\n    public static C Combine(C a, C b) => b.W > a.W ? b : a;\n}",
        "public partial record struct C(EntityId Id, [MaxBy] float W) : ISingletonComponent\n{\n}")]
    [TestCase("EECS125", "Declare it with [Tile]",
        "public record struct Tp(int X, int Z);\npublic record struct Plate([LookupKey] Tp Pos) : IComponent, ITile<Tp>\n{\n    static int ITileShape.Width => 16;\n    static int ITileShape.Depth => 8;\n    static Tp ITile<Tp>.Beside(Tp k, TileFaces f) => f switch { TileFaces.North => k with { Z = k.Z - 1 }, TileFaces.South => k with { Z = k.Z + 1 }, TileFaces.West => k with { X = k.X - 1 }, TileFaces.East => k with { X = k.X + 1 }, _ => k };\n}",
        "[Tile(Width = 16, Depth = 8)]\npublic partial record struct Plate([LookupKey] Tp Pos) : IComponent\n{\n}")]
    [TestCase("EECS125", "Declare it with [Tile]",                                                                         // a torus keeps its Beside
        "public record struct Tp(int X, int Z);\npublic record struct Plate([LookupKey] Tp Pos) : IComponent, ITile<Tp>\n{\n    static int ITileShape.Width => 4;\n    static int ITileShape.Depth => 4;\n    static Tp ITile<Tp>.Beside(Tp k, TileFaces f) => new((k.X + 1) % 4, k.Z);\n}",
        "[Tile(Width = 4, Depth = 4)]\npublic partial record struct Plate([LookupKey] Tp Pos) : IComponent\n{\n    static Tp ITile<Tp>.Beside(")]
    [TestCase("EECS125", "Remove Beside: the generator infers it",
        "public record struct Tp(int X, int Z);\n[Tile(Width = 4, Depth = 4)]\npublic partial record struct Plate([LookupKey] Tp Pos) : IComponent\n{\n    static Tp ITile<Tp>.Beside(Tp k, TileFaces f) => f switch { TileFaces.North => k with { Z = k.Z - 1 }, TileFaces.South => k with { Z = k.Z + 1 }, TileFaces.West => k with { X = k.X - 1 }, TileFaces.East => k with { X = k.X + 1 }, _ => k };\n}",
        "public partial record struct Plate([LookupKey] Tp Pos) : IComponent\n{\n}")]
    [TestCase("EECS127", "Declare it with SlotsPerAxis = 64",
        "public record struct Tp(int X, int Z);\npublic partial record struct C([UniqueKey] Tp Pos) : IComponent, IDirectMapped<Tp>\n{\n    public static int Slots => 4096;\n    public static int SlotOf(Tp p) => (p.Z & 63) * 64 + (p.X & 63);\n}",
        "public partial record struct C([UniqueKey(SlotsPerAxis = 64)] Tp Pos) : IComponent\n{\n}")]
    [TestCase("EECS066", "Fix the Identity",
        "public struct C : ISingletonComponent, IReduction<C> { public float L; public int First; public static C Identity => default; public static C Combine(C a, C b) => new C { L = System.MathF.Min(a.L, b.L), First = a.First < 0 ? b.First : a.First }; }",
        "public static C Identity => new C { L = float.PositiveInfinity };")]
    [TestCase("EECS066", "Fix the Identity",
        "public struct C : ISingletonComponent, IReduction<C> { public int Lo, Hi, First; public static C Identity => new C { Lo = int.MaxValue, First = -1 }; public static C Combine(C a, C b) => new C { Lo = System.Math.Min(a.Lo, b.Lo), Hi = System.Math.Max(a.Hi, b.Hi), First = a.First < 0 ? b.First : a.First }; }",
        "public static C Identity => new C { Lo = int.MaxValue, Hi = int.MinValue, First = -1 };")]
    [TestCase("EECS066", "Declare it with attributes",
        "public struct C : ISingletonComponent, IReduction<C> { public int Lo; public static C Identity => default; public static C Combine(C a, C b) => new C { Lo = System.Math.Min(a.Lo, b.Lo) }; }",
        "public partial struct C : ISingletonComponent { [Min] public int Lo; }")]
    [TestCase("EECS067", "Declare it with [LookupKey]",
        "public struct M : IComponent, IIndexed<int> { public int BlocksDug; public int Key => BlocksDug; }",
        "public partial struct M : IComponent { [LookupKey] public int BlocksDug; }")]
    [TestCase("EECS067", "Declare it with [UniqueKey]",
        "public record struct A(int Id) : IComponent, IUniqueIndexed<int> { readonly int IIndexed<int>.Key => Id; }",
        "public partial record struct A([UniqueKey] int Id) : IComponent { }")]
    [TestCase("EECS067", "Declare it with [LookupKey]",
        "namespace N\n{\n    public readonly struct Tile : IComponent, IIndexed<Tile>, System.IEquatable<Tile>\n    {\n        public readonly int X;\n        Tile IIndexed<Tile>.Key => this;\n        public bool Equals(Tile o) => X == o.X;\n    }\n}",
        "namespace N\n{\n    [LookupKey]\n    public readonly partial struct Tile : IComponent, System.IEquatable<Tile>\n    {\n        public readonly int X;\n        public bool Equals(Tile o) => X == o.X;\n    }\n}")]
    [TestCase("EECS067", "Declare it with [UniqueKey]",
        "public struct D : IComponent, IDirectMapped<int> { public int Cell; public int Key { get => Cell; } public static int Slots => 8; public static int SlotOf(int key) => key; }",
        "public partial struct D : IComponent, IDirectMapped<int> { [UniqueKey] public int Cell; public static int Slots")]  // IDirectMapped stays
    [TestCase("EECS067", "Declare it with [Group]",
        "public struct Z : IComponent, IGroup { public int Zone; public int Group => Zone; }",
        "public partial struct Z : IComponent { [Group] public int Zone; }")]
    [TestCase("EECS067", "Declare it with [Group]",
        "public enum E { A, B }\npublic record struct Z(E Biome, int Hp) : IComponent, EasyEcs.IGroup { readonly int IGroup.Group => (int)this.Biome; }",
        "public partial record struct Z([Group] E Biome, int Hp) : IComponent { }")]
    [TestCase("EECS043", "Declare it with [LookupKey]",
        "public readonly record struct Shop(long Id) : IComponent, IIndexed<Shop> { public Shop Key => this; }",
        "[LookupKey]\npublic readonly partial record struct Shop(long Id) : IComponent { }")]
    [TestCase("EECS069", "Mark it [NinoType]",
        "namespace Nino.Core { public sealed class NinoTypeAttribute : System.Attribute; }\npublic struct Name : IComponent { public string Text; }", // Nino's attribute, as its package declares it
        "[Nino.Core.NinoType]\npublic partial struct Name : IComponent { public string Text; }")]
    [TestCase("EECS069", "Mark it [NotSaved]",
        "namespace N\n{\n    public record struct Wire(object Socket) : IComponent;\n}",
        "namespace N\n{\n    [NotSaved]\n    public record struct Wire(object Socket) : IComponent;\n}")]
    [TestCase("EECS074", "Make it a ref struct",
        "[EcsSystem] public struct S { [ForEach] static void A(ref P p) => p.V++; }",
        "[EcsSystem] public ref struct S {")]
    [TestCase("EECS074", "Make it a ref struct",
        "[EcsSystem] public partial struct S { [ForEach] static void A(ref P p) => p.V++; }",
        "[EcsSystem] public ref partial struct S {")]
    [TestCase("EECS075", "Make it static",
        "[EcsSystem] public ref struct S { [ForEach] void A(ref P p) => p.V++; }",
        "[ForEach] static void A(ref P p) => p.V++;")]
    [TestCase("EECS075", "Make it static",
        "[EcsSystem] public ref struct S { void OnUpdate(World world) => world.GetSingleton<Clock>().Ticks++; }",
        "static void OnUpdate(World world)")]
    [TestCase("EECS095", "Pass dt, n before a static lambda",
        "public static class U { public static void F(World w, float dt) { int n = 2; w.ForEach((ref P p, in Q q) => p.V += (int)(q.V * dt) + n); } }",
        "w.ForEach(dt, n, static (ref P p, in Q q, float dt, int n) => p.V += (int)(q.V * dt) + n);")]
    [TestCase("EECS095", "Pass n before a static lambda",
        "public static class U { public static void F(World w, int n) => w.ForEach([Without<Q>] (ref P p) => p.V += n); }",
        "w.ForEach(n, [Without<Q>] static (ref P p, int n) => p.V += n);")]
    [TestCase("EECS095", "Pass n before a static lambda",
        "public static class U { public static void F(EntityList l, int n) => l.ForEach((ref P p) => p.V += n); }",
        "l.ForEach(n, static (ref P p, int n) => p.V += n);")]                                                                // over a list
    [TestCase("EECS096", "Make it internal, so the body is copied",
        "public static class U { private static int Step = 2; public static void F(World w) => w.ForEach(static (ref P p) => p.V += Step); }",
        "internal static int Step = 2;")]
    [TestCase("EECS096", "Make it internal, so the body is copied",
        "public static class U { static int Step() => 2; public static void F(World w) => w.ForEach(static (ref P p) => p.V += Step()); }",
        "internal static int Step() => 2;")]
    [TestCase("EECS053", "Take it as a Mut<T>",
        "[EcsSystem] public ref struct S { [ForEach] static void A(ref T t, in P p) { if (p.V > 0) t.V = p.V; } }",
        "static void A(Mut<T> t, in P p) { if (p.V > 0) t.Write().V = p.V; } }")]
    [TestCase("EECS053", "Take it as a Mut<T>",
        "[EcsSystem] public ref struct S { [ForEach] static void A(ref T t, in P p) { if (p.V > t.V) t.V = p.V; } }",
        "static void A(Mut<T> t, in P p) { if (p.V > t.Value.V) t.Write().V = p.V; } }")]                              // a read: Value
    [TestCase("EECS053", "Take it as a Mut<T>",
        "public static class H { [EntityMethod] static void A(ref T t, int v) { if (v > 0) t.V = v; } }",
        "static void A(Mut<T> t, int v) { if (v > 0) t.Write().V = v; } }")]                                            // [EntityMethod]
    [TestCase("EECS053", "Take it as a Mut<T>",
        "public static class Inc { public static void By(ref int v) => v++; } [EcsSystem] public ref struct S { [ForEach] static void A(ref T t, in P p) { if (p.V > 0) Inc.By(ref t.V); } }",
        "static void A(Mut<T> t, in P p) { if (p.V > 0) Inc.By(ref t.Write().V); } }")]                                // passed by ref
    [TestCase("EECS101", "Take 'PQ pQ' as a parameter",
        "[View] public ref struct PQ { public ref P P; public ref readonly Q Q; public void Add() => P.V += Q.V; }\n"
        + "[EcsSystem] public ref struct S { [ForEach] static void A(ref P p, in T t, in Q q) { var v = new PQ { P = ref p, Q = ref q }; v.Add(); p.V += t.V + q.V; } }",
        "static void A(PQ pQ, in T t) { var v = pQ; v.Add(); pQ.P.V += t.V + pQ.Q.V; }")]
    [TestCase("EECS101", "Use e.AsPQ()",
        "[View] public ref struct PQ { public ref P P; public ref readonly Q Q; public void Add() => P.V += Q.V; }\n"
        + "public static class U { public static void F(Entity e) { var v = new PQ { P = ref e.Get<P>(), Q = ref e.Read<Q>() }; v.Add(); } }",
        "var v = e.AsPQ();")]
    [TestCase("EECS086", "Take it as a Reduce<Tot> and declare Tot [Accumulate]",                                          // a total
        "public partial struct Tot : ISingletonComponent { [Sum] public long N; }\n[EcsSystem] public ref struct S { [ForEach] static void A(in P p, ref Tot t) => t.N += p.V; }",
        "[Accumulate]\npublic partial struct Tot : ISingletonComponent { [Sum] public long N; }\n[EcsSystem] public ref struct S { [ForEach] static void A(in P p, ref Reduce<Tot> t) => t.Value.N += p.V; }")]
    [TestCase("EECS086", "Take it as a Reduce<Tot> and declare Tot [Accumulate]",                                          // into its attribute list
        "[Sum] public partial struct Tot : ISingletonComponent { public long N; }\n[EcsSystem] public ref struct S { [ForEach] static void A(in P p, ref Tot t) => t.N += p.V; }",
        "[Accumulate, Sum] public partial struct Tot : ISingletonComponent { public long N; }\n[EcsSystem] public ref struct S { [ForEach] static void A(in P p, ref Reduce<Tot> t) => t.Value.N += p.V; }")]
    [TestCase("EECS086", "Take it as a Reduce<Tot>",                                                                         // already [Accumulate]
        "[Accumulate] public struct Tot : ISingletonComponent, IReduction<Tot> { public long N; public static Tot Identity => default; public static Tot Combine(Tot a, Tot b) => new() { N = a.N + b.N }; }\n"
        + "[EcsSystem] public ref struct S { [ForEach] static void A(in P p, ref Tot t) => t.N += p.V; }",
        "static void A(in P p, ref Reduce<Tot> t) => t.Value.N += p.V; }")]
    [TestCase("EECS086", "Take it as a Reduce<Tot> and declare Tot [Accumulate, Sum]",                                      // a plain struct of numbers
        "public struct Tot : ISingletonComponent { public long N; }\n[EcsSystem] public ref struct S { [ForEach] static void A(in P p, ref Tot t) => t.N += p.V; }",
        "[Accumulate, Sum]\npublic partial struct Tot : ISingletonComponent { public long N; }\n[EcsSystem] public ref struct S { [ForEach] static void A(in P p, ref Reduce<Tot> t) => t.Value.N += p.V; }")]
    [TestCase("EECS086", "Take it as a Reduce<Hi> and declare Hi [Accumulate, Sum]",                                       // the other operations on their fields
        "public struct Hi : ISingletonComponent { public int Count; public int Top; }\n[EcsSystem] public ref struct S { [ForEach] static void A(in P p, ref Hi h) { h.Count++; h.Top = System.Math.Max(h.Top, p.V); } }",
        "[Accumulate, Sum]\npublic partial struct Hi : ISingletonComponent { public int Count; [Max] public int Top; }")]
    [TestCase("EECS086", "Take it as a Reduce<Hi> and declare Hi [Accumulate, Sum]",                                       // a positional record: on its parameters
        "public record struct Hi(int Count, int Top) : ISingletonComponent;\n[EcsSystem] public ref struct S { [ForEach] static void A(in P p, ref Hi h) { h.Count++; if (p.V > h.Top) h.Top = p.V; } }",
        "[Accumulate, Sum]\npublic partial record struct Hi(int Count, [Max] int Top) : ISingletonComponent;")]
    [TestCase("EECS119", "Run the rows in a [ForEach(MaxRows = N)] method",                                      // a guard, a filter field, a declaration, continue, the id
        "[EcsSystem] public ref struct SaveSystem\n{\n    static void OnUpdate(World world)\n    {\n        if (!world.Any<Boss>()) return;\n"
        + "        System.Span<EntityId> ids = stackalloc EntityId[4];\n        int count = world.CollectIds<P>(ids, Marked);\n        var limit = 3;\n"
        + "        foreach (var id in ids[..count])\n        {\n            var e = world.GetEntity(id);\n            if (id.Index > limit) continue;\n"
        + "            world.CreateEntity(new Q { V = id.Index });\n            e.Remove<Boss>();\n        }\n    }\n\n"
        + "    static readonly QueryFilter Marked = QueryFilter.Create().With<Boss>();\n}",
        "{\n    [ForEach(MaxRows = 4), With<P>, With<Boss>]\n    static void Save(Entity e, World world)\n    {\n        var limit = 3;\n"
        + "        if (e.Id.Index > limit) return;\n        world.CreateEntity(new Q { V = e.Id.Index });\n        e.Remove<Boss>();\n    }\n}")]
    [TestCase("EECS119", "Run the rows in a [ForEach(MaxRows = N)] method",                                      // no filter, the World alone
        "[EcsSystem] public ref struct Spawner\n{\n    static void OnUpdate(World world)\n    {\n        System.Span<EntityId> ids = stackalloc EntityId[8];\n"
        + "        int count = world.CollectIds<Boss>(ids);\n        if (count == 0) return;\n        foreach (var id in ids[..count])\n        {\n"
        + "            var e = world.GetEntity(id);\n            world.CreateEntity(new Q());\n        }\n    }\n}",
        "{\n    [ForEach(MaxRows = 8), With<Boss>]\n    static void Run(World world)\n    {\n        world.CreateEntity(new Q());\n    }\n}")]
    [TestCase("EECS109", "Handle each record in a [Drain] method",                                                 // a block
        "public record struct Rec(int V); public struct Tot : ISingletonComponent { public long N; }\n[EcsSystem] public ref struct S\n{\n    static void OnUpdate(World world)\n    {\n"
        + "        ref var tot = ref world.GetOrAddSingleton<Tot>();\n        ref var records = ref world.GetOrAddSingleton<Emitted<Rec>>().Items;\n"
        + "        foreach (ref readonly var record in records.AsReadOnlySpan())\n        {\n            if (record.V > 0)\n                tot.N += record.V;\n        }\n        records.Clear();\n    }\n}",
        "{\n    [Drain]\n    static void Handle(in Rec record, ref Tot tot)\n    {\n        if (record.V > 0)\n            tot.N += record.V;\n    }\n}")]
    [TestCase("EECS109", "Handle each record in a [Drain] method",                                                 // one statement, the World
        "public record struct Rec(EntityId Id); \n[EcsSystem] public ref struct S\n{\n    static void OnUpdate(World world)\n    {\n"
        + "        ref var records = ref world.GetSingleton<Emitted<Rec>>().Items;\n        foreach (var r in records)\n            world.GetEntity(r.Id).Destroy();\n        records.Clear();\n    }\n}",
        "{\n    [Drain]\n    static void Handle(in Rec r, World world) => world.GetEntity(r.Id).Destroy();\n}")]
    [TestCase("EECS025", "Make it 'ref readonly'",                                                                           // a view's field nothing writes
        "[View] internal ref struct V { public ref P P; } [EcsSystem] public ref struct S { [ForEach] static void A(V v, ref Q q) => q.V = v.P.V; }",
        "[View] internal ref struct V { public ref readonly P P; }")]
    [TestCase("EECS025", "Take it by 'in'",                                                                                  // a lambda pass's parameter
        "public static class Run { public static void F(World world) => world.ForEach(static (ref P p, ref Q q) => q.V = p.V); }",
        "world.ForEach(static (in P p, ref Q q) => q.V = p.V);")]
    [TestCase("EECS107", "Make it a pair method",                                                                          // ids of a singleton, the self skip
        AnalyzerTests.PairParts + "\npublic struct Hood : ISingletonComponent { public EntityId[] Ids; }\n"
        + "[EcsSystem] public ref struct S { [ForEach] static void A(Entity self, in Spot p, ref Near n, in Hood g, Lookup<Spot> spots) { "
        + "foreach (var id in g.Ids) { if (id == self.Id) continue; ref readonly var q = ref spots.Read(id); float dx = p.X - q.X, dy = p.Y - q.Y; "
        + "if (dx * dx + dy * dy >= 1) continue; n.Value++; } } }",
        "static void A(Entity self, in Spot p, ref Near n, [Neighbor] in Spot q, [Neighbor] Entity other) {\n    float dx = p.X - q.X, dy = p.Y - q.Y; if (dx * dx + dy * dy >= 1 || other.Id == self.Id) return; n.Value++;\n}")]
    [TestCase("EECS107", "Make it a pair method",                                                                          // a grid of cells, two lookups
        AnalyzerTests.PairParts + "\npublic struct Grid : ISingletonComponent { public int Side; public int[] Start; public EntityId[] Ids; }\n"
        + "[EcsSystem] public ref struct S\n{\n    [ForEach]\n    static void A(in Spot p, in Drift v, ref Shove push, in Grid grid, Lookup<Spot> spots, Lookup<Drift> drifts)\n    {\n"
        + "        int cx = (int)p.X, cy = (int)p.Y, side = grid.Side;\n"
        + "        for (int y = System.Math.Max(cy - 1, 0); y <= System.Math.Min(cy + 1, side - 1); y++)\n"
        + "        for (int x = System.Math.Max(cx - 1, 0); x <= System.Math.Min(cx + 1, side - 1); x++)\n        {\n"
        + "            int c = y * side + x;\n            for (int k = grid.Start[c]; k < grid.Start[c + 1]; k++)\n            {\n"
        + "                var id = grid.Ids[k];\n                ref readonly var q = ref spots.Read(id);\n"
        + "                float dx = p.X - q.X, dy = p.Y - q.Y, d2 = dx * dx + dy * dy;\n                if (d2 >= 1f || d2 == 0)\n                    continue;\n"
        + "                // the neighbor's drift, only for the near ones\n                ref readonly var u = ref drifts.Read(id);\n"
        + "                push.X += (1f - d2) * (dx + 0.5f * (u.X - v.X));\n                push.Y += (1f - d2) * (dy + 0.5f * (u.Y - v.Y));\n"
        + "            }\n        }\n    }\n}",
        "    static void A(in Spot p, in Drift v, ref Shove push, [Neighbor] in Spot q, [Neighbor] in Drift u)\n    {\n"
        + "        float dx = p.X - q.X, dy = p.Y - q.Y, d2 = dx * dx + dy * dy;\n        if (d2 >= 1f || d2 == 0)\n            return;\n"
        + "        push.X += (1f - d2) * (dx + 0.5f * (u.X - v.X));\n        push.Y += (1f - d2) * (dy + 0.5f * (u.Y - v.Y));\n    }")]
    [TestCase("EECS107", "Make it a pair method",                                                                          // reads inline, the id kept, a cutoff per row
        AnalyzerTests.PairParts + "\npublic struct Hood : ISingletonComponent { public EntityId[] Ids; }\npublic record struct Prey(EntityId Id, float D2) : IComponent;\n"
        + "[EcsSystem] public ref struct S { [ForEach] static void A(in Spot p, in Sight s, ref Prey prey, in Hood g, Lookup<Spot> spots) { "
        + "foreach (var id in g.Ids) { float dx = p.X - spots.Read(id).X, dy = p.Y - spots.Read(id).Y, d2 = dx * dx + dy * dy; "
        + "if (d2 >= s.Range * s.Range || d2 >= prey.D2) continue; prey = new Prey(id, d2); } } }",
        "static void A(in Spot p, in Sight s, ref Prey prey, [Neighbor] in Spot spot, [Neighbor] Entity other) {\n    float dx = p.X - spot.X, dy = p.Y - spot.Y, d2 = dx * dx + dy * dy; if (d2 >= s.Range * s.Range || d2 >= prey.D2) return; prey = new Prey(other.Id, d2);\n}")]
    [TestCase("EECS107", "Make it a pair method",                                                                          // a walk of a query, the self skip, an unread component
        AnalyzerTests.PairParts + "\n[EcsSystem] public ref struct S { [ForEach] static void A(Entity self, in Spot p, ref Near n, World world) { "
        + "foreach (var o in world.Read<Spot, Drift>()) { if (o.Entity.Id == self.Id) continue; float dx = p.X - o.Component1.X, dy = p.Y - o.Component1.Y; "
        + "if (dx * dx + dy * dy >= 1) continue; n.Value += o.Entity.Id.Index; } } }",
        "static void A(Entity self, in Spot p, ref Near n, [Neighbor] in Spot spot, [Neighbor] in Drift drift, [Neighbor] Entity other) {\n    float dx = p.X - spot.X, dy = p.Y - spot.Y; if (dx * dx + dy * dy >= 1 || other.Id == self.Id) return; n.Value += other.Id.Index;\n}")]
    [TestCase("EECS107", "Make it a pair method",                                                                          // a half walk writing both sides: each unordered pair once
        AnalyzerTests.PairParts + "\n[EcsSystem] public ref struct S { [ForEach] static void A(Entity self, in Spot p, ref Drift f, World world) { "
        + "foreach (var o in world.Query<Spot, Drift>()) { if (o.Entity.Id.Index <= self.Id.Index) continue; float dx = p.X - o.Component1.X; "
        + "if (dx * dx >= 1) continue; f.X += dx; o.Component2.X -= dx; } } }",
        "static void A(in Spot p, ref Drift f, [Neighbor] in Spot spot, [Neighbor] ref Drift drift) {\n    float dx = p.X - spot.X; if (dx * dx >= 1) return; f.X += dx; drift.X -= dx;\n}")]
    [TestCase("EECS133", "Write the job as a lambda pass",                                                                 // the job's field read as a value
        "public struct Scale : IForSpan<float> { public float By; public void Execute(int start, System.Span<float> items) { foreach (ref float x in items) x *= By; } }\n"
        + "public static class U { public static void F(World w, ref DynamicBuffer<float> b, float k)\n    {\n        var j = new Scale { By = k };\n        w.ParallelFor(ref b, ref j);\n    }\n}",
        "    {\n        w.ParallelFor(ref b, k, static (ref float x, float by) => { x *= by; });\n    }")]
    public async Task FixesTheDiagnostic(string id, string title, string source, string expected) =>
        await AssertFixes(id, title, Document(Data + source, generate: string.CompareOrdinal(id, "EECS025") >= 0), expected);

    // EECS134 where 'static' or 'internal' settles it (a project referencing EasyEcs.Native).
    [TestCase("Make it static", "public class G { [EasyEcs.Native.ExportWorld] World Make() => new World(); }", "[EasyEcs.Native.ExportWorld] static World Make()")]
    [TestCase("Make it internal", "public struct G { [EasyEcs.Native.ExportWorld] static World Make() => new World(); }",
        "[EasyEcs.Native.ExportWorld] internal static World Make()")]
    [TestCase("Make it internal", "public struct G { [EasyEcs.Native.ExportWorld] private static World Make() => new World(); }",
        "[EasyEcs.Native.ExportWorld] internal static World Make()")]
    public async Task FixesAnExportWorld(string title, string source, string expected) =>
        await AssertFixes("EECS134", title, Document(Data + source, generate: true, reference: NativeGeneratorTests.Native), expected);

    [TestCase("public class G { int _n; [EasyEcs.Native.ExportWorld] World Make() => new World(); int N() => _n; void F() => Make(); }")] // a caller
    [TestCase("public class G { int _n; [EasyEcs.Native.ExportWorld] World Make() { _n++; return new World(); } }")]                     // its instance
    [TestCase("public class O { private struct G { [EasyEcs.Native.ExportWorld] static World Make() => new World(); } }")]               // the struct is private
    [TestCase("public static class G { [EasyEcs.Native.ExportWorld] static World Make(int n) => new World(); }")]                       // parameters
    public async Task OffersNoExportWorldFixThatDoesNotSettleIt(string source)
    {
        var document = Document(Data + source, reference: NativeGeneratorTests.Native);
        var found = (await Analyze(document)).Where(d => d.Id == "EECS134").ToArray();
        Assert.That(found, Has.Length.EqualTo(1), "the case reports EECS134");
        var actions = new List<CodeAction>();
        await Register(new CodeFixContext(document, found[0], (a, _) => actions.Add(a), CancellationToken.None));
        Assert.That(actions, Is.Empty);
    }

    // As an IDE does: a diagnostic whose id the provider does not list is never handed to it.
    private static Task Register(CodeFixContext context)
    {
        var provider = new EasyEcsCodeFixes();
        Assert.That(provider.FixableDiagnosticIds, Is.SupersetOf(context.Diagnostics.Select(d => d.Id)), "the ids the provider lists");
        return provider.RegisterCodeFixesAsync(context);
    }

    private static async Task AssertFixes(string id, string title, Document document, string expected)
    {
        var diagnostic = (await Analyze(document)).First(d => d.Id == id && d.Location.SourceSpan.Start >= Data.Length); // not one of Data's

        var actions = new List<CodeAction>();
        var context = new CodeFixContext(document, diagnostic, (action, _) => actions.Add(action), CancellationToken.None);
        await Register(context);
        var action = actions.SingleOrDefault(a => a.Title == title);
        Assert.That(action, Is.Not.Null, string.Join(", ", actions.Select(a => a.Title)));

        var operation = (await action!.GetOperationsAsync(CancellationToken.None)).OfType<ApplyChangesOperation>().Single();
        var fixedDocument = operation.ChangedSolution.GetDocument(document.Id)!;
        var text = (await fixedDocument.GetTextAsync()).ToString();
        Assert.That(text, Does.Contain(expected));
        Assert.That((await Analyze(fixedDocument)).Where(d => d.Id == id && d.Location.SourceSpan.Start >= Data.Length), Is.Empty, text);
        var errors = (await fixedDocument.Project.GetCompilationAsync())!.GetDiagnostics().Where(d => d.Severity == DiagnosticSeverity.Error);
        Assert.That(errors, Is.Empty, text);
        await AssertNoNewDiagnostic(document, fixedDocument, text, id);
        Assert.That(await Offered(fixedDocument, id), Has.None.EqualTo(title), "the fix again: " + text); // idempotent
    }

    // EECS116's fix deletes the commit and the buffer's element type it no longer needs, in the other documents too.
    [Test]
    public async Task TheStepFixDeletesTheCommitAndItsBufferInEveryDocument()
    {
        var document = Document(Data + AnalyzerTests.TileParts + "\n[EcsSystem] public ref struct Step { [ForEach] static void A(Tile<byte, G> t, Mut<DynamicBuffer<NB>> next) { var into = System.Runtime.InteropServices.MemoryMarshal.Cast<NB, byte>(next.Write().AsSpan()); t.ExchangeHalo(); foreach (var row in t.Rows()) into[row.Index] = 0; } }", generate: true);
        document = document.Project.AddDocument("Commit.cs", "using EasyEcs;\n[EcsSystem] public ref struct Commit { [ForEach] static void A(in DynamicBuffer<NB> next, Mut<DynamicBuffer<byte>> cells) => next.AsReadOnlySpan().CopyTo(System.Runtime.InteropServices.MemoryMarshal.Cast<byte, NB>(cells.Write().AsSpan())); }\n"
            + "public static class Setup { public static void Add(World w) { w.AddSystem<Step>(); w.AddSystem<Commit>(); } }").Project.GetDocument(document.Id)!;
        var diagnostic = (await Analyze(document)).Single(d => d.Id == "EECS116");
        var actions = new List<CodeAction>();
        await Register(new CodeFixContext(document.Project.Solution.GetDocument(diagnostic.Location.SourceTree)!, diagnostic, (a, _) => actions.Add(a), CancellationToken.None));
        Assert.That(actions.Select(a => a.Title), Is.EqualTo(new[] { "Step the tile by ref and write its rows with Write(row), deleting this commit and NB" }));
        var solution = (await actions[0].GetOperationsAsync(CancellationToken.None)).OfType<ApplyChangesOperation>().Single().ChangedSolution;
        var texts = new List<string>();
        foreach (var changed in solution.Projects.Single().Documents) texts.Add((await changed.GetTextAsync()).ToString());
        string all = string.Join("\n", texts);
        Assert.That(all, Does.Not.Contain("struct Commit").And.Not.Contain("AddSystem<Commit>").And.Not.Contain("record struct NB").And.Contain("w.AddSystem<Step>();"), all);
        var errors = (await solution.Projects.Single().GetCompilationAsync())!.GetDiagnostics().Where(d => d.Severity == DiagnosticSeverity.Error);
        Assert.That(errors, Is.Empty, all);
    }

    // EECS086's fix declares the total [Accumulate] where it is written, in another document than the method.
    [Test]
    public async Task TheTotalFixDeclaresItInItsOwnDocument()
    {
        var document = Document(Data + "[EcsSystem] public ref struct S { [ForEach(Parallel = true)] static void A(in P p, ref Tot t) => t.Sum += p.V; }");
        document = document.Project.AddDocument("Tot.cs", "using EasyEcs;\npublic partial struct Tot : ISingletonComponent { [Sum] public int Sum; }").Project.GetDocument(document.Id)!;
        var diagnostic = (await Analyze(document)).Single(d => d.Id == "EECS086");
        var actions = new List<CodeAction>();
        await Register(new CodeFixContext(document, diagnostic, (a, _) => actions.Add(a), CancellationToken.None));
        var action = actions.Single(a => a.Title == "Take it as a Reduce<Tot> and declare Tot [Accumulate]");
        var project = (await action.GetOperationsAsync(CancellationToken.None)).OfType<ApplyChangesOperation>().Single().ChangedSolution.Projects.Single();
        var texts = project.Documents.ToDictionary(d => d.Name, d => d.GetTextAsync().Result.ToString());
        Assert.That(texts["Test.cs"], Does.Contain("static void A(in P p, ref Reduce<Tot> t) => t.Value.Sum += p.V;"));
        Assert.That(texts["Tot.cs"], Does.Contain("[Accumulate]\npublic partial struct Tot : ISingletonComponent { [Sum] public int Sum; }"));
    }

    /// <summary>The case's own EasyEcs diagnostics (not Data's), counted per id.</summary>
    private static async Task<Dictionary<string, int>> Counts(Document document) =>
        (await Analyze(document)).Where(d => d.Location.SourceSpan.Start >= Data.Length).GroupBy(d => d.Id).ToDictionary(g => g.Key, g => g.Count());

    /// <summary>
    /// The diagnostics a rule defers to (one mistake, one diagnostic: D60), which its fix lets through: an instance
    /// method made static can be judged for its vector loop (EECS055), a key written by hand is then a key [LookupKey]
    /// could declare (EECS067), a lambda reaching the private member it names can be judged for its loop (EECS097), a
    /// singleton written row by row on one thread is a total [Accumulate] could hold (EECS086), a commit EECS116's fix
    /// cannot delete copies a buffer no method writes once the step is by ref (EECS121).
    /// </summary>
    private static readonly Dictionary<string, string[]> Deferred = new()
    {
        ["EECS005"] = ["EECS055"], ["EECS043"] = ["EECS067"], ["EECS096"] = ["EECS097"], ["EECS010"] = ["EECS086"], ["EECS116"] = ["EECS121"],
    };

    /// <summary>
    /// A fix trades its diagnostic for nothing: no id is reported more often after it than before, but the ones the
    /// fixed rule <paramref name="id"/> defers to (<see cref="Deferred"/>). With <paramref name="kinds"/>, only an id
    /// not reported before counts (a split gives the new parameter the old one's modifier, and with it its diagnostic).
    /// </summary>
    private static async Task AssertNoNewDiagnostic(Document before, Document after, string text, string id, bool kinds = false)
    {
        var was = await Counts(before);
        var deferred = Deferred.GetValueOrDefault(id) ?? [];
        foreach (var (other, count) in await Counts(after))
            if (System.Array.IndexOf(deferred, other) < 0)
                Assert.That(count, Is.LessThanOrEqualTo(kinds && was.ContainsKey(other) ? int.MaxValue : was.GetValueOrDefault(other)), $"the fix adds {other}:\n{text}");
    }

    /// <summary>The titles of the fixes offered for the case's own <paramref name="id"/> diagnostics (not Data's).</summary>
    private static async Task<string[]> Offered(Document document, string id)
    {
        var actions = new List<CodeAction>();
        foreach (var diagnostic in (await Analyze(document)).Where(d => d.Id == id && d.Location.SourceSpan.Start >= Data.Length))
            await Register(new CodeFixContext(document, diagnostic, (a, _) => actions.Add(a), CancellationToken.None));
        return actions.Select(a => a.Title).ToArray();
    }

    [TestCase("EECS005", "public class Runner { int x = 1; [ForEach] void A(ref P p) => p.V += x; }")]
    [TestCase("EECS005", "public class Runner { int X() => 1; [ForEach] void A(ref P p) => p.V += this.X(); }")]
    [TestCase("EECS006", "public partial class R : IComponent { public int V; }\npublic partial class R { }")]
    [TestCase("EECS006", "public class Base { } public class R : Base, IComponent { public int V; }")]
    [TestCase("EECS006", "public class R : IComponent { protected int V; }")]
    [TestCase("EECS011", "public struct Grid : ISingletonComponent { public System.Collections.Generic.List<int> Cells; }\n"
                         + "[EcsSystem] public ref struct S { [ForEach(Parallel = true)] static void A(ref P p, in Grid g) => g.Cells.Add(p.V); }")]
    [TestCase("EECS010", "[EcsSystem] public ref struct S { [ForEach(Parallel = true)] static void A(ref P p, World world) => p.V = world.Clock.Ticks; }",
        "Run it on one thread")]                                                                                    // reaches the world
    [TestCase("EECS012", "public interface IUse { int Count(DynamicBuffer<int> items); }\n"
                         + "public class Use : IUse { public int Count(DynamicBuffer<int> items) => items.Count; }")]
    [TestCase("EECS012", "public static class Use { public static int Count(DynamicBuffer<int> items) => items.Count;\n"
                         + "  public static int Call(Entity e) => Count(e.Read<DynamicBuffer<int>>()); }", "Take it by 'in' (read)")]
    [TestCase("EECS022", "file struct C : IComponent { public int V; } [EcsSystem] public ref struct S { [ForEach] static void A(ref C c) => c.V++; }")]
    [TestCase("EECS026", "[EcsSystem] public ref struct S { [ForEach] static void A(ref P p, ref T t) => p.V++; }")]  // the stamp: [With<T>] would change it
    [TestCase("EECS025", "public static class R { [ForEach] static void A(ref P p, ref int n) => n += p.V;\n"
                         + "  public static int Call() { P p = default; int n = 0; A(ref p, ref n); return n; } }")]       // a caller passes 'ref'
    [TestCase("EECS032", "public static class U { public static bool F(World w) => w.Count<P>(QueryFilter.Create().With<Q>()) > 0; }", "Use Any")]
    [TestCase("EECS017", "public struct Target : IComponent { public Entity Of; } public static class U { public static void F(Entity e) => e.Read<Target>().Of.Destroy(); }")]
    [TestCase("EECS007", "[EcsSystem] public ref struct S { static int _kills; static void K() => _kills++; }")]
    [TestCase("EECS007", "[EcsSystem] public ref struct S { private static int _limit; static S() { System.Action a = () => _limit = 3; a(); } }")]
    [TestCase("EECS043", "public readonly record struct Shop(long Id) : IComponent, IIndexed<Shop> { public Shop Key => this; } public static class U { public static long F(Shop s) => s.Key.Id; }")]
    [TestCase("EECS015", "public struct Owned : IComponent, IIndexed<int> { public int K; public readonly int Key => K; } public static class U { public static void F(Entity e) => e.Get<Owned>().K = 1; }")]
    [TestCase("EECS015", "public struct Owned : IComponent, IIndexed<int> { public int K; public readonly int Key => K; } [EcsSystem] public ref struct S { [ForEach] static void A(ref Owned o) => o.K++; }")]
    [TestCase("EECS038", "public struct Owned : IComponent, IIndexed<int> { public int K; public readonly int Key => K; } public static class U { public static void F(Entity e) { var o = e.Read<Owned>(); o.K = 1; } }")]
    [TestCase("EECS039", "public static class R { [ForEach] public static void B(Mut<P> p, in Q q) { if (q.V > 0) p.Write().V = q.V; }\n"
                         + "  public static void Call() { P p = default; B(new Mut<P>(ref p, default), default); } }")]                 // a caller passes a Mut
    [TestCase("EECS046", "public static class U { public static int F(World w) { int n = 0; foreach (QueryItem<T> item in w.Query<T>()) n += item.Component1.V; return n; } }")] // typed by hand
    [TestCase("EECS027", "[EcsSystem] public ref struct S { [ForEach] static void A(Entity e, ref P p) { int q = 1; p.V = e.Get<Q>().V + q; } }")]   // the name is taken
    [TestCase("EECS027", "[EcsSystem] public ref struct S { [ForEach] static void A(Entity e, ref P p) { p.V = e.Get<Q>().V; if (e.TryGet<Q>(out var x)) p.V += x.V; } }")] // a TryGet stays
    [TestCase("EECS027", "[EcsSystem] public ref struct S { [ForEach] static void A(Entity e, ref P p, Maybe<Q> m) { p.V = e.Get<Q>().V; if (m.HasValue) p.V++; } }")]   // taken as a Maybe
    [TestCase("EECS027", "[EcsSystem] public ref struct S { [ForEach] static void A(Entity e, ref P p, in Q q) => e.Get<Q>().V = p.V + q.V; }")]                     // 'in' cannot write
    [TestCase("EECS027", "public static class R { [ForEach] public static void A(Entity e, ref P p) => p.V = e.Get<Q>().V; public static void Call(Entity e) { P p = default; A(e, ref p); } }")] // a caller
    [TestCase("EECS061", "public struct Sum : IForEach<P>, INoStructuralChanges { public int Total; public void Execute(ref P p) => Total += p.V; }\n"
                         + "public static class U { public static int F(World w) { var s = new Sum(); w.ForEachParallel<P, Sum>(ref s, default, 64); return s.Total; } }")] // its chunk size: chosen for threads
    [TestCase("EECS081", "public class R { int x = 1; [EntityMethod] void A(ref P p) => p.V += x; }")]                              // uses its instance
    [TestCase("EECS053", "public static class R { [ForEach] public static void A(ref T t, in P p) { if (p.V > 0) t.V = p.V; }\n"
                         + "  public static void Call() { T t = default; A(ref t, default); } }")]                                     // a caller passes 'ref'
    [TestCase("EECS053", "public static class Run { public static void F(World world) => world.ForEach(static (ref T t, in Q q) => { if (q.V > 0) t.V = q.V; }); }")] // a lambda: the Mut fix rewrites methods
    [TestCase("EECS071", "[EcsSystem] public ref struct S { [ForEach] static void A(ref P p) => p.V = (int)System.Random.Shared.NextInt64(9); }")] // no EntityRandom twin
    [TestCase("EECS071", "[EcsSystem] public ref struct S { [ForEach] static void A(System.Span<P> p) => p[0].V = System.Random.Shared.Next(); }")] // a batch method: no Entity
    [TestCase("EECS116", AnalyzerTests.TileParts + "\n[EcsSystem] public ref struct Step { [ForEach] static void A(Tile<byte, G> t, Mut<DynamicBuffer<NB>> next) { t.ExchangeHalo(); var into = next.Write().AsSpan(); Fill(t, into); } static void Fill(Tile<byte, G> t, System.Span<NB> into) { } }" + "\n[EcsSystem] public ref struct Commit { [ForEach] static void A(in DynamicBuffer<NB> next, Mut<DynamicBuffer<byte>> cells) => next.AsReadOnlySpan().CopyTo(System.Runtime.InteropServices.MemoryMarshal.Cast<byte, NB>(cells.Write().AsSpan())); }")]  // a helper takes the buffer
    [TestCase("EECS116", AnalyzerTests.TileParts + "\n[EcsSystem] public ref struct Step { [ForEach] static void A(Tile<byte, G> t, Mut<DynamicBuffer<NB>> next) { t.ExchangeHalo(); var into = next.Write().AsSpan(); into[0] = default; foreach (var row in t.Rows()) into[row.Index] = default; } }" + "\n[EcsSystem] public ref struct Commit { [ForEach] static void A(in DynamicBuffer<NB> next, Mut<DynamicBuffer<byte>> cells) => next.AsReadOnlySpan().CopyTo(System.Runtime.InteropServices.MemoryMarshal.Cast<byte, NB>(cells.Write().AsSpan())); }")]          // a write outside the row loop
    [TestCase("EECS116", AnalyzerTests.TileParts + "\n[EcsSystem] public ref struct Step { [ForEach] static void A(Tile<byte, G> t, Mut<DynamicBuffer<NB>> next) { t.ExchangeHalo(); var into = next.Write().AsSpan(); foreach (var row in t.Rows()) into[row.Z] = default; } }" + "\n[EcsSystem] public ref struct Commit { [ForEach] static void A(in DynamicBuffer<NB> next, Mut<DynamicBuffer<byte>> cells) => next.AsReadOnlySpan().CopyTo(System.Runtime.InteropServices.MemoryMarshal.Cast<byte, NB>(cells.Write().AsSpan())); }")]                                  // not at the row
    [TestCase("EECS116", AnalyzerTests.TileParts + "\n[EcsSystem] public ref struct Step { [ForEach] static void A(Tile<byte, G> t, Mut<DynamicBuffer<NB>> next) { t.ExchangeHalo(); foreach (var row in t.Rows()) next.Write().AsSpan()[row.Index] = default; } }" + "\n[EcsSystem] public ref struct Commit { [ForEach] static void A(in DynamicBuffer<NB> next, Mut<DynamicBuffer<byte>> cells) => next.AsReadOnlySpan().CopyTo(System.Runtime.InteropServices.MemoryMarshal.Cast<byte, NB>(cells.Write().AsSpan())); }")]                                               // no local to move
    [TestCase("EECS116", AnalyzerTests.TileParts + "\n[EcsSystem] public ref struct Step { [ForEach] static void A(Tile<byte, G> t, Mut<DynamicBuffer<NB>> next) { t.ExchangeHalo(); var into = next.Write().AsSpan(); var also = next.Write().AsSpan(); foreach (var row in t.Rows()) into[row.Index] = also[0]; } }" + "\n[EcsSystem] public ref struct Commit { [ForEach] static void A(in DynamicBuffer<NB> next, Mut<DynamicBuffer<byte>> cells) => next.AsReadOnlySpan().CopyTo(System.Runtime.InteropServices.MemoryMarshal.Cast<byte, NB>(cells.Write().AsSpan())); }")] // the buffer twice
    [TestCase("EECS117", AnalyzerTests.TileParts + "\n[EcsSystem] public ref struct S { [ForEach] static void A(ref Tile<byte, N> t) { t.ExchangeHalo(); foreach (var row in t.Rows()) { var c = t.At(row); var into = t.Write(row); "
                         + "for (int x = 0; x < 4; x++) into[x] = (byte)System.Math.Min(c[x, 0, 0], c[x - 1, 0, 0] + 1); } } }")] // a key with a string: no colors
    [TestCase("EECS024", "public static class U { public static void M(int k) { [ForEach] void Local(ref P p) => p.V += k; } }")]                 // it captures k
    [TestCase("EECS024", "public static class U { public static void M() { [ForEach] static void Local(ref P p) => p.V++; } static void Local() { } }")] // the name is taken
    [TestCase("EECS024", "public class C { public void M() { [ForEach] static void Local(ref P p) => p.V++; } }")]                                 // no type for a [ForEach] method
    [TestCase("EECS129", "public static class U { public static void F(World w) { w.AddSingleton<Clock>(); w.AddSingleton<Clock>(); } }", "Take it with GetOrAddSingleton<Clock>()")]
    public async Task OffersNoFixThatBreaksTheCode(string id, string source, string only = null)
    {
        var document = Document(Data + source);
        var actions = new List<CodeAction>();
        foreach (var diagnostic in (await Analyze(document)).Where(d => d.Id == id))
            await Register(new CodeFixContext(document, diagnostic, (a, _) => actions.Add(a), CancellationToken.None));
        Assert.That(actions.Select(a => a.Title), only == null ? Is.Empty : Is.EquivalentTo(new[] { only }));
        Assert.That(await Analyze(document), Has.Some.Matches<Diagnostic>(d => d.Id == id), "the case reports " + id);
    }

    // The split of a component (EECS091: the fields no frequent pass touches; EECS055: the few fields a method uses): the
    // moved fields become a component declared after the old one, and every use follows them, so the program does what
    // it did: a pass over moved fields only takes the new component, a pass over both gains it, creations and Set give
    // both, Remove removes both, entity.C.X and entity.Get<C>().X read the new one.
    private const string Body = "public struct Body : IComponent { public float X, VX; public string Name; public long Born; public long Kind; }\n"
        + "[EcsSystem] public ref struct Movement { [ForEach] static void Move(ref Body b) => b.X += b.VX; }\n";

    [TestCase("EECS091", "Move Name, Born and Kind into a new component BodyName",
        Body + "[EcsSystem, UpdateInterval(10)] public ref struct Aging { [ForEach] static void Age(ref Body b) => b.Born++; }\n"
             + "[EcsSystem, UpdateInterval(10)] public ref struct Report { [ForEach] static void Log(in Body b, ref P p) => p.V = (int)b.X + b.Name.Length; }\n"
             + "public static class Spawner\n{\n"
             + "    public static Entity Spawn(World w) => w.CreateEntity(new Body { X = 1, Name = \"a\" }, new P());\n"
             + "    public static Prefab Ship() => new Prefab().Set(new Body { VX = 2 });\n"
             + "    public static string NameOf(Entity e) => e.Body.Name;\n"
             + "    public static float XOf(Entity e) => e.Body.X;\n"
             + "    public static long BornOf(Entity e) => e.Get<Body>().Born;\n"
             + "    public static void Drop(Entity e) => e.Remove<Body>();\n"
             + "    public static bool Is(Entity e) => e.Has<Body>();\n}",
        new[]
        {
            "public struct Body : IComponent { public float X, VX; }\npublic struct BodyName : IComponent { public string Name; public long Born; public long Kind; }\n",
            "static void Age(ref BodyName b) => b.Born++;",
            "static void Log(in Body b, in BodyName bName, ref P p) => p.V = (int)b.X + bName.Name.Length;",
            "w.CreateEntity(new Body { X = 1 }, new BodyName { Name = \"a\" }, new P())",
            "new Prefab().Set(new Body { VX = 2 }, new BodyName())",
            "e.BodyName.Name", "e.Body.X", "e.Get<BodyName>().Born", "e.Remove<Body, BodyName>()", "e.Has<Body>()",
        })]
    [TestCase("EECS055", "Move A and B into a new component FiveA",
        "public struct Five : IComponent\n{\n    public float A, B, C, D, E;\n}\n"
        + "[EcsSystem] public ref struct S\n{\n    [ForEach] static void Mix(ref Five t) => t.A = t.B;\n    [ForEach] static void Both(ref Five t, ref P p) => p.V = (int)(t.A + t.C + t.D + t.E);\n}\n"
        + "public static class Spawner { public static void Spawn(World w) => w.CreateEntity(new Five { A = 1, C = 2 }); }",
        new[]
        {
            "public struct Five : IComponent\n{\n    public float C, D, E;\n}\n\npublic struct FiveA : IComponent\n{\n    public float A, B;\n}\n",
            "static void Mix(ref FiveA t) => t.A = t.B;",
            "static void Both(ref Five t, ref FiveA tA, ref P p) => p.V = (int)(tA.A + t.C + t.D + t.E);",
            "w.CreateEntity(new Five { C = 2 }, new FiveA { A = 1 })",
        })]
    [TestCase("EECS091", "Move Name, Born and Kind into a new component BodyName", // a span, a Maybe and a Mut, each read by its own form
        Body + "[EcsSystem, UpdateInterval(10)] public ref struct Batch { [ForEach] static void Age(System.Span<Body> b) { for (int i = 0; i < b.Length; i++) b[i].Born++; } }\n"
             + "[EcsSystem, UpdateInterval(10)] public ref struct Both { [ForEach] static void Sum(System.ReadOnlySpan<Body> b, System.Span<P> p) { for (int i = 0; i < p.Length; i++) p[i].V = (int)(b[i].X + b[i].Kind); } }\n"
             + "[EcsSystem, UpdateInterval(10)] public ref struct Changing { [ForEach] static void Set(Mut<Body> b, in P p) { if (b.Value.Kind != p.V) b.Write().Kind = p.V; } }\n"
             + "[EcsSystem, UpdateInterval(10)] public ref struct Optional { [ForEach] static void Read(Maybe<Body> b, ref P p) { if (b.HasValue) p.V = (int)b.Value.Born; } }",
        new[]
        {
            "static void Age(System.Span<BodyName> b) { for (int i = 0; i < b.Length; i++) b[i].Born++; }",
            "static void Sum(System.ReadOnlySpan<Body> b, System.ReadOnlySpan<BodyName> bName, System.Span<P> p) { for (int i = 0; i < p.Length; i++) p[i].V = (int)(b[i].X + bName[i].Kind); }",
            "static void Set(Mut<BodyName> b, in P p) { if (b.Value.Kind != p.V) b.Write().Kind = p.V; }",
            "static void Read(Maybe<BodyName> b, ref P p) { if (b.HasValue) p.V = (int)b.Value.Born; }",
        })]
    public async Task SplitsAComponent(string id, string title, string source, string[] expected)
    {
        var document = Document(Data + source, generate: true);
        var diagnostic = (await Analyze(document)).First(d => d.Id == id && d.Properties.TryGetValue("Fix", out var fix) && fix == "Split");
        var actions = new List<CodeAction>();
        await Register(new CodeFixContext(document, diagnostic, (a, _) => actions.Add(a), CancellationToken.None));
        Assert.That(actions.Select(a => a.Title), Is.EqualTo(new[] { title }));

        var operation = (await actions[0].GetOperationsAsync(CancellationToken.None)).OfType<ApplyChangesOperation>().Single();
        var fixedDocument = operation.ChangedSolution.GetDocument(document.Id)!;
        var text = (await fixedDocument.GetTextAsync()).ToString();
        foreach (var part in expected) Assert.That(text, Does.Contain(part));
        var errors = (await fixedDocument.Project.GetCompilationAsync())!.GetDiagnostics().Where(d => d.Severity == DiagnosticSeverity.Error);
        Assert.That(errors, Is.Empty, text);
        var message = diagnostic.GetMessage();
        Assert.That((await Analyze(fixedDocument)).Where(d => d.Id == id && d.Location.SourceSpan.Start >= Data.Length).Select(d => d.GetMessage()),
            Has.None.EqualTo(message), text);
        await AssertNoNewDiagnostic(document, fixedDocument, text, id, kinds: true);
        Assert.That(await Offered(fixedDocument, id), Has.None.EqualTo(title), "the split again: " + text); // idempotent
    }

    // What the split cannot rewrite and keep exact: the component used whole (a copy, a helper's parameter, a ref local,
    // a query), a member of the component reading a moved field, a tracked component (its Changed<T> would miss the
    // moved fields), a constructor, a saved world (its format would change), a pass method called directly.
    [TestCase("public static class U { public static int F(in Body b) => b.Name.Length; }")]
    [TestCase("public static class U { public static void F(Entity e) { var b = new Body { Born = 1 }; e.Set(b); } }")]
    [TestCase("public static class U { public static void F(Entity e) { ref var b = ref e.Body; b.Born = 2; } }")]
    [TestCase("public static class U { public static long F(World w) { long n = 0; foreach (var item in w.Query<Body>()) n += item.Body.Born; return n; } }")]
    [TestCase("public static class U { public static void F(World w, System.Buffers.ArrayBufferWriter<byte> output) => w.Save(output); }")]
    [TestCase("public static class U { public static Body F() => default; }")]
    [TestCase("public static class R { [ForEach] public static void Age(ref Body b) => b.Born++; public static void Call() { var b = default(Body); Age(ref b); } }")]
    [TestCase("", "public struct Body : IComponent { public float X, VX; public string Name; public long Born; public long Kind; public readonly string Label => Name; }")]
    [TestCase("", "public struct Body : IComponent, ITracked { public float X, VX; public string Name; public long Born; public long Kind; }")]
    [TestCase("", "public struct Body : IComponent { public float X, VX; public string Name; public long Born; public long Kind; public Body(string name) { X = VX = 0; Name = name; Born = Kind = 0; } }")]
    public async Task OffersNoSplitThatChangesTheProgram(string source, string declaration = null)
    {
        var text = Body + source;
        if (declaration != null) text = text.Replace(Body.Substring(0, Body.IndexOf('\n')), declaration);
        var document = Document(Data + text, generate: true);
        var diagnostic = (await Analyze(document)).First(d => d.Id == "EECS091");
        var actions = new List<CodeAction>();
        await Register(new CodeFixContext(document, diagnostic, (a, _) => actions.Add(a), CancellationToken.None));
        Assert.That(actions, Is.Empty, string.Join(", ", actions.Select(a => a.Title)));
    }

    // The migration of a system of the old form (a class deriving from EcsSystem, which no longer exists: CS0246): the
    // members turn static, the hooks take the world and the handle they use, the members the base class gave become
    // the handle's, and the calls between the methods pass them on.
    [TestCase("public class Move : EcsSystem { [ForEach] void A(ref P p) => p.V++; }",
        "[EcsSystem]\npublic ref struct Move { [ForEach] static void A(ref P p) => p.V++; }")]
    [TestCase("public sealed class Tick : EcsSystem\n{\n    protected override void OnUpdate() => World.GetSingleton<Clock>().Ticks++;\n}",
        "[EcsSystem]\npublic ref struct Tick\n{\n    static void OnUpdate(World world) => world.GetSingleton<Clock>().Ticks++;\n}")]
    [TestCase("public class Once : EcsSystem { protected override void OnUpdate() { if (RunCount > 2) Enabled = false; } }",
        "static void OnUpdate(SystemHandle system) { if (system.RunCount > 2) system.Enabled = false; } }")]
    [TestCase("public class Spawn : EcsSystem { protected override void OnCreate() => Make(); void Make() => World.CreateEntity(new P()); }",
        "static void OnCreate(World world) => Make(world); static void Make(World world) => world.CreateEntity(new P()); }")]
    [TestCase("[UpdateInterval(2)] internal class Pace : EcsSystem { private const int Step = 2; [ForEach] void A(ref P p) => p.V += Step; }",
        "[UpdateInterval(2), EcsSystem] internal ref struct Pace { private const int Step = 2; [ForEach] static void A(ref P p) => p.V += Step; }")]
    [TestCase("public class Table : EcsSystem { protected readonly int[] Steps = { 1, 2 }; private enum Kind { A } public Table() { } [ForEach] void A(ref P p) => p.V += Steps[(int)Kind.A]; }",
        "private static readonly int[] Steps = { 1, 2 }; private enum Kind { A } [ForEach] static void A(ref P p) => p.V += Steps[(int)Kind.A]; }")]
    [TestCase("public class Own : EcsSystem { protected override void OnUpdate() { this.Make(3); this.Enabled = false; } protected virtual void Make(int n) { for (int i = 0; i < n; i++) this.World.CreateEntity(new P()); } }",
        "static void OnUpdate(World world, SystemHandle system) { Make(world, 3); system.Enabled = false; } private static void Make(World world, int n) { for (int i = 0; i < n; i++) world.CreateEntity(new P()); } }")]
    [TestCase("public class Feed : EcsSystem { [ForEach] void A(ref P p) => p.V = World.Count<T>(); }",
        "[ForEach] static void A(ref P p, World world) => p.V = world.Count<T>(); }")]
    [TestCase("public class Outer { protected internal class Inner : EcsSystem, IMarker { [ForEach] void A(ref P p) => p.V++; } } public interface IMarker;",
        "internal ref struct Inner : IMarker { [ForEach] static void A")]
    public async Task MigratesASystemOfTheOldForm(string source, string expected)
    {
        var document = Document(Data + source);
        var actions = await MigrationsOf(document);
        Assert.That(actions.Select(a => a.Title), Is.EqualTo(new[] { "Make it an [EcsSystem] ref struct" }));
        var operation = (await actions[0].GetOperationsAsync(CancellationToken.None)).OfType<ApplyChangesOperation>().Single();
        var fixedDocument = operation.ChangedSolution.GetDocument(document.Id)!;
        var text = (await fixedDocument.GetTextAsync()).ToString();
        Assert.That(text, Does.Contain(expected));
        var errors = (await fixedDocument.Project.GetCompilationAsync())!.GetDiagnostics().Where(d => d.Severity == DiagnosticSeverity.Error);
        Assert.That(errors, Is.Empty, text);
        Assert.That((await Analyze(fixedDocument)).Where(d => d.Severity == DiagnosticSeverity.Error), Is.Empty, text);
    }

    // What the migration cannot write mechanically: configuration taken by a constructor (it goes into a singleton),
    // a base class of other systems, a [ForEach] method that reads the system's run (the handle is no [ForEach]
    // parameter), an interface's member (a system has no instance).
    [TestCase("public class Slow(int every) : EcsSystem { [ForEach] void A(ref P p) => p.V += every; }")]
    [TestCase("public class Slow : EcsSystem { private readonly int _every; public Slow(int every) => _every = every; [ForEach] void A(ref P p) => p.V += _every; }")]
    [TestCase("public abstract class Base : EcsSystem { [ForEach] void A(ref P p) => p.V++; }")]
    [TestCase("public class Count : EcsSystem { [ForEach] void A(ref P p) => p.V = (int)RunCount; }")]
    [TestCase("public class Closes : EcsSystem, System.IDisposable { public void Dispose() { } [ForEach] void A(ref P p) => p.V++; }")]
    [TestCase("public class Closes : EcsSystem, System.IDisposable { void System.IDisposable.Dispose() { } [ForEach] void A(ref P p) => p.V++; }")]
    public async Task OffersNoMigrationThatBreaksTheCode(string source)
    {
        var document = Document(Data + source);
        Assert.That((await document.Project.GetCompilationAsync())!.GetDiagnostics(), Has.Some.Matches<Diagnostic>(d => d.Id == "CS0246"));
        Assert.That(await MigrationsOf(document), Is.Empty);
    }

    private static async Task<List<CodeAction>> MigrationsOf(Document document)
    {
        var actions = new List<CodeAction>();
        foreach (var diagnostic in (await document.Project.GetCompilationAsync())!.GetDiagnostics().Where(d => d.Id == "CS0246"))
            await Register(new CodeFixContext(document, diagnostic, (a, _) => actions.Add(a), CancellationToken.None));
        return actions;
    }

    // Forms of released versions that no longer compile, migrated from the compiler's error: single-type WithAny
    // attributes and calls (CS0305) merged into one WithAny of several types (a lone one is With), and
    // World.ParallelChunkRows (CS0117) renamed.
    [TestCase("CS0305", "[EcsSystem] public ref struct S { [ForEach, WithAny<P>, WithAny<Q>] static void A(ref T t) => t.V++; }",
        "[ForEach, WithAny<P, Q>] static void A", "Write it as WithAny<P, Q>")]
    [TestCase("CS0305", "[EcsSystem] public ref struct S { [ForEach, With<T>]\n  [WithAny<P>]\n  [WithAny<Q>]\n  static void A(ref T t) => t.V++; }",
        "[ForEach, With<T>]\n  [WithAny<P, Q>]\n  static void A", "Write it as WithAny<P, Q>")]
    [TestCase("CS0305", "[EcsSystem] public ref struct S { [ForEach, WithAny<P>] static void A(ref T t) => t.V++; }",
        "[ForEach, With<P>] static void A", "Write it as With<P>")]
    [TestCase("CS0305", "[WithAny<P>, WithAny<Q>] public struct G : ISystemGroup;", "[WithAny<P, Q>] public struct G", "Write it as WithAny<P, Q>")]
    [TestCase("CS0305", "public static class U { static readonly QueryFilter F = QueryFilter.Create().WithAny<P>().Without<T>().WithAny<Q>(); public static int N(World w) => w.Count<T>(F); }",
        "QueryFilter.Create().WithAny<P, Q>().Without<T>();", "Write it as WithAny<P, Q>")]
    [TestCase("CS0305", "public static class U { public static int N(World w) => w.Count<T>(QueryFilter.Create().WithAny<P>()); }",
        "QueryFilter.Create().With<P>()", "Write it as With<P>")]
    [TestCase("CS0117", "public static class C { public static int Cap() => World.ParallelChunkRows * 2; }",
        "World.MaxChunkSize * 2", "Rename it to MaxChunkSize")]
    [TestCase("CS0117", "public static class C { public static int Cap() => EasyEcs.World.ParallelChunkRows; }",
        "EasyEcs.World.MaxChunkSize;", "Rename it to MaxChunkSize")]
    public async Task MigratesADeclarationOfTheOldForm(string id, string source, string expected, string title)
    {
        var document = Document(Data + source);
        var actions = new List<CodeAction>();
        var compiled = (await document.Project.GetCompilationAsync())!.GetDiagnostics();
        foreach (var diagnostic in compiled.Where(d => d.Id == id).Take(1))
            await Register(new CodeFixContext(document, diagnostic, (a, _) => actions.Add(a), CancellationToken.None));
        Assert.That(actions.Select(a => a.Title), Is.EqualTo(new[] { title }), string.Join("\n", compiled));
        var operation = (await actions[0].GetOperationsAsync(CancellationToken.None)).OfType<ApplyChangesOperation>().Single();
        var fixedDocument = operation.ChangedSolution.GetDocument(document.Id)!;
        var text = (await fixedDocument.GetTextAsync()).ToString();
        Assert.That(text, Does.Contain(expected));
        var errors = (await fixedDocument.Project.GetCompilationAsync())!.GetDiagnostics().Where(d => d.Severity == DiagnosticSeverity.Error);
        Assert.That(errors, Is.Empty, text); // the error the fix was offered for is gone: it is not offered again
        Assert.That((await Analyze(fixedDocument)).Where(d => d.Severity == DiagnosticSeverity.Error), Is.Empty, text);
    }

    // A [ForEach] method called by its bare name inside its own type binds to the method itself (CS7036 with two
    // components, CS1620 with one ref component): the fix qualifies the call by the type, where it binds to the generated entry point.
    [TestCase("public static partial class Crowd { [ForEach] public static void Separate(ref P p, in Q q) => p.V += q.V; public static void Run(World w) => Separate(w); }", "CS7036")]
    [TestCase("public static partial class Crowd { [ForEach] public static void Separate(ref P p) => p.V++; public static void Run(World w) { Separate(w); } }", "CS1620")]
    public async Task QualifiesABareCallOfAnEntryPoint(string source, string id)
    {
        var document = Document(Data + source, generate: true);
        var compiled = (await document.Project.GetCompilationAsync())!.GetDiagnostics();
        var actions = new List<CodeAction>();
        foreach (var diagnostic in compiled.Where(d => d.Id == id).Take(1))
            await Register(new CodeFixContext(document, diagnostic, (a, _) => actions.Add(a), CancellationToken.None));
        Assert.That(actions.Select(a => a.Title), Is.EqualTo(new[] { "Call its entry point: Crowd.Separate" }), string.Join("\n", compiled));
        var operation = (await actions[0].GetOperationsAsync(CancellationToken.None)).OfType<ApplyChangesOperation>().Single();
        var text = (await operation.ChangedSolution.GetDocument(document.Id)!.GetTextAsync()).ToString();
        Assert.That(text, Does.Contain("Crowd.Separate(w)"));
        Assert.That((await operation.ChangedSolution.GetDocument(document.Id)!.Project.GetCompilationAsync())!.GetDiagnostics()
            .Where(d => d.Severity == DiagnosticSeverity.Error), Is.Empty, text);
    }

    // Two fixes of one kind in a row: the second runs on the tree the first rewrote (a marker the first left there
    // must not be found again by the second).
    [Test]
    public async Task TwoFixesOfOneKindApplyInARow()
    {
        var document = Document(Data + "namespace Nino.Core { public sealed class NinoTypeAttribute : System.Attribute; }\n"
                                     + "public struct Name : IComponent { public string Text; }\npublic struct Tag : IComponent { public string Text; }", generate: true);
        for (int round = 0; round < 2; round++)
        {
            var diagnostic = (await Analyze(document)).First(d => d.Id == "EECS069" && d.Location.SourceSpan.Start >= Data.Length);
            var actions = new List<CodeAction>();
            await Register(new CodeFixContext(document, diagnostic, (a, _) => actions.Add(a), CancellationToken.None));
            var operation = (await actions.Single(a => a.Title == "Mark it [NinoType]").GetOperationsAsync(CancellationToken.None)).OfType<ApplyChangesOperation>().Single();
            document = operation.ChangedSolution.GetDocument(document.Id)!;
        }
        var text = (await document.GetTextAsync()).ToString();
        Assert.That(text, Does.Contain("[Nino.Core.NinoType]\npublic partial struct Name").And.Contain("[Nino.Core.NinoType]\npublic partial struct Tag"));
        Assert.That((await Analyze(document)).Where(d => d.Id == "EECS069" && d.Location.SourceSpan.Start >= Data.Length), Is.Empty, text);
    }

    // CS0117 on a member of the same name of another type is no renamed EasyEcs member.
    [Test]
    public async Task AMissingMemberOfAnotherTypeIsNoRenamedOne()
    {
        var document = Document(Data + "public static class Other { } public static class C { public static int Cap() => Other.ParallelChunkRows; }");
        var diagnostic = (await document.Project.GetCompilationAsync())!.GetDiagnostics().First(d => d.Id == "CS0117");
        var actions = new List<CodeAction>();
        await Register(new CodeFixContext(document, diagnostic, (a, _) => actions.Add(a), CancellationToken.None));
        Assert.That(actions, Is.Empty, "only the members RenamedMembers lists, of the types it names, are migrated");
    }

    [Test]
    public async Task ByValueParameterOfOtherTypesHasNoFix()
    {
        var document = Document(Data + "[EcsSystem] public ref struct S { [ForEach] static void A(ref P p, Box b) { } }");
        var diagnostic = (await Analyze(document)).First(d => d.Id == "EECS002");
        var actions = new List<CodeAction>();
        await Register(new CodeFixContext(document, diagnostic, (a, _) => actions.Add(a), CancellationToken.None));
        Assert.That(actions, Is.Empty, "a class is no component: nothing mechanical to do");
    }

    /// <summary>
    /// EECS033's fix for a library's component beside the program's own of the same name
    /// (<see cref="AnalyzerTests.TheGeneratedMemberIsTheComponentsOwnAcrossAssemblies"/>): <c>e.Spot</c> where it is the
    /// library's member, so the fixed method still returns the library's Spot (the program's would not convert).
    /// </summary>
    [Test]
    public async Task TheGeneratedMemberOfALibrarysComponentReadsThatComponent()
    {
        var document = Document("using EasyEcs;\n" + AnalyzerTests.OwnSpot
            + "namespace Other { using Lib; public static class U { public static Lib.Spot F(Entity e) => e.Read<Lib.Spot>(); } }",
            generate: true, reference: GeneratorTests.ForeignLibrary(source: AnalyzerTests.LibrarySpot));
        var diagnostic = (await Analyze(document)).Single(d => d.Id == "EECS033");
        var actions = new List<CodeAction>();
        await Register(new CodeFixContext(document, diagnostic, (a, _) => actions.Add(a), CancellationToken.None));
        var operation = (await actions.Single(a => a.Title == "Use .Spot").GetOperationsAsync(CancellationToken.None)).OfType<ApplyChangesOperation>().Single();
        var fixedDocument = operation.ChangedSolution.GetDocument(document.Id)!;
        var text = (await fixedDocument.GetTextAsync()).ToString();
        Assert.That(text, Does.Contain("=> e.Spot;"), text);
        Assert.That((await fixedDocument.Project.GetCompilationAsync())!.GetDiagnostics().Where(d => d.Severity == DiagnosticSeverity.Error), Is.Empty, text);
        Assert.That((await Analyze(fixedDocument)).Where(d => d.Id == "EECS033"), Is.Empty, text);
    }

    /// <summary>A one-file project; with <paramref name="generate"/> the generators run as in a build (the generated members exist).</summary>
    private static Document Document(string source, bool generate = false, MetadataReference reference = null)
    {
        var workspace = new AdhocWorkspace();
        var project = workspace.AddProject(ProjectInfo.Create(ProjectId.CreateNewId(), VersionStamp.Default, "Test", "Test", LanguageNames.CSharp,
            compilationOptions: new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary),
            parseOptions: GeneratorTests.Parse, // the interceptors of lambda passes too
            metadataReferences: GeneratorHost.References
                .Concat(reference != null ? [reference] : []),
            analyzerReferences: generate ? [new Generators()] : []));
        return workspace.AddDocument(project.Id, "Test.cs", SourceText.From(source));
    }

    /// <summary>The package's generators, run by the workspace as a build runs them: the generated members exist.</summary>
    private sealed class Generators : AnalyzerReference
    {
        public override string FullPath => "EasyEcs.Generator";
        public override object Id => typeof(Generators);
        public override ImmutableArray<DiagnosticAnalyzer> GetAnalyzers(string language) => [];
        public override ImmutableArray<DiagnosticAnalyzer> GetAnalyzersForAllLanguages() => [];
        // The same instances every call: the workspace maps each generator back to its reference.
        private readonly ImmutableArray<ISourceGenerator> _generators =
            [new SystemGenerator().AsSourceGenerator(), new ComponentGenerator().AsSourceGenerator(), new PartGenerator().AsSourceGenerator(),
                new ViewGenerator().AsSourceGenerator(), new PrefabGenerator().AsSourceGenerator()];

        public override ImmutableArray<ISourceGenerator> GetGenerators(string language) => _generators;
    }

    /// <summary>
    /// EECS103: each hand-written vector loop of <see cref="AnalyzerTests.HandWrittenLoops"/> becomes the method for one
    /// row, which compiles, gets the generator's loop (no EECS055), adds no diagnostic and is not offered the fix again.
    /// </summary>
    [TestCase(0, new[] { "[ForEach, With<Burning>]\n    static void Hurt(ref Health health) => health.Value -= 1;\n}" })]
    [TestCase(1, new[] { "    static void Move(ref Position position, in Velocity velocity, in Clock clock)\n    {\n        float dt = clock.Dt;\n"
                         + "        position.X += velocity.X * dt;\n        position.Y += velocity.Y * dt;\n    }\n}" })]
    [TestCase(2, new[] { "    static void StepBatch(ref Heat heat, ref Speed speed, in Mass mass, in Pull pull)\n    {\n        float half = 0.5f;\n"
                         + "        float p = pull.Value;\n        float drag = Drag;\n        float limit = Limit;\n        float hot = 100f;\n        float eighth = 0.125f;\n"
                         + "        float vh = heat.Value;\n        float vs = speed.Value;\n        float vm = mass.Value;\n        float force = vh * half - vm * p;\n"
                         + "        vs = MathF.Max(MathF.Min(vs + force - drag, limit), -limit);\n        vh = vh > hot ? hot : vh + vs * eighth;\n"
                         + "        heat.Value = vh;\n        speed.Value = vs;\n    }" })]
    [TestCase(3, new[] { "    static void StepBatch512(ref Heat heat, ref Speed speed, in Mass mass, in Pull pull)\n    {\n        float half = 0.5f;\n",
                         "        vh = vh > hot ? hot : vh + vs * eighth;\n        heat.Value = vh;\n        speed.Value = vs;\n    }\n}" })]
    [TestCase(4, new[] { "    static void Move(ref Position position, in Velocity velocity, in Clock clock)\n    {\n        float dt = clock.Dt;\n"
                         + "        position.X = position.X + velocity.X * dt;\n        position.Y = position.Y + velocity.Y * dt;\n    }" })]
    public async Task RewritesAHandWrittenVectorLoop(int index, string[] expected)
    {
        var document = Document("using EasyEcs;\n" + AnalyzerTests.Usings + AnalyzerTests.Lanes + "\n" + AnalyzerTests.HandWrittenLoops[index].Replace("\r\n", "\n"), generate: true);
        var before = await Analyze(document);
        var diagnostic = before.Single(d => d.Id == "EECS103");
        var actions = new List<CodeAction>();
        await Register(new CodeFixContext(document, diagnostic, (a, _) => actions.Add(a), CancellationToken.None));
        var action = actions.Single(a => a.Title == "Write the method for one row");
        var operation = (await action.GetOperationsAsync(CancellationToken.None)).OfType<ApplyChangesOperation>().Single();
        var fixedDocument = operation.ChangedSolution.GetDocument(document.Id)!;
        var text = (await fixedDocument.GetTextAsync()).ToString();
        foreach (var part in expected) Assert.That(text, Does.Contain(part));
        var errors = (await fixedDocument.Project.GetCompilationAsync())!.GetDiagnostics().Where(d => d.Severity == DiagnosticSeverity.Error);
        Assert.That(errors, Is.Empty, text);
        var after = await Analyze(fixedDocument);
        Assert.That(after.Where(d => d.Id is "EECS103" or "EECS055"), Is.Empty, text); // the generator's loop: no scalar-loop message
        foreach (var group in after.GroupBy(d => d.Id))
            Assert.That(group.Count(), Is.LessThanOrEqualTo(before.Count(d => d.Id == group.Key)), $"the fix adds {group.Key}:\n{text}");
    }

    /// <summary>
    /// EECS103 v3: each hand-written loop of <see cref="AnalyzerTests.HandWrittenElementLoops"/> becomes the plain loop over
    /// the elements, which compiles, gets the generator's element loop (no EECS055) and is not offered the fix again.
    /// </summary>
    [TestCase(0, "        float k = fade.Value;\n        var s = heat.AsSpan();\n        float vk = k;\n        float add = 0.25f;\n"
                 + "        for (int i = 0; i < s.Length; i++) s[i] = s[i] * vk + add;\n    }")]
    [TestCase(1, "        var dst = to.AsSpan();\n        for (int i = 0; i < src.Length; i++) dst[i] = src[i] * gain.Value + 1f;\n    }")]
    public async Task RewritesAHandWrittenElementLoop(int index, string expected)
    {
        var document = Document("using EasyEcs;\n" + AnalyzerTests.Usings + AnalyzerTests.Buffers + "\n" + AnalyzerTests.HandWrittenElementLoops[index].Replace("\r\n", "\n"), generate: true);
        var before = await Analyze(document);
        var diagnostic = before.Single(d => d.Id == "EECS103");
        var actions = new List<CodeAction>();
        await Register(new CodeFixContext(document, diagnostic, (a, _) => actions.Add(a), CancellationToken.None));
        var action = actions.Single(a => a.Title == "Write the plain loop");
        var operation = (await action.GetOperationsAsync(CancellationToken.None)).OfType<ApplyChangesOperation>().Single();
        var fixedDocument = operation.ChangedSolution.GetDocument(document.Id)!;
        var text = (await fixedDocument.GetTextAsync()).ToString();
        Assert.That(text, Does.Contain(expected));
        var errors = (await fixedDocument.Project.GetCompilationAsync())!.GetDiagnostics().Where(d => d.Severity == DiagnosticSeverity.Error);
        Assert.That(errors, Is.Empty, text);
        var after = await Analyze(fixedDocument);
        Assert.That(after.Where(d => d.Id is "EECS103" or "EECS055"), Is.Empty, text);
    }

    /// <summary>
    /// EECS103 v2: each hand-written stencil of <see cref="AnalyzerTests.HandWrittenStencils"/> becomes the cell method,
    /// which compiles, gets the generator's row loop (no EECS055) and is not offered the fix again.
    /// </summary>
    [TestCase(0, "    static void Blur(Cell<Warm, G> warm, out NW next) => next = new NW((warm[-1, 0, 0].T + warm.Value.T + warm[1, 0, 1].T) * (1f / 3));")]
    [TestCase(1, "    static void Wave(Cell<Warm, G> warm, out NW next)\n    {\n        float here = warm.Value.T;\n"
                 + "        float sum = warm[-1, 0, 0].T + warm[1, 0, 0].T - 2f * here;\n        next = new NW(here + sum * 0.25f);\n    }")]
    [TestCase(2, "    static void Blur(Cell<Warm, Ground<G>> warm, out NW next) => next = new NW((warm[0, 0, -1].T + warm.Value.T + warm[0, 0, 1].T) * (1f / 3));")]
    [TestCase(3, "    static void Spread(Cell<Warm, Ground<G>> warm, out Warm next)\n    {\n        float here = warm.Value.T;\n"
                 + "        next = new Warm(here + (warm[-1, 0, 0].T + warm[1, 0, 0].T - 2f * here) * 0.25f);\n    }")]
    public async Task RewritesAHandWrittenStencil(int index, string expected)
    {
        var document = Document("using EasyEcs;\n" + AnalyzerTests.Usings + AnalyzerTests.TileParts + "\n" + AnalyzerTests.Stencils + "\n"
                                + AnalyzerTests.HandWrittenStencils[index].Replace("\r\n", "\n"), generate: true);
        var before = await Analyze(document);
        var diagnostic = before.Single(d => d.Id == "EECS103");
        var actions = new List<CodeAction>();
        await Register(new CodeFixContext(document, diagnostic, (a, _) => actions.Add(a), CancellationToken.None));
        var action = actions.Single(a => a.Title == "Write the method for one cell");
        var operation = (await action.GetOperationsAsync(CancellationToken.None)).OfType<ApplyChangesOperation>().Single();
        var fixedDocument = operation.ChangedSolution.GetDocument(document.Id)!;
        var text = (await fixedDocument.GetTextAsync()).ToString();
        Assert.That(text, Does.Contain(expected));
        var errors = (await fixedDocument.Project.GetCompilationAsync())!.GetDiagnostics().Where(d => d.Severity == DiagnosticSeverity.Error);
        Assert.That(errors, Is.Empty, text);
        var after = await Analyze(fixedDocument);
        Assert.That(after.Where(d => d.Id is "EECS103" or "EECS055"), Is.Empty, text);
    }

    private static async Task<Diagnostic[]> Analyze(Document document)
    {
        var compilation = (await document.Project.GetCompilationAsync())!;
        var all = await compilation.WithAnalyzers(EasyEcsAnalyzer.All).GetAnalyzerDiagnosticsAsync();
        return all.Where(d => d.Id.StartsWith("EECS")).ToArray();
    }
}
