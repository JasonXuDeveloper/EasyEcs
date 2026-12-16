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
            "easyecs_world_group", "easyecs_world_update_group", "easyecs_entity_count", "easyecs_entity_destroy", "easyecs_entity_is_alive"];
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
}
