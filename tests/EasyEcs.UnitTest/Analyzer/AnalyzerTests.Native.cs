using System.Linq;
using System.Threading.Tasks;
using Microsoft.CodeAnalysis;
using NUnit.Framework;

namespace EasyEcs.UnitTest;

// EasyEcsAnalyzer.Native.cs: [ExportWorld] methods the generator cannot write the C exports for (EECS134, EECS135).
public partial class AnalyzerTests
{
    /// <summary>The EasyEcs diagnostics and errors of <paramref name="source"/> compiled against EasyEcs.Native.</summary>
    private static async Task<string[]> NativeDiagnostics(string source) =>
        (await GeneratorTests.Analyze([source], [NativeGeneratorTests.Native])).Where(d => d.Id.StartsWith("EECS") || d.Severity == DiagnosticSeverity.Error)
        .Select(d => d.Id).ToArray();

    [TestCase("public static class G { [ExportWorld] static World Make(int n) => new World(); }", "takes parameters")]
    [TestCase("public class G { [ExportWorld] World Make() => new World(); }", "not static")]
    [TestCase("public static class G { [ExportWorld] static object Make() => new World(); }", "does not return")]
    [TestCase("public static class G { [ExportWorld] static World Make<T>() => new World(); }", "generic")]
    [TestCase("public static class G<T> { [ExportWorld] static World Make() => new World(); }", "G is generic")]
    [TestCase("public static class O<T> { public static class G { [ExportWorld] static World Make() => new World(); } }", "O is generic")]
    [TestCase("public interface G { [ExportWorld] static World Make() => new World(); }", "not a class or a struct")]
    [TestCase("file static class G { [ExportWorld] static World Make() => new World(); }", "file-local")]
    [TestCase("public struct G { [ExportWorld] static World Make() => new World(); }", "private in struct G")]
    [TestCase("public static class G { static void F() { [ExportWorld] static World Make() => new World(); } }", "local function")]
    public async Task AnExportWorldTheExportsCannotCallIsReported(string source, string reason)
    {
        string code = "using EasyEcs.Native;\n" + source;
        Assert.That(await NativeDiagnostics(code), Is.EqualTo(new[] { "EECS134" }));
        var diagnostic = (await GeneratorTests.Analyze([code], [NativeGeneratorTests.Native])).Single(d => d.Id == "EECS134");
        Assert.That(diagnostic.GetMessage(), Does.Contain(reason).And.Contain("Make"));
        Assert.That(NativeGeneratorTests.Exports(code), Is.Null, "skipped by the generator");
    }

    [TestCase("public static class G { [ExportWorld] static World Make() => new World(); }")]             // private in a class
    [TestCase("public struct G { [ExportWorld] internal static World Make() => new World(); }")]          // internal in a struct
    [TestCase("namespace N { internal class O { private static class G { [ExportWorld] public static World Make() => new World(); } } }")]
    [TestCase("public static class G { [ExportWorld] static World Make() => new World(); static World Other() => new World(); }")]
    public async Task AnExportWorldTheExportsCanCallIsClean(string source)
    {
        string code = "using EasyEcs.Native;\n" + source;
        Assert.That(await NativeDiagnostics(code), Is.Empty);
        Assert.That(NativeGeneratorTests.Exports(code), Is.Not.Null);
    }

    [Test]
    public async Task TwoExportWorldsAreEachReported()
    {
        string code = "using EasyEcs.Native;\npublic static class G { [ExportWorld] static World A() => new World(); }\n"
                      + "public static class H { [ExportWorld] static World B() => new World(); }";
        var found = (await GeneratorTests.Analyze([code], [NativeGeneratorTests.Native])).Where(d => d.Id.StartsWith("EECS")).ToArray();
        Assert.That(found.Select(d => d.Id), Is.EqualTo(new[] { "EECS135", "EECS135" }));
        Assert.That(found.Select(d => d.GetMessage()), Has.Some.Contains("G.A is one of 2").And.Some.Contains("H.B is one of 2"));
        Assert.That(NativeGeneratorTests.Exports(code), Is.Null, "skipped by the generator");
    }

