using System.Linq;
using EasyEcs.Native;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using NUnit.Framework;
using static EasyEcs.UnitTest.GeneratorTests;

namespace EasyEcs.UnitTest;

// NativeGenerator: the C exports of an [ExportWorld] method (EasyEcs.Native; the exports themselves: NativeExportTests).
public class NativeGeneratorTests
{
    /// <summary>EasyEcs.Native, as a project referencing the package has it.</summary>
    internal static readonly MetadataReference Native = MetadataReference.CreateFromFile(typeof(ExportWorldAttribute).Assembly.Location);

    /// <summary>The generated exports of <paramref name="source"/> (null when none are written); the output must compile,
    /// in a project without AllowUnsafeBlocks.</summary>
    internal static string Exports(string source)
    {
        var compilation = Compile(source).AddReferences(Native);
        Driver().RunGeneratorsAndUpdateCompilation(compilation.WithOptions(compilation.Options.WithAllowUnsafe(false)), out var output, out _);
        Assert.That(output.GetDiagnostics().Where(d => d.Severity == DiagnosticSeverity.Error && d.Location.SourceTree?.FilePath.EndsWith("WorldExports.g.cs") == true),
            Is.Empty, "the exports compile");
        return output.SyntaxTrees.SingleOrDefault(t => t.FilePath.EndsWith("EasyEcs.WorldExports.g.cs"))?.ToString();
    }

    [Test]
    public void EveryFunctionOfTheAbiIsExportedOnce()
    {
        string code = Exports("using EasyEcs.Native; public static class G { [ExportWorld] internal static World Make() => new World(); }");
        string[] exports = ["easyecs_abi_version", "easyecs_last_error", "easyecs_world_create", "easyecs_world_destroy", "easyecs_world_update",
            "easyecs_world_group", "easyecs_world_update_group", "easyecs_entity_count", "easyecs_entity_destroy", "easyecs_entity_is_alive", "easyecs_size_of",
            "easyecs_world_remove_system"];
        foreach (var export in exports)
            Assert.That(code.Split($"(EntryPoint = \"{export}\")]").Length - 1, Is.EqualTo(1), export);
        Assert.That(code.Split("EntryPoint = ").Length - 1, Is.EqualTo(exports.Length), "nothing else");
        Assert.That(code, Does.Contain("public static global::EasyEcs.World Create() => global::G.Make();"), "a direct call");
        Assert.That(code, Does.Contain("using __UnmanagedCallersOnly = global::System.Runtime.InteropServices.UnmanagedCallersOnlyAttribute;")
            .And.Contain("using __NativeExports = global::EasyEcs.Native.NativeExports;"), "the names it repeats through aliases");
        Assert.That(code, Does.Not.Contain("UnsafeAccessor"));
    }

    [Test]
    public void APrivateMethodIsReachedThroughItsClassesName()
    {
        string code = Exports("using EasyEcs.Native; namespace N { public class O { private static class G { [ExportWorld] static World Make() => new World(); } } }");
        Assert.That(code, Does.Contain("UnsafeAccessorKind.StaticMethod, Name = \"Make\")]")
            .And.Contain("[global::System.Runtime.CompilerServices.UnsafeAccessorType(\"N.O+G\")] object owner"));
        Assert.That(Exports("using EasyEcs.Native; public class __NativeExports { } public static class G { [ExportWorld] static World Make() => new World(); }"),
            Does.Not.Contain("using __NativeExports ="), "an alias leaves a name the user's code declares");
    }

    [Test]
    public void NoExportWorldWritesNothing() =>
        Assert.That(Exports("public static class G { static World Make() => new World(); }"), Is.Null);

