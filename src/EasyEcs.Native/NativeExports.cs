using System;
using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace EasyEcs.Native;

/// <summary>
/// The bodies of the C exports the generator writes for an <see cref="ExportWorldAttribute">[ExportWorld]</see> method
/// (one line each, calling these): generated code only. Pointers come as <see cref="nint"/>, so the generated code needs
/// no <c>unsafe</c> (nor <c>AllowUnsafeBlocks</c> in the user's project). Each catches every exception and returns a status
/// (<see cref="NativeAbi"/>), its message in <c>easyecs_last_error()</c>, since an exception reaching native code ends
/// the process. Steady-state calls (update, count, the entity calls) allocate nothing.
/// </summary>
[EditorBrowsable(EditorBrowsableState.Never)]
public static unsafe class NativeExports
{
    /// <summary><c>easyecs_abi_version</c>: <see cref="NativeAbi.Version"/>.</summary>
    public static uint AbiVersion() => NativeAbi.Version;

    /// <summary><c>easyecs_last_error</c>: the calling thread's last failure (UTF-8, "" before any).</summary>
    public static nint LastErrorMessage() => (nint)LastError.Pointer;

    /// <summary><c>easyecs_world_create</c>: runs <typeparamref name="TFactory"/>'s <c>Create</c> (the [ExportWorld]
    /// method) and writes the new world's handle to <paramref name="created"/> (a <c>uint64_t*</c>; 0 when it fails).</summary>
    public static int WorldCreate<TFactory>(nint created) where TFactory : IWorldFactory
    {
        var world = (ulong*)created;
        const string export = "easyecs_world_create";
        if (world == null) return LastError.InvalidArgument(export, "the handle's pointer is null");
        *world = 0;
        try
        {
            var made = TFactory.Create();
            if (made == null) return LastError.Set(NativeAbi.Failed, $"{export}: the [ExportWorld] method returned null");
            *world = NativeWorlds.Add(made);
            return NativeAbi.Ok;
        }
        catch (Exception e)
        {
            return LastError.Set(export, e);
        }
    }

    /// <summary><c>easyecs_world_destroy</c>: disposes the world (its systems' OnDestroy, then its memory); its handle
    /// turns stale even when a system's OnDestroy throws (which returns <see cref="NativeAbi.Failed"/>).</summary>
    public static int WorldDestroy(ulong world)
    {
        const string export = "easyecs_world_destroy";
        try
        {
            if (NativeWorlds.Get(world) is not { } found) return LastError.InvalidWorld(export, world);
            if (!found.Gate.Free) return Busy(export);
            NativeWorlds.Remove(world)!.Dispose();
            return NativeAbi.Ok;
        }
        catch (Exception e)
        {
            return LastError.Set(export, e);
        }
    }

    /// <summary><c>easyecs_world_update</c>: <see cref="World.Update()"/>.</summary>
    public static int WorldUpdate(ulong world)
    {
        const string export = "easyecs_world_update";
        try
        {
            if (NativeWorlds.Get(world) is not { } found) return LastError.InvalidWorld(export, world);
            if (!found.Gate.Free) return Busy(export);
            found.Update();
            return NativeAbi.Ok;
        }
        catch (Exception e)
        {
            return LastError.Set(export, e);
        }
    }

    /// <summary><c>easyecs_world_group</c>: the id of the world's group whose type is named <paramref name="name"/>
    /// (NUL-terminated UTF-8; "Default" is the default group, 0), written to <paramref name="found"/> (an <c>int32_t*</c>), for <c>easyecs_world_update_group</c>. A group's id
    /// is the same in every world of the process. Cold: look it up once, keep the id.</summary>
    public static int WorldGroup(ulong world, nint name, nint found)
    {
        var group = (int*)found;
        const string export = "easyecs_world_group";
        try
        {
            if (group == null || name == 0) return LastError.InvalidArgument(export, "a pointer is null");
            *group = -1;
            if (NativeWorlds.Get(world) is not { } target) return LastError.InvalidWorld(export, world);
            string text = Marshal.PtrToStringUTF8(name);
            int index = target.GroupIndex(text);
            if (index == -2) return LastError.InvalidArgument(export, $"two groups of the world are named '{text}'");
            if (index < 0) return LastError.InvalidArgument(export, $"the world has no group named '{text}' (no system of it was added)");
            *group = index;
            return NativeAbi.Ok;
        }
        catch (Exception e)
        {
            return LastError.Set(export, e);
        }
    }

