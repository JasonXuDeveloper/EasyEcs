using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using Microsoft.CodeAnalysis;

namespace EasyEcs.Generator;

/// <summary>
/// What the bindings writer (EasyEcs.Native's build target, <c>src/EasyEcs.Native.Bindings</c>) needs to write the C
/// header, the Rust crates, the Node module and the Go package of an assembly's exports: every C function the generator
/// exports (<see cref="Functions"/>, the same list the <c>[UnmanagedCallersOnly]</c> methods are written from), the
/// exported components, singletons and queries (<see cref="Exports.Plan"/>), and the layout of each type that crosses:
/// its fields in order with their C types (<see cref="Shapes"/>). The generator writes it as the constant
/// <c>EasyEcs.Generated.WorldBindings.Model</c> (<see cref="Model"/>); the writer reads it from the built assembly and
/// measures the sizes and offsets the runtime gives each type, so the per-language files come from this one model.
/// </summary>
internal static class Bindings
{
    /// <summary>The model's format: its first line, which the writer checks.</summary>
    public const string Format = "easyecs-bindings\t2";

    /// <summary>
    /// One C function: its return type, symbol and parameters (C types and names, as the header declares them), and the
    /// body in EasyEcs.Native.NativeExports its generated method calls.
    /// </summary>
    public sealed record Function(string Returns, string Symbol, EquatableArray<(string Type, string Name)> Parameters, string Call);

    /// <summary>
    /// A field of a type that crosses. <paramref name="Metadata"/>: its name in metadata (an auto-property's backing
    /// field's), for the writer's offset; <paramref name="Name"/>: the name as written (the property's);
    /// <paramref name="Type"/>: a C scalar (<c>float</c>, <c>int32_t</c>, <c>bool</c>, <c>void*</c>, an entity's
    /// <c>uint64_t</c>), <c>struct</c> (another type that crosses, <paramref name="Of"/>), or <c>bytes</c> (a type no binding
    /// spells out: a generic struct, or one of another assembly whose fields are not all public, as reference assemblies
    /// keep private fields only as placeholders), its size measured by the writer; <paramref name="Count"/>: the elements of
    /// a fixed buffer or an [InlineArray], else 0.
    /// </summary>
    public sealed record Field(string Metadata, string Name, string Type, string Of, int Count);

    /// <summary>A type that crosses: its fully qualified name, its assembly and metadata name (for the writer's
    /// measures), its simple name, and its fields in declaration order.</summary>
    public sealed record Shape(string Type, string Assembly, string Metadata, string Name, EquatableArray<Field> Fields);

    /// <summary>The C functions: the fixed twelve of the ABI, then each planned export's.</summary>
    public static List<Function> Functions(IReadOnlyList<Exports.Planned> exports)
    {
        var names = Names(exports);
        var functions = new List<Function>
        {
            F("uint32_t", "easyecs_abi_version", "AbiVersion()"),
            F("const char*", "easyecs_last_error", "LastErrorMessage()"),
            F("int32_t", "easyecs_world_create", "WorldCreate<Factory>(world)", ("uint64_t*", "world")),
            F("int32_t", "easyecs_world_destroy", "WorldDestroy(world)", ("uint64_t", "world")),
            F("int32_t", "easyecs_world_update", "WorldUpdate(world)", ("uint64_t", "world")),
            F("int32_t", "easyecs_world_group", "WorldGroup(world, name, group)", ("uint64_t", "world"), ("const char*", "name"), ("int32_t*", "group")),
            F("int32_t", "easyecs_world_update_group", "WorldUpdateGroup(world, group)", ("uint64_t", "world"), ("int32_t", "group")),
            F("int32_t", "easyecs_entity_count", "EntityCount(world)", ("uint64_t", "world")),
            F("int32_t", "easyecs_entity_destroy", "EntityDestroy(world, entity)", ("uint64_t", "world"), ("uint64_t", "entity")),
            F("int32_t", "easyecs_entity_is_alive", "EntityIsAlive(world, entity)", ("uint64_t", "world"), ("uint64_t", "entity")),
            F("int32_t", "easyecs_size_of", "SizeOf<Layout>(name)", ("const char*", "name")),
            F("int32_t", "easyecs_world_remove_system", "WorldRemoveSystem(world, system)", ("uint64_t", "world"), ("uint64_t", "system")),
        };
        foreach (var export in exports) functions.AddRange(Functions(export, names));
        return functions;
    }

