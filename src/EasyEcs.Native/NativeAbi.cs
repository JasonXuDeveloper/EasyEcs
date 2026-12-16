namespace EasyEcs.Native;

/// <summary>
/// The C ABI of a world exported with <see cref="ExportWorldAttribute">[ExportWorld]</see>: its version and the status
/// codes its functions return. Every function but <c>easyecs_abi_version</c> and <c>easyecs_last_error</c> returns an
/// <c>int32_t</c>: 0 or a count when it succeeded, a negative status when it failed, whose message
/// <c>easyecs_last_error()</c> then returns. No exception crosses the boundary: each export catches.
/// <code>
/// uint32_t    easyecs_abi_version(void);                     // NativeAbi.Version: major &lt;&lt; 16 | minor
/// const char* easyecs_last_error(void);                      // this thread's last failure, UTF-8 ("" before any)
/// int32_t     easyecs_world_create(uint64_t* world);         // the [ExportWorld] method's world, as a handle
/// int32_t     easyecs_world_destroy(uint64_t world);         // disposes it; the handle turns stale
/// int32_t     easyecs_world_update(uint64_t world);          // World.Update()
/// int32_t     easyecs_world_group(uint64_t world, const char* name, int32_t* group); // a group's id by its type's name
/// int32_t     easyecs_world_update_group(uint64_t world, int32_t group);            // World.Update&lt;TGroup&gt;()
/// int32_t     easyecs_entity_count(uint64_t world);          // World.EntityCount
/// int32_t     easyecs_entity_destroy(uint64_t world, uint64_t entity);  // 1 destroyed, 0 not alive
/// int32_t     easyecs_entity_is_alive(uint64_t world, uint64_t entity); // 1 alive, 0 not
/// </code>
/// A world handle is an opaque non-zero <c>uint64_t</c> (an index and a version: a destroyed world's handle is refused,
/// never another world); an entity is its <see cref="EntityId"/>'s 8 bytes as a <c>uint64_t</c> (the version in the low 32
/// bits, the index in the high 32), so arrays of ids cross without a copy. Calls into one world
/// are serialized by the host (one thread at a time, as in C#); different worlds may be driven from different threads.
/// </summary>
public static class NativeAbi
{
    /// <summary>
    /// <c>easyecs_abi_version()</c>: the major version in the high 16 bits, the minor in the low 16. A new major
    /// changes or removes a function, so a host built against another major must not call this library; a new minor
    /// only adds functions, so a host needs the same major and at least the minor it was built against.
    /// </summary>
    public const uint Version = 1u << 16;

    /// <summary>The call succeeded (a function returning a count or a flag returns that value, never negative).</summary>
    public const int Ok = 0;

    /// <summary>The call threw: <c>easyecs_last_error()</c> holds the exception's type and message.</summary>
    public const int Failed = -1;

    /// <summary>The world handle is 0, destroyed, or was never created by this library.</summary>
    public const int InvalidWorld = -2;

    /// <summary>An argument is out of range: a null pointer, a negative group, a group name the world does not have.</summary>
    public const int InvalidArgument = -3;
}
