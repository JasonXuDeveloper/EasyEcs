using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.Loader;
using Microsoft.CodeAnalysis;
using NUnit.Framework;

namespace EasyEcs.UnitTest;

/// <summary>Source compiled with the package's generators and loaded, so a test runs what they wrote for a table of cases.</summary>
internal sealed class CompiledAssembly : IDisposable
{
    private readonly AssemblyLoadContext _context = new("compiled test", isCollectible: true);
    private readonly Assembly _assembly;

    public CompiledAssembly(params string[] sources)
    {
        GeneratorTests.Driver().RunGeneratorsAndUpdateCompilation(GeneratorTests.Compile(sources), out var output, out var problems);
        using var image = new MemoryStream();
        var emitted = output.Emit(image);
        Assert.That(problems.Concat(emitted.Diagnostics).Where(d => d.Severity == DiagnosticSeverity.Error || d.Id == "CS8785"), Is.Empty); // CS8785: a generator failed
        image.Position = 0;
        _assembly = _context.LoadFromStream(image);
    }

    /// <summary>Calls the public static method <paramref name="name"/> of class <paramref name="type"/>, which takes nothing.</summary>
    public T Call<T>(string type, string name) => (T)_assembly.GetType(type)!.GetMethod(name)!.Invoke(null, null);

    public void Dispose() => _context.Unload();
}
