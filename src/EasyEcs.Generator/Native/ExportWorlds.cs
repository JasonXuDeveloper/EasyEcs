using Microsoft.CodeAnalysis;

namespace EasyEcs.Generator;

/// <summary>
/// <c>[ExportWorld]</c> methods (EasyEcs.Native): the method that makes the world a native host drives through the
/// library's C exports. Read once for the generator (NativeGenerator) and the analyzer (EECS134, EECS135), so what the
/// generator skips is what the analyzer reports.
/// </summary>
internal static class ExportWorlds
{
    public const string Attribute = "EasyEcs.Native.ExportWorldAttribute";

    /// <summary>The method (or local function) carries <c>[ExportWorld]</c>, valid or not (<see cref="Problem"/> tells).</summary>
    public static bool IsExportWorld(IMethodSymbol method)
    {
        foreach (var attribute in method.GetAttributes())
            if (Symbols.Named(attribute.AttributeClass, Attribute)) return true;
        return false;
    }

    /// <summary>
    /// Why the generator cannot call <paramref name="method"/> from the exports (EECS134), or null: it is a local
    /// function, not static, takes parameters, does not return <c>EasyEcs.World</c>, is generic or in a generic type, is
    /// declared in an interface or a file-local type, or is private in a struct (generated code reaches a private method
    /// through an UnsafeAccessor naming its type, which takes a class only).
    /// </summary>
    public static string? Problem(IMethodSymbol method, Compilation compilation)
    {
        if (method.MethodKind == MethodKind.LocalFunction) return "it is a local function: declare it as a static method of a type";
        if (method.MethodKind != MethodKind.Ordinary) return "it is not an ordinary method";
        if (!method.IsStatic) return "it is not static: the library calls it before any instance exists";
        if (method.Parameters.Length != 0) return "it takes parameters: the library calls it with none";
        if (!Symbols.Named(method.ReturnType, Symbols.World)) return "it does not return an EasyEcs.World";
        if (method.IsGenericMethod) return "it is generic: nothing gives it type arguments";
        for (var type = method.ContainingType; type != null; type = type.ContainingType)
        {
            if (type.IsGenericType) return $"{type.Name} is generic: nothing gives it type arguments";
            if (type.TypeKind is not (TypeKind.Class or TypeKind.Struct)) return $"{type.Name} is not a class or a struct";
            if (type.IsFileLocal) return $"{type.Name} is file-local: generated code cannot name it";
        }

        if (!Reachable(method, compilation) && method.ContainingType.TypeKind != TypeKind.Class)
            return $"it is private in struct {method.ContainingType.Name}: make it internal, or declare it in a class";
        return null;
    }

    /// <summary>Generated code of the compilation can call <paramref name="method"/> directly (else through an UnsafeAccessor).</summary>
    public static bool Reachable(IMethodSymbol method, Compilation compilation) =>
        compilation.IsSymbolAccessibleWithin(method, compilation.Assembly);
}
