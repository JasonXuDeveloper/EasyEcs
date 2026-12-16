using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using System.Text;
using Microsoft.CodeAnalysis;

namespace EasyEcs.Generator;

/// <summary>
/// <c>[assembly: ExportComponent&lt;T&gt;]</c> and <c>[assembly: ExportQuery&lt;T1, ...&gt;]</c> (EasyEcs.Native): the
/// components, singletons and queries whose C functions NativeGenerator writes beside the [ExportWorld] method's. Read
/// once for the generator and the analyzer (EECS136, EECS137): <see cref="Read"/> turns one attribute into an
/// <see cref="Export"/> (its problem, if any), <see cref="Plan"/> the assembly's exports into the functions written, so
/// what the generator skips is what the analyzer reports.
/// </summary>
internal static class Exports
{
    private const string Namespace = "EasyEcs.Native";
    private const string Component = "ExportComponentAttribute";
    private const string Query = "ExportQueryAttribute";

    /// <summary>What an export makes: a component's functions, a singleton's, a query's.</summary>
    public enum Kind
    {
        Component,
        Singleton,
        Query,
    }

    /// <summary>
    /// One attribute as the generator keeps it (equatable, no symbols). <paramref name="Types"/>: the type arguments
    /// (fully qualified); <paramref name="Names"/>: each one's default C name; <paramref name="Problem"/>: why the
    /// exports cannot carry it (EECS136), "" when the compiler reports it already (a managed type, a type argument that
    /// does not bind), null when it is valid.
    /// </summary>
    public sealed record Export(Kind Kind, string Name, EquatableArray<string> Types, EquatableArray<string> Names, string? Problem);

    /// <summary>The export <paramref name="attribute"/> declares, or null when it is no export attribute of EasyEcs.Native (the analyzer's read).</summary>
    public static Export? Read(AttributeData attribute, Compilation compilation)
    {
        string? name = null;
        foreach (var named in attribute.NamedArguments)
            if (named.Key == "Name" && named.Value.Value is string given) name = given;
        return Read(attribute.AttributeClass, name, compilation);
    }

    /// <summary>
    /// The export an attribute of class <paramref name="type"/> declares with <paramref name="name"/> (its Name, or null);
    /// null when the class is no export attribute of EasyEcs.Native (the generator reads
    /// the name off the syntax, so that no assembly attribute but the ones it reads is bound).
    /// </summary>
    public static Export? Read(INamedTypeSymbol? type, string? name, Compilation compilation)
    {
        if (type is not { IsGenericType: true } || type.ContainingNamespace?.ToDisplayString() != Namespace) return null;
        bool query = type.Name == Query;
        if (!query && !(type.Name == Component && type.Arity == 1)) return null;
        var arguments = type.TypeArguments;
        var names = arguments.Select(t => Snake(t.Name)).ToArray();
        name ??= string.Join("_", names);
        var kind = query ? Kind.Query : Symbols.Implements(arguments[0], Symbols.Component) ? Kind.Component : Kind.Singleton;
        string? problem = null;
        for (int i = 0; i < arguments.Length && problem == null; i++)
        {
            problem = TypeProblem(arguments[i], compilation, query);
            for (int j = 0; j < i && problem == null; j++)
                if (SymbolEqualityComparer.Default.Equals(arguments[i], arguments[j]))
                    problem = $"{arguments[i].Name} is named twice: a run has one column per component";
        }

        problem ??= NameProblem(name);
        return new Export(kind, name, new EquatableArray<string>(arguments.Select(t => t.ToDisplayString(Symbols.Fqn)).ToArray()),
            new EquatableArray<string>(names), problem);
    }

    /// <summary>Why <paramref name="type"/> cannot cross as its bytes (EECS136's reason), "" when the compiler reports it, or null.</summary>
    private static string? TypeProblem(ITypeSymbol type, Compilation compilation, bool query)
    {
        if (type.TypeKind == TypeKind.Error || !type.IsUnmanagedType) return ""; // the attribute's constraint: the compiler says so
        bool component = Symbols.Implements(type, Symbols.Component), singleton = Symbols.Implements(type, Symbols.Singleton);
        if (!component && !singleton) return $"{type.Name} is neither a component (IComponent) nor a singleton (ISingletonComponent)";
        if (component && singleton && !query) return $"{type.Name} is both a component and a singleton: the functions of which?";
        for (var outer = type as INamedTypeSymbol; outer != null; outer = outer.ContainingType)
        {
            if (outer.Arity > 0) return $"{outer.Name} is generic: export a struct of its own (its C name and layout are one type's)";
            if (outer.IsFileLocal) return $"{outer.Name} is file-local: generated code cannot name it";
        }

        if (!compilation.IsSymbolAccessibleWithin(type, compilation.Assembly)) return $"{type.Name} is not accessible here: generated code cannot name it";
        foreach (var attribute in type.GetAttributes())
            if (attribute.AttributeClass?.ToDisplayString() == "System.Runtime.InteropServices.StructLayoutAttribute"
                && attribute.ConstructorArguments.Length == 1 && attribute.ConstructorArguments[0].Value is int layout and (2 or 3))
                return layout == 2
                    ? $"{type.Name} has LayoutKind.Explicit: its fields may overlap, which a C struct does not say; declare them in order"
                    : $"{type.Name} has LayoutKind.Auto: the runtime orders its fields, so C cannot know where they lie";
        // Through Symbols, as every generator asks: the interface a [UniqueKey] / [Group] part adds is no other generator's.
        if (query && Symbols.IndexedKey(type, out _) != null)
            return $"{type.Name} is indexed (IIndexed): a run's rows are written as raw memory, which would leave its index stale; export it with ExportComponent, whose set keeps the index";
        if (query && Symbols.IsGrouped(type))
            return $"{type.Name} is a group (IGroup): a run's rows are written as raw memory, which would leave the entity in its old group's table; export it with ExportComponent, whose set moves it";
        return null;
    }