    [Test]
    public async Task AnInvalidSecondExportWorldIsReportedOnce()
    {
        // The local function is no method of the assembly: it counts for EECS134 alone, and the method is exported.
        string code = "using EasyEcs.Native;\npublic static class G { [ExportWorld] static World A() => new World(); "
                      + "static void F() { [ExportWorld] static World B() => new World(); } }";
        Assert.That(await NativeDiagnostics(code), Is.EqualTo(new[] { "EECS134" }));
        Assert.That(NativeGeneratorTests.Exports(code), Is.Not.Null);
    }

    [Test]
    public async Task WithoutEasyEcsNativeNothingIsReported() =>
        Assert.That((await GeneratorTests.Analyze(["public static class G { static World Make() => new World(); }"])).Where(d => d.Id is "EECS134" or "EECS135"), Is.Empty);

    // EECS136-138: the exported components, singletons and queries (Native/Exports.cs, read by NativeGenerator alike).
    private const string ExportTypes = "public struct Pos : IComponent { public float X, Y; } public struct Vel : IComponent { public float X, Y; }\n"
                                       + "public struct Clk : ISingletonComponent { public long T; }\n"
                                       + "public static class G { [ExportWorld] static World Make() => new World(); }\n";

    /// <summary>The EECS diagnostics and errors of <paramref name="attributes"/> (assembly attributes) over <paramref name="types"/>.</summary>
    private static async Task<Diagnostic[]> ExportDiagnostics(string attributes, string types = "") =>
        (await GeneratorTests.Analyze(["using EasyEcs.Native;\n" + attributes + "\n" + ExportTypes + types], [NativeGeneratorTests.Native]))
        .Where(d => d.Id.StartsWith("EECS") || d.Severity == DiagnosticSeverity.Error).ToArray();

    [TestCase("[assembly: ExportComponent<Pos>] [assembly: ExportComponent<Clk>(Name = \"clock\")] [assembly: ExportQuery<Pos, Vel>(Name = \"movers\")]")]
    [TestCase("[assembly: ExportQuery<Pos>] [assembly: ExportComponent<Pos>]")] // a query of one: its name the component's, its run pos_run
    [TestCase("[assembly: ExportQuery<Pos, Vel>(Name = \"movers2\")] [assembly: ExportQuery<Vel, Pos>(Name = \"backwards\")]")] // components shared
    public async Task ExportsTheFunctionsCanCarryAreClean(string attributes)
    {
        Assert.That((await ExportDiagnostics(attributes)).Select(d => d.Id), Is.Empty);
        Assert.That(NativeGeneratorTests.Exports("using EasyEcs.Native;\n" + attributes + "\n" + ExportTypes), Does.Contain("easyecs_pos_get"));
    }