    /// <summary><c>easyecs_world_update_group</c>: <see cref="World.Update{TGroup}"/> of the group
    /// <c>easyecs_world_group</c> found (0: <see cref="World.Update()"/>); a group this world has no system of is a
    /// no-op, as there.</summary>
    public static int WorldUpdateGroup(ulong world, int group)
    {
        const string export = "easyecs_world_update_group";
        try
        {
            if (NativeWorlds.Get(world) is not { } found) return LastError.InvalidWorld(export, world);
            if (group < 0) return LastError.InvalidArgument(export, $"group {group} is negative");
            if (!found.Gate.Free) return Busy(export);
            found.UpdateGroup(group);
            return NativeAbi.Ok;
        }
        catch (Exception e)
        {
            return LastError.Set(export, e);
        }
    }

    /// <summary>
    /// A call that would update or destroy a world whose structure is frozen: from a host system's callback (the world is
    /// updating), or from another thread during a structural change (calls into one world are serialized).
    /// </summary>
    private static int Busy(string export) =>
        LastError.InvalidArgument(export, "the world is running a host system's callback (or a call from another thread): it cannot update or be destroyed from inside");

    /// <summary><c>easyecs_entity_count</c>: <see cref="World.EntityCount"/>.</summary>
    public static int EntityCount(ulong world)
    {
        const string export = "easyecs_entity_count";
        try
        {
            return NativeWorlds.Get(world) is { } found ? found.EntityCount : LastError.InvalidWorld(export, world);
        }
        catch (Exception e)
        {
            return LastError.Set(export, e);
        }
    }

    /// <summary><c>easyecs_entity_destroy</c>: destroys the entity (retires one holding cleanup components, as
    /// <see cref="Entity.Destroy"/> does): 1, or 0 when it is not alive (destroyed, or never created).</summary>
    public static int EntityDestroy(ulong world, ulong entity)
    {
        const string export = "easyecs_entity_destroy";
        try
        {
            if (NativeWorlds.Get(world) is not { } found) return LastError.InvalidWorld(export, world);
            if (!found.TryGetEntity(Unsafe.BitCast<ulong, EntityId>(entity), out var alive)) return 0;
            alive.Destroy();
            return 1;
        }
        catch (Exception e)
        {
            return LastError.Set(export, e);
        }
    }

    /// <summary><c>easyecs_entity_is_alive</c>: 1 when the entity (that incarnation) is alive, else 0.</summary>
    public static int EntityIsAlive(ulong world, ulong entity)
    {
        const string export = "easyecs_entity_is_alive";
        try
        {
            return NativeWorlds.Get(world) is { } found
                ? found.IsAlive(Unsafe.BitCast<ulong, EntityId>(entity)) ? 1 : 0
                : LastError.InvalidWorld(export, world);
        }
        catch (Exception e)
        {
            return LastError.Set(export, e);
        }
    }

    /// <summary><c>easyecs_size_of</c>: the bytes of the exported type whose C name is <paramref name="name"/>
    /// (NUL-terminated UTF-8): a component's or singleton's (<c>position</c>), or a query's run (<c>movers_run</c>), as
    /// <typeparamref name="TLayout"/> (generated) knows them. A binding checks its layouts against it once, at load.</summary>
    public static int SizeOf<TLayout>(nint name) where TLayout : INativeLayout
    {
        const string export = "easyecs_size_of";
        try
        {
            if (name == 0) return LastError.InvalidArgument(export, "the name's pointer is null");
            string text = Marshal.PtrToStringUTF8(name);
            return TLayout.SizeOf(text) is var size and > 0 ? size : LastError.InvalidArgument(export, $"the library exports no type named '{text}'");
        }
        catch (Exception e)
        {
            return LastError.Set(export, e);
        }
    }

