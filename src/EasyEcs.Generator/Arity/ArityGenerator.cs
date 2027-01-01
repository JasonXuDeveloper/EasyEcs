using System.Linq;
using System.Text;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Text;
using static EasyEcs.Generator.Code;

namespace EasyEcs.Generator;

/// <summary>
/// Expands the T1..T9 API families of EasyEcs.Core (and EasyEcs.Native's ExportQuery attributes) from one template each,
/// so the hand-written runtime stays a single shared implementation. Only runs when compiling one of those two: the
/// pipeline depends on nothing but the assembly name (an equatable string), so it is computed once and cached for every
/// later edit.
/// </summary>
[Generator(LanguageNames.CSharp)]
public sealed class ArityGenerator : IIncrementalGenerator
{
    private const int MaxArity = 9;

    public void Initialize(IncrementalGeneratorInitializationContext context)
    {
        var assembly = context.CompilationProvider
            .Select(static (c, _) => c.AssemblyName is "EasyEcs.Core" or "EasyEcs.Native" ? c.AssemblyName : null)
            .WithTrackingName("IsEasyEcsCore");

        context.RegisterSourceOutput(assembly, static (spc, name) =>
        {
            if (name == "EasyEcs.Native")
            {
                spc.AddSource("ExportQueryAttributes.g.cs", SourceText.From(ExportQueries(), Encoding.UTF8));
                return;
            }

            if (name == null) return;
            spc.AddSource("Entity.Structural.g.cs", SourceText.From(Structural(), Encoding.UTF8));
            spc.AddSource("World.Queries.g.cs", SourceText.From(Queries(), Encoding.UTF8));
            spc.AddSource("QueryItems.g.cs", SourceText.From(QueryItems(), Encoding.UTF8));
            spc.AddSource("Filters.g.cs", SourceText.From(Filters(), Encoding.UTF8));
            spc.AddSource("World.Lambdas.g.cs", SourceText.From(Lambdas(), Encoding.UTF8));
            spc.AddSource("PrefetchedEntities.g.cs", SourceText.From(PrefetchedEntities(), Encoding.UTF8));
            spc.AddSource("EntityListWalks.g.cs", SourceText.From(EntityListWalks(), Encoding.UTF8));
            spc.AddSource("EntityListPasses.g.cs", SourceText.From(EntityListPasses(), Encoding.UTF8));
        });
    }

    /// <summary>
    /// EasyEcs.Native's <c>[assembly: ExportQuery&lt;T1, ..., Tn&gt;]</c>, one to <see cref="MaxArity"/> components (read by
    /// the generator's Native/Exports.cs; a spawn makes each entity through <c>World.CreateEntity</c> of the same arity).
    /// </summary>
    private static string ExportQueries()
    {
        var sb = new StringBuilder(Header).Append("using System;\n\nnamespace EasyEcs.Native;\n");
        for (int n = 1; n <= MaxArity; n++)
            sb.Append($$"""

                /// <summary>
                /// <c>[assembly: ExportQuery&lt;{{TypeParams(n)}}&gt;(Name = "movers")]</c>: the library exports the query's functions
                /// (<see cref="NativeAbi"/>): <c>easyecs_movers_spawn</c> creates entities with these components from one array per
                /// component, <c>easyecs_movers_runs</c> hands out the runs of rows of the entities having them, each a count, the
                /// entities and a pointer per component into the world's own rows (no copy: the host reads and writes them in
                /// place). Each component is also exported on its own, as <see cref="ExportComponentAttribute{T}"/> does. The rows
                /// are written as raw memory, so a component kept in an index or a group (<see cref="IIndexed"/>,
                /// <see cref="IGroup"/>) cannot be in a query (EECS136), and the components are distinct.
                /// </summary>
                {{Lines(n, i => $"/// <typeparam name=\"T{i}\">Component {i} of the query.</typeparam>")}}
                [AttributeUsage(AttributeTargets.Assembly, AllowMultiple = true)]
                public sealed class ExportQueryAttribute<{{TypeParams(n)}}> : ExportAttribute
                {{Lines(n, i => $"    where T{i} : unmanaged, IComponent")}};

                """);
        return sb.ToString();
    }

    /// <summary>The most values a lambda pass takes from its caller (<c>world.ForEach(a, b, c, d, static (...) =&gt; ...)</c>).</summary>
    internal const int MaxLambdaValues = 4;

    // ---------------- World.Prefetch(entities) ----------------

    /// <summary>
    /// <c>world.Prefetch&lt;T1..Tn&gt;(entities)</c> and the loop it returns: thin wrappers over Core's <c>EntityWalk</c>,
    /// which adds only the rows of its components to the walk's second stage.
    /// </summary>
    private static string PrefetchedEntities()
    {
        var sb = new StringBuilder(Header).Append("using System;\nusing System.Runtime.CompilerServices;\n\nnamespace EasyEcs;\n");
        var world = new StringBuilder("\npublic sealed partial class World\n{\n");
        for (int n = 1; n <= MaxArity; n++)
        {
            string tps = TypeParams(n);
            sb.Append($$"""

                /// <summary>
                /// The entities of a list, in order, for a <c>foreach</c> whose body reads or writes their {{(n == 1 ? "<typeparamref name=\"T1\"/>" : $"{n} components")}}
                /// (<see cref="World.Prefetch{{{tps}}}(ReadOnlySpan{Entity})"/>).
                /// </summary>
                {{Lines(n, i => $"/// <typeparam name=\"T{i}\">Component {i} the loop reads or writes.</typeparam>")}}
                public ref struct PrefetchedEntities<{{tps}}>
                {{Constraints(n, "    ")}}
                {
                    private EntityWalk _walk;

                    internal PrefetchedEntities(World world, ReadOnlySpan<Entity> entities)
                    {
                        _walk = new EntityWalk(world, entities, {{List(n, i => $"Unsafe.SizeOf<T{i}>()", " + ")}});
                        if (_walk.Ahead == null) return;
                        foreach (ref readonly var entity in entities[..EntityWalk.Distance]) PrefetchRows(entity.Id.Index);
                    }

                    /// <summary>The loop itself.</summary>
                    public readonly PrefetchedEntities<{{tps}}> GetEnumerator() => this;

                    /// <summary>The entity the loop is at.</summary>
                    public readonly Entity Current
                    {
                        [MethodImpl(MethodImplOptions.AggressiveInlining)]
                        get => _walk.Current;
                    }

                    /// <summary>Moves on to the next entity; false after the last.</summary>
                    [MethodImpl(MethodImplOptions.AggressiveInlining)]
                    public bool MoveNext()
                    {
                        if (_walk.NextPlain()) return true;
                        if (!_walk.NextAhead(out int reached)) return false;
                        if (reached >= 0) PrefetchRows(reached);
                        return true;
                    }

                    [MethodImpl(MethodImplOptions.AggressiveInlining)]
                    private readonly void PrefetchRows(int index)
                    {
                        ref readonly var record = ref _walk.RecordAt(index);
                        if (Unsafe.IsNullRef(in record)) return;
                {{Lines(n, i => $"        _walk.PrefetchRow(in record, ComponentType<T{i}>.Bit, Unsafe.SizeOf<T{i}>());")}}
                    }
                }

                """);
            world.Append($$"""
                    /// <summary>
                    /// The entities of <paramref name="entities"/>, in order, for a loop that reads or writes their {{(n == 1 ? "<typeparamref name=\"T1\"/>" : $"{n} components")}}:
                    /// <c>foreach (var target in world.Prefetch&lt;Health&gt;(targets)) target.Health.Value -= 1;</c>. The loop is the
                    /// one over the list itself; once the world's entities outgrow one core's L2 cache, it also asks the
                    /// processor for the rows of the entities a few places ahead, so a list in random order does not wait for
                    /// memory at each one. In the cache, for a list of at most 16 entities, and where the processor has no
                    /// prefetch, it asks for nothing. It checks and changes nothing: a destroyed entity is handed out like any
                    /// other (the access throws, <see cref="Entity.IsAlive"/> tells), one without the component too, and the
                    /// body may change the world's structure. O(1) to start; allocates nothing.
                    /// </summary>
                    {{List(n, i => $"/// <typeparam name=\"T{i}\">Component {i} the loop reads or writes.</typeparam>", "\n    ")}}
                    /// <param name="entities">Entities of this world: an array, or a list as <c>CollectionsMarshal.AsSpan(list)</c>.</param>
                    public PrefetchedEntities<{{tps}}> Prefetch<{{tps}}>(ReadOnlySpan<Entity> entities)
                    {{Constraints(n, "    ")}}
                        => new(this, entities);


                """);
        }

        return sb.Append(world).Append("}\n").ToString();
    }

    // ---------------- EntityList.Prefetch() ----------------

    /// <summary>
    /// <c>targets.Prefetch&lt;T1..Tn&gt;()</c>: the walk of an <c>EntityList</c>, whose checks also prefetch the rows of its
    /// components. The walk's own, so the elements are the plain walk's too.
    /// </summary>
    private static string EntityListWalks()
    {
        var sb = new StringBuilder(Header).Append("using System;\nusing System.Runtime.CompilerServices;\n\nnamespace EasyEcs;\n");
        var list = new StringBuilder("\npublic sealed partial class EntityList\n{\n");
        for (int n = 1; n <= MaxArity; n++)
        {
            string tps = TypeParams(n);
            string docs = List(n, i => $"/// <typeparam name=\"T{i}\">Component {i} the loop reads or writes.</typeparam>", "\n");
            sb.Append($$"""

                /// <summary>
                /// The entities of an <see cref="EntityList"/>, in order, for a <c>foreach</c> whose body reads or writes their {{(n == 1 ? "<typeparamref name=\"T1\"/>" : $"{n} components")}}
                /// (<see cref="EntityList.Prefetch{{{tps}}}()"/>).
                /// </summary>
                {{docs}}
                public ref struct PrefetchedEntityList<{{tps}}>
                {{Constraints(n, "    ")}}
                {
                    private EntityList.Enumerator _walk;

                    internal PrefetchedEntityList(EntityList list) => _walk = list.GetEnumerator();

                    /// <summary>The loop itself.</summary>
                    public readonly PrefetchedEntityList<{{tps}}> GetEnumerator() => this;

                    /// <summary>The entity the loop is at.</summary>
                    public readonly ListedEntity Current
                    {
                        [MethodImpl(MethodImplOptions.AggressiveInlining)]
                        get => _walk.Current;
                    }

                    /// <summary>Moves on to the next entity; false after the last.</summary>
                    /// <exception cref="InvalidOperationException">The list was changed since the loop began.</exception>
                    [MethodImpl(MethodImplOptions.AggressiveInlining)]
                    public bool MoveNext() => _walk.Step() || _walk.Turn<EntityList.Rows<{{tps}}>>();
                }

                """);
            list.Append($$"""
                    /// <summary>The rows of {{(n == 1 ? "a component" : $"{n} components")}} a loop over the list uses, prefetched while it checks.</summary>
                    internal readonly struct Rows<{{tps}}> : IRows
                    {{Constraints(n, "        ")}}
                    {
                        public static int Size => {{List(n, i => $"Unsafe.SizeOf<T{i}>()", " + ")}};

                        public static void Prefetch(World world, long place)
                        {
                {{Lines(n, i => $"            PrefetchRow<T{i}>(world, place);")}}
                        }
                    }

                    /// <summary>
                    /// The entities of the list, in order, for a loop that reads or writes their {{(n == 1 ? "<typeparamref name=\"T1\"/>" : $"{n} components")}}:
                    /// <c>foreach (var target in targets.Prefetch&lt;Health&gt;()) target.Health.Value -= 1;</c>. The loop is the one over the
                    /// list itself; while it checks the rows the list kept, after entities moved, it also asks the processor for
                    /// the components' rows, once the world's entities outgrow one core's L2 cache and where the processor has a
                    /// prefetch. O(1) to start; allocates nothing.
                    /// </summary>
                    {{docs.Replace("\n", "\n    ")}}
                    public PrefetchedEntityList<{{tps}}> Prefetch<{{tps}}>()
                    {{Constraints(n, "    ")}}
                        => new(this);


                """);
        }

        return sb.Append(list).Append("}\n").ToString();
    }

    // ---------------- EntityList.ForEach ----------------

    /// <summary>
    /// <c>EntityList.ForEach</c> / <c>ForEachEntity</c>: a job over the entities of a list, in order (what
    /// <c>targets.ForEach(lambda)</c> compiles to), one entity at a time: a list may hold one twice.
    /// </summary>
    private static string EntityListPasses()
    {
        var sb = new StringBuilder(Header).Append("""
            using System;
            using System.ComponentModel;
            using System.Runtime.CompilerServices;
            using System.Runtime.InteropServices;

            namespace EasyEcs;

            public sealed partial class EntityList
            {

            """);
        for (int n = 0; n <= MaxLambdaValues; n++)
            sb.Append($$"""
                    /// <summary>
                    /// Runs <paramref name="body"/>, a static lambda, for every entity of the list that is alive and has the components it takes, one
                    /// at a time in the list's order: <c>targets.ForEach({{(n == 0 ? "" : "dt, ")}}static (ref Burning b{{(n == 0 ? "" : ", float dt")}}) =&gt; b.Left -= {{(n == 0 ? "1" : "dt")}})</c>.
                    /// The lambda takes what one of <see cref="World.ForEach(Delegate)"/> takes, with its filters, and the generator compiles
                    /// the call as it compiles that one's. A loop over the list (<c>foreach</c>) does the same work with a handle per entity; this
                    /// finds the columns once for a block of entities in one table. An entity added twice runs twice. The body may
                    /// change entities (one it destroys or that loses a component is then skipped), but not the list. Allocation-free. Owner thread, or a system of a
                    /// parallel stage. O(entities of the list).
                    /// </summary>{{LambdaValueDocs(n)}}
                    /// <param name="body">A static lambda written at the call.</param>
                    /// <exception cref="InvalidOperationException">The generator did not compile this call (EECS095 says why), or the body changed the list.</exception>
                    public void ForEach{{LambdaTypes(n)}}({{LambdaValues(n)}}Delegate body) => throw World.NotCompiled();


                """);
        for (int n = 1; n <= MaxArity; n++)
            sb.Append(EntityListPass(n, "ForEach", "IForEach", false)).Append(EntityListPass(n, "ForEachEntity", "IForEachEntity", true));
        return sb.Append("}\n").ToString();
    }

