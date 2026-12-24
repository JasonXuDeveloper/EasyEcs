using System.Numerics;
using System.Runtime.InteropServices;
using EasyEcs;

namespace VoxelServer;

// The border between two zones: the exchange that runs between two ticks, while both zones wait, so the one thread
// running it may touch both worlds. Host code, not a system: a system belongs to one world, the border to two.
//
// It leaves each zone with its neighbor as the last tick ended, which is what a step of the water reads of the chunks
// around its own in one world too: the water is the same on both sides of a border as without one, block for block.
// Ghosts stay from one exchange to the next, and only what the owner wrote since is copied: a [Changed<T>] system and a
// sleeping tile see a write beyond the border as they see one beside it, and no write where nothing happened.
public sealed class Border(World west, World east, int players)
{
    // How far from the border a player has a ghost beyond it, in chunks: as far as it sees, or a zombie sees it.
    internal static readonly int Sight = Rules.ChunksIn(MathF.Max(Rules.PlayerVision, Rules.ZombieVision));

    static readonly QueryFilter Own = QueryFilter.Create().Without<Ghost>();
    static readonly QueryFilter Ghosts = QueryFilter.Create().With<Ghost>();
    static readonly QueryFilter Entered = Own.Changed<InChunk>(0);              // Since(tick): into another chunk since

    readonly List<EntityId> _ids = [], _players = [];                           // reused: no allocation once large enough
    readonly Entity[] _made = new Entity[1];
    readonly PlayerSight[] _sights = new PlayerSight[players];                    // by client
    int _exchange;

    // #region exchange
    public void Exchange()
    {
        MoveCrossers(west, east);
        MoveCrossers(east, west);
        ShowPlayers(west, east);
        ShowPlayers(east, west);
        ShowChunks(west, east);
        ShowChunks(east, west);
        west.Beyond = new Beyond(east.Any<Zombie>());
        east.Beyond = new Beyond(west.Any<Zombie>());
        west.Exchanged = new Exchanged(west.ChangeTick);
        east.Exchanged = new Exchanged(east.ChangeTick);
    }
    // #endregion exchange

    // #region cross
    // A body that walked over the border goes to the zone it stands in with every component and buffer it has. What it
    // showed the clients here (Visible, a cleanup component) stays behind, Retired: this zone despawns it, the other spawns it.
    void MoveCrossers(World from, World to)
    {
        _ids.Clear();
        _players.Clear();
        foreach (var body in from.Read<InChunk>(Entered.Since(from.Exchanged.Tick)))
            if (!from.Zone.Owns(body.InChunk.Pos))
                (body.Entity.HasPlayer ? _players : _ids).Add(body.Entity.Id);
        to.Stats.Crossed += from.MoveEntities(to, CollectionsMarshal.AsSpan(_ids)) + _players.Count;
        foreach (var id in _players) MovePlayer(from, to, id);
    }

    // A player trades places with its ghost: the ghost beyond goes, the player takes its view, and the ghost it leaves on
    // this side keeps the view it had here. The client keeps every chunk it has, where a view released and made again
    // would send them all a second time.
    void MovePlayer(World from, World to, EntityId id)
    {
        var player = from.GetEntity(id);
        var here = TakeView(player);
        ViewCenter? beyond = null;                                              // none: it came from further than Sight
        if (to.PlayerIndex.TryGet(player.Player.Client, out var ghost))
        {
            beyond = TakeView(ghost);
            ghost.Destroy();                                                    // first: a client is in a world once
        }
        from.MoveEntities(to, [id], _made);
        var moved = _made[0];
        if (beyond is { } view) moved.SetViewCenter(view.Chunk);
        to.CopyEntities<Ghost>(from, [moved.Id], PlayerSeen, _made);
        if (here is { } left) _made[0].SetViewCenter(left.Chunk);
    }

    static ViewCenter? TakeView(Entity player)
    {
        if (!player.HasViewCenter) return null;
        var view = player.ViewCenter;
        player.RemoveViewCenter();
        return view;
    }
    // #endregion cross

    // #region players
    // What a zone knows of a player beyond the border: who it is and where it stands.
    static readonly ComponentSet PlayerSeen = ComponentSet.Create().With<Player>().With<Position>().With<InChunk>();