    /// <summary><c>easyecs_{name}_get</c>: copies the entity's <typeparamref name="T"/> to <paramref name="value"/> (a
    /// <c>T*</c>): 1, or 0 when the entity is not alive or lacks it (the value then zeroed). <paramref name="export"/> names
    /// the function in a failure's message.</summary>
    public static int ComponentGet<T>(ulong world, ulong entity, nint value, string export) where T : unmanaged, IComponent
    {
        try
        {
            if (value == 0) return LastError.InvalidArgument(export, "the value's pointer is null");
            if (NativeWorlds.Get(world) is not { } found) return LastError.InvalidWorld(export, world);
            ref T into = ref *(T*)value;
            if (found.TryGetEntity(Unsafe.BitCast<ulong, EntityId>(entity), out var alive)) return alive.TryGet(out into) ? 1 : 0;
            into = default;
            return 0;
        }
        catch (Exception e)
        {
            return LastError.Set(export, e);
        }
    }

    /// <summary><c>easyecs_{name}_set</c>: adds or replaces the entity's <typeparamref name="T"/> with <paramref name="value"/>
    /// (a <c>const T*</c>), as <c>Entity.Set</c> does (change ticks, indexes, groups): 1, or 0 when the entity is not alive.</summary>
    public static int ComponentSet<T>(ulong world, ulong entity, nint value, string export) where T : unmanaged, IComponent
    {
        try
        {
            if (value == 0) return LastError.InvalidArgument(export, "the value's pointer is null");
            if (NativeWorlds.Get(world) is not { } found) return LastError.InvalidWorld(export, world);
            if (!found.TryGetEntity(Unsafe.BitCast<ulong, EntityId>(entity), out var alive)) return 0;
            alive.Set(in *(T*)value);
            return 1;
        }
        catch (Exception e)
        {
            return LastError.Set(export, e);
        }
    }

    /// <summary><c>easyecs_{name}_remove</c>: removes the entity's <typeparamref name="T"/>: 1, or 0 when the entity is not
    /// alive or lacks it.</summary>
    public static int ComponentRemove<T>(ulong world, ulong entity, string export) where T : unmanaged, IComponent
    {
        try
        {
            if (NativeWorlds.Get(world) is not { } found) return LastError.InvalidWorld(export, world);
            if (!found.TryGetEntity(Unsafe.BitCast<ulong, EntityId>(entity), out var alive) || !alive.Has<T>()) return 0;
            alive.Remove<T>();
            return 1;
        }
        catch (Exception e)
        {
            return LastError.Set(export, e);
        }
    }

    /// <summary><c>easyecs_{name}_get_many</c>: <see cref="ComponentGet{T}"/> for <paramref name="count"/> entities
    /// (<paramref name="entities"/>, a <c>const uint64_t*</c>) into <paramref name="values"/> (a <c>T*</c> of as many):
    /// how many had it; the values of the others are zeroed. Null pointers only with a count of 0.</summary>
    public static int ComponentGetMany<T>(ulong world, nint entities, int count, nint values, string export) where T : unmanaged, IComponent
    {
        try
        {
            if (Arrays(count, entities, values) is { } wrong) return LastError.InvalidArgument(export, wrong);
            if (NativeWorlds.Get(world) is not { } found) return LastError.InvalidWorld(export, world);
            var ids = (EntityId*)entities;
            var into = (T*)values;
            int got = 0;
            for (int i = 0; i < count; i++)
                if (found.TryGetEntity(ids[i], out var alive) && alive.TryGet(out into[i])) got++;
                else into[i] = default;
            return got;
        }
        catch (Exception e)
        {
            return LastError.Set(export, e);
        }
    }

    /// <summary><c>easyecs_{name}_set_many</c>: <see cref="ComponentSet{T}"/> for <paramref name="count"/> entities
    /// (<paramref name="entities"/>) from <paramref name="values"/> (a <c>const T*</c> of as many): how many were alive.</summary>
    public static int ComponentSetMany<T>(ulong world, nint entities, int count, nint values, string export) where T : unmanaged, IComponent
    {
        try
        {
            if (Arrays(count, entities, values) is { } wrong) return LastError.InvalidArgument(export, wrong);
            if (NativeWorlds.Get(world) is not { } found) return LastError.InvalidWorld(export, world);
            var ids = (EntityId*)entities;
            var from = (T*)values;
            int set = 0;
            for (int i = 0; i < count; i++)
            {
                if (!found.TryGetEntity(ids[i], out var alive)) continue;
                alive.Set(in from[i]);
                set++;
            }

            return set;
        }
        catch (Exception e)
        {
            return LastError.Set(export, e);
        }
    }