    // The IDE's keystroke: an edit that changes no model emits nothing again; an edit of the method's name emits it.
    [TestCase("public class Unrelated { }", "public class Unrelated { int x; }", false)]
    [TestCase("=> new World();", "=> new World(new WorldOptions());", false)] // the method's body
    [TestCase("static World Make()", "static World Made()", true)]
    public void AnEditOutsideTheMethodsSignatureHitsTheCache(string before, string after, bool emitted)
    {
        var method = CSharpSyntaxTree.ParseText("using EasyEcs; using EasyEcs.Native;\npublic static class G { [ExportWorld] static World Make() => new World(); }", Parse);
        var other = CSharpSyntaxTree.ParseText("public class Unrelated { }", Parse);
        var compilation = Compile().AddReferences(Native).AddSyntaxTrees(method, other);
        var edited = method.ToString().Contains(before) ? method : other;
        var driver = Driver().RunGenerators(compilation);
        driver = driver.RunGenerators(compilation.ReplaceSyntaxTree(edited, CSharpSyntaxTree.ParseText(edited.ToString().Replace(before, after), Parse)));

        var steps = Steps(driver);
        Assert.That(steps["ExportWorlds"].SelectMany(s => s.Outputs).Select(o => o.Reason),
            emitted ? Has.Some.EqualTo(IncrementalStepRunReason.Modified) : Is.All.AnyOf(IncrementalStepRunReason.Cached, IncrementalStepRunReason.Unchanged));
        Assert.That(steps["ExportWorld"].SelectMany(s => s.Outputs).Select(o => o.Reason),
            emitted ? Is.All.EqualTo(IncrementalStepRunReason.Modified) : Is.All.AnyOf(IncrementalStepRunReason.Cached, IncrementalStepRunReason.Unchanged));
    }

    private const string Exported = "using EasyEcs.Native;\n[assembly: ExportComponent<Clk>] [assembly: ExportComponent<Hp>(Name = \"health\")]\n"
                                    + "[assembly: ExportQuery<Pos, Vel>(Name = \"movers\")]\n"
                                    + "public struct Pos : IComponent { public float X; } public struct Vel : IComponent { public float X; }\n"
                                    + "public struct Hp : IComponent { public int V; } public struct Clk : ISingletonComponent { public long T; }\n"
                                    + "public static class G { [ExportWorld] static World Make() => new World(); }";

    [Test]
    public void EachExportGetsItsFunctionsOnceAndCompilesWithoutUnsafe()
    {
        string code = Exports(Exported); // compiled without AllowUnsafeBlocks
        string[] exports =
        [
            "easyecs_pos_get", "easyecs_pos_set", "easyecs_pos_remove", "easyecs_pos_get_many", "easyecs_pos_set_many",
            "easyecs_vel_get", "easyecs_vel_set", "easyecs_vel_remove", "easyecs_vel_get_many", "easyecs_vel_set_many",
            "easyecs_health_get", "easyecs_health_set", "easyecs_health_remove", "easyecs_health_get_many", "easyecs_health_set_many",
            "easyecs_clk_get", "easyecs_clk_set", "easyecs_movers_spawn", "easyecs_movers_runs", "easyecs_movers_add_system",
        ];
        foreach (var export in exports)
            Assert.That(code.Split($"(EntryPoint = \"{export}\")]").Length - 1, Is.EqualTo(1), export);
        Assert.That(code.Split("EntryPoint = ").Length - 1, Is.EqualTo(exports.Length + 12), "and the fixed twelve, nothing else");
        Assert.That(code, Does.Contain("public static int MoversAddSystem(ulong world, nint name, int group, nint after, nint before, uint writes, nint callback, nint user, nint system) => __NativeExports.HostSystemAdd<MoversQuery>(world, name, group, after, before, writes, callback, user, system, \"easyecs_movers_add_system\");"),
            "a host system's callback a function pointer as an nint");
        Assert.That(code, Does.Contain("public static int PosGetMany(ulong world, nint entities, int count, nint values) => __NativeExports.ComponentGetMany<__Pos>(world, entities, count, values, \"easyecs_pos_get_many\");"));
        Assert.That(code, Does.Contain("public static int MoversSpawn(ulong world, int count, nint pos, nint vel, nint entities) => __NativeExports.QuerySpawn<MoversQuery>(world, count, [pos, vel], entities, \"easyecs_movers_spawn\");"));
        Assert.That(code, Does.Contain("world.CreateEntity(__NativeExports.Row<__Pos>(values[0], row), __NativeExports.Row<__Vel>(values[1], row)).Id;"));
        Assert.That(code, Does.Contain("columns.Add<__Pos>();\n            columns.Add<__Vel>();"), "the columns in order");
        Assert.That(code, Does.Contain("\"movers_run\" => 4 * global::System.IntPtr.Size,").And.Contain("\"health\" => __Unsafe.SizeOf<__Hp>(),"));
        Assert.That(code, Does.Contain("SingletonSet<__Clk>(world, value, \"easyecs_clk_set\")"));
    }

