using System.Numerics;
using EasyEcs;

namespace VoxelServer;

// #region dig
// Digs the block under a player who asked to: the chunk's buffer loses the block (a tracked write: the chunk is sent
// again, and WaterWakeSystem wakes the water around it) and the block drops as an item, grass as dirt, as in
// Minecraft. The digger's score goes up by one. It runs before the bodies move, so the block is in a chunk of the
// player's own zone, and after the water's step, so the water on both sides of a border sees it at the same tick.
[EcsSystem]
public ref struct DigSystem
{
    [ForEach]
    static void Dig(Entity player, in Dig dig, in Position position, in Score score, in Prefabs prefabs, in Clock clock,
        ref Reduce<Stats> stats, World world)
    {
        if (!dig.Value) return;
        var at = Terrain.Cell(position.Value.X, position.Value.Y - 1, position.Value.Z);
        if (at.Y <= 0 || at.Y >= Terrain.Height || !world.ChunkIndex.TryGet(Terrain.ChunkOf(at.X, at.Z), out var chunk))
            return;

        int slot = Terrain.IndexOf(at.X, at.Y, at.Z);
        var kind = chunk.Block[slot];                          // a read: not a change
        if (!Terrain.IsSolid(kind) || kind == Block.Bedrock) return;
        chunk.WriteBlock().AsSpan()[slot] = Block.Air;

        var drop = kind == Block.Grass ? Block.Dirt : kind;
        world.Instantiate(prefabs.Item, new Position(new Vector3(at.X + 0.5f, at.Y + 0.5f, at.Z + 0.5f)),
            new InChunk(Terrain.ChunkOf(at.X, at.Z)), new Item(drop, 1), new Dropped(clock.Tick));
        player.SetScore(score.BlocksDug + 1);                  // indexed: written with Set, read as a parameter
        stats.Value.BlocksDug++;
    }
}
// #endregion dig

// #region pickup
// An item lying on the ground for Rules.PickupDelay ticks goes to a player standing on it, any player, as in
// Minecraft: the players near are the ones whose view centers on the chunks its pickup range touches, one to four
// (world.ViewCenterIndex: players only, not the zombies and items of those chunks). The stacks of its kind grow up to
// Rules.StackSize, then free slots take the rest; what does not fit stays on the ground. Each tick looks at half the
// items (Slices = 2): a pickup comes a tick later at most, and costs half. A player beyond the border is a ghost here: the
// item goes over the border to its feet, and the player's zone picks it up.
[EcsSystem]
public ref struct PickupSystem
{
    [ForEach(Slices = 2)]
    static void Pickup(Entity entity, ref Item item, in Dropped dropped, Mut<Position> position, in Clock clock, ref Reduce<Stats> stats, World world)
    {
        if (clock.Tick - dropped.Tick < Rules.PickupDelay) return;
        var p = position.Value.Value;
        var low = Terrain.ChunkOf(new Vector3(p.X - Rules.PickupRange, 0, p.Z - Rules.PickupRange));
        var high = Terrain.ChunkOf(new Vector3(p.X + Rules.PickupRange, 0, p.Z + Rules.PickupRange));
        for (int cz = low.Z; cz <= high.Z; cz++)
        for (int cx = low.X; cx <= high.X; cx++)
        foreach (var player in world.ViewCenterIndex.Find(new ChunkPos(cx, cz)))
        {
            if ((player.Position.Value - p).LengthSquared() > Rules.PickupRange * Rules.PickupRange) continue;
            if (player.IsGhost)
            {
                position.Write() = player.Position;
                return;
            }
            if (!Inventory.HasRoom(player.ItemStack, item.Kind)) continue;   // a read: a full inventory is not stamped
            int taken = Inventory.Add(ref player.WriteItemStack(), item.Kind, item.Count);
            stats.Value.ItemsPickedUp += taken;
            if (taken == item.Count)
            {
                entity.Destroy();
                return;
            }
            item = item with { Count = item.Count - taken };
        }
    }
}

// A player's inventory: a DynamicBuffer<ItemStack> of at most Rules.InventorySlots stacks of Rules.StackSize.
public static class Inventory
{
    // Whether a block of `kind` fits: a stack of it with room, or a free slot.
    public static bool HasRoom(in DynamicBuffer<ItemStack> inventory, Block kind)
    {
        if (inventory.Count < Rules.InventorySlots) return true;
        foreach (var stack in inventory)
            if (stack.Kind == kind && stack.Count < Rules.StackSize) return true;
        return false;
    }

    // Adds up to `count` blocks of `kind`; returns how many fit.
    public static int Add(ref DynamicBuffer<ItemStack> inventory, Block kind, int count)
    {
        int left = count;
        var stacks = inventory.AsSpan();
        for (int i = 0; i < stacks.Length && left > 0; i++)
        {
            if (stacks[i].Kind != kind || stacks[i].Count == Rules.StackSize) continue;
            int moved = Math.Min(left, Rules.StackSize - stacks[i].Count);
            stacks[i] = stacks[i] with { Count = stacks[i].Count + moved };
            left -= moved;
        }
        while (left > 0 && inventory.Count < Rules.InventorySlots)
        {
            int moved = Math.Min(left, Rules.StackSize);
            inventory.Add(new ItemStack(kind, moved));
            left -= moved;
        }
        return count - left;
    }
}
// #endregion pickup

// #region expiry
// Removes the items nobody picked up in time. The ordered index of drop ticks walks the items from the oldest and stops
// at the first that has time left: a tick visits the items that expire, not every item.
[EcsSystem]
public ref struct ItemExpirySystem
{
    static void OnUpdate(World world)
    {
        ref var stats = ref world.Stats;
        foreach (var item in world.DroppedIndex.Range(long.MinValue, world.Clock.Tick - Rules.ItemLifetime))
        {
            item.Destroy();                                       // allowed while the walk goes on
            stats.ItemsExpired++;
        }
    }
}
// #endregion expiry