    /// <summary>What is wrong with a count and its arrays, or null: a negative count, a null array with a count above 0.</summary>
    private static string Arrays(int count, nint first, nint second) =>
        count < 0 ? $"count {count} is negative" : count > 0 && (first == 0 || second == 0) ? "an array's pointer is null" : null;

    /// <summary><c>easyecs_{name}_get</c> of a singleton: copies the world's <typeparamref name="T"/> to <paramref name="value"/>
    /// (a <c>T*</c>): 1, or 0 when the world has none (the value then zeroed).</summary>
    public static int SingletonGet<T>(ulong world, nint value, string export) where T : unmanaged, ISingletonComponent
    {
        try
        {
            if (value == 0) return LastError.InvalidArgument(export, "the value's pointer is null");
            if (NativeWorlds.Get(world) is not { } found) return LastError.InvalidWorld(export, world);
            return found.TryGetSingleton(out *(T*)value) ? 1 : 0;
        }
        catch (Exception e)
        {
            return LastError.Set(export, e);
        }
    }

    /// <summary><c>easyecs_{name}_set</c> of a singleton: adds or replaces the world's <typeparamref name="T"/> with
    /// <paramref name="value"/> (a <c>const T*</c>).</summary>
    public static int SingletonSet<T>(ulong world, nint value, string export) where T : unmanaged, ISingletonComponent
    {
        try
        {
            if (value == 0) return LastError.InvalidArgument(export, "the value's pointer is null");
            if (NativeWorlds.Get(world) is not { } found) return LastError.InvalidWorld(export, world);
            found.GetOrAddSingleton<T>() = *(T*)value;
            return NativeAbi.Ok;
        }
        catch (Exception e)
        {
            return LastError.Set(export, e);
        }
    }

    /// <summary>
    /// <c>easyecs_{name}_spawn</c>: creates <paramref name="count"/> entities with the query's components, entity i from
    /// element i of each array of <paramref name="values"/> (a <c>const T*</c> per component, in order; 0: default values),
    /// and writes their ids to <paramref name="entities"/> (a <c>uint64_t*</c> of <paramref name="count"/>; 0: not
    /// written). The table grows once (<c>World.Reserve</c>), then each entity is made by <c>World.CreateEntity</c> (groups, unique
    /// keys, indexes and change ticks as there). Returns <paramref name="count"/>. When a creation throws (a unique key taken), the entities made before
    /// it stay, their ids written, and the rest of the ids are 0.
    /// </summary>
    public static int QuerySpawn<TQuery>(ulong world, int count, ReadOnlySpan<nint> values, nint entities, string export) where TQuery : INativeQuery
    {
        var ids = (EntityId*)entities;
        int row = 0;
        try
        {
            if (count < 0) return LastError.InvalidArgument(export, $"count {count} is negative");
            if (NativeWorlds.Get(world) is not { } found) return LastError.InvalidWorld(export, world);
            if (count > 1) TQuery.Reserve(found, count);
            for (; row < count; row++)
            {
                var id = TQuery.Create(found, values, row);
                if (ids != null) ids[row] = id;
            }

            return count;
        }
        catch (Exception e)
        {
            if (ids != null) new Span<EntityId>(ids + row, count - row).Clear();
            return LastError.Set(export, e);
        }
    }

