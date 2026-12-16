using System.Text;

namespace EasyEcs.Native.Bindings;

/// <summary>
/// <c>easyecs.g.h</c>: the C declarations of the library (the Go package includes it too). Each struct as a typedef with
/// <c>_Static_assert</c>s of its size and each field's offset against the runtime's (the header does not compile where a C
/// compiler lays a struct out otherwise), the status codes, the ABI version written for, and every exported function's
/// prototype.
/// </summary>
internal static class CHeader
{
    public const string File = "easyecs.g.h";

    public static string Write(Model model)
    {
        var text = new StringBuilder();
        text.Append(Writer.Banner("/*", " */", model));
        text.Append("#ifndef EASYECS_G_H\n#define EASYECS_G_H\n\n#include <stdbool.h>\n#include <stddef.h>\n#include <stdint.h>\n\n");
        text.Append("#ifdef __cplusplus\nextern \"C\" {\n#define EASYECS_STATIC_ASSERT static_assert\n#else\n#define EASYECS_STATIC_ASSERT _Static_assert\n#endif\n\n");
        text.Append("/* The ABI these declarations were written for: major << 16 | minor. A library whose easyecs_abi_version() has\n");
        text.Append(" * another major, or a lower minor, is not the one they declare. */\n");
        text.Append($"#define EASYECS_ABI_VERSION 0x{NativeAbi.Version:X8}u\n\n");
        text.Append("/* A function's status: 0 or a count when it succeeded, negative when it failed (easyecs_last_error() then says why). */\n");
        foreach (var (name, value) in Writer.Statuses)
            text.Append($"#define EASYECS_{Writer.Snake(name).ToUpperInvariant()} ({value})\n");
        text.Append('\n');
        foreach (var s in model.Structs) Struct(text, s);
        foreach (var q in model.Queries)
        {
            text.Append($"/* A run of query {q.Name}: count rows, their entities and each column's values, the world's own memory (valid until\n");
            text.Append(" * the next call into the world that may change its structure). */\n");
            Struct(text, q.Run, pointers: true);
        }

        foreach (var c in model.Callbacks)
            text.Append($"/* A host system's callback: every run of an update at once; 0 to go on, negative to fail the system. */\n"
                        + $"typedef {c.Returns} (*{c.Name})({string.Join(", ", c.Parameters.Select(p => $"{p.Type} {Name(p.Name)}"))});\n");
        foreach (var q in model.Queries)
        {
            text.Append($"/* The columns of query {q.Name} a host system writes (_add_system's writes): their tracked components are stamped. */\n");
            for (int i = 0; i < q.Columns.Count; i++)
                text.Append($"#define {WriteFlag(q, i)} (1u << {i})\n");
        }

        text.Append('\n');
        foreach (var f in model.Functions)
            text.Append($"{f.Returns} {f.Symbol}({(f.Parameters.Count == 0 ? "void" : string.Join(", ", f.Parameters.Select(p => $"{p.Type} {Name(p.Name)}")))});\n");
        text.Append("\n#ifdef __cplusplus\n}\n#endif\n\n#endif\n");
        return text.ToString();
    }

    private static void Struct(StringBuilder text, Struct s, bool pointers = false)
    {
        text.Append($"typedef struct {s.Name}\n{{\n");
        foreach (var f in s.Fields)
            text.Append($"    {f.Type} {Name(f.Name)}{(f.Count > 0 ? $"[{f.Count}]" : "")};\n");
        text.Append($"}} {s.Name};\n");
        // A run's size in pointers, which every target has; a type's in the bytes the runtime gave it.
        text.Append(pointers
            ? $"EASYECS_STATIC_ASSERT(sizeof({s.Name}) == {s.Fields.Count} * sizeof(void*), \"{s.Name}: a count and {s.Fields.Count - 1} pointers\");\n"
            : $"EASYECS_STATIC_ASSERT(sizeof({s.Name}) == {s.Size}, \"{s.Name} is {s.Size} bytes in .NET\");\n");
        foreach (var f in s.Fields)
            if (!f.Padding && !pointers)
                text.Append($"EASYECS_STATIC_ASSERT(offsetof({s.Name}, {Name(f.Name)}) == {f.Offset}, \"{s.Name}.{f.Name} lies at byte {f.Offset} in .NET\");\n");
        text.Append('\n');
    }

    /// <summary>The flag of column <paramref name="i"/> of <paramref name="q"/> in a host system's writes: <c>EASYECS_MOVERS_WRITES_POSITION</c>.</summary>
    public static string WriteFlag(Query q, int i) => $"EASYECS_{q.Name.ToUpperInvariant()}_WRITES_{q.Columns[i].Name.ToUpperInvariant()}";

    private static readonly HashSet<string> Keywords =
    [
        "auto", "break", "case", "char", "const", "continue", "default", "do", "double", "else", "enum", "extern", "float", "for",
        "goto", "if", "inline", "int", "long", "register", "restrict", "return", "short", "signed", "sizeof", "static", "struct",
        "switch", "typedef", "union", "unsigned", "void", "volatile", "while", "bool", "true", "false", "class", "new", "delete",
        "this", "template", "typename", "namespace", "operator", "private", "protected", "public", "virtual", "friend",
    ];

    /// <summary>A field or parameter name as C (and C++) takes it: a keyword gets a trailing underscore.</summary>
    public static string Name(string name) => Keywords.Contains(name) ? name + "_" : name;
}