    [TestCase("Position", "position")]
    [TestCase("HTTPServer", "http_server")]
    [TestCase("Vec2D", "vec2_d")]
    [TestCase("UnitStats", "unit_stats")]
    [TestCase("hp", "hp")]
    public void ATypesCNameIsItsNameInSnakeCase(string type, string name) =>
        Assert.That(Exports($"using EasyEcs.Native;\n[assembly: ExportComponent<{type}>]\npublic struct {type} : IComponent {{ public int V; }}\n"
                            + "public static class G { [ExportWorld] static World Make() => new World(); }"), Does.Contain($"EntryPoint = \"easyecs_{name}_get\""));

    // The IDE's keystroke: an edit that changes no export reads only its own attribute lists again and emits nothing; a
    // new name or a new component re-plans the exports. (A field of an exported type: AFieldWritesTheModelAndNotTheExports.)
    [TestCase("public class Unrelated { }", "public class Unrelated { int x; }", false)]
    [TestCase("Name = \"health\"", "Name = \"hit_points\"", true)]
    [TestCase("ExportQuery<Pos, Vel>", "ExportQuery<Vel, Pos>", true)]
    public void AnEditOfNoExportHitsTheCache(string before, string after, bool emitted)
    {
        var exports = CSharpSyntaxTree.ParseText("using EasyEcs;\n" + Exported, Parse);
        var other = CSharpSyntaxTree.ParseText("public class Unrelated { }", Parse);
        var compilation = Compile().AddReferences(Native).AddSyntaxTrees(exports, other);
        var edited = exports.ToString().Contains(before) ? exports : other;
        var driver = Driver().RunGenerators(compilation);
        driver = driver.RunGenerators(compilation.ReplaceSyntaxTree(edited, CSharpSyntaxTree.ParseText(edited.ToString().Replace(before, after), Parse)));

        var steps = Steps(driver);
        Assert.That(steps["Exports"].SelectMany(s => s.Outputs).Select(o => o.Reason),
            emitted ? Is.All.EqualTo(IncrementalStepRunReason.Modified) : Is.All.AnyOf(IncrementalStepRunReason.Cached, IncrementalStepRunReason.Unchanged));
        Assert.That(steps["ExportDeclarations"].SelectMany(s => s.Outputs).Select(o => o.Reason),
            emitted ? Has.Some.EqualTo(IncrementalStepRunReason.Modified) : Is.All.AnyOf(IncrementalStepRunReason.Cached, IncrementalStepRunReason.Unchanged));
        var native = driver.GetRunResult().Results.Single(r => r.Generator.GetGeneratorType() == typeof(EasyEcs.Generator.NativeGenerator));
        Assert.That(native.TrackedOutputSteps["SourceOutput"].SelectMany(s => s.Outputs).Select(o => o.Reason),
            emitted ? Has.Some.EqualTo(IncrementalStepRunReason.Modified) : Is.All.AnyOf(IncrementalStepRunReason.Cached, IncrementalStepRunReason.Unchanged));
    }