    /// <summary>
    /// <c>easyecs_{name}_runs</c>: the runs of rows of the entities having the query's components, written to
    /// <paramref name="runs"/> (a <c>{name}_run*</c> of <paramref name="capacity"/>: per run its count, then pointers to its
    /// entity ids and to each component's rows, in order, all pointer-sized). Returns how many runs there are; past
    /// <paramref name="capacity"/> only the first are written (call again with room for all). The pointers are the
    /// world's rows: valid until the next call into the world that may change its structure. The tracked components of the
    /// runs written are stamped as written at the world's current tick, as a <c>World.Query</c> pass stamps them.
    /// O(tables + runs), plus O(rows / 64) for a table whose rows must be tested (some lack a component).
    /// </summary>
    public static int QueryRuns<TQuery>(ulong world, nint runs, int capacity, string export) where TQuery : INativeQuery
    {
        try
        {
            if (capacity < 0) return LastError.InvalidArgument(export, $"capacity {capacity} is negative");
            if (capacity > 0 && runs == 0) return LastError.InvalidArgument(export, "the runs' pointer is null");
            if (NativeWorlds.Get(world) is not { } found) return LastError.InvalidWorld(export, world);
            var match = found.KeptMatch(NativeQuery<TQuery>.Kept, NativeQuery<TQuery>.Bits, default);
            var cursor = new RunCursor((nint*)runs, capacity, NativeQuery<TQuery>.Bits, NativeQuery<TQuery>.Ticks, NativeQuery<TQuery>.Sizes, found.ChangeTick);
            World.VisitRuns(match, ref cursor);
            return cursor.Count;
        }
        catch (Exception e)
        {
            return LastError.Set(export, e);
        }
    }

    /// <summary>
    /// The runs <see cref="QueryRuns{TQuery}"/> and a host system's update write: each run's count, entities and columns
    /// while there is room (all pointer-sized: <c>{name}_run</c>), and the change-tick columns of <paramref name="ticks"/>
    /// (-1: not stamped) of each run written stamped at <paramref name="tick"/>; <see cref="Count"/> counts them all.
    /// </summary>
    internal ref struct RunCursor(nint* into, int capacity, ushort[] bits, int[] ticks, int[] sizes, ulong tick) : IRunVisitor
    {
        public int Count;

        public void Visit(Archetype table, int first, int length)
        {
            if (Count++ >= capacity) return;
            World.StampRun(table, first, length, ticks, tick);
            nint* run = into + (nint)(Count - 1) * (2 + bits.Length);
            run[0] = length;
            run[1] = (nint)(table.Slots.Data + first);
            for (int c = 0; c < bits.Length; c++) run[2 + c] = table.ByBit[bits[c]].Rows + (nint)first * sizes[c];
        }
    }

    /// <summary>
    /// <c>easyecs_{name}_add_system</c>: adds a host system over the query's runs to the world's schedule and writes its
    /// handle to <paramref name="added"/> (a <c>uint64_t*</c>; 0 when it fails). Each update of its group
    /// (<paramref name="group"/>: <c>easyecs_world_group</c>'s id, 0 the default group) calls <paramref name="callback"/>
    /// (<c>int32_t (*)(void* user, const {name}_run* runs, int32_t count)</c>) once with every run of the query, on the
    /// updating thread, alone in its stage, the world's structure frozen; a negative return fails the system. It runs
    /// where the schedule puts it: after the systems added before it unless <paramref name="after"/> /
    /// <paramref name="before"/> (NUL-terminated UTF-8 names of a system of the group, as <c>DescribeSchedule</c> names
    /// them; NULL: none) move it. <paramref name="writes"/>: the query's columns it writes (bit i: column i), whose
    /// tracked components each update stamps as written, and which the schedule shows; the others it only reads.
    /// <paramref name="name"/> names it in the schedule and in its failures.
    /// </summary>
    public static int HostSystemAdd<TQuery>(ulong world, nint name, int group, nint after, nint before, uint writes, nint callback, nint user,
        nint added, string export) where TQuery : INativeQuery
    {
        var handle = (ulong*)added;
        try
        {
            if (handle == null || name == 0 || callback == 0) return LastError.InvalidArgument(export, "a pointer is null");
            *handle = 0;
            if (NativeWorlds.Get(world) is not { } found) return LastError.InvalidWorld(export, world);
            var bits = NativeQuery<TQuery>.Bits;
            if (writes >> bits.Length != 0) return LastError.InvalidArgument(export, $"writes 0x{writes:x} names a column past the query's {bits.Length}");
            string text = Marshal.PtrToStringUTF8(name);
            if (text.Length == 0) return LastError.InvalidArgument(export, "the name is empty");
            if (found.GroupName(group) is not { } groupName)
                return LastError.InvalidArgument(export, $"the world has no group {group} (easyecs_world_group gives a group's id)");
            if (Ordering(found, after, export, out var first) is { } noAfter) return noAfter;
            if (Ordering(found, before, export, out var then) is { } noBefore) return noBefore;

            var access = new SystemAccess();
            var ticks = new int[bits.Length];
            for (int c = 0; c < bits.Length; c++)
            {
                access.ReadComponents.SetBit(bits[c]);
                bool written = (writes >> c & 1) != 0;
                if (written) access.WriteComponents.SetBit(bits[c]);
                ticks[c] = written ? NativeQuery<TQuery>.Ticks[c] : -1;
            }

            access.RunAlone(); // on the updating thread: a stage of its own
            int id = HostSystems.Add(new HostSystems.Host
            {
                Name = text, Callback = callback, User = user, Bits = bits, Sizes = NativeQuery<TQuery>.Sizes, Ticks = ticks,
                Kept = NativeQuery<TQuery>.Kept, Runs = GC.AllocateArray<nint>(4 * (2 + bits.Length), pinned: true),
            });
            SystemHandle system;
            try
            {
                system = found.AddSystem(SystemCode.Entry.Runtime<HostSystems.Set>(id, text, group, groupName, then, first, in access));
            }
            catch
            {
                HostSystems.Remove(id);
                throw;
            }

            *handle = (ulong)(uint)system.Version << 32 | (uint)(system.Index + 1);
            return NativeAbi.Ok;
        }
        catch (Exception e)
        {
            return LastError.Set(export, e);
        }
    }

