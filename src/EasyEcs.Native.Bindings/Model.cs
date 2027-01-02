using System.Reflection;
using System.Reflection.Emit;
using System.Runtime.Loader;

namespace EasyEcs.Native.Bindings;

/// <summary>A C parameter of an exported function: its type as the header writes it (<c>const easyecs_position*</c>) and name.</summary>
internal sealed record Parameter(string Type, string Name)
{
    /// <summary>The type without <c>const</c> and <c>*</c> (<c>easyecs_position</c>, <c>uint64_t</c>, <c>char</c>).</summary>
    public string Base => Type.Replace("const ", "").TrimEnd('*');

    public bool Pointer => Type.EndsWith('*');

    public bool Const => Type.StartsWith("const ");
}

/// <summary>An exported C function: its return type, symbol and parameters.</summary>
internal sealed record Function(string Returns, string Symbol, IReadOnlyList<Parameter> Parameters);

/// <summary>A C function pointer type a function takes (a query's host systems' callback): its return type, name and parameters.</summary>
internal sealed record Callback(string Returns, string Name, IReadOnlyList<Parameter> Parameters);

/// <summary>
/// A field of a struct that crosses, at its measured offset: a C scalar (<c>float</c>, <c>int32_t</c>, <c>bool</c>,
/// <c>void*</c>), another struct (<see cref="Struct"/>), or bytes (<c>uint8_t</c> with a count: a type no binding spells
/// out, or <see cref="Padding"/> the writer inserts where the runtime's offset is past the C one). <see cref="Count"/>: the
/// elements of an array, 0 for one value.
/// </summary>
internal sealed record Field(string Name, string Type, int Count, int Offset, int Size, bool Padding)
{
    /// <summary>The struct this field holds, or null for a scalar.</summary>
    public Struct? Struct { get; init; }
}

/// <summary>A C struct: an exported type's, one a field holds, or a query's run; its measured size and its alignment.</summary>
internal sealed record Struct(string Name, int Size, int Align, IReadOnlyList<Field> Fields);

/// <summary>An exported component or singleton (<see cref="Singleton"/>): its C name and struct.</summary>
internal sealed record Component(string Name, Struct Struct, bool Singleton);

/// <summary>An exported query: its C name, its run's struct and its columns (each the run's field and the spawn's
/// parameter, and its component's struct), in order.</summary>
internal sealed record Query(string Name, Struct Run, IReadOnlyList<(string Name, Struct Struct)> Columns)
{
    /// <summary>The C type of its host systems' callback (<c>easyecs_movers_system_fn</c>).</summary>
    public string SystemFn => $"easyecs_{Name}_system_fn";
}

/// <summary>
/// The bindings' model of one built assembly: the constant <c>EasyEcs.Generated.WorldBindings.Model</c> the generator wrote
/// (EasyEcs.Generator's Native/Bindings.cs: the functions, exports and fields), with each struct's size and its fields'
/// offsets measured from the runtime's own layout of the types, so the files every writer produces state what the
/// library does.
/// </summary>
internal sealed class Model
{
    public required string Library { get; init; }
    public required IReadOnlyList<Function> Functions { get; init; }
    public required IReadOnlyList<Struct> Structs { get; init; } // in declaration order: a field's struct before its holder
    public required IReadOnlyList<Component> Components { get; init; } // components and singletons, in the model's order
    public required IReadOnlyList<Query> Queries { get; init; }
    public required IReadOnlyList<Callback> Callbacks { get; init; } // the function pointer types the functions take

    /// <summary>The functions of an export, by suffix (<c>get</c>, <c>spawn</c>): <c>easyecs_{name}_{suffix}</c>.</summary>
    public Function Of(string name, string suffix) => Functions.Single(f => f.Symbol == $"easyecs_{name}_{suffix}");

    private const string Format = "easyecs-bindings\t2";

    /// <summary>
    /// Reads the model of the assembly at <paramref name="path"/> (null when it has none: no [ExportWorld] method), loading
    /// it with its dependencies into a context of its own. <paramref name="library"/>: the native library's
    /// file name without extension.
    /// </summary>
    public static Model? Read(string path, string library)
    {
        // Not collectible: the measuring methods (DynamicMethod) reference its types, and the process ends after one write.
        var context = new Isolated(path);
        var assembly = context.LoadFromAssemblyPath(Path.GetFullPath(path));
        var holder = assembly.GetType("EasyEcs.Generated.WorldBindings");
        if (holder?.GetField("Model", BindingFlags.NonPublic | BindingFlags.Static)?.GetRawConstantValue() is not string text) return null;
        return Parse(text, library, context);
    }