    /// <summary>One flavor of <see cref="EntityListPasses"/>; <paramref name="entity"/>: the job receives the entity before the components.</summary>
    private static string EntityListPass(int n, string name, string job, bool entity)
    {
        string tps = TypeParams(n);
        string cons = Constraints(n, "        ");
        const string stable = "typeof(INoStructuralChanges).IsAssignableFrom(typeof(TJob))";
        string stamps = Lines(n, i => $"            if ((TJob.WriteMask & ~TJob.SelfStamped & {1 << (i - 1)}) != 0 && default(T{i}) is ITracked) Entity.StampAt<T{i}>(world, table, row);");
        string execute = $"job.Execute({(entity ? "new Entity(world, id), " : "")}{List(n, i => $"ref r{i}")});";
        return $$"""
                /// <summary>
                /// Run <paramref name="job"/>{{(entity ? " with the entity" : "")}} on every entity of the list that has all of <c>{{tps}}</c>, in the list's order:
                /// what the generator compiles <c>list.ForEach(lambda)</c> to. The list cannot change while it runs. O(entities of the list), allocation-free.
                /// </summary>
                [EditorBrowsable(EditorBrowsableState.Never)]
                public void {{name}}<{{tps}}, TJob>(ref TJob job)
            {{cons}}
                    where TJob : struct, {{job}}<{{tps}}>, allows ref struct
                    => {{name}}Pass<{{tps}}, TJob, Unfiltered>(ref job, in Unfiltered.Filter);

                /// <summary><see cref="{{name}}{{{tps}}, TJob}(ref TJob)"/> on those that also pass <paramref name="filter"/>, tested as <c>entity.Run</c> tests one.</summary>
                [EditorBrowsable(EditorBrowsableState.Never)]
                public void {{name}}<{{tps}}, TJob>(ref TJob job, in QueryFilter filter)
            {{cons}}
                    where TJob : struct, {{job}}<{{tps}}>, allows ref struct
                    => {{name}}Pass<{{tps}}, TJob, Filtered>(ref job, in filter);

                [MethodImpl(MethodImplOptions.NoInlining)] // the pass's loops, apart from the gate's try/finally, are inlined into no caller
                private void {{name}}Pass<{{tps}}, TJob, TFilter>(ref TJob job, in QueryFilter filter)
            {{cons}}
                    where TJob : struct, {{job}}<{{tps}}>, allows ref struct
                    where TFilter : struct
                {
                    if (Count == 0) return;
                    var world = _world;
                    bool began = BeginPass(); // the list's own changes throw until it ends
                    // As World.{{name}}: a job that promises no structural change runs in a frozen world (a JIT-time test), another as a pass, whose
                    // rows stay where they are while it moves or destroys their entities.
                    bool alone = {{stable}} ? world.Gate.FreezeAlone() : world.BeginPassAlone();
                    try
                    {
                        job = {{name}}Blocks<{{tps}}, TJob, TFilter>(job, in filter);
                    }
                    finally
                    {
                        if (began) EndPass();
                        if (!{{stable}}) world.EndPassAlone(alone);
                        else if (alone) world.Gate.ThawAlone();
                    }
                }

                [MethodImpl(MethodImplOptions.NoInlining)]
                private TJob {{name}}Blocks<{{tps}}, TJob, TFilter>(TJob job, scoped in QueryFilter filter)
            {{cons}}
                    where TJob : struct, {{job}}<{{tps}}>, allows ref struct
                    where TFilter : struct
                {
                    // The job goes by value and comes back, as in World.{{name}}: its fields are locals of the row loops.
                    for (int from = 0, to; from < Count; from = to)
                    {
                        to = Settle<Rows<{{tps}}>>(from, out int table);
                        job = {{stable}} && typeof(TFilter) == typeof(Unfiltered) && table > 0{{string.Concat(Enumerable.Range(1, n).Select(i => $" && HasRows<T{i}>(table)"))}}
                            ? {{name}}Rows<{{tps}}, TJob>(job, table, from, to)
                            : {{name}}Places<{{tps}}, TJob, TFilter>(job, from, to, in filter);
                    }

                    return job;
                }

                /// <summary>The entities [<paramref name="from"/>, <paramref name="to"/>), all in one table whose every row has the components: their columns are found once.</summary>
                [MethodImpl(MethodImplOptions.NoInlining)]
                private TJob {{name}}Rows<{{tps}}, TJob>(TJob job, int table, int from, int to)
            {{cons}}
                    where TJob : struct, {{job}}<{{tps}}>, allows ref struct
                {
                    var world = _world;
            {{Lines(n, i => $"        ref T{i} c{i} = ref Column<T{i}>(table);")}}
                    ref long place = ref Unsafe.Add(ref MemoryMarshal.GetArrayDataReference(_places), from);
                    ref long end = ref Unsafe.Add(ref place, to - from);
            {{(entity ? "        ref EntityId id = ref Unsafe.Add(ref MemoryMarshal.GetArrayDataReference(_ids), from);\n" : "")}}        for (; Unsafe.IsAddressLessThan(ref place, ref end); place = ref Unsafe.Add(ref place, 1){{(entity ? ", id = ref Unsafe.Add(ref id, 1)" : "")}})
                    {
                        int row = (int)place;
            {{Lines(n, i => $"            ref T{i} r{i} = ref Unsafe.Add(ref c{i}, (nint)(uint)row);")}}
            {{stamps}}
                        {{execute}}
                    }

                    return job;
                }

                /// <summary>The entities [<paramref name="from"/>, <paramref name="to"/>), whose places were right when the call began: each in its own table, or looked up once the job moved rows.</summary>
                [MethodImpl(MethodImplOptions.NoInlining)]
                private TJob {{name}}Places<{{tps}}, TJob, TFilter>(TJob job, int from, int to, scoped in QueryFilter filter)
            {{cons}}
                    where TJob : struct, {{job}}<{{tps}}>, allows ref struct
                    where TFilter : struct
                {
                    var world = _world;
                    long seen = world.Vacated;
                    ref long places = ref MemoryMarshal.GetArrayDataReference(_places);
                    ref var ids = ref MemoryMarshal.GetArrayDataReference(_ids);
                    for (nint i = from; i < to; i++)
                    {
                        long place = Unsafe.Add(ref places, i);
                        var id = {{(entity ? "Unsafe.Add(ref ids, i)" : $"{stable} ? default : Unsafe.Add(ref ids, i)")}};
                        if (!{{stable}} && world.Vacated != seen) place = Find(world, id);
                        if (place == 0) continue; // not alive
                        int table = (int)(place >> 32), row = (int)place;
                        if (typeof(TFilter) == typeof(Filtered) && !Passes<{{tps}}>(table, row, in filter)) continue;
            {{Lines(n, i => $"            ref T{i} r{i} = ref Entity.At<T{i}>(world, in table, row, false);\n            if (Unsafe.IsNullRef(ref r{i})) continue;")}}
            {{stamps}}
                        if ({{stable}})
                        {
                            {{execute}}
                            continue;
                        }

                        var archetype = world.Tables[table];
                        int version = (int)world.StorageVersion;
                        {{execute}}
                        // As World.{{name}}: what the job wrote goes with an entity it moved.
                        if (version != (int)world.StorageVersion && archetype.Slots[row].Index < 0)
                            world.CarryOver(archetype, row, id.Index, TJob.WriteMask, [{{List(n, i => $"ComponentType<T{i}>.Bit")}}]);
                    }

                    return job;
                }


            """
            // One per arity: the entity flavor takes the same test.
            + (entity ? "" : $$"""
                /// <summary>Whether the entity in <paramref name="row"/> passes a filter of a pass over <c>{{tps}}</c>.</summary>
                private bool Passes<{{tps}}>(int table, int row, in QueryFilter filter)
            {{cons}}
                {
                    var archetype = _world.Tables[table];
                    return filter.HasOverflow
                        ? World.RowPasses(_world.Match<{{tps}}>(in filter, {{List(n, i => "out _")}}), archetype, row, filter.Tick)
                        : filter.Passes(archetype, row, filter.Tick);
                }


            """);
    }

    // ---------------- World.ForEach(lambda) ----------------

    /// <summary>
    /// <c>World.ForEach</c> / <c>ForEachParallel</c> over a static lambda, with 0..<see cref="MaxLambdaValues"/> values of
    /// the caller before it: the call sites the generator compiles into jobs (SystemGenerator.Lambdas.cs). The bodies
    /// here run only where the generator did not, which the analyzer reports (EECS095).
    /// </summary>
    private static string Lambdas()
    {
        var sb = new StringBuilder(Header).Append("using System;\n\nnamespace EasyEcs;\n\npublic sealed partial class World\n{\n");
        foreach (bool parallel in new[] { false, true })
            for (int n = 0; n <= MaxLambdaValues; n++)
            {
                string name = parallel ? "ForEachParallel" : "ForEach";
                sb.Append($$"""
                        /// <summary>
                        /// Runs <paramref name="body"/>, a static lambda, for every entity that has the components it takes{{(parallel ? ", its rows split into chunks run on several threads" : "")}}:
                        /// <c>world.{{name}}({{(n == 0 ? "" : "dt, ")}}static (ref Position p, in Velocity v{{(n == 0 ? "" : ", float dt")}}) =&gt; p.Value += v.Value{{(n == 0 ? "" : " * dt")}})</c>.
                        /// The lambda's parameters are those of a <see cref="ForEachAttribute"/> method (components by <c>ref</c> or
                        /// <c>in</c>, singletons, <c>Reduce&lt;T&gt;</c>, <c>Mut&lt;T&gt;</c>, <c>Emit&lt;T&gt;</c>, <c>Scratch&lt;T&gt;</c>,
                        /// <c>Lookup&lt;T&gt;</c>, the <c>Entity</c>; not <c>Maybe&lt;T&gt;</c>, tiles or spans) and the values before it,
                        /// in order; its attributes are a [ForEach] method's filters (<c>[Without&lt;Dead&gt;]</c>). A change filter
                        /// looks back from the tick passed first: <c>world.ForEach(since, [Changed&lt;Health&gt;] static (in Health h) =&gt; …)</c>.
                        /// The EasyEcs generator compiles each call into the
                        /// job a [ForEach] method gets (a vector loop where the body qualifies), so the call allocates nothing.
                        /// Owner thread only.
                        /// </summary>{{LambdaValueDocs(n)}}
                        /// <param name="body">A static lambda written at the call.</param>
                        /// <exception cref="InvalidOperationException">The generator did not compile this call (EECS095 says why).</exception>
                        public void {{name}}{{LambdaTypes(n)}}({{LambdaValues(n)}}Delegate body) => throw NotCompiled();


                    """);
            }

        // ParallelFor over a buffer's elements: the lambda takes the element by ref (or in) and the values before it.
        for (int n = 0; n <= MaxLambdaValues; n++)
        {
            string tps = "<T" + string.Concat(Enumerable.Range(1, n).Select(i => $", TValue{i}")) + ">";
            string values = string.Concat(Enumerable.Range(1, n).Select(i => $"TValue{i} value{i}, "));
            string typeDocs = string.Concat(Enumerable.Range(1, n).Select(i => $"\n    /// <typeparam name=\"TValue{i}\">The type of <paramref name=\"value{i}\"/>.</typeparam>"));
            string valueDocs = string.Concat(Enumerable.Range(1, n).Select(i =>
                $"\n    /// <param name=\"value{i}\">The {Ordinal(i)} value before the lambda, held by its job for the call: the lambda's {(i == 1 ? "parameter after the element" : $"{Ordinal(i)} parameter after the element")}.</param>"));
            sb.Append($$"""
                    /// <summary>
                    /// Runs <paramref name="body"/>, a static lambda, for every element of <paramref name="items"/>, the elements split into
                    /// chunks run on several threads as <see cref="ParallelFor{T, TJob}(ref DynamicBuffer{T}, ref TJob, int)"/> runs a job:
                    /// <c>world.ParallelFor(ref hits.Items{{(n == 0 ? "" : ", keep")}}, static (ref Hit hit{{(n == 0 ? "" : ", float keep")}}) =&gt; hit.Amount{{(n == 0 ? " += 1" : " *= keep")}})</c>.
                    /// The lambda takes the element by <c>ref</c> (or <c>in</c>) and then the values before it, in order. The EasyEcs
                    /// generator compiles each call into an <see cref="IForSpan{T}"/> job whose loop over a chunk's elements is a vector
                    /// loop where the body qualifies (as a [ForEach] method's), so the call allocates nothing after the first per job.
                    /// The body must not change the world's structure nor write what another element reads. Owner thread only.
                    /// </summary>
                    /// <typeparam name="T">The element.</typeparam>{{typeDocs}}
                    /// <param name="items">The elements, written in place (a buffer of a singleton, an <see cref="Emitted{T}"/>'s records).</param>{{valueDocs}}
                    /// <param name="body">A static lambda written at the call.</param>
                    /// <exception cref="InvalidOperationException">The generator did not compile this call (EECS095 says why).</exception>
                    public void ParallelFor{{tps}}(ref DynamicBuffer<T> items, {{values}}Delegate body) => throw NotCompiled();


                """);
        }

        sb.Append("""
                internal static InvalidOperationException NotCompiled() => new(
                    "World.ForEach / ForEachParallel / ParallelFor(lambda) and EntityList.ForEach(lambda) run the job the EasyEcs generator writes at each call: this call has none (EECS095 says why).");
            }

            """);
        return sb.ToString();
    }

    // The values before the lambda of a pass: their type parameters, parameters and documentation.

    private static string LambdaTypes(int n) => n == 0 ? "" : $"<{List(n, i => $"TValue{i}")}>";

    private static string LambdaValues(int n) => string.Concat(Enumerable.Range(1, n).Select(i => $"TValue{i} value{i}, "));

