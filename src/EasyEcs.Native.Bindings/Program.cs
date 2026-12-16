using EasyEcs.Native.Bindings;

// The bindings writer (EasyEcs.Native's build target, build/EasyEcs.Native.targets, runs it after a build):
//   EasyEcs.Native.Bindings <assembly> <library name> <library directory> <output directory>
// reads the model the generator wrote into the built assembly (EasyEcs.Generated.WorldBindings.Model), measures its types
// and writes c/easyecs.g.h, rust/easyecs-sys + rust/easyecs, node/ and go/ under the output directory. A file whose
// text is unchanged is not written again. An assembly without an [ExportWorld] method writes nothing.
if (args.Length != 4)
{
    Console.Error.WriteLine("usage: EasyEcs.Native.Bindings <assembly> <library name> <library directory> <output directory>");
    return 2;
}

try
{
    var model = Model.Read(args[0], args[1]);
    if (model == null)
    {
        Console.WriteLine($"EasyEcs.Native.Bindings: {args[0]} has no [ExportWorld] method: no bindings written");
        return 0;
    }

    string libraryDirectory = Path.GetFullPath(args[2]), output = Path.GetFullPath(args[3]);
    var files = new Dictionary<string, string> { [Path.Combine("c", CHeader.File)] = CHeader.Write(model) };
    foreach (var (path, text) in RustCrates.Write(model, libraryDirectory)) files[Path.Combine("rust", path)] = text;
    foreach (var (path, text) in NodeModule.Write(model, libraryDirectory)) files[Path.Combine("node", path)] = text;
    foreach (var (path, text) in GoPackage.Write(model, libraryDirectory)) files[Path.Combine("go", path)] = text;
    int written = 0;
    foreach (var (path, text) in files)
    {
        string full = Path.Combine(output, path);
        if (File.Exists(full) && File.ReadAllText(full) == text) continue;
        Directory.CreateDirectory(Path.GetDirectoryName(full)!);
        File.WriteAllText(full, text);
        written++;
    }

    Console.WriteLine($"EasyEcs.Native.Bindings: {files.Count} files for {model.Library} in {output} ({written} written)");
    return 0;
}
catch (Exception e) when (e is InvalidDataException or IOException or TypeLoadException or FileNotFoundException)
{
    Console.Error.WriteLine($"EasyEcs.Native.Bindings: error: {e.Message}");
    return 1;
}