    [TestCase("[assembly: ExportComponent<Plain>]", "public struct Plain { public int V; }", "neither a component")]
    [TestCase("[assembly: ExportComponent<Both>]", "public struct Both : IComponent, ISingletonComponent { public int V; }", "both a component and a singleton")]
    [TestCase("[assembly: ExportComponent<Gen<int>>]", "public struct Gen<T> : IComponent where T : unmanaged { public T V; }", "Gen is generic")]
    [TestCase("[assembly: ExportComponent<Ex>]", "[System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Explicit)] public struct Ex : IComponent { [System.Runtime.InteropServices.FieldOffset(0)] public int A; [System.Runtime.InteropServices.FieldOffset(0)] public float B; }", "LayoutKind.Explicit")]
    [TestCase("[assembly: ExportComponent<Au>]", "[System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Auto)] public struct Au : IComponent { public int A; public byte B; }", "LayoutKind.Auto")]
    [TestCase("[assembly: ExportComponent<Fl>]", "file struct Fl : IComponent { public int V; }", "file-local")]
    [TestCase("[assembly: ExportQuery<Pos, Key>]", "public partial record struct Key([UniqueKey] int V) : IComponent;", "indexed")]
    [TestCase("[assembly: ExportQuery<Pos, Team>]", "public partial record struct Team([GroupBy] int V) : IComponent;", "is a group")]
    [TestCase("[assembly: ExportQuery<Pos, Pos>]", "", "named twice")]
    [TestCase("[assembly: ExportComponent<Pos>(Name = \"Pos\")]", "", "'Pos' is not lower case")]
    [TestCase("[assembly: ExportComponent<Pos>(Name = \"pos__x\")]", "", "'pos__x'")]
    [TestCase("[assembly: ExportComponent<Pos>(Name = \"pos_\")]", "", "ends with an underscore")]
    [TestCase("[assembly: ExportComponent<Pos>(Name = \"pos_2d\")]", "", "'pos_2d'")]
    [TestCase("[assembly: ExportComponent<_Lead>]", "public struct _Lead : IComponent { public int V; }", "'_lead'")]
    public async Task AnExportTheFunctionsCannotCarryIsReported(string attribute, string types, string reason)
    {
        var found = await ExportDiagnostics(attribute, types);
        Assert.That(found.Select(d => d.Id), Is.EqualTo(new[] { "EECS136" }));
        Assert.That(found[0].GetMessage(), Does.Contain(reason));
        string code = "using EasyEcs.Native;\n" + attribute + "\n" + ExportTypes + types;
        Assert.That(NativeGeneratorTests.Exports(code), Does.Not.Contain("EntryPoint = \"easyecs_pos_").And.Not.Contain("_runs\""), "skipped by the generator");
    }

    [Test]
    public async Task AManagedTypeIsTheCompilersError()
    {
        var found = await ExportDiagnostics("[assembly: ExportComponent<Held>] [assembly: ExportQuery<Pos, Held>]", "public struct Held : IComponent { public string S; }");
        // EECS069 is the managed component's own (no Nino formatter), not the export's.
        Assert.That(found.Select(d => d.Id).Where(id => id != "EECS069"), Is.EqualTo(new[] { "CS8377", "CS8377" }), "the attributes take unmanaged types: no EECS136 beside it");
    }

    [TestCase("[assembly: ExportComponent<Pos>(Name = \"same\")] [assembly: ExportComponent<Vel>(Name = \"same\")]", "'same' names 2 exports", 2)]
    [TestCase("[assembly: ExportComponent<Clk>(Name = \"movers_run\")] [assembly: ExportQuery<Pos, Vel>(Name = \"movers\")]", "'movers_run'", 2)]
    [TestCase("[assembly: ExportComponent<Clk>(Name = \"movers_system_fn\")] [assembly: ExportQuery<Pos, Vel>(Name = \"movers\")]", "'movers_system_fn'", 2)] // the callback's type
    [TestCase("[assembly: ExportComponent<Pos>] [assembly: ExportComponent<Pos>(Name = \"p\")]", "exported as 'pos' already", 1)]
    [TestCase("[assembly: ExportComponent<Clk>(Name = \"pos\")] [assembly: ExportQuery<Pos, Vel>]", "'pos' names 2 exports", 2)] // a query's component
    public async Task TwoExportsOfOneNameAreReported(string attributes, string text, int count)
    {
        var found = await ExportDiagnostics(attributes);
        Assert.That(found.Select(d => d.Id), Is.EqualTo(Enumerable.Repeat("EECS137", count)));
        Assert.That(found.Select(d => d.GetMessage()), Has.All.Contains(text));
    }

    [Test]
    public async Task ExportsWithoutAnExportWorldAreReported()
    {
        var found = (await GeneratorTests.Analyze(["using EasyEcs.Native;\n[assembly: ExportComponent<Pos>]\npublic struct Pos : IComponent { public float X; }"],
            [NativeGeneratorTests.Native])).Where(d => d.Id.StartsWith("EECS")).ToArray();
        Assert.That(found.Select(d => d.Id), Is.EqualTo(new[] { "EECS138" }));
        Assert.That(found[0].Severity, Is.EqualTo(DiagnosticSeverity.Warning));
        Assert.That(found[0].GetMessage(), Does.Contain("ExportComponent<Pos> exports nothing"));
    }
}