    // A field of an exported type changes the bindings' model (its layout), never the exports: their sizes are read at
    // run time.
    [Test]
    public void AFieldWritesTheModelAndNotTheExports()
    {
        var exports = CSharpSyntaxTree.ParseText("using EasyEcs;\n" + Exported, Parse);
        var compilation = Compile().AddReferences(Native).AddSyntaxTrees(exports);
        var driver = Driver().RunGenerators(compilation);
        driver = driver.RunGenerators(compilation.ReplaceSyntaxTree(exports, CSharpSyntaxTree.ParseText(
            exports.ToString().Replace("public float X; } public struct Vel", "public float X; public float Y; } public struct Vel"), Parse)));

        var steps = Steps(driver);
        Assert.That(steps["Exports"].SelectMany(s => s.Outputs).Select(o => o.Reason), Is.All.AnyOf(IncrementalStepRunReason.Cached, IncrementalStepRunReason.Unchanged));
        Assert.That(steps["BindingsModel"].SelectMany(s => s.Outputs).Select(o => o.Reason), Is.All.EqualTo(IncrementalStepRunReason.Modified));
        var output = driver.GetRunResult().Results.Single(r => r.Generator.GetGeneratorType() == typeof(EasyEcs.Generator.NativeGenerator));
        Assert.That(output.GeneratedSources.Single(g => g.HintName == "EasyEcs.WorldBindings.g.cs").SourceText.ToString(),
            Does.Contain("field\\tX\\tx\\tfloat\\t0\\nfield\\tY\\ty\\tfloat\\t0"));
    }

    /// <summary>The bindings' model of <paramref name="source"/> (EasyEcs.Generated.WorldBindings.Model), read back from the generated constant.</summary>
    private static string Model(string source)
    {
        var compilation = Compile(source).AddReferences(Native);
        Driver().RunGeneratorsAndUpdateCompilation(compilation.WithOptions(compilation.Options.WithAllowUnsafe(true)), out var output, out _);
        Assert.That(output.GetDiagnostics().Where(d => d.Severity == DiagnosticSeverity.Error), Is.Empty, "it compiles");
        var model = output.GetTypeByMetadataName("EasyEcs.Generated.WorldBindings")!.GetMembers("Model").OfType<IFieldSymbol>().Single();
        return (string)model.ConstantValue;
    }