    /// <summary>Why <paramref name="name"/> is no C name of the library's (EECS136), or null.</summary>
    private static string? NameProblem(string name)
    {
        bool start = true;
        foreach (char c in name)
        {
            if (c == '_' && !start) start = true;
            else if (start && c is >= 'a' and <= 'z' || !start && c is >= 'a' and <= 'z' or >= '0' and <= '9') start = false;
            else return $"its C name '{name}' is not lower case words of letters and digits, each starting with a letter, joined by single underscores: give it a Name";
        }

        return name.Length == 0 || start ? $"its C name '{name}' is empty or ends with an underscore: give it a Name" : null;
    }

    /// <summary><paramref name="name"/> (a type's) in snake case: <c>Position</c> position, <c>HTTPServer</c> http_server, <c>Vec2D</c> vec2_d.</summary>
    public static string Snake(string name)
    {
        var text = new StringBuilder(name.Length + 4);
        for (int i = 0; i < name.Length; i++)
        {
            char c = name[i];
            if (char.IsUpper(c))
            {
                bool after = i > 0 && (char.IsLower(name[i - 1]) || char.IsDigit(name[i - 1])
                                       || char.IsUpper(name[i - 1]) && i + 1 < name.Length && char.IsLower(name[i + 1]));
                if (after) text.Append('_');
                text.Append(char.ToLowerInvariant(c));
            }
            else text.Append(c);
        }

        return text.ToString();
    }

    /// <summary>A function group the generator writes: a component's, a singleton's or a query's, by its C name.</summary>
    public sealed record Planned(Kind Kind, string Name, EquatableArray<string> Types);

    /// <summary>
    /// The functions the valid <paramref name="exports"/> make: each query, and each component (also a query's, under
    /// the name its own ExportComponent gives it, else its default) and singleton once. Exports sharing a C name, or a
    /// type exported twice under two names, are left out: <paramref name="clashes"/> gets the attributes (by index into
    /// <paramref name="exports"/>) and the name, EECS137's.
    /// </summary>
    public static ImmutableArray<Planned> Plan(IReadOnlyList<Export> exports, List<(int Export, string Name)>? clashes = null)
    {
        // The name of each type its own ExportComponent attributes give (the first; two different ones clash).
        var own = new Dictionary<string, (string Name, int Export)>();
        var all = new List<(Planned Planned, int Export)>();
        for (int i = 0; i < exports.Count; i++)
        {
            var export = exports[i];
            if (export.Problem != null || export.Kind == Kind.Query) continue;
            if (own.TryGetValue(export.Types[0], out var first))
            {
                if (first.Name != export.Name) clashes?.Add((i, $"{export.Types[0]} is exported as '{first.Name}' already"));
                continue;
            }

            own[export.Types[0]] = (export.Name, i);
            all.Add((new Planned(export.Kind, export.Name, export.Types), i));
        }

        for (int i = 0; i < exports.Count; i++)
        {
            var export = exports[i];
            if (export.Problem != null || export.Kind != Kind.Query) continue;
            all.Add((new Planned(Kind.Query, export.Name, export.Types), i));
            for (int c = 0; c < export.Types.Length; c++)
                if (!own.ContainsKey(export.Types[c]))
                {
                    own[export.Types[c]] = (export.Names[c], i);
                    all.Add((new Planned(Kind.Component, export.Names[c], new EquatableArray<string>([export.Types[c]])), i));
                }
        }

        // Every C symbol once: no function suffix of one kind ends another's (a component's and a query's of one
        // name differ), and none is a fixed function's tail (version, error, create, ...), so the keys clash alone: a
        // component's or singleton's name, a query's run's and its host systems' callback's (the C types').
        var byKey = new Dictionary<string, int>();
        foreach (var (planned, _) in all)
            foreach (var key in Keys(planned))
                byKey[key] = byKey.TryGetValue(key, out int n) ? n + 1 : 1;
        var kept = ImmutableArray.CreateBuilder<Planned>();
        foreach (var (planned, export) in all)
        {
            string? taken = null;
            foreach (var key in Keys(planned))
                if (byKey[key] > 1) taken ??= key;
            if (taken == null) kept.Add(planned);
            else clashes?.Add((export, planned.Kind == Kind.Query
                ? $"the {(taken == Key(planned) ? "run" : "host systems' callback")} of query '{planned.Name}' and a component are both named '{taken}'"
                : $"'{planned.Name}' names {byKey[taken]} exports"));
        }

        return kept.ToImmutable();
    }

    /// <summary>
    /// The export's name among the C types (easyecs_size_of's): a component's or singleton's own, a query's run's
    /// (<c>movers_run</c>, the C struct <c>easyecs_movers_run</c>), so a query may share its one component's name.
    /// </summary>
    public static string Key(Planned planned) => planned.Kind == Kind.Query ? planned.Name + "_run" : planned.Name;

    /// <summary>The export's names among the C types: <see cref="Key"/>, and a query's host systems' callback type
    /// (<c>movers_system_fn</c>, the C type <c>easyecs_movers_system_fn</c>).</summary>
    private static string[] Keys(Planned planned) => planned.Kind == Kind.Query ? [Key(planned), planned.Name + "_system_fn"] : [planned.Name];
}
