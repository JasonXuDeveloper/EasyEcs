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
    /// through an UnsafeAccessor naming its type, which takes a class only). <c>Fix</c> names the code fix that settles
    /// it: <c>Static</c> (make it static) or <c>Internal</c> (make it internal), else null.
    /// </summary>
    public static (string Text, string? Fix)? Problem(IMethodSymbol method, Compilation compilation)
    {
        if (method.MethodKind == MethodKind.LocalFunction) return ("it is a local function: declare it as a static method of a type", null);
        if (method.MethodKind != MethodKind.Ordinary) return ("it is not an ordinary method", null);
        if (!method.IsStatic) return ("it is not static: the library calls it before any instance exists", "Static");
        if (method.Parameters.Length != 0) return ("it takes parameters: the library calls it with none", null);
        if (!Symbols.Named(method.ReturnType, Symbols.World)) return ("it does not return an EasyEcs.World", null);
        if (method.IsGenericMethod) return ("it is generic: nothing gives it type arguments", null);
        for (var type = method.ContainingType; type != null; type = type.ContainingType)
        {
            if (type.Arity > 0) return ($"{type.Name} is generic: nothing gives it type arguments", null);
            if (type.TypeKind is not (TypeKind.Class or TypeKind.Struct)) return ($"{type.Name} is not a class or a struct", null);
            if (type.IsFileLocal) return ($"{type.Name} is file-local: generated code cannot name it", null);
        }

        if (!Reachable(method, compilation) && method.ContainingType.TypeKind != TypeKind.Class)
            return ($"it is private in struct {method.ContainingType.Name}: make it internal, or declare it in a class",
                compilation.IsSymbolAccessibleWithin(method.ContainingType, compilation.Assembly) ? "Internal" : null);
        return null;
    }

    /// <summary>Generated code of the compilation can call <paramref name="method"/> directly (else through an UnsafeAccessor).</summary>
    public static bool Reachable(IMethodSymbol method, Compilation compilation) =>
        compilation.IsSymbolAccessibleWithin(method, compilation.Assembly);
}