    private static string LambdaValueDocs(int n) => n == 0 ? ""
        : $"\n    /// {List(n, i => $"<typeparam name=\"TValue{i}\">The type of <paramref name=\"value{i}\"/>.</typeparam>", "\n    /// ")}\n    /// "
          + List(n, i => $"<param name=\"value{i}\">The {Ordinal(i)} value before the lambda, held by its job for the pass: a parameter of the lambda that is no component, singleton or parameter of EasyEcs, in order{(i == 1 ? "; with a change filter, the tick it looks back from (a <c>ulong</c>, which the lambda does not take)" : "")}.</param>", "\n    /// ");

    private static string Ordinal(int i) => i switch { 1 => "first", 2 => "second", 3 => "third", _ => "fourth" };

    // ---------------- WithAny / ChangedAny / RemovedAny ----------------

    /// <summary>
    /// The "any of these" filters, 2..9 components: <c>QueryFilter.WithAny&lt;T1..Tn&gt;()</c>,
    /// <c>ChangedAny&lt;T1..Tn&gt;(since)</c> / <c>RemovedAny</c> and the <c>[WithAny&lt;T1..Tn&gt;]</c>,
    /// <c>[ChangedAny&lt;T1..Tn&gt;]</c> / <c>[RemovedAny&lt;T1..Tn&gt;]</c> attributes of [ForEach] methods (one
    /// component is <c>With</c> / <c>Changed</c> / <c>Removed</c>).
    /// </summary>
    private static string Filters()
    {
        var filter = new StringBuilder(Header).Append(
            "using System;\n\nnamespace EasyEcs;\n\npublic readonly partial struct QueryFilter\n{\n");
        var attributes = new StringBuilder();
        for (int n = 2; n <= MaxArity; n++)
        {
            string tps = TypeParams(n);
            string cons = Lines(n, i => $"        where T{i} : struct, IComponent, ITracked");
            string anyCons = Lines(n, i => $"        where T{i} : struct, IComponent");
            string bits = List(n, i => $"ComponentType<T{i}>.Bit");
            filter.Append($$"""
                    /// <summary>
                    /// Require at least one of <c>{{tps}}</c>: <c>WithAny&lt;Burning, Poisoned&gt;()</c> matches entities
                    /// with Burning, Poisoned or both. Every <c>WithAny</c> call of a filter joins one set, combined with the
                    /// other filters with AND (one component alone is <see cref="With{T}"/>).
                    /// </summary>
                    public QueryFilter WithAny<{{tps}}>()
                {{anyCons}}
                        => AddingWithAny([{{bits}}]);

                    /// <summary>
                    /// Only rows where at least one of <c>{{tps}}</c> was written at or after change tick
                    /// <paramref name="since"/>: <c>Changed&lt;T1&gt;(since)</c> OR ... OR <c>Changed&lt;T{{n}}&gt;(since)</c>
                    /// (a row has the component it counts for; the others need not be there). Every <c>ChangedAny</c> call
                    /// of a filter joins one set; the set, the <c>Changed</c> and <c>Removed</c> filters, a
                    /// <c>RemovedAny</c> set and the other filters combine with AND. A table none of whose columns was
                    /// written since the tick is skipped whole, and words and blocks of rows no column wrote. A filter has
                    /// one tick (<see cref="Since"/> moves it): keep one per client, run it with each client's tick.
                    /// </summary>
                    /// <exception cref="ArgumentException">An earlier change filter named another tick.</exception>
                    public QueryFilter ChangedAny<{{tps}}>(ulong since)
                {{cons}}
                        => AddingAny(false, since, [{{bits}}]);

                    /// <summary>
                    /// Only rows that lost at least one of <c>{{tps}}</c> at or after change tick <paramref name="since"/>
                    /// and have not got it back: <c>Removed&lt;T1&gt;(since)</c> OR ... OR <c>Removed&lt;T{{n}}&gt;(since)</c>.
                    /// Every <c>RemovedAny</c> call joins one set, combined with the other filters with AND; one tick
                    /// per filter, as <see cref="ChangedAny{{{tps}}}(ulong)"/>.
                    /// </summary>
                    /// <exception cref="ArgumentException">An earlier change filter named another tick.</exception>
                    public QueryFilter RemovedAny<{{tps}}>(ulong since)
                {{cons}}
                        => AddingAny(true, since, [{{bits}}]);


                """);
            string attributeCons = Lines(n, i => $"    where T{i} : struct, IComponent, ITracked");
            string anyAttributeCons = Lines(n, i => $"    where T{i} : struct, IComponent");
            attributes.Append($$"""
                /// <summary>
                /// The <see cref="ForEachAttribute"/> method requires at least one of <c>{{tps}}</c> (not passed in):
                /// <c>[ForEach, WithAny&lt;Burning, Poisoned&gt;]</c>, <see cref="QueryFilter.WithAny{{{tps}}}()"/>. Several
                /// attributes join one set; combined with the other filters with AND (one component alone is
                /// <see cref="WithAttribute{T}"/>). On a system group (an <see cref="ISystemGroup"/> struct), every [ForEach]
                /// method of the group's systems requires one of the group's.
                /// </summary>
                [AttributeUsage(AttributeTargets.Method | AttributeTargets.Struct, AllowMultiple = true)]
                public sealed class WithAnyAttribute<{{tps}}> : Attribute
                {{anyAttributeCons}};

                /// <summary>
                /// The <see cref="ForEachAttribute"/> method visits only entities where at least one of <c>{{tps}}</c> was
                /// written since its system last ran (<see cref="SystemHandle.LastRunTick"/>; on the first run, every entity
                /// having one): <see cref="QueryFilter.ChangedAny{{{tps}}}(ulong)"/>. Several attributes join one set;
                /// combined with <c>[Changed&lt;T&gt;]</c> and the other filters with AND.
                /// </summary>
                [AttributeUsage(AttributeTargets.Method, AllowMultiple = true)]
                public sealed class ChangedAnyAttribute<{{tps}}> : Attribute
                {{attributeCons}};

                /// <summary>
                /// The <see cref="ForEachAttribute"/> method visits only entities that lost at least one of <c>{{tps}}</c>
                /// since its system last ran and have not got it back: <see cref="QueryFilter.RemovedAny{{{tps}}}(ulong)"/>.
                /// Several attributes join one set; combined with the other filters with AND.
                /// </summary>
                [AttributeUsage(AttributeTargets.Method, AllowMultiple = true)]
                public sealed class RemovedAnyAttribute<{{tps}}> : Attribute
                {{attributeCons}};


                """);
        }

        return filter.Append("}\n\n").Append(attributes).ToString();
    }

    // ---------------- Entity.Set / Entity.Remove / World.CreateEntity ----------------

    private static string Structural()
    {
        var entity = new StringBuilder(Header).Append(
            "using System;\nusing System.Runtime.CompilerServices;\nusing System.Runtime.InteropServices;\n\nnamespace EasyEcs;\n\npublic readonly partial struct Entity\n{\n");
        var world = new StringBuilder("public sealed partial class World\n{\n");
        var prefab = new StringBuilder("public sealed partial class Prefab\n{\n");

        for (int n = 1; n <= MaxArity; n++)
        {
            string tps = TypeParams(n);
            string cons = Constraints(n, "        ");
            string values = List(n, i => $"in T{i} c{i}");
            string what = n == 1 ? "a component" : n + " components";
            // Dense index of the generic signature: keys the cached multi-component transitions of an archetype.
            string signature = $"TypeIndex<ComponentSignature, ({tps})>.Value";

            if (n > 1)
                entity.Append($$"""
                        /// <summary>Whether the entity has all of <c>{{tps}}</c>; false for a destroyed or default handle. O({{n}}).</summary>
                        [MethodImpl(MethodImplOptions.AggressiveInlining)]
                        public bool Has<{{tps}}>()
                    {{cons}}
                            => HasAll([{{List(n, i => $"ComponentType<T{i}>.Bit")}}]);


                    """);

            entity.Append($$"""
                    /// <summary>
                    /// Add or overwrite {{what}} with the given value{{(n == 1 ? "" : "s")}}, with at most one row copy. Returns the entity
                    /// for chaining. O({{n}}) amortized. Owner thread only (see docs/content/guide/performance/threading.md).
                    /// </summary>
                    [MethodImpl(MethodImplOptions.AggressiveInlining)]
                    public Entity Set<{{tps}}>({{values}})
                {{cons}}
                    {
                        SetCore(_world, Index, Version, {{List(n, i => $"in c{i}")}});
                        return this;
                    }

                    // The handle goes by value: a loop calling Set keeps its handle in registers (a call through `this`
                    // would take its address and store it to memory on every row, even when the call is rare).
                    [MethodImpl(MethodImplOptions.NoInlining)] // keeps the loops that call it lean
                    private static void SetCore<{{tps}}>(World world, int id, int version, {{values}})
                {{cons}}
                    {
                        if (world == null) ThrowStale(); // a default handle
                        using (world.Structural())
                        {
                            ref var meta = ref world.Live(new Entity(world, id, version));
                {{(n == 1 ? "            world.SetRow(ref meta, id, version, in c1);" : SetRows(n, signature))}}
                        }
                    }

                    /// <summary>
                    /// Remove {{what}}; missing components are ignored. The entity keeps its row (no move). Returns the entity
                    /// for chaining. O({{n}}). Owner thread only (see docs/content/guide/performance/threading.md).
                    /// </summary>
                    [MethodImpl(MethodImplOptions.AggressiveInlining)]
                    public Entity Remove<{{tps}}>()
                {{cons}}
                    {
                        RemoveCore<{{tps}}>(_world, Index, Version);
                        return this;
                    }


                    [MethodImpl(MethodImplOptions.NoInlining)] // keeps the loops that call it lean; the handle by value (see SetCore)
                    private static void RemoveCore<{{tps}}>(World world, int id, int version)
                {{cons}}
                    {
                        if (world == null) ThrowStale(); // a default handle
                        using (world.Structural())
                        {
                            ref var meta = ref world.Live(new Entity(world, id, version));
                {{(n == 1 ? "            world.RemoveBit<T1>(ref meta);" : TakeRows(n))}}
                        }
                    }


                """);

            prefab.Append($$"""
                    /// <summary>Add {{what}} to the recipe, or replace {{(n == 1 ? "its value" : "their values")}}. Returns this prefab (chain calls). O({{n}}).</summary>
                    public Prefab Set<{{tps}}>({{values}})
                {{cons}}
                    {
                        Row.Set({{List(n, i => $"in c{i}")}});
                        return this;
                    }

                    /// <summary>Drop {{what}} from the recipe; missing components are ignored. Returns this prefab. O({{n}}).</summary>
                    public Prefab Remove<{{tps}}>()
                {{cons}}
                    {
                        Row.Remove<{{tps}}>();
                        return this;
                    }


                """);

            world.Append($$"""
                    /// <summary>
                    /// Pre-size the table of entities with exactly <c>{{tps}}</c> and the entity storage, so the next
                    /// <paramref name="count"/> <c>CreateEntity</c> / <c>CreateEntities</c> calls with these components never grow
                    /// them: a start-up or a wave of spawns pays its growth once, before the loop. Entities whose groups put them
                    /// in another table (<see cref="GroupBy{T}"/>) grow that one; components added later move entities to other
                    /// tables, which grow on their own. O({{n}}) plus one growth. Owner thread only (see docs/content/guide/performance/threading.md).
                    /// </summary>
                    public void Reserve<{{tps}}>(int count)
                {{cons}}
                    {
                        using (Structural())
                        {
                {{Lines(n, i => $"            ushort b{i} = ComponentType<T{i}>.Bit;")}}
                            var target = ({{(n == 1 ? "_emptyArchetype.GetAddEdge(b1) ?? CreateEdge(_emptyArchetype, b1)"
                                : $"_emptyArchetype.GetAddSetEdge({signature}) ?? CreateSetEdge(_emptyArchetype, [{List(n, i => $"b{i}")}], {signature})")}}).Target;
                            if (count <= 0) return;
                            ReserveIds(count, true);
                            target.Reserve(target.Count + count, true); // filled later: its pages faulted in now
                            ReserveBeside(target, count);
                            StorageVersion++; // its columns may have moved: a pass in progress refreshes its refs
                        }
                    }

                    /// <summary>
                    /// Create an entity with {{what}} placed directly in its final archetype (no intermediate moves).
                    /// O({{n}}) amortized. Owner thread only (see docs/content/guide/performance/threading.md).
                    /// </summary>
                    [MethodImpl(MethodImplOptions.NoInlining)] // keeps the loops that call it lean
                    public Entity CreateEntity<{{tps}}>({{values}})
                {{cons}}
                    {
                        using (Structural())
                        {
                {{Lines(n, i => $"            Claim(-1, in c{i});")}}
                {{Lines(n, i => $"            ushort b{i} = ComponentType<T{i}>.Bit;")}}
                            // Straight into the final archetype through an edge cached on the empty archetype (no mask hashing).
                            var target = ({{(n == 1 ? "_emptyArchetype.GetAddEdge(b1) ?? CreateEdge(_emptyArchetype, b1)"
                                : $"_emptyArchetype.GetAddSetEdge({signature}) ?? CreateSetEdge(_emptyArchetype, [{List(n, i => $"b{i}")}], {signature})")}}).Target;
                {{Lines(n, i => $"            target = GroupTarget(target, b{i}, in c{i});")}}
                            int id = AllocateId(); // after the tables: creating one may throw (a unique component without an index)
                            int slot = Place(id, target);
                {{Lines(n, i => $"            Unsafe.Add(ref target.Base<T{i}>(b{i}), slot) = c{i};")}}
                {{Lines(n, i => $"            target.Stamp<T{i}>(slot, _changeTick);")}}
                            int version = Meta[id].Version;
                {{Lines(n, i => $"            Written(id, version, in c{i});")}}
                            return new Entity(this, id, version);
                        }
                    }

                    /// <summary>
                    /// <see cref="Instantiate(Prefab)"/> with {{what}} given as well: a copy of every component of
                    /// <paramref name="prefab"/>, then the given value{{(n == 1 ? "" : "s")}} (replacing the prefab's, a disabled one enabled
                    /// as <c>Set</c> does), the entity placed directly in the table of both (no intermediate moves, one row
                    /// copy). Tracked components count as written now, indexes and groups learn the values, a given
                    /// <see cref="ChildOf"/> links the hierarchy. O(components) amortized, allocation-free once the table exists.
                    /// A prefab with members creates them all and sets the components on the entity of the one passed after
                    /// (one row move for it). Owner thread only (see docs/content/guide/performance/threading.md).
                    /// </summary>
                    [MethodImpl(MethodImplOptions.NoInlining)] // keeps the loops that call it lean
                    public Entity Instantiate<{{tps}}>(Prefab prefab, {{values}})
                {{cons}}
                    {
                        if (prefab.IsGroup) return InstantiateGroup(prefab).Set({{List(n, i => $"in c{i}")}});
                        using (Structural())
                        {
                {{Lines(n, i => $"            ushort b{i} = ComponentType<T{i}>.Bit;")}}
                            var target = PrefabTable(prefab, {{(n == 1 ? "TypeIndex<ComponentSignature, T1>.Value" : signature)}}, [{{List(n, i => $"b{i}")}}], out var source, out int from);
                            ClaimPrefab(source, from, 1, [{{List(n, i => $"b{i}")}}]); // before anything changes
                {{Lines(n, i => $"            ClaimAll(1, in c{i});")}}
                {{Lines(n, i => $"            target = GroupTarget(target, b{i}, in c{i});")}}
                            int id = AllocateId();
                            int slot = Place(id, target);
                            target.CloneRows(source, from, slot, 1, _changeTick);
                {{Lines(n, i => $"            Unsafe.Add(ref target.Base<T{i}>(b{i}), slot) = c{i};")}}
                {{Lines(n, i => $"            target.Stamp<T{i}>(slot, _changeTick);")}}
                            int version = MetaRef(id).Version;
                            Instantiated(target, slot, 1, [{{List(n, i => $"b{i}")}}]);
                            return new Entity(this, id, version);
                        }
                    }

                    /// <summary>
                    /// <see cref="Instantiate(Prefab, Span{Entity})"/> with {{what}} given as well (the same value{{(n == 1 ? "" : "s")}} for each
                    /// entity), as the single-entity overload does for one: the entities placed directly in their final table,
                    /// their handles written to <paramref name="entities"/>. One pass through the structural gate and at most one
                    /// table growth: O(count × components). Owner thread only.
                    /// </summary>
                    public void Instantiate<{{tps}}>(Prefab prefab, Span<Entity> entities, {{values}})
                {{cons}}
                        => InstantiateMany(prefab, new Handles(entities), {{List(n, i => $"in c{i}")}});

                    /// <summary>
                    /// <see cref="Instantiate(Prefab, int)"/> with {{what}} given as well (the same value{{(n == 1 ? "" : "s")}} for each
                    /// entity): <paramref name="count"/> entities whose handles nobody reads, placed directly in their final
                    /// table. One pass through the structural gate and at most one table growth: O(count × components).
                    /// Owner thread only.
                    /// </summary>
                    /// <exception cref="ArgumentOutOfRangeException"><paramref name="count"/> is negative; nothing is changed.</exception>
                    public void Instantiate<{{tps}}>(Prefab prefab, int count, {{values}})
                {{cons}}
                    {
                        ArgumentOutOfRangeException.ThrowIfNegative(count);
                        InstantiateMany(prefab, new NoHandles(count), {{List(n, i => $"in c{i}")}});
                    }

                    private void InstantiateMany<TNew, {{tps}}>(Prefab prefab, TNew created, {{values}})
                        where TNew : struct, INewEntities, allows ref struct
                {{cons}}
                    {
                        if (prefab.IsGroup)
                        {
                            for (int i = 0; i < created.Count; i++) created.Set(i, InstantiateGroup(prefab).Set({{List(n, i => $"in c{i}")}}));
                            return;
                        }

                        using (Structural())
                        {
                {{Lines(n, i => $"            ushort b{i} = ComponentType<T{i}>.Bit;")}}
                            var target = PrefabTable(prefab, {{(n == 1 ? "TypeIndex<ComponentSignature, T1>.Value" : signature)}}, [{{List(n, i => $"b{i}")}}], out var source, out int from);
                            if (created.Count == 0) return;
                            ClaimPrefab(source, from, created.Count, [{{List(n, i => $"b{i}")}}]); // before anything changes
                {{Lines(n, i => $"            ClaimAll(created.Count, in c{i});")}}
                {{Lines(n, i => $"            target = GroupTarget(target, b{i}, in c{i});")}}
                            int first = PlaceRows(target, created); // consecutive rows: each column is filled at once
                            target.CloneRows(source, from, first, created.Count, _changeTick);
                {{Lines(n, i => $"            MemoryMarshal.CreateSpan(ref Unsafe.Add(ref target.Base<T{i}>(b{i}), first), created.Count).Fill(c{i});")}}
                {{Lines(n, i => $"            target.StampRows<T{i}>(first, created.Count, _changeTick);")}}
                            Instantiated(target, first, created.Count, [{{List(n, i => $"b{i}")}}]);
                        }
                    }

                    /// <summary>
                    /// Create <c>entities.Length</c> entities with {{what}} (the same value{{(n == 1 ? "" : "s")}} for each), placed directly in
                    /// their final archetype, and write their handles to <paramref name="entities"/>. One pass through the
                    /// structural gate and at most one table growth: O(count × {{n}}). Owner thread only (see docs/content/guide/performance/threading.md).
                    /// </summary>
                    public void CreateEntities<{{tps}}>(Span<Entity> entities, {{values}})
                {{cons}}
                        => CreateMany(new Handles(entities), {{List(n, i => $"in c{i}")}});

                    /// <summary>
                    /// <see cref="CreateEntities{{{tps}}}(Span{Entity}, {{List(n, i => $"in T{i}")}})"/> for
                    /// <paramref name="count"/> entities whose handles nobody reads: no span to fill. O(count × {{n}}). Owner thread
                    /// only (see docs/content/guide/performance/threading.md).
                    /// </summary>
                    /// <exception cref="ArgumentOutOfRangeException"><paramref name="count"/> is negative; nothing is changed.</exception>
                    public void CreateEntities<{{tps}}>(int count, {{values}})
                {{cons}}
                    {
                        ArgumentOutOfRangeException.ThrowIfNegative(count);
                        CreateMany(new NoHandles(count), {{List(n, i => $"in c{i}")}});
                    }

                    private void CreateMany<TNew, {{tps}}>(TNew created, {{values}})
                        where TNew : struct, INewEntities, allows ref struct
                {{cons}}
                    {
                        using (Structural())
                        {
                {{Lines(n, i => $"            ushort b{i} = ComponentType<T{i}>.Bit;")}}
                            var target = ({{(n == 1 ? "_emptyArchetype.GetAddEdge(b1) ?? CreateEdge(_emptyArchetype, b1)"
                                : $"_emptyArchetype.GetAddSetEdge({signature}) ?? CreateSetEdge(_emptyArchetype, [{List(n, i => $"b{i}")}], {signature})")}}).Target;
                            if (created.Count == 0) return;
                {{Lines(n, i => $"            ClaimAll(created.Count, in c{i});")}}
                {{Lines(n, i => $"            target = GroupTarget(target, b{i}, in c{i});")}}
                            int first = PlaceRows(target, created); // consecutive rows: each column is filled at once
                {{Lines(n, i => $"            MemoryMarshal.CreateSpan(ref Unsafe.Add(ref target.Base<T{i}>(b{i}), first), created.Count).Fill(c{i});")}}
                {{Lines(n, i => $"            target.StampRows<T{i}>(first, created.Count, _changeTick);")}}
                {{Lines(n, i => $"            if (ComponentType<T{i}>.Indexed) WrittenAll(target, first, created.Count, in c{i});")}}
                        }
                    }


                """);
        }

        return entity.Append("}\n\n").Append(world).Append("}\n\n").Append(prefab).Append("}\n").ToString();
    }

    // ---------------- IForEach / ForEach / Query / Count / Any ----------------

    private const string JobMasks = """
            /// <summary>
            /// Components the job writes through its refs: bit k - 1 for component k (default: all). When the job changes
            /// the archetype of the entity it visits, ForEach carries those components over from the row the refs point
            /// into to the entity's new row after the job returns. Generated jobs set only their <c>ref</c> parameters.
            /// </summary>
            static virtual int WriteMask => -1;

            /// <summary>
            /// Components among <see cref="WriteMask"/> that the job stamps itself, only in the rows it writes (bits like
            /// <see cref="WriteMask"/>; default none): the loop leaves their rows unstamped. Generated jobs set their
            /// <see cref="Mut{T}"/> parameters.
            /// </summary>
            static virtual int SelfStamped => 0;

            /// <summary>
            /// Tracked components the job writes besides its own (through a <see cref="Maybe{T}"/>; default none): a
            /// parallel pass opens their change-tick blocks with those of <see cref="WriteMask"/>, so chunks splitting a
            /// block share it. Generated parallel jobs set their <see cref="Maybe{T}"/> writes.
            /// </summary>
            static virtual ComponentSet OptionalWrites => default;

            /// <summary>
            /// The job keeps partial results in its fields (<see cref="Reduce{T}"/>; default false): a parallel pass keeps
            /// each chunk's copy of the job and combines them into the caller's job in chunk order (<see cref="Merge{TSelf}"/>).
            /// </summary>
            static virtual bool Merges => false;

            /// <summary>
            /// Every pass of the job type takes the same filter, its tick and slice aside (default false): a world keeps the
            /// query's match per job type and finds it without comparing filters. Generated jobs set it (their filter is a
            /// constant of the method).
            /// </summary>
            static virtual bool OneQuery => false;

            /// <summary>
            /// Combine the partial results <paramref name="chunk"/> holds into <paramref name="job"/> (both of the job's
            /// own type; <see cref="Merges"/>). Generated jobs with <see cref="Reduce{T}"/> parameters implement it.
            /// </summary>
            static virtual void Merge<TSelf>(ref TSelf job, in TSelf chunk) where TSelf : struct { }
        """;

    /// <summary>
    /// A job interface's RowBytes: the bytes of the columns a row's run reads and writes, by default its components'
    /// (and the entity row's, for a job taking the entity). A merging parallel pass cuts chunks of at least
    /// World.MinChunkBytes of them; hidden, as generated jobs set it.
    /// </summary>
    private static string RowBytes(int n, bool entity) => $$"""
            /// <summary>
            /// The bytes of the columns one row of the job's pass reads and writes (default: its components'{{(entity ? ", and the entity's id" : "")}}): a
            /// parallel pass that <see cref="Merges"/> cuts chunks of at least <c>World.MinChunkBytes</c> of them, so
            /// its chunk boundaries follow the data alone. Generated jobs set it.
            /// </summary>
            [System.ComponentModel.EditorBrowsable(System.ComponentModel.EditorBrowsableState.Never)]
            static virtual int RowBytes => {{List(n, i => $"Unsafe.SizeOf<T{i}>()", " + ")}}{{(entity ? " + Unsafe.SizeOf<EntityId>()" : "")}};
        """;

    private static string Queries()
    {
        var sb = new StringBuilder(Header).Append("""
            using System;
            using System.Buffers;
            using System.Numerics;
            using System.Runtime.CompilerServices;
            using System.Runtime.InteropServices;
            using System.Threading;

            namespace EasyEcs;


            """);

        for (int n = 1; n <= MaxArity; n++)
        {
            sb.Append($$"""
                /// <summary>
                /// Struct callback for <c>World.ForEach</c>. Being a struct-constrained generic, calls are devirtualized and
                /// usually inlined by the JIT: no delegate, no closure, no allocation. <c>[ForEach]</c> methods compile to this.
                /// </summary>
                public interface IForEach<{{TypeParams(n)}}>
                {{Constraints(n, "    ")}}
                {
                    /// <summary>One matching entity: its components, by reference (<c>ref</c> writes them in place).</summary>
                    void Execute({{List(n, i => $"ref T{i} c{i}")}});

                {{JobMasks}}

                {{RowBytes(n, false)}}
                }

                /// <summary>
                /// Struct callback for <c>World.ForEachBatch</c>: receives whole runs of rows as spans, one per component, so
                /// the job can process them with SIMD (<c>System.Numerics.Vector</c>, <c>MemoryMarshal.Cast</c>), and their
                /// entities (built only when indexed). <c>[ForEach]</c> methods taking <c>Span&lt;T&gt;</c> /
                /// <c>ReadOnlySpan&lt;T&gt;</c> compile to this.
                /// </summary>
                public interface IForEachBatch<{{TypeParams(n)}}>
                {{Constraints(n, "    ")}}
                {
                    /// <summary>
                    /// One run of consecutive rows of one archetype: element i of <paramref name="entities"/> and of every span
                    /// belongs to the same entity.
                    /// </summary>
                    void Execute(EntitySpan entities, {{List(n, i => $"Span<T{i}> c{i}")}});

                {{JobMasks}}

                {{RowBytes(n, false)}}
                }

                /// <summary>
                /// A batch job that also takes a word of 64 rows of which only some pass (a filter that tests presence bits
                /// or change ticks): <c>World.ForEachMasked</c> hands it the whole word with the passing rows as bits, where
                /// <see cref="IForEachBatch{{{TypeParams(n)}}}"/> would get each run of passing rows apart. A vector loop
                /// computes every lane and keeps the passing ones. <c>[ForEach]</c> methods with a vector loop compile to this.
                /// </summary>
                public interface IForEachMasked<{{TypeParams(n)}}> : IForEachBatch<{{TypeParams(n)}}>
                {{Constraints(n, "    ")}}
                {
                    /// <summary>
                    /// Rows of one word: row i (of <paramref name="entities"/> and of every span) passes when bit i of
                    /// <paramref name="rows"/> is set; the job leaves the other rows as they are (it may store their values
                    /// back unchanged). The spans may start before the first passing row and end after the last (on a cache line); no bit is at or past their length.
                    /// </summary>
                    void Execute(EntitySpan entities, ulong rows, {{List(n, i => $"Span<T{i}> c{i}")}});

                    /// <summary>
                    /// Fold the partial results <paramref name="job"/> (of the job's own type) carried across the words of
                    /// one table or chunk into its own and ready it for the next words (default: nothing): the masked runner
                    /// calls it before a table's or chunk's first word and after its last. A generated job's masked words
                    /// keep a reduction's lanes from word to word, so the lanes fold once per table instead of once per word.
                    /// </summary>
                    static virtual void FoldWords<TSelf>(ref TSelf job) where TSelf : allows ref struct { }
                }

                /// <summary>
                /// Like <see cref="IForEach{{{TypeParams(n)}}}"/> but also receives the <see cref="Entity"/> handle, built from the
                /// archetype's entity rows (id and version side by side) without a per-entity lookup. <c>[ForEach]</c> methods taking an
                /// <see cref="Entity"/> compile to this.
                /// </summary>
                public interface IForEachEntity<{{TypeParams(n)}}>
                {{Constraints(n, "    ")}}
                {
                    /// <summary>One matching entity: its handle and its components, by reference.</summary>
                    void Execute(Entity entity, {{List(n, i => $"ref T{i} c{i}")}});

                {{JobMasks}}

                {{RowBytes(n, true)}}
                }


                """);
        }

        sb.Append("public sealed partial class World\n{\n");
        for (int n = 1; n <= MaxArity; n++)
        {
            string tps = TypeParams(n);
            string cons = Constraints(n, "        ");
            string bits = List(n, i => $"b{i}");
            sb.Append($$"""
                    /// <summary>Resolve the archetypes matching <c>{{tps}}</c> plus <paramref name="filter"/>.</summary>
                    [MethodImpl(MethodImplOptions.AggressiveInlining)]
                    internal QueryMatch Match<{{tps}}>(in QueryFilter filter, {{List(n, i => $"out ushort b{i}")}})
                {{cons}}
                    {
                {{Lines(n, i => $"        b{i} = ComponentType<T{i}>.Bit;")}}
                        return GetMatchingArchetypes(TypeIndex<ComponentSignature, {{(n == 1 ? "T1" : $"({tps})")}}>.Value, [{{bits}}], in filter);
                    }

                    /// <summary>
                    /// <see cref="Match{{"{"}}{{tps}}{{"}"}}(in QueryFilter, {{List(n, _ => "out ushort")}})"/> for a pass of a job that runs one query (<paramref name="one"/>: its
                    /// <c>OneQuery</c>, a JIT-time constant): the match kept for the job type, without comparing filters.
                    /// </summary>
                    [MethodImpl(MethodImplOptions.AggressiveInlining)]
                    internal QueryMatch Match<{{tps}}, TJob>(bool one, in QueryFilter filter, {{List(n, i => $"out ushort b{i}")}})
                {{cons}}
                        where TJob : allows ref struct
                    {
                        if (!one) return Match<{{tps}}>(in filter, {{List(n, i => $"out b{i}")}});
                {{Lines(n, i => $"        b{i} = ComponentType<T{i}>.Bit;")}}
                        return KeptMatch(TypeIndex<KeptQuery, TJob>.Value, [{{bits}}], in filter);
                    }

                {{ForEach(n, "ForEach", "IForEach", "", "", "the components")}}
                {{ForEach(n, "ForEachEntity", "IForEachEntity", "new Entity(this, idp)", "new Entity(this, ids)", "the entity handle")}}
                    /// <summary>
                    /// Run <paramref name="job"/> over every entity having all of <c>{{tps}}</c> (and matching
                    /// <paramref name="filter"/>), one run of consecutive rows at a time: a dense archetype is a single
                    /// call. Allocation-free. The job sees spans into the tables, so structural changes throw while it runs
                    /// (<see cref="InvalidOperationException"/>).
                    /// </summary>
                    public void ForEachBatch<{{tps}}, TJob>(ref TJob job, in QueryFilter filter = default)
                {{cons}}
                        where TJob : struct, IForEachBatch<{{tps}}>, allows ref struct
                    {
                        // The job holds spans into the tables: a structural change throws. The owner's plain freeze while
                        // nothing holds the gate (two locked instructions per pass otherwise); a held gate throws anyway.
                        bool froze = Gate.FreezeAlone();
                        try
                        {
                            Batches<{{tps}}, TJob>(ref job, in filter);
                        }
                        finally
                        {
                            if (froze) Gate.ThawAlone();
                        }
                    }

                    [MethodImpl(MethodImplOptions.NoInlining)] // like ForEach: the job inlines into this loop, not further up
                    private void Batches<{{tps}}, TJob>(ref TJob job, in QueryFilter filter)
                {{cons}}
                        where TJob : struct, IForEachBatch<{{tps}}>, allows ref struct
                    {
                        var match = Match<{{tps}}, TJob>(TJob.OneQuery, in filter, {{List(n, i => $"out var b{i}")}});
                        var archetypes = match.Archetypes;
                        for (int ai = 0; ai < archetypes.Length; ai++)
                        {
                            var archetype = archetypes[ai];
                            var rows = new RowFilter(match.Filters[ai], filter.Tick);
                            var (first, count) = filter.Rows(ai, archetype.Count); // all rows, or a slice's
                            int mode = rows.Mode(archetype);
                            if (archetype.AliveCount == 0 || mode == RowFilter.None || first >= count) continue;
                            ForEachBatchRuns<{{tps}}, TJob>(ref job, archetype, rows, mode == RowFilter.Test, first, count, {{bits}});
                        }
                    }

                    /// <summary>
                    /// <see cref="ForEachBatch{{"{"}}{{tps}}, TJob{{"}"}}"/> for a job that also takes a word of rows of
                    /// which only some pass: in a table whose rows must be tested, each word whose rows all pass joins
                    /// the run of the words before it, and each word with some passing rows goes to the job whole with
                    /// those rows as bits. Allocation-free.
                    /// </summary>
                    public void ForEachMasked<{{tps}}, TJob>(ref TJob job, in QueryFilter filter = default)
                {{cons}}
                        where TJob : struct, IForEachMasked<{{tps}}>, allows ref struct
                    {
                        bool froze = Gate.FreezeAlone(); // as ForEachBatch
                        try
                        {
                            Masked<{{tps}}, TJob>(ref job, in filter);
                        }
                        finally
                        {
                            if (froze) Gate.ThawAlone();
                        }
                    }

                    [MethodImpl(MethodImplOptions.NoInlining)]
                    private void Masked<{{tps}}, TJob>(ref TJob job, in QueryFilter filter)
                {{cons}}
                        where TJob : struct, IForEachMasked<{{tps}}>, allows ref struct
                    {
                        var match = Match<{{tps}}, TJob>(TJob.OneQuery, in filter, {{List(n, i => $"out var b{i}")}});
                        var archetypes = match.Archetypes;
                        for (int ai = 0; ai < archetypes.Length; ai++)
                        {
                            var archetype = archetypes[ai];
                            var rows = new RowFilter(match.Filters[ai], filter.Tick);
                            var (first, count) = filter.Rows(ai, archetype.Count);
                            int mode = rows.Mode(archetype);
                            if (archetype.AliveCount == 0 || mode == RowFilter.None || first >= count) continue;
                            if (mode == RowFilter.Test) MaskedRuns<{{tps}}, TJob>(ref job, archetype, rows, first, count, {{bits}});
                            else ForEachBatchRuns<{{tps}}, TJob>(ref job, archetype, rows, false, first, count, {{bits}}); // every row passes: runs
                        }
                    }

                    /// <summary>
                    /// The rows [<paramref name="first"/>, <paramref name="count"/>) of a table whose rows must be tested, word by
                    /// word: whole words make runs, the others go to the job with their passing rows (a table of <c>Masked</c>,
                    /// or a chunk of a parallel masked pass, which ends on a word or at the table's end).
                    /// Out of line, called once per table or chunk: the job's masked Execute and its vector loops inline into
                    /// this walk, under the inliner's budget of this method, which the JIT sizes from the root's own IL. Inlined
                    /// into a chunk's <c>Run</c> (a few loads and a call), a job with two widths of masked loops over lookups
                    /// ran past that budget, and the second width became a call per word.
                    /// </summary>
                    [MethodImpl(MethodImplOptions.NoInlining)]
                    private void MaskedRuns<{{tps}}, TJob>(ref TJob job, Archetype archetype, RowFilter rows, int first, int count, {{List(n, i => $"ushort b{i}")}})
                {{cons}}
                        where TJob : struct, IForEachMasked<{{tps}}>, allows ref struct
                    {
                        // The job readies what its words carry before the first (a call while nothing of the walk is live),
                        // and folds it after the last.
                        TJob.FoldWords(ref job);
                        ref EntityId slots = ref archetype.Slots.Ref0;
                {{Lines(n, i => $"        ref T{i} r{i} = ref archetype.Base<T{i}>(b{i});")}}
                        // The rows of a cache line in every column (row 0 of each is on a line): 64 bytes over the largest
                        // power of two dividing each size, the largest of them. A JIT-time constant.
                        int line = 1 << (31 - BitOperations.LeadingZeroCount((uint)({{List(n, i => $"(64 >> Math.Min(6, BitOperations.TrailingZeroCount(Unsafe.SizeOf<T{i}>())))", " | ")}})));
                        // Word by word: whole words make runs, the others go to the job with their passing rows.
                        bool tombstones = archetype.Count != archetype.AliveCount;
                        var passes = new RowWords(in rows, archetype); // the filter's columns read once, not per word
                        // The pending run: start .. end. No local holds the count of words, nor first (end is first in the first
                        // word, at most row after): the walk holds no register more across the job (RigHolesGenerated).
                        int start = first, end = first;
                        for (int row = first & -64; row < count; row += 64)
                        {
                            int w = row >> 6;
                            int at = Math.Max(row, end); // the pass's first row in its first word
                            ulong range = RowFilter.RowMask(0, count - row) & (ulong.MaxValue << at); // the rows left from row; shift is mod 64
                            ulong bits = passes.Word(in rows, in archetype, w) & range;
                            if (tombstones && bits != 0) bits &= AliveRows(ref Unsafe.Add(ref slots, row), Math.Min(64, count - row));
                            // A word that does not continue the pending run ends it, before the word goes to the job: the
                            // job sees the rows in table order (the rows it marks, the records it emits and its partial
                            // results follow that order, as the method's own would).
                            bool whole = bits == range;
                            if (end > start && (!whole || end != at))
                            {
                                MaskedRun<{{tps}}, TJob>(ref job, in archetype, start, end - start, {{bits}});
                                start = end;
                            }

                            if (whole)
                            {
                                // The whole words after it join the run at once where one column decides (4 words per
                                // compare; a table with tombstones tests each word's ids).
                                if (end != at) start = at;
                                int past = tombstones ? w + 1 : passes.WholeEnd(w + 1, count >> 6);
                                end = Math.Min(past << 6, count);
                                row = (past - 1) << 6;
                                continue;
                            }

                            if (bits == 0)
                            {
                                // words without a passing row, or no Changed column reaches
                                row = (passes.NextPassing(in rows, in archetype, w + 1, (count + 63) >> 6) - 1) << 6;
                                continue;
                            }

                            // From the line of its first passing row (not before the pass's first row): the job's vectors
                            // load and store whole lines; from the row itself, every 512-bit one split across two
                            // (KernelBenchmark.Move2Gaps, 0.84-0.90x).
                            // To the end of its last passing row's line too (not past the rows): whole vectors, no tail loop for a word.
                            // A line of 64 rows (a byte column) is the word itself: no bit scan.
                            int low = line == 64 ? at : Math.Max(at, (row + BitOperations.TrailingZeroCount(bits)) & -line);
                            int high = Math.Min(count, line == 64 ? row + 64 : (row + 63 - BitOperations.LeadingZeroCount(bits) | line - 1) + 1);
                            // One row: that row alone, not its line (a changed row here and there: ChangeTrackingBenchmark).
                            if ((bits & (bits - 1)) == 0)
                            {
                                low = row + BitOperations.TrailingZeroCount(bits);
                                high = low + 1;
                            }

                            ulong passing = bits >> (low & 63);
                {{StampWord(n, "            ", "w", "bits")}}
                            job.Execute(new EntitySpan(this, archetype, low, ref Unsafe.Add(ref slots, low), high - low), passing, {{List(n, i => $"MemoryMarshal.CreateSpan(ref Unsafe.Add(ref r{i}, low), high - low)")}});
                            if (passes.Sparse) row = (passes.NextPassing(in rows, in archetype, (row >> 6) + 1, (count + 63) >> 6) - 1) << 6;
                        }

                        if (end > start) MaskedRun<{{tps}}, TJob>(ref job, in archetype, start, end - start, {{bits}});
                        TJob.FoldWords(ref job); // the partial results the words carried, once per table or chunk
                    }

                    /// <summary>
                    /// A run of whole words of <c>MaskedRuns</c>: the job's loop over rows that all pass. Out of line, so the
                    /// walk over words holds only its own state (with the job inlined at each run, the masked words'
                    /// loop paid for it: LateHolesBenchmark.Step); a call per run of words is nothing beside its rows. The table by
                    /// reference: the walk's parameter stays in its frame home, never in a register the masked words hold
                    /// across the job's cold calls (lane-kernel.md, "Shape 25").
                    /// </summary>
                    [MethodImpl(MethodImplOptions.NoInlining)]
                    private void MaskedRun<{{tps}}, TJob>(ref TJob job, in Archetype archetype, int start, int length, {{List(n, i => $"ushort b{i}")}})
                {{cons}}
                        where TJob : struct, IForEachMasked<{{tps}}>, allows ref struct
                    {
                        ref EntityId slots = ref archetype.Slots.Ref0;
                {{Lines(n, i => $"        ref T{i} r{i} = ref archetype.Base<T{i}>(b{i});")}}
                {{BatchRun(n, "        ", "start", "length")}}
                    }

                    /// <summary>A chunk of a parallel masked pass: <c>MaskedRuns</c> in a table whose rows must be tested, else its runs.</summary>
                    private void ForEachMaskedChunk<{{tps}}, TJob>(ref TJob job, Archetype archetype, RowFilter rows, int start, int end, {{List(n, i => $"ushort b{i}")}})
                {{cons}}
                        where TJob : struct, IForEachMasked<{{tps}}>, allows ref struct
                    {
                        if (rows.Mode(archetype) == RowFilter.Test) MaskedRuns<{{tps}}, TJob>(ref job, archetype, rows, start, end, {{bits}});
                        else ForEachBatchRuns<{{tps}}, TJob>(ref job, archetype, rows, false, start, end, {{bits}});
                    }

                {{ParallelLoop(n, "ForEachMasked", "IForEachMasked")}}
                {{ParallelLoop(n, "ForEachBatch", "IForEachBatch")}}
                    /// <summary>
                    /// The runs of rows [<paramref name="start"/>, <paramref name="end"/>) of a table, a nonempty range of a table
                    /// some row of which may pass: a table of <c>Batches</c>, a table of <c>Masked</c> whose rows all pass, a chunk
                    /// of a parallel batch pass. A dense range is a single call.
                    /// </summary>
                    private void ForEachBatchChunk<{{tps}}, TJob>(ref TJob job, Archetype archetype, RowFilter rows, int start, int end, {{List(n, i => $"ushort b{i}")}})
                {{cons}}
                        where TJob : struct, IForEachBatch<{{tps}}>, allows ref struct
                        => ForEachBatchRuns<{{tps}}, TJob>(ref job, archetype, rows, rows.Mode(archetype) == RowFilter.Test, start, end, {{bits}});

                    /// <summary>
                    /// <c>ForEachBatchChunk</c> with the table's mode known (<paramref name="test"/>: its rows must be tested),
                    /// which the sequential passes have computed already.
                    /// </summary>
                    private void ForEachBatchRuns<{{tps}}, TJob>(ref TJob job, Archetype archetype, RowFilter rows, bool test, int start, int end, {{List(n, i => $"ushort b{i}")}})
                {{cons}}
                        where TJob : struct, IForEachBatch<{{tps}}>, allows ref struct
                    {
                        if (test || archetype.Count != archetype.AliveCount)
                        {
                            ForEachBatchGaps<{{tps}}, TJob>(ref job, archetype, rows, test, start, end, {{bits}});
                            return;
                        }

                        ref EntityId slots = ref archetype.Slots.Ref0;
                {{Lines(n, i => $"        ref T{i} r{i} = ref archetype.Base<T{i}>(b{i});")}}
                {{BatchRun(n, "        ", "start", "end - start")}}
                    }

                    /// <summary>
                    /// <c>ForEachBatchRuns</c> over a table with rows to skip (tombstones, or rows the filter tests): one run between
                    /// two gaps at a time. A method of its own: a runner inlines the job's loops at each call of the job, and a table
                    /// without gaps, the runs past tombstones and the tested ones in one method took the larger jobs past the 512 locals the
                    /// JIT inlines into it.
                    /// </summary>
                    [MethodImpl(MethodImplOptions.NoInlining)]
                    private void ForEachBatchGaps<{{tps}}, TJob>(ref TJob job, Archetype archetype, RowFilter rows, bool test, int start, int end, {{List(n, i => $"ushort b{i}")}})
                {{cons}}
                        where TJob : struct, IForEachBatch<{{tps}}>, allows ref struct
                    {
                        ref EntityId slots = ref archetype.Slots.Ref0;
                {{Lines(n, i => $"        ref T{i} r{i} = ref archetype.Base<T{i}>(b{i});")}}
                        for (int at = start; test ? rows.NextRun(archetype, ref at, end, out int length) : archetype.NextRun(ref at, end, out length); at += length)
                        {
                {{BatchRun(n, "            ", "at", "length")}}
                        }
                    }

                    /// <summary>Enumerate entities having all of <c>{{tps}}</c> (and matching <paramref name="filter"/>). Allocation-free.</summary>
                    [MethodImpl(MethodImplOptions.AggressiveInlining)]
                    public QueryEnumerator<{{tps}}> Query<{{tps}}>(in QueryFilter filter = default)
                {{cons}}
                    {
                        filter.Whole(); // a slice is for passes: a query sees every matching row
                        var match = Match<{{tps}}>(in filter, {{List(n, i => $"out var b{i}")}});
                        return new QueryEnumerator<{{tps}}>(this, match, filter.Tick, {{bits}});
                    }

                    /// <summary>
                    /// Enumerate entities having all of <c>{{tps}}</c> (and matching <paramref name="filter"/>) to read
                    /// them: the items hand out <c>ref readonly</c> refs and stamp nothing, so a <c>[Changed&lt;T&gt;]</c>
                    /// reader does not see a row as written because it was read (<see cref="Query{{"{"}}{{tps}}{{"}"}}"/> stamps the
                    /// rows of tracked components it visits). Allocation-free.
                    /// </summary>
                    [MethodImpl(MethodImplOptions.AggressiveInlining)]
                    public ReadEnumerator<{{tps}}> Read<{{tps}}>(in QueryFilter filter = default)
                {{cons}}
                    {
                        filter.Whole();
                        var match = Match<{{tps}}>(in filter, {{List(n, i => $"out var b{i}")}});
                        return new ReadEnumerator<{{tps}}>(this, match, filter.Tick, {{bits}});
                    }

                    /// <summary>Number of alive entities having all of <c>{{tps}}</c>. O(matching archetypes), plus O(rows / 64) for tables with rows to test.</summary>
                    [MethodImpl(MethodImplOptions.AggressiveInlining)]
                    public int Count<{{tps}}>(in QueryFilter filter = default)
                {{cons}}
                    {
                        filter.Whole();
                        return Match<{{tps}}>(in filter, {{List(n, i => "out _")}}).CountAlive(filter.Tick);
                    }

                    /// <summary>Whether any alive entity has all of <c>{{tps}}</c>. O(matching archetypes), plus O(rows / 64) for tables with rows to test; early exit.</summary>
                    [MethodImpl(MethodImplOptions.AggressiveInlining)]
                    public bool Any<{{tps}}>(in QueryFilter filter = default)
                {{cons}}
                    {
                        filter.Whole();
                        return Match<{{tps}}>(in filter, {{List(n, i => "out _")}}).AnyAlive(filter.Tick);
                    }

                    /// <summary>
                    /// Destroy every alive entity having all of <c>{{tps}}</c> (and matching <paramref name="filter"/>) and return
                    /// how many. One pass through the structural gate: O(matching archetypes + rows). Owner thread only (see docs/content/guide/performance/threading.md).
                    /// </summary>
                    public int DestroyAll<{{tps}}>(in QueryFilter filter = default)
                {{cons}}
                    {
                        filter.Whole();
                        return DestroyMatching(Match<{{tps}}>(in filter, {{List(n, i => "out _")}}), filter.Tick);
                    }

                    /// <summary>
                    /// Whether a pass over these entities that destroys some of them ends alike when it destroys them after it:
                    /// no target rule (<see cref="ChildOf"/>, <c>WhenTargetDestroyed</c>) can take another of its rows out of the
                    /// pass. <paramref name="counts"/>: the pass reduces or emits, so a row it did not visit shows. The generated
                    /// vector loop of a method that destroys its entity runs where this is true, the method row by row elsewhere.
                    /// O(the rules and tables of the pass they reach). Owner thread only.
                    /// </summary>
                    [global::System.ComponentModel.EditorBrowsable(global::System.ComponentModel.EditorBrowsableState.Never)]
                    [MethodImpl(MethodImplOptions.NoInlining)] // DestroysAlone<TJob> answers first, inlined
                    public bool DestroysAlone<{{tps}}, TJob>(bool counts, in QueryFilter filter = default)
                {{cons}}
                        where TJob : struct, IForEachBatch<{{tps}}>, allows ref struct
                    {
                        var match = Match<{{tps}}, TJob>(TJob.OneQuery, in filter, {{List(n, i => $"out var b{i}")}}); // the pass's own
                        if (match.RulesVersion != _rulesVersion) FindReaches(match, QueryKey.ForLookup([{{List(n, i => $"b{i}")}}], in filter));
                        return RulesSpare(match, counts);
                    }

                    /// <summary>
                    /// Write the ids of the alive entities having all of <c>{{tps}}</c> (and matching <paramref name="filter"/>)
                    /// into <paramref name="into"/>, in the order <c>Query</c> and <c>Read</c> visit them, until it is full, and
                    /// return how many: a bounded batch of work (the first requests of a tick, the next chunks to unload) to hand
                    /// to <c>DestroyEntities</c>, <c>SaveEntities</c> or a loop that changes structure, which a query loop may
                    /// not. O(matching archetypes), plus the rows read until <paramref name="into"/> is full (a table whose rows
                    /// all match is one copy). Allocation-free.
                    /// </summary>
                    public int CollectIds<{{tps}}>(Span<EntityId> into, in QueryFilter filter = default)
                {{cons}}
                    {
                        filter.Whole();
                        return Match<{{tps}}>(in filter, {{List(n, i => "out _")}}).CollectAlive(filter.Tick, into);
                    }

                    /// <summary>
                    /// Run <paramref name="job"/> on at most <paramref name="maxRows"/> entities having all of
                    /// <c>{{tps}}</c> (and matching <paramref name="filter"/>), the first in the order <c>Query</c> visits
                    /// them, outside any pass: their ids are collected first (<c>CollectIds</c>), then the job runs on each in
                    /// turn with copies of its components, so it may make any change, the calls a pass refuses included
                    /// (<c>LoadEntities</c>, <c>SaveEntities</c>). An entity an earlier run destroyed, or changed so it no
                    /// longer matches, is skipped; the components the job writes (<c>IForEachEntity.WriteMask</c>) are
                    /// written back after it ran, to the row the entity moved to, unless it lost them. What
                    /// <c>[ForEach(MaxRows = N)]</c> methods run as. Returns how many entities the job ran on. O(matching
                    /// archetypes + the rows read until <paramref name="maxRows"/> are collected); allocation-free once warm
                    /// (up to 64 ids on the stack, more in an array the world keeps per nesting level). Owner thread only.
                    /// </summary>
                    public int ForEachCollected<{{tps}}, TJob>(ref TJob job, int maxRows, in QueryFilter filter = default)
                {{cons}}
                        where TJob : struct, IForEachEntity<{{tps}}>, allows ref struct
                    {
                        filter.Whole();
                        if (maxRows <= 0) return 0;
                        var match = Match<{{tps}}>(in filter, {{List(n, i => "out _")}});
                        Span<EntityId> ids = stackalloc EntityId[CollectedOnStack];
                        bool taken = false;
                        int ran = 0;
                        try
                        {
                            if (maxRows > CollectedOnStack)
                            {
                                int matching = match.CountAlive(filter.Tick); // the array's size: the rows there are, not the budget
                                if (matching > CollectedOnStack)
                                {
                                    ids = TakeCollected(Math.Min(maxRows, matching)); // the world's, per nesting level
                                    taken = true;
                                }
                            }

                            int collected = match.CollectAlive(filter.Tick, ids.Slice(0, Math.Min(maxRows, ids.Length)));
                            for (int i = 0; i < collected; i++)
                                if (TryGetEntity(ids[i], out var entity) && entity.RunCollected<{{tps}}, TJob>(ref job, in filter, match))
                                    ran++;
                        }
                        finally
                        {
                            if (taken) ReturnCollected();
                        }

                        return ran;
                    }


                """);
        }

        sb.Append("}\n\npublic readonly partial struct Entity\n{\n");
        for (int n = 1; n <= MaxArity; n++) sb.Append(RunOne(n));
        return sb.Append("}\n").ToString();
    }

    /// <summary>
    /// <c>entity.Run</c>: one entity's job, with the refs a pass gives it (a structural change made by the job moves
    /// the components it writes to the entity's new row, like <c>ForEachEntity</c>).
    /// </summary>
    private static string RunOne(int n)
    {
        string tps = TypeParams(n);
        string refs = Lines(n, i => $"        ref T{i} r{i} = ref At<T{i}>(archetype, slot);\n        if (Unsafe.IsNullRef(ref r{i})) return false;");
        string args = List(n, i => $"ref r{i}");
        string cons = Constraints(n, "        ");
        return $$"""
                /// <summary>
                /// Run <paramref name="job"/> on this entity when it has all of <c>{{tps}}</c>, with the refs
                /// <c>World.ForEachEntity</c> would give it: true when the job ran, false when the entity lacks a
                /// component or is not alive. The components the job writes (<c>IForEachEntity.WriteMask</c>) count as
                /// written; a structural change the job makes takes effect at once, and those writes are carried over to
                /// the entity's new row (also when the job throws). A job implementing <see cref="INoStructuralChanges"/>
                /// skips that bookkeeping. O(1), allocation-free.
                /// </summary>
                [MethodImpl(MethodImplOptions.AggressiveInlining)]
                public bool Run<{{tps}}, TJob>(ref TJob job)
            {{cons}}
                    where TJob : struct, IForEachEntity<{{tps}}>, allows ref struct
                {
                    var archetype = LocateArchetype(out int slot, false);
                    if (archetype == null) return false;
            {{refs}}
                    RunJob<{{tps}}, TJob>(ref job, archetype, slot, {{args}});
                    return true;
                }

                /// <summary>
                /// <see cref="Run{{{tps}}, TJob}(ref TJob)"/> when the entity also passes <paramref name="filter"/>, tested
                /// as a query tests a row (<c>Without</c>, <c>WithAny</c>, <c>Changed</c>, <c>InGroup</c>): false, without running
                /// the job, when it does not. O(components the filter names).
                /// </summary>
                [MethodImpl(MethodImplOptions.AggressiveInlining)]
                public bool Run<{{tps}}, TJob>(ref TJob job, in QueryFilter filter)
            {{cons}}
                    where TJob : struct, IForEachEntity<{{tps}}>, allows ref struct
                    => Run<{{tps}}, TJob>(ref job, in filter, filter.Tick);

                /// <summary>
                /// <see cref="Run{{{tps}}, TJob}(ref TJob, in QueryFilter)"/> with <paramref name="since"/> as the filter's
                /// tick: its <c>Changed</c> components must have been written (its <c>Removed</c> ones removed) at or after
                /// <paramref name="since"/>. The same test as <c>filter.Since(since)</c>, without the copy of the filter
                /// (a static filter, as the entry point of an <c>[EntityMethod, Changed&lt;T&gt;]</c> method passes it).
                /// O(components the filter names).
                /// </summary>
                [MethodImpl(MethodImplOptions.AggressiveInlining)]
                public bool Run<{{tps}}, TJob>(ref TJob job, in QueryFilter filter, ulong since)
            {{cons}}
                    where TJob : struct, IForEachEntity<{{tps}}>, allows ref struct
                {
                    filter.Whole();
                    var archetype = LocateArchetype(out int slot, false);
                    if (archetype == null) return false;
                    // The filter first: it rules out an entity (a dead one) before any column is looked up.
                    if (filter.HasOverflow ? !World.RowPasses(_world.Match<{{tps}}>(in filter, {{List(n, i => "out _")}}), archetype, slot, since) : !filter.Passes(archetype, slot, since))
                        return false;
            {{refs}}
                    RunJob<{{tps}}, TJob>(ref job, archetype, slot, {{args}});
                    return true;
                }

                /// <summary>
                /// The job of <c>World.ForEachCollected</c> on this entity, outside any pass: false when it is not
                /// alive, lacks a component or fails <paramref name="filter"/>. The job gets copies of the components (a
                /// structural change it makes moves rows, and with no pass running nothing keeps a ref to the old row);
                /// those it writes go back to the row the entity is in after it ran, stamped, unless it lost them.
                /// </summary>
                internal bool RunCollected<{{tps}}, TJob>(ref TJob job, in QueryFilter filter, QueryMatch match)
            {{cons}}
                    where TJob : struct, IForEachEntity<{{tps}}>, allows ref struct
                {
                    var archetype = LocateArchetype(out int slot, false);
                    if (archetype == null) return false;
                    if (filter.HasOverflow ? !World.RowPasses(match, archetype, slot, filter.Tick) : !filter.Passes(archetype, slot, filter.Tick))
                        return false;
            {{Lines(n, i => $"        ref T{i} r{i} = ref At<T{i}>(archetype, slot);\n        if (Unsafe.IsNullRef(ref r{i})) return false;\n        var c{i} = r{i};")}}
                    job.Execute(this, {{List(n, i => $"ref c{i}")}});
                    if (TJob.WriteMask == 0) return true;
                    archetype = LocateArchetype(out slot, false); // where the job left the entity
                    if (archetype == null) return true;
                    var world = _world;
            {{Lines(n, i => $"        if ((TJob.WriteMask & {1 << (i - 1)}) != 0 && !Unsafe.IsNullRef(ref r{i} = ref At<T{i}>(archetype, slot)))\n        {{\n            r{i} = c{i};\n            archetype.Stamp<T{i}>(slot, world.ChangeTick);\n        }}")}}
                    return true;
                }

                /// <summary>The job of <c>Run</c> on row <paramref name="slot"/>, whose refs are given.</summary>
                private void RunJob<{{tps}}, TJob>(ref TJob job, Archetype archetype, int slot, {{List(n, i => $"ref T{i} r{i}")}})
            {{cons}}
                    where TJob : struct, IForEachEntity<{{tps}}>, allows ref struct
                {
                    var world = _world;
            {{Lines(n, i => $"        if ((TJob.WriteMask & ~TJob.SelfStamped & {1 << (i - 1)}) != 0) archetype.Stamp<T{i}>(slot, world.ChangeTick);")}}
                    if (typeof(INoStructuralChanges).IsAssignableFrom(typeof(TJob))) // a JIT-time constant
                    {
                        // A broken promise throws instead of moving the row under the refs. The owner's plain freeze:
                        // an atomic one would cost more than the rest of the call.
                        bool froze = world.Gate.FreezeAlone();
                        try
                        {
                            job.Execute(this, {{args}});
                        }
                        finally
                        {
                            if (froze) world.Gate.ThawAlone();
                        }

                        return;
                    }

                    // Inside a pass a structural change leaves the row where it is (a tombstone): the refs stay valid.
                    int seen = (int)world.StorageVersion;
                    bool alone = world.BeginPassAlone();
                    try
                    {
                        job.Execute(this, {{args}});
                    }
                    finally
                    {
                        if (seen != (int)world.StorageVersion && archetype.Slots[slot].Index < 0)
                        {
                            // The entity moved (or died): its old row is a tombstone that holds the job's writes, which
                            // go to the new row, typed (a component the job removed is not there).
                            ref var meta = ref world.MetaRef(Index);
                            if (meta.Version == Version && world.TableOf(meta) is { } moved)
                            {
            {{Lines(n, i => $"                    if ((TJob.WriteMask & {1 << (i - 1)}) != 0) CarryTo(moved, meta.Slot, in r{i});")}}
                            }
                        }

                        world.EndPassAlone(alone);
                    }
                }


            """;
    }

    /// <summary>
    /// The body of RemoveCore for several components: the row is found once, and passes are told once. The table is not
    /// remembered (<c>OwnTableOf</c>): entities of many tables in turn would pay a GC write barrier each.
    /// </summary>
    private static string TakeRows(int n) =>
        "            var map = world.ByBitOf(meta);\n" +
        "            var table = world.NearTableOf(meta);\n" +
        "            int slot = meta.Slot;\n" +
        "            bool removed = world.Take<T1>(map, table, slot);\n" +
        string.Join("\n", Enumerable.Range(2, n - 1).Select(i => $"            removed |= world.Take<T{i}>(map, table, slot);")) + "\n" +
        "            world.Taken(ref meta, table, removed);";

    /// <summary>
    /// The body of SetCore for several components: a table with every column (the common Set) gets each value through its
    /// column entry; else one move adds every bit, then each value is written.
    /// </summary>
    private static string SetRows(int n, string signature) =>
        Lines(n, i => $"            world.Claim(id, in c{i});") + "\n" +
        Lines(n, i => $"            ushort b{i} = ComponentType<T{i}>.Bit;") + "\n" +
        "            var map = world.ByBitOf(meta);\n" +
        $"            if ({string.Join(" && ", Enumerable.Range(1, n).Select(i => $"World.HasColumn(map, b{i})"))})\n            {{\n" +
        Lines(n, i => $"                world.Give(map, in meta, in c{i});") + "\n            }\n            else\n            {\n" +
        $"                var table = world.AddBits(ref meta, id, [{List(n, i => $"b{i}")}], {signature});\n" +
        Lines(n, i => $"                Unsafe.Add(ref table.Base<T{i}>(b{i}), meta.Slot) = c{i};") + "\n" +
        Lines(n, i => $"                world.StampRow<T{i}>(in meta);") + "\n            }\n" +
        Lines(n, i => $"            world.Written(id, version, in c{i});");

    /// <summary>Stamp row <paramref name="row"/> of every component the job writes (only tracked ones emit code).</summary>
    private static string StampRow(int n, string indent, string row) =>
        Lines(n, i => $"{indent}    if ((TJob.WriteMask & ~TJob.SelfStamped & {1 << (i - 1)}) != 0) s{i}.Visit<T{i}>({row}, tick);");

    /// <summary>
    /// The stamps of <see cref="StampRow"/>, looked up once per call of a loop that ends at a structural change, and the
    /// pass's tick.
    /// </summary>
    private static string Stamps(int n, string indent) =>
        $"{indent}    ulong tick = _changeTick;\n" +
        Lines(n, i => $"{indent}    var s{i} = (TJob.WriteMask & ~TJob.SelfStamped & {1 << (i - 1)}) != 0 ? archetype.Visiting<T{i}>() : default;");

    /// <summary>A run of <paramref name="length"/> rows from <paramref name="start"/>: stamped, then the job's batch Execute.</summary>
    private static string BatchRun(int n, string indent, string start, string length) =>
        StampRows(n, indent, start, $"({length})") + "\n" + indent
        + $"    job.Execute(new EntitySpan(this, archetype, {start}, ref Unsafe.Add(ref slots, {start}), {length}), {List(n, i => $"MemoryMarshal.CreateSpan(ref Unsafe.Add(ref r{i}, {start}), {length})")});";

    /// <summary>
    /// Stamp the rows <paramref name="rows"/> (bits) of word <paramref name="word"/> of every tracked component the job
    /// writes. The test of the type is the caller's: inside StampWord the call still null-checked the table and read the
    /// world's tick for a component without ticks, which kept both live in a walk over words (lane-kernel.md "Shape 25").
    /// </summary>
    private static string StampWord(int n, string indent, string word, string rows) =>
        Lines(n, i => $"{indent}    if ((TJob.WriteMask & ~TJob.SelfStamped & {1 << (i - 1)}) != 0 && default(T{i}) is ITracked) archetype.StampWord<T{i}>({word}, {rows}, _changeTick);");

    /// <summary>Stamp a run of rows of every component the job writes.</summary>
    private static string StampRows(int n, string indent, string start, string count) =>
        Lines(n, i => $"{indent}    if ((TJob.WriteMask & ~TJob.SelfStamped & {1 << (i - 1)}) != 0) archetype.StampRows<T{i}>({start}, {count}, _changeTick);");

    /// <summary>
    /// Drop the per-row advance of the entity rows when the job does not receive the entity (the step becomes 0): a
    /// ref a loop advances but never reads still takes a register, and the refs the job uses then spill to the stack.
    /// </summary>
    private static string Lean(string rowArg, string code) => rowArg.Length > 0
        ? code
        : System.Text.RegularExpressions.Regex.Replace(code, @"\b(ids|idk|idr) = ref Unsafe\.Add\(ref (ids|idk|idr), 1\)", "$1 = ref Unsafe.Add(ref $1, 0)");

    /// <summary>
    /// The dense row loop stepping one index instead of one ref per column, for three or more columns whose element sizes
    /// are all x64 address scales (1, 2, 4 or 8 bytes; a JIT-time constant), followed by <c>else</c> and the ref loop.
    /// The JIT turns the index into a byte offset plus a counter, two steps per row, which pays only against three or
    /// more refs; with fewer it is slower (and an offset inside the element is then not always folded into the address).
    /// </summary>
    private static string IndexedRows(int n, string rowArg) => $$"""
        if ({{string.Join(" && ", Enumerable.Range(1, n).Select(i => $"Unsafe.SizeOf<T{i}>() is 1 or 2 or 4 or 8"))}})
                {
                    nint rowCount = end - start;
                    for (nint i = 0; i < rowCount; i++)
                        job.Execute({{Args(rowArg, List(n, k => $"ref Unsafe.Add(ref r{k}, i)"))}});
                }
                else
        """;

    /// <summary>The arguments of a job call: the entity (none for <c>IForEach</c>), then the component refs.</summary>
    private static string Args(string entity, string refs) => entity.Length == 0 ? refs : entity + ", " + refs;

    /// <summary>
    /// One ForEach flavor: <paramref name="entityArg"/> is what the job receives before the components (nothing, or an
    /// Entity built from the archetype's entity rows).
    /// </summary>
    private static string ForEach(int n, string name, string job, string entityArg, string rowArg, string receives)
    {
        string tps = TypeParams(n);
        string execute = $"job.Execute({Args(entityArg, List(n, i => $"ref r{i}"))});";
        // The row argument inside a run of rows of a word (idk walks the run).
        string rowArgRun = System.Text.RegularExpressions.Regex.Replace(rowArg, @"\bids\b", "idk");
        string rowArgIndexed = System.Text.RegularExpressions.Regex.Replace(rowArg, @"\bids\b", "Unsafe.Add(ref ids, i)");
        // Row loops move one ref per column by one element per row (strength-reduced by hand): with an int index the
        // JIT sign-extends and rebuilds every address, which nearly doubles the cost of a tight loop.
        string advance = List(n, i => $"r{i} = ref Unsafe.Add(ref r{i}, 1)");
        string startAt = Lines(n, i => $"                ref T{i} r{i} = ref Unsafe.Add(ref archetype.Base<T{i}>(b{i}), start);");
        string bits = List(n, i => $"b{i}");
        string ushorts = List(n, i => $"ushort b{i}");
        // The lean loop over a run of rows: the form of a pass that has changed structure, else the one its table needs.
        string live(string rows) =>
            $"(changing ? {name}Live<{tps}, TJob, Changing>(job, archetype, {rows}, {bits}) : archetype.Count == archetype.AliveCount " +
            $"? {name}Live<{tps}, TJob, NoTombstones>(job, archetype, {rows}, {bits}) : {name}Live<{tps}, TJob, Tombstones>(job, archetype, {rows}, {bits}))";
        return Lean(rowArg, $$"""
                /// <summary>
                /// Run <paramref name="job"/> with {{receives}} for every entity having all of <c>{{tps}}</c> (and matching
                /// <paramref name="filter"/>). The fastest iteration: walks each matching archetype's columns front to back,
                /// O(matching archetypes + rows), allocation-free.
                /// Structural changes inside the job are allowed and take effect immediately: an entity is visited at most
                /// once (entities that enter a matching archetype during the pass are not visited, entities that leave
                /// before their turn are skipped), and when the job changes the archetype of the entity it visits, its
                /// writes through the refs are carried over to the entity's new row (<c>{{job}}.WriteMask</c>). A job
                /// implementing <see cref="INoStructuralChanges"/> skips that bookkeeping.
                /// </summary>
                // Never inlined: a caller that profile-guided inlining grows to hold this loop runs out of inlining
                // budget for the job, which then becomes a call per entity. Called once per pass, the call is free.
                [MethodImpl(MethodImplOptions.NoInlining)]
                public void {{name}}<{{tps}}, TJob>(ref TJob job, in QueryFilter filter = default)
            {{Constraints(n, "        ")}}
                    where TJob : struct, {{job}}<{{tps}}>, allows ref struct
                {
                    if (typeof(INoStructuralChanges).IsAssignableFrom(typeof(TJob)))
                    {
                        // The job promises no structural change (the type test is a JIT-time constant), so its pass keeps no
                        // bookkeeping; the frozen gate turns a broken promise (a change made in a helper the analyzer does
                        // not follow) into an exception instead of torn rows.
                        bool froze = Gate.FreezeAlone(); // the owner's plain freeze, as ForEachBatch
                        try
                        {
                            job = {{name}}Stable<{{tps}}, TJob>(job, in filter);
                        }
                        finally
                        {
                            if (froze) Gate.ThawAlone();
                        }

                        return;
                    }

                    var match = Match<{{tps}}, TJob>(TJob.OneQuery, in filter, {{List(n, i => $"out var b{i}")}});
                    var archetypes = match.Archetypes;

                    // Row counts at the start of the pass: rows appended during the pass are not visited.
                    var filters = match.Filters;
                    ulong since = filter.Tick;
                    // The world's array for this nesting depth, not stackalloc'd: a localloc would keep this method out
                    // of tiered compilation (no OSR, no PGO), and with it the inlining of the job into the loop.
                    int[] counts = PassCounts(archetypes.Length);
                    for (int ai = 0; ai < archetypes.Length; ai++) counts[ai] = archetypes[ai].Count;
                    bool changing = false; // the job has changed structure: its loops go on after changes to the visited entity
                    bool alone = BeginPassAlone(); // a plain count on the owner thread while nothing holds the gate
                    try // a job that throws still ends the pass, so its tombstones are closed
                    {
                        for (int ai = 0; ai < archetypes.Length; ai++)
                        {
                            var archetype = archetypes[ai];
                            var rows = new RowFilter(filters[ai], since);
                            var (first, count) = filter.Rows(ai, counts[ai]); // all rows, or a slice's
                            int mode = rows.Mode(archetype);
                            if (archetype.AliveCount == 0 || mode == RowFilter.None) continue;
                            // The row loops return after a structural change (the next row and the visited entity): the
                            // refs are re-read and the visited entity's writes carried over here, so the loops keep only
                            // their row state live across the job. A table whose rows all pass takes the lean loop.
                            for (int at = first; at < count && mode != RowFilter.None;)
                            {
                                job = mode == RowFilter.All
                                    ? {{live("at, count")}}
                                    : {{name}}LiveTested<{{tps}}, TJob>(job, archetype, rows, at, count, changing, {{bits}});
                                long stop = _stop;
                                if (stop < 0) break; // the rows ran out without a structural change
                                changing = true;
                                at = count - (int)stop;
                                int moved = (int)(stop >> 32);
                                if (archetype.Slots[at - 1].Index < 0) CarryOver(archetype, at - 1, moved, TJob.WriteMask, [{{bits}}]);
                                mode = rows.Mode(archetype); // the change may have made rows fail (or pass)
                            }
                        }
                    }
                    finally
                    {
                        EndPassAlone(alone);
                    }
                }

                /// <summary>
                /// Rows [<paramref name="start"/>, <paramref name="count"/>) of a pass that may make structural changes,
                /// while every row passes the query. Returns the job; sets <c>_stop</c> to -1 when the rows ran out, or,
                /// after a structural change, to the rows left after the visited one (low 32 bits; the caller knows
                /// <paramref name="count"/>) and the visited entity (high 32 bits): the caller refreshes and carries over.
                /// </summary>
                [MethodImpl(MethodImplOptions.NoInlining)] // per table or run: kept out of the caller, which profile-guided
                // inlining would otherwise grow until the loop's refs spill to the stack
                private TJob {{name}}Live<{{tps}}, TJob, TRows>(TJob job, Archetype archetype, int start, int count, {{ushorts}})
            {{Constraints(n, "        ")}}
                    where TJob : struct, {{job}}<{{tps}}>, allows ref struct
                    where TRows : struct
                {
                    // TRows is NoTombstones when the table had none at the call: one appears only with a structural
                    // change (a destroy or a move bumps StorageVersion), which ends the loop, so it tests no row. Changing is
                    // the form of a job that has changed structure in this pass: it goes on after a change to the visited
                    // entity's own row. The others leave the loop at any change, and so hold no call: a call here, however
                    // rare, would keep the job's floats in the frame at every row (no vector register survives one).
                    // The loop walks refs up to an end ref: no row index or count stays live across the job (the row
                    // is computed only to stamp a tracked write), so the job's own values keep more registers. The
                    // version seen stays in memory (Volatile.Read takes its address): one load per row, while held in
                    // a register it pushes a column ref out, which is then stored and reloaded every row, a dependency
                    // chain through memory (a structural job's call leaves too few callee-saved registers for all).
                    int seen = (int)StorageVersion;
                    ref EntityId slots = ref archetype.Slots.Ref0;
                    ref EntityId idp = ref Unsafe.Add(ref slots, start);
                    ref EntityId end = ref Unsafe.Add(ref slots, count);
            {{startAt}}
            {{Stamps(n, "        ")}}
                    for (; Unsafe.IsAddressLessThan(ref idp, ref end); idp = ref Unsafe.Add(ref idp, 1), {{advance}})
                    {
                        if (typeof(TRows) != typeof(NoTombstones) && idp.Index < 0) continue; // a JIT-time test

            {{StampRow(n, "            ", "(int)((nuint)Unsafe.ByteOffset(ref slots, ref idp) / (nuint)Unsafe.SizeOf<EntityId>())")}}
                        {{execute}}

                        if (Volatile.Read(ref seen) != (int)StorageVersion)
                        {
                            if (typeof(TRows) == typeof(Changing) && OnlyItself(idp.Index, seen))
                            {
                                seen = (int)StorageVersion; // no other row changed, and none moved
                                continue;
                            }

                            _stop = (long)VisitedId(idp) << 32 | (uint)(Unsafe.ByteOffset(ref idp, ref end) / Unsafe.SizeOf<EntityId>() - 1);
                            return job;
                        }
                    }

                    _stop = -1;
                    return job;
                }

                /// <summary>
                /// The rows from <paramref name="start"/> of a pass that may make structural changes, testing presence
                /// bits: words that pass whole join one run through the lean loop, the passing rows of any other word run
                /// one by one (<c>{{name}}Bits</c>), a word of failing rows costs one load. Returns like
                /// <c>{{name}}Live</c>.
                /// </summary>
                [MethodImpl(MethodImplOptions.NoInlining)] // per table: kept out of the caller like the lean loop
                private TJob {{name}}LiveTested<{{tps}}, TJob>(TJob job, Archetype archetype, RowFilter rows, int start, int count, bool changing, {{ushorts}})
            {{Constraints(n, "        ")}}
                    where TJob : struct, {{job}}<{{tps}}>, allows ref struct
                {
                    // Only finds the rows: the job runs in the two row loops, each a small method of its own that the
                    // JIT inlines the job into with registers to spare (a loop of whole words would pay a call per short
                    // run of a word with failing rows, a loop by bit would walk a full word bit by bit).
                    int words = (count + 63) >> 6;
                    int run = -1; // the first row of the whole words not run yet
                    int ahead = 4; // whole words a run may span, doubled after each run without a structural change
                    ulong from = ulong.MaxValue << start; // the first word's rows before start fail (the shift is mod 64)
                    for (int w = start >> 6; w < words; w++, from = ulong.MaxValue)
                    {
                        ulong pass = rows.Word(archetype, w) & from;
                        if (pass == from && (w + 1) << 6 <= count)
                        {
                            if (run < 0) run = (w << 6) + BitOperations.TrailingZeroCount(from);
                            // The whole words that follow, at once when one presence column decides (else none).
                            w = rows.WholeEnd(archetype, w + 1, Math.Min(count >> 6, (run >> 6) + ahead)) - 1;
                            // A bounded lookahead: a structural change ends the run, and the pass then comes back here
                            // and finds its words again (unbounded, a table of passing rows would be scanned per change).
                            // Doubling from 4 words keeps the words scanned again within twice the rows run since the
                            // last change, while a long stretch without changes takes few runs.
                            if ((w + 1) - (run >> 6) < ahead) continue;
                            job = {{live("run, (w + 1) << 6")}};
                            if (Stopped((w + 1) << 6, count)) return job;
                            run = -1;
                            ahead = Math.Min(ahead * 2, 1024);
                            continue;
                        }

                        if (run >= 0)
                        {
                            job = {{live("run, w << 6")}};
                            if (Stopped(w << 6, count)) return job;
                            run = -1;
                        }

                        pass &= RowFilter.RowMask(w, count);
                        if (pass == 0)
                        {
                            w = rows.NextPassing(archetype, w + 1, words) - 1; // words without passing rows
                            continue;
                        }

                        job = changing ? {{name}}Bits<{{tps}}, TJob, Changing>(job, archetype, w, pass, count, {{bits}}) : {{name}}Bits<{{tps}}, TJob, Tombstones>(job, archetype, w, pass, count, {{bits}});
                        if (_stop >= 0) return job;
                    }

                    if (run >= 0)
                    {
                        job = {{live("run, words << 6")}}; // whole words: <= count
                        if (Stopped(words << 6, count)) return job;
                    }

                    _stop = -1;
                    return job;
                }

                /// <summary>
                /// The rows of word <paramref name="w"/> set in <paramref name="pass"/>, one by one, in a pass that may make
                /// structural changes. Returns like <c>{{name}}Live</c> (rows left counted to <paramref name="count"/>).
                /// </summary>
                [MethodImpl(MethodImplOptions.NoInlining)] // per word: the row comes from the bit, no ref per column stays live
                private TJob {{name}}Bits<{{tps}}, TJob, TRows>(TJob job, Archetype archetype, int w, ulong pass, int count, {{ushorts}})
            {{Constraints(n, "        ")}}
                    where TJob : struct, {{job}}<{{tps}}>, allows ref struct
                    where TRows : struct
                {
                    int seen = (int)StorageVersion;
                    ref EntityId slots = ref archetype.Slots.Ref0;
            {{Lines(n, i => $"            ref T{i} c{i} = ref archetype.Base<T{i}>(b{i});")}}
            {{Stamps(n, "        ")}}
                    for (; pass != 0; pass &= pass - 1)
                    {
                        int row = (w << 6) + BitOperations.TrailingZeroCount(pass);
                        ref EntityId idp = ref Unsafe.Add(ref slots, row);
                        if (idp.Index < 0) continue; // tombstone
            {{Lines(n, i => $"            ref T{i} r{i} = ref Unsafe.Add(ref c{i}, row);")}}

            {{StampRow(n, "        ", "row")}}
                        {{execute}}

                        if (Volatile.Read(ref seen) != (int)StorageVersion)
                        {
                            if (typeof(TRows) == typeof(Changing) && OnlyItself(idp.Index, seen))
                            {
                                seen = (int)StorageVersion; // no other row changed, and none moved
                                continue;
                            }

                            _stop = (long)VisitedId(idp) << 32 | (uint)(count - 1 - row);
                            return job;
                        }
                    }

                    _stop = -1;
                    return job;
                }

                /// <summary>The pass of a job that makes no structural change, inside the frozen gate.</summary>
                [MethodImpl(MethodImplOptions.NoInlining)] // the pass's loop, apart from the gate's try/finally
                private TJob {{name}}Stable<{{tps}}, TJob>(TJob job, scoped in QueryFilter filter)
            {{Constraints(n, "        ")}}
                    where TJob : struct, {{job}}<{{tps}}>, allows ref struct
                {
                    var match = Match<{{tps}}, TJob>(TJob.OneQuery, in filter, {{List(n, i => $"out var b{i}")}});
                    var archetypes = match.Archetypes;
                    // The job cannot change rows or reallocate storage. The row
                    // loops live in small methods of their own, so the JIT keeps their refs in registers. They take the
                    // job by value and return it: its fields are locals there (registers, not reloaded every row), and
                    // a job of up to 16 bytes travels in registers, so no pointer back to it stays live across the
                    // loop. A job that calls out on some rows (a write barrier, a structural change) clobbers the
                    // caller-saved registers, and with one more value held across the call a row ref would spill and
                    // round-trip the stack every row.
                    for (int ai = 0; ai < archetypes.Length; ai++)
                    {
                        var archetype = archetypes[ai];
                        var rows = new RowFilter(match.Filters[ai], filter.Tick);
                        var (first, count) = filter.Rows(ai, archetype.Count); // all rows, or a slice's (from a word's first row)
                        int mode = rows.Mode(archetype);
                        if (archetype.AliveCount == 0 || mode == RowFilter.None || first >= count) continue;
                        if (mode == RowFilter.Test)
                            job = {{name}}Filtered<{{tps}}, TJob>(job, archetype, rows, first, count, {{bits}});
                        else if (archetype.Count == archetype.AliveCount)
                            job = {{name}}Rows<{{tps}}, TJob>(job, archetype, first, count, {{bits}}); // dense table
                        else // tombstones: runs of alive rows, found with vectorized scans
                            for (int start = first; archetype.NextRun(ref start, count, out int length); start += length)
                                job = {{name}}Rows<{{tps}}, TJob>(job, archetype, start, start + length, {{bits}});
                    }

                    return job;
                }

                /// <summary>Rows [<paramref name="start"/>, <paramref name="end"/>) of a stable pass: every row is alive.</summary>
                [MethodImpl(MethodImplOptions.NoInlining)] // per table or run: kept out of the caller, which profile-guided
                // inlining would otherwise grow until the loop's refs spill to the stack
                private TJob {{name}}Rows<{{tps}}, TJob>(TJob job, Archetype archetype, int start, int end, {{ushorts}})
            {{Constraints(n, "        ")}}
                    where TJob : struct, {{job}}<{{tps}}>, allows ref struct
                {
                    ref EntityId ids = ref Unsafe.Add(ref archetype.Slots.Ref0, start);
            {{startAt}}
            {{StampRows(n, "        ", "start", "end - start")}}
            {{(n >= 3 ? IndexedRows(n, rowArgIndexed) : "")}}
                    {
                        // The first column's end bounds the loop: no counter to step besides the refs.
                        ref T1 stop = ref Unsafe.Add(ref r1, end - start);
                        for (; Unsafe.IsAddressLessThan(ref r1, ref stop); ids = ref Unsafe.Add(ref ids, 1), {{advance}})
                            job.Execute({{Args(rowArg, List(n, i => $"ref r{i}"))}});
                    }

                    return job;
                }

                /// <summary>
                /// A stable pass over rows [<paramref name="start"/>, <paramref name="count"/>) of a table with rows lacking a
                /// queried component (<paramref name="start"/> is a multiple of 64): the refs walk every row like a dense
                /// table, 64 presence bits per load decide which rows run (a word with none skips 64 rows).
                /// </summary>
                [MethodImpl(MethodImplOptions.NoInlining)] // per table or run: kept out of the caller, which profile-guided
                // inlining would otherwise grow until the loop's refs spill to the stack
                private TJob {{name}}Filtered<{{tps}}, TJob>(TJob job, Archetype archetype, RowFilter rows, int start, int count, {{ushorts}})
            {{Constraints(n, "        ")}}
                    where TJob : struct, {{job}}<{{tps}}>, allows ref struct
                {
                    bool tombstones = archetype.Count != archetype.AliveCount;
                    ref EntityId ids = ref Unsafe.Add(ref archetype.Slots.Ref0, start);
            {{startAt}}
                    int words = (count + 63) >> 6;
                    for (int w = start >> 6; w < words; w++)
                    {
                        int next = rows.NextWord(archetype, w, words);
                        if (next != w)
                        {
                            // Whole words without a passing row (unwritten rows of a Changed filter): skip them.
                            int skip = (next - w) << 6;
                            w = next;
                            if (w >= words) break;
                            ids = ref Unsafe.Add(ref ids, skip);
            {{Lines(n, i => $"                    r{i} = ref Unsafe.Add(ref r{i}, skip);")}}
                        }

                        int left = Math.Min(64, count - (w << 6));
                        // Runs of passing rows (a word that passes whole is one run; a few failing rows split a word into
                        // long runs, a sparse word costs one step per run), each walked like a dense table. The run's refs
                        // are locals of the run, so they stay in registers while the word loop's state waits on the stack.
                        ulong bits = rows.Word(archetype, w) & RowFilter.RowMask(w, count);
                        if (bits == 0 && rows.NextPassing(archetype, w + 1, words) is var to && to > w + 1)
                        {
                            // Words without a passing row (vectorized when one presence column decides): skip them.
                            int skip = (to - w - 1) << 6;
                            w = to - 1; // the step below moves to word `to`
                            ids = ref Unsafe.Add(ref ids, skip);
            {{Lines(n, i => $"                    r{i} = ref Unsafe.Add(ref r{i}, skip);")}}
                        }

                        if (tombstones) bits &= AliveRows(ref ids, left); // rare: the run loops then test nothing
            {{StampWord(n, "            ", "w", "bits")}}
                        while (bits != 0)
                        {
                            int k = BitOperations.TrailingZeroCount(bits);
                            // The shift fills zeros, so ~ stops the run at the word's end at the latest.
                            int end = k + BitOperations.TrailingZeroCount(~(bits >> k));
                            bits = end >= 64 ? 0 : bits & (ulong.MaxValue << end);
                            ref EntityId idk = ref Unsafe.Add(ref ids, k);
            {{Lines(n, i => $"                ref T{i} q{i} = ref Unsafe.Add(ref r{i}, k);")}}
                            for (int run = end - k; run > 0; run--, idk = ref Unsafe.Add(ref idk, 1), {{List(n, i => $"q{i} = ref Unsafe.Add(ref q{i}, 1)")}})
                                job.Execute({{Args(rowArgRun, List(n, i => $"ref q{i}"))}});
                        }

                        ids = ref Unsafe.Add(ref ids, left);
            {{Lines(n, i => $"            r{i} = ref Unsafe.Add(ref r{i}, left);")}}
                    }

                    return job;
                }

            {{ParallelLoop(n, name, job)}}
                /// <summary>One chunk: rows [<paramref name="start"/>, <paramref name="end"/>) of a table, stable pass.</summary>
                private void {{name}}Chunk<{{tps}}, TJob>(ref TJob job, Archetype archetype, RowFilter rows, int start, int end, {{ushorts}})
            {{Constraints(n, "        ")}}
                    where TJob : struct, {{job}}<{{tps}}>
                {
                    if (rows.Mode(archetype) == RowFilter.All && archetype.Count == archetype.AliveCount)
                        job = {{name}}Rows<{{tps}}, TJob>(job, archetype, start, end, {{bits}});
                    else
                        job = {{name}}Filtered<{{tps}}, TJob>(job, archetype, rows, start, end, {{bits}});
                }
            """);
    }

    /// <summary>
    /// <c>{name}Parallel</c> and its chunks (<c>{name}Chunks</c>): one template for every parallel pass. Each pass shape
    /// supplies <c>{name}Chunk</c>, which runs one chunk of rows with the chunk's copy of the job.
    /// </summary>
    private static string ParallelLoop(int n, string name, string job)
    {
        string tps = TypeParams(n);
        string bits = List(n, i => $"b{i}");
        string ushorts = List(n, i => $"ushort b{i}");
        return $$"""
                /// <summary>
                /// <see cref="{{name}}{{{tps}}, TJob}(ref TJob, in QueryFilter)"/> on several threads: the matching rows are cut into chunks (a multiple of
                /// 64 rows: about four per thread, at most <see cref="MaxChunkSize"/>, until a call has measured the rows' cost,
                /// then chunks of about 25 µs for heavy rows and fewer for a short pass; cut by row count for a job that merges, whatever
                /// the threads and the cost, so its result does not depend on them; or <paramref name="chunkSize"/> rounded
                /// up to 64: <c>[ForEach(Parallel = true, ChunkSize = n)]</c>) that the calling thread and up to
                /// <see cref="WorldOptions.MaxDegreeOfParallelism"/> - 1 helper threads run at the same time, each with its own copy of <paramref name="job"/> (state
                /// a job keeps in its fields is not merged back, unless the job merges: <c>Merges</c>, a <c>Reduce&lt;T&gt;</c>;
                /// its copies, one per chunk, the size of the job's fields, are then kept in an array reused by every call and
                /// combined in chunk order). The job must not change structure or write anything
                /// that another row's run reads (a singleton, another entity); nothing else may change the world
                /// during the call. Fewer than two chunks of rows, or a runner already busy, run on the calling thread.
                /// Allocation-free after the first call per job type.
                /// </summary>
                public void {{name}}Parallel<{{tps}}, TJob>(ref TJob job, in QueryFilter filter = default, int chunkSize = 0)
            {{Constraints(n, "        ")}}
                    where TJob : struct, {{job}}<{{tps}}>, INoStructuralChanges
                {
                    var match = Match<{{tps}}, TJob>(TJob.OneQuery, in filter, {{List(n, i => $"out var b{i}")}});
                    // A job that merges is cut by count: rows that fit one chunk of it are its serial pass.
                    int most = TJob.Merges ? MergedChunkRows(match.Archetypes, {{name}}Stamps<{{tps}}, TJob>(), TJob.RowBytes, filter.SliceCount, chunkSize) : 64;
                    if (SmallPass(match, in filter, most, out var table, out var rows, out int first, out int end) is var small and >= 0)
                    {
                        if (small == 0) return;
                        // One chunk: run it here as the chunk would run, on a copy of the job, merged after (the result a
                        // cut into one chunk gives), frozen as a serial pass is (RunChunks).
                        var part = job;
                        bool froze = Gate.FreezeAlone();
                        try
                        {
                            {{name}}Chunk<{{tps}}, TJob>(ref part, table, rows, first, end, {{bits}});
                        }
                        finally
                        {
                            if (froze) Gate.ThawAlone();
                        }

                        if (TJob.Merges) TJob.Merge(ref job, in part);
                        return;
                    }

                    var work = WorkOf<{{name}}Chunks<{{tps}}, TJob>>();
                    if (work.Alone && work.RanAlone(this, match, in filter, chunkSize, most, ref job, {{bits}})) return;
                    int chunks = work.Cut(this, match, in filter, chunkSize, most, ref job, false, {{bits}});
                    try
                    {
                        RunChunks(work, chunks);
                        if (TJob.Merges) work.MergeInto(ref job, chunks); // after the run: the helpers are done with the copies
                    }
                    finally
                    {
                        work.Release();
                    }
                }

                /// <summary>
                /// Whether <typeparamref name="TJob"/> writes a tracked component, stamping change-tick summaries shared by
                /// 4,096 rows (<see cref="ChunkRows(ParallelWork, Archetype[], bool, int, int)"/>): a JIT-time constant.
                /// </summary>
                [MethodImpl(MethodImplOptions.AggressiveInlining)]
                private static bool {{name}}Stamps<{{tps}}, TJob>()
            {{Constraints(n, "        ")}}
                    where TJob : struct, {{job}}<{{tps}}>
                    => {{List(n, i => $"(TJob.WriteMask & {1 << (i - 1)}) != 0 && default(T{i}) is ITracked", " || ")}} || TJob.OptionalWrites.HasComponents;

                /// <summary>The chunks of one <see cref="{{name}}Parallel{{{tps}}, TJob}(ref TJob, in QueryFilter, int)"/> call: (table, first row) pairs.</summary>
                private sealed class {{name}}Chunks<{{tps}}, TJob> : ParallelWork
            {{Constraints(n, "        ")}}
                    where TJob : struct, {{job}}<{{tps}}>
                {
                    public TJob Job;
                    // Each chunk's copy of the job, when it keeps partial results (TJob.Merges): a box per chunk, reused by
                    // every call. Not a TJob[]: the runtime refuses arrays of value types of 64 KB or more (a large Reduce<T>).
                    private Part[] _parts = [];
                    private World _world;
                    private Archetype[] _tables = [];
                    private RowFilter[] _filters = [];
                    private int[] _starts = [], _ends = [];
                    private int _cut; // chunks of the last Cut: Release clears those, not the whole reserve
            {{Lines(n, i => $"            private ushort _b{i};")}}

                    /// <summary>
                    /// Run the pass alone when the work chose to and this run is no probe (<see cref="ParallelWork.StaysAlone"/>):
                    /// its chunks in order on this thread as <see cref="Cut"/> walks them, each on a copy of the job merged
                    /// as it ends (the partial results of a cut, combined in the same order), with no cut kept and no
                    /// runner; frozen as a serial pass is, timed as the runner's run alone. False otherwise: the caller cuts.
                    /// Out of line, so the pass's own method (its one-chunk path inlined) compiles as it did without it.
                    /// </summary>
                    [MethodImpl(MethodImplOptions.NoInlining)]
                    public bool RanAlone(World world, QueryMatch match, in QueryFilter filter, int chunkSize, int merged, ref TJob job, {{ushorts}})
                    {
                        if (!StaysAlone(out bool sample)) return false;
                        bool froze = world.Gate.FreezeAlone();
                        long began = sample ? global::System.Diagnostics.Stopwatch.GetTimestamp() : 0;
                        try
                        {
                            Cut(world, match, in filter, chunkSize, merged, ref job, true, {{bits}});
                        }
                        finally
                        {
                            if (froze) world.Gate.ThawAlone();
                        }

                        if (sample) Took(false, global::System.Diagnostics.Stopwatch.GetTimestamp() - began, 0);
                        return true;
                    }

                    /// <summary>
                    /// Cut the matching rows into chunks (a job that merges: of <paramref name="merged"/> rows); returns how many.
                    /// <paramref name="alone"/>: run each chunk as it is cut instead, on a copy of the job, merged into
                    /// <paramref name="job"/> as it ends (the order MergeInto takes), keeping nothing.
                    /// </summary>
                    public int Cut(World world, QueryMatch match, in QueryFilter filter, int chunkSize, int merged, ref TJob job, bool alone, {{ushorts}})
                    {
                        _world = world;
                        Job = job;
            {{Lines(n, i => $"            _b{i} = b{i};")}}
                        int chunks = 0;
                        var archetypes = match.Archetypes;
                        bool stamps = {{name}}Stamps<{{tps}}, TJob>();
                        if (TJob.Merges) Items = 0; // cut by count: nothing to learn
                        int size = TJob.Merges ? merged : world.ChunkRows(this, archetypes, stamps, filter.SliceCount, chunkSize);
                        bool open = stamps && (size & 4095) != 0; // chunks split blocks: open them first (Archetype.OpenBlocks)
                        for (int a = 0; a < archetypes.Length; a++)
                        {
                            var archetype = archetypes[a];
                            var rows = new RowFilter(match.Filters[a], filter.Tick);
                            if (archetype.AliveCount == 0 || rows.Mode(archetype) == RowFilter.None) continue;
                            var (first, end) = filter.Rows(a, archetype.Count); // all rows, or a slice's (from a word's first row)
                            if (open)
                            {
                                ulong tick = world.ChangeTick;
            {{Lines(n, i => $"                    if ((TJob.WriteMask & {1 << (i - 1)}) != 0) archetype.OpenBlocks<T{i}>(first, end, tick);")}}
                                if (TJob.OptionalWrites.HasComponents) archetype.OpenBlocks(TJob.OptionalWrites, first, end, tick);
                            }
                            // Chunks end on multiples of size, not size rows after a slice's start: a slice starts at any
                            // word, and two chunks of one unopened 4,096-row block would race on its change-tick summary.
                            for (int start = first, stop; start < end; start = stop)
                            {
                                stop = Math.Min(start - start % size + size, end);
                                if (alone)
                                {
                                    var part = Job;
                                    world.{{name}}Chunk<{{tps}}, TJob>(ref part, archetype, rows, start, stop, {{bits}});
                                    if (TJob.Merges) TJob.Merge(ref job, in part);
                                    chunks++;
                                    continue;
                                }

                                if (chunks == _starts.Length) Grow(world, archetypes, stamps, chunkSize, chunks);
                                _tables[chunks] = archetype;
                                _filters[chunks] = rows;
                                _ends[chunks] = stop;
                                _starts[chunks++] = start;
                            }
                        }

                        _cut = alone ? 0 : chunks;
                        if (alone) Release();
                        return chunks;
                    }

                    public override void Run(int index)
                    {
                        var archetype = _tables[index];
                        var job = Job;
                        _world.{{name}}Chunk<{{tps}}, TJob>(ref job, archetype, _filters[index], _starts[index], _ends[index], {{List(n, i => $"_b{i}")}});
                        // One write per chunk: neighboring slots written by other threads share a line only for this store.
                        if (TJob.Merges) _parts[index].Job = job;
                    }

                    /// <summary>
                    /// Room for the most chunks a cost can ask for, or the tables' room can hold (<see cref="World.ChunkRoom"/>):
                    /// a world that reserved its peak never grows the slots in a pass. Out of line: the cut's loop stays as small.
                    /// </summary>
                    [MethodImpl(MethodImplOptions.NoInlining)]
                    private void Grow(World world, Archetype[] tables, bool stamps, int chunkSize, int chunks)
                    {
                        int room = World.ChunkRoom(tables, TJob.Merges, stamps, TJob.RowBytes, chunkSize);
                        int grown = Math.Max(Math.Max(TJob.Merges ? 8 : world.ChunkCapacity, room), chunks * 2);
                        Array.Resize(ref _tables, grown);
                        Array.Resize(ref _filters, grown);
                        Array.Resize(ref _starts, grown);
                        Array.Resize(ref _ends, grown);
                        if (!TJob.Merges) return;
                        int old = _parts.Length;
                        Array.Resize(ref _parts, grown);
                        for (int i = old; i < grown; i++) _parts[i] = new Part();
                    }

                    private sealed class Part
                    {
                        public TJob Job;
                    }

                    /// <summary>
                    /// Combine the chunks' partial results into <paramref name="job"/> in chunk order (tables in match order,
                    /// rows in table order): the result depends on where chunks begin, never on which thread ran which.
                    /// </summary>
                    public void MergeInto(ref TJob job, int chunks)
                    {
                        for (int i = 0; i < chunks; i++) TJob.Merge(ref job, in _parts[i].Job);
                    }

                    /// <summary>Drop the references of the last call (tables, filters, the job's own) until the next one.</summary>
                    public void Release()
                    {
                        Array.Clear(_tables, 0, _cut);
                        Array.Clear(_filters, 0, _cut);
                        if (TJob.Merges && RuntimeHelpers.IsReferenceOrContainsReferences<TJob>()) // the copies hold the job's references
                            for (int i = 0; i < _cut; i++) _parts[i].Job = default; // only the last cut's chunks wrote theirs
                        Job = default;
                        _world = null;
                    }
                }

            """;
    }

    private static string QueryItems()
    {
        var sb = new StringBuilder(Header).Append("""
            using System;
            using System.Runtime.CompilerServices;
            using System.Runtime.InteropServices;

            namespace EasyEcs;


            """);

        // Query items hand out refs (a visited row of a tracked component counts as written); Read items hand out
        // ref readonly refs and stamp nothing. One template, two families.
        foreach (bool read in new[] { false, true })
        for (int n = 1; n <= MaxArity; n++)
        {
            string tps = TypeParams(n);
            string item = read ? "ReadItem" : "QueryItem", enumerator = read ? "ReadEnumerator" : "QueryEnumerator";
            string refKind = read ? "ref readonly" : "ref";
            sb.Append($$"""
                /// <summary>
                /// One {{(read ? "read-only query result: the entity and read-only refs into its row (nothing is stamped)" : "query result: the entity and refs into its row")}}. Like every ref into ECS storage, the refs are valid
                /// until the next structural change; re-read through <see cref="Entity"/> after one.
                /// </summary>
                public readonly ref struct {{item}}<{{tps}}>
                {{Constraints(n, "    ")}}
                {
                    private readonly World _world;
                    private readonly int _id;
                    private readonly ref int _version;
                {{Lines(n, i => $"    private readonly ref T{i} _c{i};")}}

                    internal {{item}}(World world, int id, ref int version, {{List(n, i => $"ref T{i} c{i}")}})
                    {
                        _world = world;
                        _id = id;
                        _version = ref version;
                {{Lines(n, i => $"        _c{i} = ref c{i};")}}
                    }

                    /// <summary>Handle of the current entity.</summary>
                    public Entity Entity
                    {
                        [MethodImpl(MethodImplOptions.AggressiveInlining)]
                        get => new(_world, _id, _version);
                    }

                {{Lines(n, i => $$"""
                    /// <summary>The current entity's T{{i}}, a reference into its row (the generator names it after the component: <c>item.Position</c>).</summary>
                    public {{refKind}} T{{i}} Component{{i}}
                    {
                        [MethodImpl(MethodImplOptions.AggressiveInlining)]
                        get => ref _c{{i}};
                    }

                """)}}
                }

                /// <summary>
                /// Allocation-free {{(read ? "read-only " : "")}}query enumerator; safe under structural changes during iteration (same visiting rules as
                /// ForEach). A ref struct: it holds refs into the current table, so a loop over it cannot <c>await</c>.
                /// </summary>
                /// <remarks>
                /// Every member the loop calls is inlined and the cold work is static (<see cref="QueryWalk"/>, by value
                /// in and out): the enumerator is never passed by reference, so its fields live in registers.
                /// </remarks>
                public ref struct {{enumerator}}<{{tps}}>
                {{Constraints(n, "    ")}}
                {
                    private readonly World _world;
                    private readonly QueryMatch _match;
                    private readonly ulong _since;
                {{Lines(n, i => $"    private readonly ushort _b{i};")}}
                    private QueryWalk _walk;
                    private int _ticket; // 0: not started; QueryWalk.Ended: ended
                    private ref EntityId _rows;
                {{Lines(n, i => $"    private ref T{i} _r{i};")}}
                {{(read ? "" : Lines(n, i => $"    private ref RowTick _t{i}; // the change ticks of a tracked T{i}"))}}
                    private int _id, _storage;
                    // Native-sized: indexing needs no sign extension (movsxd on x64, sbfiz/sxtw on arm64) per row.
                    private nint _slot;
                    private nint _count; // rows of the current table to walk; negative: rows to test (QueryWalk.NextTested)

                    internal {{enumerator}}(World world, QueryMatch match, ulong since, {{List(n, i => $"ushort b{i}")}})
                    {
                        _world = world;
                        _match = match;
                        _since = since;
                {{Lines(n, i => $"        _b{i} = b{i};")}}
                    }

                    /// <summary>The current entity and its components.</summary>
                    public readonly {{item}}<{{tps}}> Current
                    {
                        [MethodImpl(MethodImplOptions.AggressiveInlining)]
                        get
                        {
                            nint slot = _slot;
                            // Version is the row's first field: the row's address is the version's.
                            return new(_world, _id, ref Unsafe.As<EntityId, int>(ref Unsafe.Add(ref _rows, slot)), {{List(n, i => $"ref Unsafe.Add(ref _r{i}, slot)")}});
                        }
                    }

                    /// <summary>The enumerator itself (<c>foreach</c> support, no allocation).</summary>
                    public readonly {{enumerator}}<{{tps}}> GetEnumerator() => this;

                    /// <summary>Move to the next matching entity. O(1) per row, plus the tables it steps over.</summary>
                    [MethodImpl(MethodImplOptions.AggressiveInlining)]
                    public bool MoveNext()
                    {
                        if (_storage == (int)_world.StorageVersion) // no structural change since the last row
                        {
                            if (_count >= 0)
                            {
                                while (++_slot < _count)
                                {
                                    int id = Unsafe.Add(ref _rows, _slot).Index; // _slot < _count <= rows
                                    if (id >= 0)
                                    {
                                        _id = id;
                                        goto Found;
                                    }
                                }
                            }
                            else
                            {
                                int slot = _walk.NextTested((int)_slot);
                                if (slot >= 0)
                                {
                                    _slot = slot;
                                    _id = Unsafe.Add(ref _rows, slot).Index;
                                    goto Found;
                                }
                            }
                        }

                        // Another table, a structural change, the start or the end: the walk's cold path.
                        var step = QueryWalk.Step(_walk, _ticket, _world, _match, _since, (int)_slot, _storage);
                        _ticket = step.Ticket;
                        _walk = step.Walk;
                        _rows = ref step.Rows;
                        _slot = step.Slot;
                        _count = step.Count;
                        _storage = step.Storage;
                        var table = step.Table;
                        if (table == null) return false;
                        _id = Unsafe.Add(ref _rows, _slot).Index;
                {{Lines(n, i => $"        _r{i} = ref table.Base<T{i}>(_b{i});")}}
                {{(read ? "" : Lines(n, i => $"        if (default(T{i}) is ITracked) _t{i} = ref table.TickBase<T{i}>();"))}}

                    Found:
                {{(read ? "        return true;\n    }\n" : Stamping(n))}}
                    /// <summary>Ends the walk early (<c>foreach</c> calls it); a walk that reaches the end ends by itself.</summary>
                    [MethodImpl(MethodImplOptions.AggressiveInlining)]
                    public void Dispose()
                    {
                        if (_ticket > 0) QueryWalk.End(_walk, _ticket);
                        _ticket = QueryWalk.Ended;
                    }
                }


                """);
        }

        return sb.ToString();
    }

    /// <summary>
    /// The end of a <c>QueryEnumerator.MoveNext</c> and its stamping: items hand out refs, so a visited row of a tracked
    /// component counts as written (a JIT-time constant: no code for queries without tracked components).
    /// </summary>
    private static string Stamping(int n) => $$"""
                // The row's tick stored here, one store per tracked component: the word's summaries are noted by a call
                // once per word and tick (rows come in order), so a row costs no call.
                if ({{List(n, i => $"default(T{i}) is ITracked", " || ")}})
                {
                    ulong tick = _world.ChangeTick;
                    if ((int)(_slot >> 6) != _walk.StampWord || tick != _walk.StampTick) Note(_walk, (int)_slot, tick);
        {{Lines(n, i => $"            if (default(T{i}) is ITracked) Unsafe.Add(ref _t{i}, _slot).Value = tick;")}}
                }

                return true;
            }

            /// <summary>The first visited row of a word (or of a tick): its change-tick summaries noted, the row stamped by the caller.</summary>
            [MethodImpl(MethodImplOptions.NoInlining)]
            private static void Note(QueryWalk walk, int slot, ulong tick)
            {
                var archetype = walk.Current;
                walk.StampWord = slot >> 6;
                walk.StampTick = tick;
        {{Lines(n, i => $"        archetype.NoteVisited<T{i}>(slot, tick);")}}
            }
        """;
}
