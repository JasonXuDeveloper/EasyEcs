using System;

namespace EasyEcs.Native;

/// <summary>
/// <c>[assembly: ExportComponent&lt;Position&gt;]</c>: the library exports functions for component or singleton
/// <typeparamref name="T"/> (<see cref="NativeAbi"/> lists them): a component's get, set and remove by entity, and the
/// same for arrays of entities (<c>_get_many</c>, <c>_set_many</c>); a singleton's get and set. Their C names start with
/// <see cref="ExportAttribute.Name"/>, by default the type's name in snake case (<c>Position</c>:
/// <c>easyecs_position_get</c>). The value crosses as its bytes, so <typeparamref name="T"/> is an unmanaged struct whose
/// fields lie in declaration order: not <c>LayoutKind.Explicit</c> or <c>Auto</c>, not generic, one the assembly can
/// name (EECS136). Put it in the assembly holding the <see cref="ExportWorldAttribute">[ExportWorld]</see> method.
/// </summary>
/// <typeparam name="T">The component (<see cref="IComponent"/>) or singleton (<see cref="ISingletonComponent"/>).</typeparam>
[AttributeUsage(AttributeTargets.Assembly, AllowMultiple = true)]
public sealed class ExportComponentAttribute<T> : ExportAttribute where T : unmanaged;

/// <summary>
/// What <see cref="ExportComponentAttribute{T}"/> and the <c>ExportQuery</c> attributes (generated for one to nine
/// components) share: the name of their C functions.
/// </summary>
public abstract class ExportAttribute : Attribute
{
    /// <summary>
    /// The name the C functions carry after <c>easyecs_</c>: lower case letters and digits, words joined by single
    /// underscores, each starting with a letter (<c>movers</c>, <c>unit_stats</c>). Default: the type's name in snake
    /// case, for a query its components' joined by underscores (<c>position_velocity</c>). A query's run is the C type
    /// <c>{name}_run</c>. Unique among the library's components and singletons, and no run's (EECS137); a query may take its
    /// one component's name, as their functions differ.
    /// </summary>
    public string Name { get; init; }
}
