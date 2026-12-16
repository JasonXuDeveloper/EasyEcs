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
}