    private static Model Parse(string text, string library, AssemblyLoadContext context)
    {
        var lines = text.Split('\n', StringSplitOptions.RemoveEmptyEntries).Select(l => l.Split('\t')).ToList();
        if (string.Join("\t", lines[0]) != Format)
            throw new InvalidDataException($"the model is '{string.Join("\t", lines[0])}', this writer reads '{Format}': the EasyEcs.Native package and its generator differ");
        var functions = new List<Function>();
        var callbacks = new List<Callback>();
        var structs = new Dictionary<string, Struct>();
        var order = new List<Struct>();
        var exports = new List<string[]>();
        for (int i = 1; i < lines.Count; i++)
        {
            var line = lines[i];
            switch (line[0])
            {
                case "function":
                    functions.Add(new Function(line[1], line[2], Parameters(line)));
                    break;
                case "callback":
                    callbacks.Add(new Callback(line[1], line[2], Parameters(line)));
                    break;
                case "struct":
                    var fields = new List<string[]>();
                    while (i + 1 < lines.Count && lines[i + 1][0] == "field") fields.Add(lines[++i]);
                    var measured = Measure(line[1], context.LoadFromAssemblyName(new AssemblyName(line[2])).GetType(line[3], throwOnError: true)!, fields, structs);
                    structs[measured.Name] = measured;
                    order.Add(measured);
                    break;
                case "component" or "singleton" or "query":
                    exports.Add(line);
                    break;
                default:
                    throw new InvalidDataException($"unknown record '{line[0]}' in the model");
            }
        }

        var components = exports.Where(e => e[0] != "query").Select(e => new Component(e[1], structs[e[2]], e[0] == "singleton")).ToList();
        var queries = new List<Query>();
        foreach (var e in exports.Where(e => e[0] == "query"))
        {
            var columns = e.Skip(3).Select(c => (Name: c[..c.IndexOf(':')], Struct: structs[c[(c.IndexOf(':') + 1)..]])).ToList();
            CheckQueryColumns(e[1], columns.Count);
            // A run: its count, its entities, then a pointer per column (NativeExports.QueryRuns writes them pointer-sized).
            var runFields = new List<Field> { new("count", "intptr_t", 0, 0, IntPtr.Size, false), new("entities", "const uint64_t*", 0, IntPtr.Size, IntPtr.Size, false) };
            runFields.AddRange(columns.Select((c, k) => new Field(c.Name, c.Struct.Name + "*", 0, (2 + k) * IntPtr.Size, IntPtr.Size, false) { Struct = c.Struct }));
            var run = new Struct(e[2], (2 + columns.Count) * IntPtr.Size, IntPtr.Size, runFields);
            queries.Add(new Query(e[1], run, columns));
        }

        return new Model { Library = library, Functions = functions, Structs = order, Components = components, Queries = queries, Callbacks = callbacks };
    }

    /// <summary>
    /// Refuses a query past 32 columns: a host system's writes mask is 32 bits wide in the ABI (uint32_t), one bit
    /// per column, so such a query has no flag for its later columns: the C writer would emit (1u &lt;&lt; 32), which is
    /// undefined behaviour, and the Rust writer a u32 constant that does not compile. Fail naming the query instead
    /// of writing broken bindings.
    /// </summary>
    internal static void CheckQueryColumns(string name, int columns)
    {
        if (columns > 32)
            throw new InvalidDataException($"query '{name}' has {columns} columns, but a host system's writes mask holds at most 32: split the query or widen the mask in the ABI");
    }

    /// <summary>A record's parameters after its return type and name: "type name" each.</summary>
    private static List<Parameter> Parameters(string[] line) => line.Skip(3).Select(p =>
    {
        int space = p.LastIndexOf(' ');
        return new Parameter(p[..space], p[(space + 1)..]);
    }).ToList();

