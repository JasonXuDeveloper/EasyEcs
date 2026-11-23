using System.Runtime.InteropServices;

namespace EasyEcs;

/// <summary>
/// Everything a world stores per entity id, in one 16-byte record (4 per 64-byte cache line): a version check, a
/// component lookup or a structural change touches a single line. The entity's component set is its archetype's
/// mask, so it is not duplicated per entity. Plain data (the table by its id, no reference), so the records live on a
/// native block (<see cref="NativeColumns"/>) the GC neither budgets nor scans.
/// </summary>
[StructLayout(LayoutKind.Sequential)]
internal struct EntityMeta
{
    /// <summary>The id of the table the entity lives in (<see cref="World.TableOf"/>); 0 means the id is free.</summary>
    public int Table;

    private int _unused; // Version and Slot stay 8-byte aligned at 8 and 12: the lookup lanes gather them as a pair

    /// <summary>Incremented on destroy; handles carry the version they were created with.</summary>
    public int Version;

    /// <summary>Slot index inside the table's <see cref="Archetype.Slots"/>.</summary>
    public int Slot;
}