    /// <summary>The functions of one export (a component's five, a singleton's two, a query's three).</summary>
    private static IEnumerable<Function> Functions(Exports.Planned export, Dictionary<string, string> names)
    {
        string name = export.Name, prefix = "easyecs_" + name + "_";
        if (export.Kind == Exports.Kind.Query)
        {
            // A column's parameter is its component's C name, unless the function's own parameters take it.
            var columns = export.Types.Select((_, i) => Column(export, i, names)).ToArray();
            var spawn = new List<(string, string)> { ("uint64_t", "world"), ("int32_t", "count") };
            spawn.AddRange(columns.Select(c => ("const " + c.Struct + "*", c.Name)));
            spawn.Add(("uint64_t*", "entities"));
            string query = Pascal(name) + "Query";
            yield return F("int32_t", prefix + "spawn",
                $"QuerySpawn<{query}>(world, count, [{string.Join(", ", columns.Select(c => Code.Escape(c.Name)))}], entities, \"{prefix}spawn\")", spawn.ToArray());
            yield return F("int32_t", prefix + "runs", $"QueryRuns<{query}>(world, runs, capacity, \"{prefix}runs\")",
                ("uint64_t", "world"), (Run(name) + "*", "runs"), ("int32_t", "capacity"));
            yield return F("int32_t", prefix + "add_system",
                $"HostSystemAdd<{query}>(world, name, group, after, before, writes, callback, user, system, \"{prefix}add_system\")",
                ("uint64_t", "world"), ("const char*", "name"), ("int32_t", "group"), ("const char*", "after"), ("const char*", "before"),
                ("uint32_t", "writes"), (SystemFn(name), "callback"), ("void*", "user"), ("uint64_t*", "system"));
            yield break;
        }

        string type = export.Types[0], c = Struct(name);
        if (export.Kind == Exports.Kind.Singleton)
        {
            yield return F("int32_t", prefix + "get", $"SingletonGet<{type}>(world, value, \"{prefix}get\")", ("uint64_t", "world"), (c + "*", "value"));
            yield return F("int32_t", prefix + "set", $"SingletonSet<{type}>(world, value, \"{prefix}set\")", ("uint64_t", "world"), ("const " + c + "*", "value"));
            yield break;
        }

        yield return F("int32_t", prefix + "get", $"ComponentGet<{type}>(world, entity, value, \"{prefix}get\")",
            ("uint64_t", "world"), ("uint64_t", "entity"), (c + "*", "value"));
        yield return F("int32_t", prefix + "set", $"ComponentSet<{type}>(world, entity, value, \"{prefix}set\")",
            ("uint64_t", "world"), ("uint64_t", "entity"), ("const " + c + "*", "value"));
        yield return F("int32_t", prefix + "remove", $"ComponentRemove<{type}>(world, entity, \"{prefix}remove\")", ("uint64_t", "world"), ("uint64_t", "entity"));
        yield return F("int32_t", prefix + "get_many", $"ComponentGetMany<{type}>(world, entities, count, values, \"{prefix}get_many\")",
            ("uint64_t", "world"), ("const uint64_t*", "entities"), ("int32_t", "count"), (c + "*", "values"));
        yield return F("int32_t", prefix + "set_many", $"ComponentSetMany<{type}>(world, entities, count, values, \"{prefix}set_many\")",
            ("uint64_t", "world"), ("const uint64_t*", "entities"), ("int32_t", "count"), ("const " + c + "*", "values"));
    }

    private static Function F(string returns, string symbol, string call, params (string, string)[] parameters) =>
        new(returns, symbol, new EquatableArray<(string, string)>(parameters), call);

    /// <summary>The C struct of an exported component or singleton (<c>easyecs_position</c>).</summary>
    public static string Struct(string name) => "easyecs_" + name;