    /// <summary>
    /// The struct <paramref name="name"/> as <paramref name="type"/> lies in memory: each field at the runtime's offset,
    /// padding inserted where C would place it earlier (a field of bytes, which C aligns to 1, or a larger alignment the
    /// runtime keeps), and at the end up to the runtime's size. A layout C places later than the runtime (a packed
    /// struct) cannot be written as a C struct: an error naming the field.
    /// </summary>
    internal static Struct Measure(string name, Type type, List<string[]> declared, Dictionary<string, Struct> structs)
    {
        int size = SizeOf(type);
        var fields = new List<Field>();
        int cursor = 0, align = 1, pads = 0;
        foreach (var f in declared)
        {
            var info = type.GetField(f[1], BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)
                       ?? throw new InvalidDataException($"{type} has no field {f[1]}: build the project again");
            int offset = OffsetOf(type, info), count = int.Parse(f[4]);
            string kind = f[3];
            Struct? held = structs.GetValueOrDefault(kind);
            int fieldSize, fieldAlign;
            if (kind == "bytes")
            {
                kind = "uint8_t";
                count = SizeOf(info.FieldType);
                fieldSize = count;
                fieldAlign = 1;
            }
            else
            {
                int element = held?.Size ?? Scalar(kind);
                fieldAlign = held?.Align ?? element;
                fieldSize = element * Math.Max(count, 1);
            }

            int natural = Align(cursor, fieldAlign);
            if (offset > natural)
            {
                // Where the runtime leaves more room than C would (bytes standing for an aligned type, or an alignment the
                // runtime raises), the gap as bytes, so the C layout lands on the runtime's.
                int gap = offset - cursor;
                fields.Add(new Field($"_pad{pads++}", "uint8_t", gap, cursor, gap, true));
            }
            else if (offset < natural)
                throw new InvalidDataException($"{type}.{info.Name} lies at byte {offset}, where C places it at {natural}: a packed layout (StructLayout Pack) has no C struct; remove the Pack");

            fields.Add(new Field(f[2], kind, count, offset, fieldSize, false) { Struct = held });
            cursor = offset + fieldSize;
            align = Math.Max(align, fieldAlign);
        }

        int end = Align(cursor, align);
        if (size > end) fields.Add(new Field($"_pad{pads}", "uint8_t", size - cursor, cursor, size - cursor, true));
        else if (size < end)
            throw new InvalidDataException($"{type} is {size} bytes, where C makes it {end}: a packed layout (StructLayout Pack) has no C struct; remove the Pack");
        return new Struct(name, size, align, fields);
    }

    private static int Align(int offset, int align) => (offset + align - 1) / align * align;

    /// <summary>The bytes of a C scalar of the model (its alignment too).</summary>
    public static int Scalar(string type) => type switch
    {
        "bool" or "int8_t" or "uint8_t" => 1,
        "int16_t" or "uint16_t" => 2,
        "int32_t" or "uint32_t" or "float" => 4,
        "int64_t" or "uint64_t" or "double" => 8,
        "intptr_t" or "uintptr_t" or "void*" => IntPtr.Size,
        _ => throw new InvalidDataException($"unknown C type '{type}' in the model"),
    };

    /// <summary>The runtime's size of <paramref name="type"/>: IL <c>sizeof</c>, as <c>Unsafe.SizeOf</c> reads it.</summary>
    private static int SizeOf(Type type)
    {
        var method = new DynamicMethod("SizeOf", typeof(int), Type.EmptyTypes, typeof(Model).Module, skipVisibility: true);
        var il = method.GetILGenerator();
        il.Emit(OpCodes.Sizeof, type);
        il.Emit(OpCodes.Ret);
        return (int)method.Invoke(null, null)!;
    }

    /// <summary>The runtime's offset of <paramref name="field"/> in <paramref name="type"/>: the address of the field of a
    /// local less the local's (private fields and types included: the method skips visibility).</summary>
    private static int OffsetOf(Type type, FieldInfo field)
    {
        var method = new DynamicMethod("OffsetOf", typeof(int), Type.EmptyTypes, typeof(Model).Module, skipVisibility: true);
        var il = method.GetILGenerator();
        il.DeclareLocal(type);
        il.Emit(OpCodes.Ldloca_S, (byte)0);
        il.Emit(OpCodes.Ldflda, field);
        il.Emit(OpCodes.Conv_U);
        il.Emit(OpCodes.Ldloca_S, (byte)0);
        il.Emit(OpCodes.Conv_U);
        il.Emit(OpCodes.Sub);
        il.Emit(OpCodes.Conv_I4);
        il.Emit(OpCodes.Ret);
        return (int)method.Invoke(null, null)!;
    }

    /// <summary>The built assembly with the dependencies its deps.json names, apart from the writer's own.</summary>
    private sealed class Isolated(string path) : AssemblyLoadContext("EasyEcs.Native.Bindings")
    {
        private readonly AssemblyDependencyResolver _resolver = new(Path.GetFullPath(path));

        protected override Assembly? Load(AssemblyName name) =>
            _resolver.ResolveAssemblyToPath(name) is { } found ? LoadFromAssemblyPath(found) : null;
    }
}