    void ShowPlayers(World from, World to)
    {
        // Where the players stand now, packed by client on one side and unpacked on the other: two passes over rows,
        // no lookup of a player for each ghost.
        int gone = 0;
        PlayerHalo.Pack(from, _sights, ++_exchange);
        PlayerHalo.Unpack(to, _sights, _exchange, ref gone);
        if (gone > 0)
            foreach (var ghost in to.Read<Player, InChunk>(Ghosts))
                if (!PlayerHalo.Stays(_sights[ghost.Player.Client], _exchange, ghost.InChunk.Pos, to.Zone))
                    ghost.Entity.Destroy();

        _ids.Clear();
        foreach (var player in from.Read<Player, InChunk>(Entered.Since(from.Exchanged.Tick)))
            if (to.Zone.Within(player.InChunk.Pos, Sight) && !to.PlayerIndex.TryGet(player.Player.Client, out _))
                _ids.Add(player.Entity.Id);
        from.CopyEntities<Ghost>(to, CollectionsMarshal.AsSpan(_ids), PlayerSeen);
    }
    // #endregion players

    // #region chunks
    // What a zone knows of a chunk beside the border: what the tiles, the bodies and the zombies of the chunks next to it
    // read. Its height map and footing follow from its blocks and water here as there (HeightMapSystem, FootingSystem).
    static readonly ComponentSet ChunkSeen = ComponentSet.Create()
        .With<Chunk>().With<DynamicBuffer<Block>>().With<DynamicBuffer<Surface>>()
        .With<DynamicBuffer<Fluid>>().With<FluidCount>().With<FluidStep>().With<Stepped>().With<Flowing>()
        .With<Ground>().With<DynamicBuffer<Footing>>().With<DynamicBuffer<Scent>>();

    void ShowChunks(World from, World to)
    {
        // The chunks unloaded since, then what was written since in the others.
        foreach (var ghost in to.Read<Chunk>(Ghosts))
            if (!from.ChunkIndex.TryGet(ghost.Chunk.Pos, out _)) ghost.Entity.Destroy();
        CopyChanged<Block>(from, to);                                           // digs
        CopyChanged<Fluid>(from, to);
        CopyChanged<Scent>(from, to);
        foreach (var chunk in from.Read<Chunk, FluidStep, Stepped, FluidCount>(Own.Changed<FluidStep>(from.Exchanged.Tick)))
        {
            if (!to.ChunkIndex.TryGet(chunk.Chunk.Pos, out var ghost)) continue;
            ghost.SetFluidStep(chunk.FluidStep.Edges);                          // wakes the water beside the edges that changed
            ghost.SetStepped(chunk.Stepped.Result);
            ghost.Set(chunk.FluidCount);
        }

        // The chunks loaded since, whole.
        _ids.Clear();
        foreach (var chunk in from.Read<Chunk>(Own))
            if (to.Zone.Within(chunk.Chunk.Pos, 1) && !to.ChunkIndex.TryGet(chunk.Chunk.Pos, out _))
                _ids.Add(chunk.Entity.Id);
        from.CopyEntities<Ghost>(to, CollectionsMarshal.AsSpan(_ids), ChunkSeen);
    }

    static void CopyChanged<T>(World from, World to) where T : unmanaged
    {
        foreach (var chunk in from.Read<Chunk, DynamicBuffer<T>>(Own.Changed<DynamicBuffer<T>>(from.Exchanged.Tick)))
        {
            if (!to.ChunkIndex.TryGet(chunk.Component1.Pos, out var ghost)) continue;
            var cells = chunk.Component2.AsReadOnlySpan();
            cells.CopyTo(ghost.Get<DynamicBuffer<T>>().SetCount(cells.Length));
        }
    }
    // #endregion chunks
}

// #region halo
// Where a player stood at an exchange, and which exchange that was: an older one means that it has left the zone since.
public record struct PlayerSight(Vector3 At, ChunkPos Chunk, int Exchange);

// The positions of the players as a halo: what one zone packs, the ghosts of the other take.
public static class PlayerHalo
{
    [ForEach, Without<Ghost>]
    static void Pack(in Player player, in Position position, in InChunk chunk, PlayerSight[] sights, int exchange) =>
        sights[player.Client] = new PlayerSight(position.Value, chunk.Pos, exchange);

    // Counts the ghosts to destroy instead of destroying them: almost every tick there is none.
    [ForEach, With<Ghost>]
    static void Unpack(in Player player, in InChunk chunk, Mut<Position> position, in Zone zone, PlayerSight[] sights, int exchange, ref int gone)
    {
        var sight = sights[player.Client];
        if (Stays(sight, exchange, chunk.Pos, zone)) position.SetIfChanged(new Position(sight.At));
        else gone++;
    }

    // A ghost goes once its player left, or walked out of sight and AoiViewSystem moved the ghost's view out of the zone
    // with it.
    public static bool Stays(in PlayerSight sight, int exchange, ChunkPos ghost, in Zone zone) =>
        sight.Exchange == exchange && (zone.Within(sight.Chunk, Border.Sight) || zone.Within(ghost, Border.Sight));
}
// #endregion halo