    /// <summary>The system <paramref name="name"/> (a NUL-terminated UTF-8 name, or 0: none) names as <paramref name="types"/>,
    /// or the status when the world has no system of that name.</summary>
    private static int? Ordering(World world, nint name, string export, out Type[] types)
    {
        types = [];
        if (name == 0) return null;
        string other = Marshal.PtrToStringUTF8(name);
        if (world.SystemTypeNamed(other) is not { } type)
            return LastError.InvalidArgument(export, $"the world has no system named '{other}' to order by (host systems keep the order they were added in)");
        types = [type];
        return null;
    }

    /// <summary><c>easyecs_world_remove_system</c>: removes the host system <paramref name="system"/> (a handle
    /// <c>_add_system</c> wrote): 1, or 0 when it is not alive (removed before, or of another world).</summary>
    public static int WorldRemoveSystem(ulong world, ulong system)
    {
        const string export = "easyecs_world_remove_system";
        try
        {
            if (NativeWorlds.Get(world) is not { } found) return LastError.InvalidWorld(export, world);
            int index = (int)((uint)system - 1);
            var handle = new SystemHandle(found, index, (int)(system >> 32));
            if (index < 0 || index >= found.SystemRows.Length || !handle.IsAlive || handle.Type != null) return 0;
            return found.RemoveSystem(handle) ? 1 : 0;
        }
        catch (Exception e)
        {
            return LastError.Set(export, e);
        }
    }

    /// <summary>Row <paramref name="row"/> of <paramref name="values"/> (a <c>const T*</c>), or the default value when it is
    /// 0: an element of a spawn's array (generated code's <see cref="INativeQuery.Create"/>).</summary>
    public static ref readonly T Row<T>(nint values, int row) where T : unmanaged =>
        ref values == 0 ? ref Defaults<T>.Value : ref ((T*)values)[row];

    private static class Defaults<T> where T : unmanaged
    {
        public static readonly T Value = default;
    }
}

/// <summary>The exported types' sizes by C name, for <see cref="NativeExports.SizeOf{TLayout}"/> (generated code only).</summary>
[EditorBrowsable(EditorBrowsableState.Never)]
public interface INativeLayout
{
    /// <summary>The bytes of the type named <paramref name="name"/> (a component's or singleton's, or <c>{query}_run</c>), or 0.</summary>
    static abstract int SizeOf(string name);
}

/// <summary>The [ExportWorld] method as a type argument of <see cref="NativeExports.WorldCreate{TFactory}"/> (generated code only).</summary>
[EditorBrowsable(EditorBrowsableState.Never)]
public interface IWorldFactory
{
    /// <summary>Calls the [ExportWorld] method.</summary>
    static abstract World Create();
}