    /// <summary>The C struct of a query's run (<c>easyecs_movers_run</c>): <see cref="Exports.Key"/> with the prefix.</summary>
    public static string Run(string query) => "easyecs_" + query + "_run";

    /// <summary>The C type of a query's host system callback (<c>easyecs_movers_system_fn</c>):
    /// <c>int32_t (*)(void* user, const easyecs_movers_run* runs, int32_t count)</c>.</summary>
    public static string SystemFn(string query) => "easyecs_" + query + "_system_fn";

    /// <summary>Each exported component's and singleton's C name, by its fully qualified type.</summary>
    public static Dictionary<string, string> Names(IReadOnlyList<Exports.Planned> exports)
    {
        var names = new Dictionary<string, string>();
        foreach (var export in exports)
            if (export.Kind != Exports.Kind.Query) names[export.Types[0]] = export.Name;
        return names;
    }

    /// <summary>
    /// Column <paramref name="i"/> of a query: its name (its component's C name, <paramref name="names"/>' entry or the
    /// type's default when its export clashed; <c>{name}_values</c> where the run's <c>count</c> and <c>entities</c> or
    /// the spawn's <c>world</c> take it), the run's field and the spawn's parameter, and its component's C struct.
    /// </summary>
    public static (string Name, string Struct) Column(Exports.Planned query, int i, Dictionary<string, string> names)
    {
        string type = query.Types[i];
        if (!names.TryGetValue(type, out var component)) component = Exports.Snake(type.Substring(Math.Max(type.LastIndexOf('.'), type.LastIndexOf(':')) + 1));
        return (component is "world" or "count" or "entities" ? component + "_values" : component, Struct(component));
    }

    /// <summary>A C name as a method's (<c>unit_stats</c> UnitStats): one to one, as each word starts with a letter (Exports' name rule).</summary>
    public static string Pascal(string name)
    {
        var text = new StringBuilder(name.Length);
        bool start = true;
        foreach (char c in name)
        {
            if (c == '_') start = true;
            else
            {
                text.Append(start ? char.ToUpperInvariant(c) : c);
                start = false;
            }
        }

        return text.ToString();
    }

    /// <summary>
    /// <paramref name="type"/> and every struct its fields hold that a binding spells out (depth first: a field's type
    /// before the type holding it), each once.
    /// </summary>
    public static EquatableArray<Shape> Shapes(ITypeSymbol type)
    {
        var shapes = new List<Shape>();
        Add(type, shapes, new HashSet<string>(), type.ContainingAssembly);
        return new EquatableArray<Shape>(shapes.ToArray());
    }

    private static void Add(ITypeSymbol type, List<Shape> shapes, HashSet<string> seen, IAssemblySymbol? source)
    {
        string fqn = type.ToDisplayString(Symbols.Fqn);
        if (!seen.Add(fqn)) return;
        var fields = new List<Field>();
        foreach (var member in type.GetMembers())
        {
            if (member is not IFieldSymbol { IsStatic: false, IsConst: false } field) continue;
            string name = field.AssociatedSymbol?.Name ?? field.Name;
            if (field.IsFixedSizeBuffer && field.Type is IPointerTypeSymbol pointer)
            {
                fields.Add(new Field(field.Name, name, Scalar(pointer.PointedAtType) ?? "bytes", "", field.FixedSize));
                continue;
            }

            var (kind, spelled, count) = Kind(field.Type, source);
            if (spelled != null) Add(spelled, shapes, seen, source);
            fields.Add(new Field(field.Name, name, kind, spelled?.ToDisplayString(Symbols.Fqn) ?? "", count));
        }

        string metadata = type.MetadataName;
        for (var outer = type.ContainingType; outer != null; outer = outer.ContainingType) metadata = outer.MetadataName + "+" + metadata;
        if (type.ContainingNamespace is { IsGlobalNamespace: false } ns) metadata = ns.ToDisplayString() + "." + metadata;
        shapes.Add(new Shape(fqn, type.ContainingAssembly?.Identity.Name ?? "", metadata, type.Name, new EquatableArray<Field>(fields.ToArray())));
    }

