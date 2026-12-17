using EasyEcs.Native.Bindings;

// The bindings writer (EasyEcs.Native's build target, build/EasyEcs.Native.targets, runs it after a build):
//   EasyEcs.Native.Bindings <assembly> <library name> <library directory> <output directory>
// reads the model the generator wrote into the built assembly (EasyEcs.Generated.WorldBindings.Model), measures its types
// and writes c/easyecs.g.h, rust/easyecs-world, node/ and go/ under the output directory. A file whose text is unchanged
// is not written again; a file of those directories this run did not write (an earlier version's) is deleted, but not
// what a host's tools put there (node_modules, target). An assembly without an [ExportWorld] method writes nothing.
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

    int deleted = 0;
    foreach (string language in new[] { "c", "rust", "node", "go" })
    {
        string directory = Path.Combine(output, language);
        if (!Directory.Exists(directory)) continue;
        foreach (string file in Directory.EnumerateFiles(directory, "*", SearchOption.AllDirectories))
        {
            string relative = Path.GetRelativePath(output, file);
            if (files.ContainsKey(relative) || relative.Split(Path.DirectorySeparatorChar).Any(d => d is "node_modules" or "target")) continue;
            File.Delete(file);
            deleted++;
        }

        foreach (string empty in Directory.EnumerateDirectories(directory, "*", SearchOption.AllDirectories).OrderByDescending(d => d.Length))
            if (!Directory.EnumerateFileSystemEntries(empty).Any()) Directory.Delete(empty);
    }

    Console.WriteLine($"EasyEcs.Native.Bindings: {files.Count} files for {model.Library} in {output} ({written} written, {deleted} stale deleted)");
    return 0;
}
catch (Exception e) when (e is InvalidDataException or IOException or TypeLoadException or FileNotFoundException)
{
    Console.Error.WriteLine($"EasyEcs.Native.Bindings: error: {e.Message}");
    return 1;
}
