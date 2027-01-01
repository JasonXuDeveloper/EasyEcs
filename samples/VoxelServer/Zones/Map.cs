using System.Numerics;
using EasyEcs;

namespace VoxelServer;

// The server's map: its zones, a world each (one or two), the region files of each, and the border between them. The same
// systems run in every zone (Startup.Create); the map as one world has no border and nothing beyond it.
public sealed class Map : IDisposable
{
    public World[] Zones { get; }
    public RegionFiles[] Files { get; }

    readonly Border? _border;
    readonly ZoneThread? _east;
    readonly bool _ownsFiles;

    // `files`: those of a map that ran before, for a restart; none: new ones.
    public Map(int zones, in Capacity capacity, bool measure = false, RegionFiles[]? files = null)
    {
        Zone[] owned = zones == 1 ? [Zone.All] : [Zone.West, Zone.East];
        _ownsFiles = files == null;
        Files = files ?? new RegionFiles[zones];
        Zones = new World[zones];
        for (int z = 0; z < zones; z++)
        {
            Files[z] ??= new RegionFiles(capacity.Chunks * 4);
            // Each zone is sized for every player: they may all walk to the same side.
            Zones[z] = Startup.Create(Files[z], capacity, measure, owned[z]);
        }
        if (zones == 1) return;
        _border = new Border(Zones[0], Zones[1], capacity.Players);
        _east = new ZoneThread(Zones[1]);
    }

    public void AddPlayers(int count)
    {
        for (int client = 0; client < count; client++) Startup.AddPlayer(ZoneAt(Rules.SpawnPoint(client)), client);
        _border?.Exchange();                 // the first ghosts, before the first tick
    }

    // The zone a point is in.
    public World ZoneAt(Vector3 point) => Array.Find(Zones, zone => zone.Zone.Owns(Terrain.ChunkOf(point)))!;

    // #region tick
    // A tick of the map: the zones at the same time, the east one on its own thread, then the exchange while both wait.
    // Nothing is shared between two exchanges, so the threads' timing changes nothing: every run gives the same map.
    public void Tick()
    {
        _east?.Start();
        Server.Tick(Zones[0]);
        _east?.Wait();
        _border?.Exchange();
    }
    // #endregion tick

    // What a zone owns: not the ghosts of its neighbor's.
    public static readonly QueryFilter Owned = QueryFilter.Create().Without<Ghost>();

    // The entities with T in all zones, each counted by the zone that owns it.
    public int Count<T>() where T : struct, IComponent
    {
        int count = 0;
        foreach (var zone in Zones) count += zone.Count<T>(Owned);
        return count;
    }

    // What the zones counted, together.
    public Stats Stats
    {
        get
        {
            var total = default(Stats);
            foreach (var zone in Zones) total = Stats.Combine(total, zone.Stats);
            return total;
        }
    }

    // What the east zone's thread allocated so far (Host/Steady.cs).
    public long ThreadBytes => _east?.Allocated ?? 0;

    public void Dispose()
    {
        _east?.Dispose();
        foreach (var zone in Zones) zone.Dispose();
        if (!_ownsFiles) return;
        foreach (var files in Files) files.Dispose();
    }
}