    /// <summary>A field type as a binding writes it: a C scalar, a struct it spells out (and that struct), or bytes; an
    /// [InlineArray] as its element's, with its count.</summary>
    private static (string Kind, ITypeSymbol? Spelled, int Count) Kind(ITypeSymbol type, IAssemblySymbol? source)
    {
        if (Scalar(type) is { } scalar) return (scalar, null, 0);
        if (type is INamedTypeSymbol { TypeKind: TypeKind.Struct } named && InlineLength(named) is int length && InlineElement(named) is { } element)
        {
            var (kind, spelled, count) = Kind(element, source);
            return kind == "bytes" || count > 0 ? ("bytes", null, 0) : (kind, spelled, length);
        }

        return Spelled(type, source) ? ("struct", type, 0) : ("bytes", null, 0);
    }

    /// <summary>A struct a binding spells out field by field: not generic, unmanaged, and either of this assembly or with
    /// only public instance fields, at least one (a reference assembly keeps a struct's private fields only as placeholders,
    /// or none).</summary>
    private static bool Spelled(ITypeSymbol type, IAssemblySymbol? source)
    {
        if (type is not INamedTypeSymbol { TypeKind: TypeKind.Struct, IsUnmanagedType: true } named) return false;
        for (var t = named; t != null; t = t.ContainingType)
            if (t.Arity > 0) return false;
        if (SymbolEqualityComparer.Default.Equals(named.ContainingAssembly, source)) return true;
        int fields = 0;
        foreach (var member in named.GetMembers())
            if (member is IFieldSymbol { IsStatic: false, IsConst: false } field)
            {
                if (field.DeclaredAccessibility != Accessibility.Public) return false;
                fields++;
            }

        return fields > 0; // a reference assembly may keep no field of a struct at all (decimal)
    }

    private static int? InlineLength(INamedTypeSymbol type)
    {
        foreach (var attribute in type.GetAttributes())
            if (attribute.AttributeClass?.ToDisplayString() == "System.Runtime.CompilerServices.InlineArrayAttribute"
                && attribute.ConstructorArguments.Length == 1 && attribute.ConstructorArguments[0].Value is int length)
                return length;
        return null;
    }

    private static ITypeSymbol? InlineElement(INamedTypeSymbol type)
    {
        foreach (var member in type.GetMembers())
            if (member is IFieldSymbol { IsStatic: false, IsConst: false } field) return field.Type;
        return null;
    }

    /// <summary>The C scalar of <paramref name="type"/>, or null: a number, bool, char (uint16_t), an enum's underlying
    /// type, a pointer (void*), an EntityId (its 8 bytes, as the ABI passes entities).</summary>
    private static string? Scalar(ITypeSymbol type)
    {
        if (type is INamedTypeSymbol { TypeKind: TypeKind.Enum, EnumUnderlyingType: { } underlying }) return Scalar(underlying);
        if (type.TypeKind is TypeKind.Pointer or TypeKind.FunctionPointer) return "void*";
        if (Symbols.Named(type, Symbols.EntityId)) return "uint64_t";
        return type.SpecialType switch
        {
            SpecialType.System_Boolean => "bool",
            SpecialType.System_Char => "uint16_t",
            SpecialType.System_SByte => "int8_t",
            SpecialType.System_Byte => "uint8_t",
            SpecialType.System_Int16 => "int16_t",
            SpecialType.System_UInt16 => "uint16_t",
            SpecialType.System_Int32 => "int32_t",
            SpecialType.System_UInt32 => "uint32_t",
            SpecialType.System_Int64 => "int64_t",
            SpecialType.System_UInt64 => "uint64_t",
            SpecialType.System_Single => "float",
            SpecialType.System_Double => "double",
            SpecialType.System_IntPtr => "intptr_t",
            SpecialType.System_UIntPtr => "uintptr_t",
            _ => null,
        };
    }