    // The model lists every function as the exports are written (one list for both) and each type's fields by C type: a
    // scalar (an enum by its underlying type, char and an EntityId by their bytes), a struct it spells out (before the
    // struct holding it), arrays (a fixed buffer, an [InlineArray]), an auto-property's backing field by the property's
    // name, and bytes for what no binding spells out (a generic struct, a struct of another assembly with private fields).
    [Test]
    public void TheModelHoldsTheFunctionsAndEachFieldByItsCType()
    {
        string model = Model("""
            using System.Runtime.CompilerServices;
            using EasyEcs.Native;
            [assembly: ExportComponent<U>]
            [assembly: ExportQuery<U, Reach>(Name = "units")]
            public enum Team : byte { A, B }
            public struct Reach : IComponent { public float Min, Max; }
            [InlineArray(3)] public struct Slots { private short _s; }
            public unsafe struct U : IComponent
            {
                public Team Team; public bool Alive; public char C; public Reach Range; public EntityId Target; public Slots Slots;
                public fixed int F[2]; public System.Numerics.Vector3 V; public decimal D; public System.Runtime.Intrinsics.Vector128<float> W;
                public int Hp { get; set; } public void* P; public nint N;
            }
            public static class G { [ExportWorld] static World Make() => new World(); }
            """);
        var lines = model.Split('\n');
        Assert.That(lines[0], Is.EqualTo("easyecs-bindings\t2"));
        Assert.That(lines, Does.Contain("function\tint32_t\teasyecs_world_group\tuint64_t world\tconst char* name\tint32_t* group"));
        Assert.That(lines, Does.Contain("function\tint32_t\teasyecs_units_spawn\tuint64_t world\tint32_t count\tconst easyecs_u* u\tconst easyecs_reach* reach\tuint64_t* entities"));
        Assert.That(lines, Does.Contain("function\tint32_t\teasyecs_u_get_many\tuint64_t world\tconst uint64_t* entities\tint32_t count\teasyecs_u* values"));
        Assert.That(lines.Count(l => l.StartsWith("function\t")), Is.EqualTo(12 + 3 + 5 + 5), "the fixed twelve, the query's three, each component's five");
        Assert.That(lines, Does.Contain("query\tunits\teasyecs_units_run\tu:easyecs_u\treach:easyecs_reach").And.Contain("component\tu\teasyecs_u"));
        Assert.That(lines, Does.Contain("callback\tint32_t\teasyecs_units_system_fn\tvoid* user\tconst easyecs_units_run* runs\tint32_t count"));
        Assert.That(lines, Does.Contain("function\tint32_t\teasyecs_units_add_system\tuint64_t world\tconst char* name\tint32_t group\tconst char* after\tconst char* before\tuint32_t writes\teasyecs_units_system_fn callback\tvoid* user\tuint64_t* system"));
        string[] fields =
        [
            "field\tTeam\tteam\tuint8_t\t0", "field\tAlive\talive\tbool\t0", "field\tC\tc\tuint16_t\t0",
            "field\tRange\trange\teasyecs_reach\t0", "field\tTarget\ttarget\tuint64_t\t0", "field\tSlots\tslots\tint16_t\t3",
            "field\tF\tf\tint32_t\t2", "field\tV\tv\teasyecs_vector3\t0", "field\tD\td\tbytes\t0", "field\tW\tw\tbytes\t0",
            "field\t<Hp>k__BackingField\thp\tint32_t\t0", "field\tP\tp\tvoid*\t0", "field\tN\tn\tintptr_t\t0",
        ];
        int u = System.Array.IndexOf(lines, "struct\teasyecs_u\tTest\tU");
        Assert.That(lines.Skip(u + 1).Take(fields.Length), Is.EqualTo(fields), "U's fields in order");
        Assert.That(System.Array.FindIndex(lines, l => l.StartsWith("struct\teasyecs_vector3\t")), Is.InRange(0, u), "a held struct before its holder");
        Assert.That(System.Array.IndexOf(lines, "struct\teasyecs_reach\tTest\tReach"), Is.InRange(0, u), "Reach once, under its export's name");
        Assert.That(lines.Count(l => l.StartsWith("struct\teasyecs_reach")), Is.EqualTo(1));
    }

    // A struct only held by an export takes its name in snake case, numbered when an export's or another held struct's
    // name takes it.
    [Test]
    public void AHeldStructsNameIsNumberedWhenTaken()
    {
        string model = Model("""
            using EasyEcs.Native;
            [assembly: ExportComponent<P>(Name = "inner")]
            [assembly: ExportComponent<Q>]
            namespace A { public struct Inner { public int V; } }
            namespace B { public struct Inner { public long V; } }
            public struct P : IComponent { public A.Inner X; }
            public struct Q : IComponent { public A.Inner X; public B.Inner Y; }
            public static class G { [ExportWorld] static World Make() => new World(); }
            """);
        Assert.That(model, Does.Contain("struct\teasyecs_inner_2\tTest\tA.Inner\n").And.Contain("struct\teasyecs_inner_3\tTest\tB.Inner\n")
            .And.Contain("struct\teasyecs_inner\tTest\tP\n").And.Contain("field\tY\ty\teasyecs_inner_3\t0"));
    }

    [Test]
    public void NoExportWorldWritesNoModel() =>
        Assert.That(Compile("using EasyEcs.Native; [assembly: ExportComponent<P>] public struct P : IComponent { public int V; }")
            .AddReferences(Native) is var c && Driver().RunGenerators(c).GetRunResult().GeneratedTrees.Any(t => t.FilePath.EndsWith("WorldBindings.g.cs")), Is.False);
}
