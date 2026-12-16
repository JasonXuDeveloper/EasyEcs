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
/// int32_t     easyecs_size_of(const char* name);             // the bytes of an exported type: "position", "movers_run" (1.1)
/// int32_t     easyecs_world_remove_system(uint64_t world, uint64_t system); // 1 removed, 0 not alive (1.2)
/// </code>
/// Since 1.1, the types the assembly declares with <see cref="ExportComponentAttribute{T}">[assembly: ExportComponent&lt;T&gt;]</see>
/// and <c>[assembly: ExportQuery&lt;T1, ...&gt;]</c> add functions named after them (<c>position</c> is
/// <c>Position</c>'s C name; <c>movers</c> a query's):
/// <code>
/// int32_t easyecs_position_get(uint64_t world, uint64_t entity, easyecs_position* value);        // 1 copied, 0 not alive or lacks it
/// int32_t easyecs_position_set(uint64_t world, uint64_t entity, const easyecs_position* value);  // 1 added or replaced, 0 not alive
/// int32_t easyecs_position_remove(uint64_t world, uint64_t entity);                      // 1 removed, 0 not alive or lacks it
/// int32_t easyecs_position_get_many(uint64_t world, const uint64_t* entities, int32_t count, easyecs_position* values); // how many had it (the rest zeroed)
/// int32_t easyecs_position_set_many(uint64_t world, const uint64_t* entities, int32_t count, const easyecs_position* values); // how many were alive
/// int32_t easyecs_clock_get(uint64_t world, easyecs_clock* value);        // a singleton: 1 copied, 0 the world has none
/// int32_t easyecs_clock_set(uint64_t world, const easyecs_clock* value);  // added or replaced
/// int32_t easyecs_movers_spawn(uint64_t world, int32_t count, const easyecs_position* position, const easyecs_velocity* velocity,
///                              uint64_t* entities);              // count entities from the arrays (NULL: default values)
/// int32_t easyecs_movers_runs(uint64_t world, easyecs_movers_run* runs, int32_t capacity); // how many runs (the first capacity written)
/// typedef struct easyecs_movers_run { intptr_t count; const uint64_t* entities; easyecs_position* position; easyecs_velocity* velocity; } easyecs_movers_run;
/// typedef int32_t (*easyecs_movers_system_fn)(void* user, const easyecs_movers_run* runs, int32_t count); // a host system (1.2)
/// int32_t easyecs_movers_add_system(uint64_t world, const char* name, int32_t group, const char* after, const char* before,
///                                   uint32_t writes, easyecs_movers_system_fn callback, void* user, uint64_t* system);
/// </code>
/// Since 1.2, a host adds systems of its own language over an exported query: <c>_add_system</c> puts a system into the
/// world's schedule (its group, after the systems added before it unless <c>after</c> / <c>before</c> name a system), whose
/// every update calls the callback once with every run of the query, on the updating thread, alone in its stage, with the
/// world's structure frozen (a structural call from the callback fails with a status; <c>easyecs_world_update</c>,
/// <c>_update_group</c> and <c>_destroy</c> of that world are refused there). <c>writes</c> sets bit i for each column i the
/// callback writes (the tracked ones are stamped each update); a negative return fails the system as a C# system's exception
/// does (the update returns <see cref="Failed"/>, its message naming the system and the failure of a call it made).
/// <c>easyecs_world_remove_system</c> takes it out.
/// Each type crosses as the C struct <c>easyecs_{name}</c>, laid out as .NET lays it out: the header
/// <c>easyecs.g.h</c> the bindings writer generates after a build (with the Rust, Node and Go bindings: EasyEcs.Native's
/// build target) declares every function and struct and checks each size and offset (<c>_Static_assert</c>).
/// A run's pointers are the world's own rows (no copy): valid until the next call into that world that may change its
/// structure (any call but the getters, <c>_runs</c>, <c>easyecs_entity_count</c> and <c>easyecs_entity_is_alive</c>).
/// Writes through them reach the world as they are; <c>_runs</c> stamps the tracked components of the rows it hands out
/// as written (as <c>World.Query</c> does), so <c>[Changed&lt;T&gt;]</c> passes see them.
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
    public const uint Version = 1u << 16 | 2;

    /// <summary>The call succeeded (a function returning a count or a flag returns that value, never negative).</summary>
    public const int Ok = 0;

    /// <summary>The call threw: <c>easyecs_last_error()</c> holds the exception's type and message.</summary>
    public const int Failed = -1;

    /// <summary>The world handle is 0, destroyed, or was never created by this library.</summary>
    public const int InvalidWorld = -2;

    /// <summary>An argument is out of range: a null pointer, a negative group or count, a group name the world does not
    /// have, a name <c>easyecs_size_of</c> does not know.</summary>
    public const int InvalidArgument = -3;
}
