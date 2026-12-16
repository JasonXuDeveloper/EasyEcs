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
            if (NativeWorlds.Remove(world) is not { } removed) return LastError.InvalidWorld(export, world);
            removed.Dispose();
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
            found.UpdateGroup(group);
            return NativeAbi.Ok;
        }
        catch (Exception e)
        {
            return LastError.Set(export, e);
        }
    }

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
}

/// <summary>The [ExportWorld] method as a type argument of <see cref="NativeExports.WorldCreate{TFactory}"/> (generated code only).</summary>
[EditorBrowsable(EditorBrowsableState.Never)]
public interface IWorldFactory
{
    /// <summary>Calls the [ExportWorld] method.</summary>
    static abstract World Create();
}