    /// <summary>
    /// The model of <paramref name="exports"/> (planned) over <paramref name="shapes"/> (every type's, from each export's
    /// <see cref="Shapes"/>), one record per line, fields separated by tabs:
    /// <code>
    /// easyecs-bindings	1
    /// function	int32_t	easyecs_position_get	uint64_t world	uint64_t entity	easyecs_position* value
    /// component	position	easyecs_position          (singleton likewise)
    /// query	movers	easyecs_movers_run	position:easyecs_position	velocity:easyecs_velocity   (its columns: name and struct)
    /// callback	int32_t	easyecs_movers_system_fn	void* user	const easyecs_movers_run* runs	int32_t count   (its host systems')
    /// struct	easyecs_position	Game	Game.Position
    /// field	&lt;X&gt;k__BackingField	x	float	0             (metadata name, C name, C type or struct or bytes, count)
    /// </code>
    /// Structs come before the structs holding them. An exported type's struct is <c>easyecs_{name}</c>; a struct only
    /// held by one is <c>easyecs_{its name in snake case}</c>, numbered when that is taken.
    /// </summary>
    public static string Model(IReadOnlyList<Exports.Planned> exports, IEnumerable<Shape> shapes)
    {
        var byType = new Dictionary<string, Shape>();
        foreach (var shape in shapes) byType[shape.Type] = shape;
        // C names: the exported types' first, then the others in order.
        var owners = Names(exports);
        var names = owners.ToDictionary(p => p.Key, p => Struct(p.Value));
        var taken = new HashSet<string>(exports.SelectMany(e => e.Kind == Exports.Kind.Query ? new[] { Run(e.Name), SystemFn(e.Name) } : [Struct(e.Name)]));
        var text = new StringBuilder(Format).Append('\n');
        foreach (var function in Functions(exports))
        {
            text.Append("function\t").Append(function.Returns).Append('\t').Append(function.Symbol);
            foreach (var (type, name) in function.Parameters) text.Append('\t').Append(type).Append(' ').Append(name);
            text.Append('\n');
        }

        foreach (var export in exports)
            text.Append(export.Kind switch
            {
                Exports.Kind.Query => $"query\t{export.Name}\t{Run(export.Name)}\t{string.Join("\t", export.Types.Select((_, i) => Column(export, i, owners).Name + ":" + Column(export, i, owners).Struct))}\n"
                                      + $"callback\tint32_t\t{SystemFn(export.Name)}\tvoid* user\tconst {Run(export.Name)}* runs\tint32_t count\n",
                Exports.Kind.Singleton => $"singleton\t{export.Name}\t{Struct(export.Name)}\n",
                _ => $"component\t{export.Name}\t{Struct(export.Name)}\n",
            });

        var written = new HashSet<string>();
        foreach (var export in exports)
            if (export.Kind != Exports.Kind.Query && byType.ContainsKey(export.Types[0]))
                Write(export.Types[0], byType, names, taken, written, text);
        return text.ToString();
    }

    private static void Write(string type, Dictionary<string, Shape> byType, Dictionary<string, string> names, HashSet<string> taken,
        HashSet<string> written, StringBuilder text)
    {
        if (!written.Add(type)) return;
        var shape = byType[type];
        foreach (var field in shape.Fields)
            if (field.Of != "" && byType.ContainsKey(field.Of))
                Write(field.Of, byType, names, taken, written, text);
        text.Append($"struct\t{Name(type, byType, names, taken)}\t{shape.Assembly}\t{shape.Metadata}\n");
        foreach (var field in shape.Fields)
        {
            string kind = field.Of == "" ? field.Type : byType.ContainsKey(field.Of) ? Name(field.Of, byType, names, taken) : "bytes";
            text.Append($"field\t{field.Metadata}\t{Exports.Snake(field.Name)}\t{kind}\t{field.Count}\n");
        }
    }

    private static string Name(string type, Dictionary<string, Shape> byType, Dictionary<string, string> names, HashSet<string> taken)
    {
        if (names.TryGetValue(type, out var name)) return name;
        string stem = Struct(Exports.Snake(byType[type].Name));
        name = stem;
        for (int n = 2; !taken.Add(name); n++) name = stem + "_" + n;
        return names[type] = name;
    }
}
