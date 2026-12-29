using BenchmarkDotNet.Attributes;
namespace EasyEcs.Benchmark;
public class ListPassProto : ListedUnits
{
    [Params(1_000, 10_000, 100_000, 262_144)] public int Units;
    [Params("none", "move one", "move 1%", "move 10%")] public string Change;
    private int _moved;
    private struct Hurt : EntityList.IRow<Wounds> { public int Power; public void Execute(ref Wounds w) => w.Taken += Power - w.Resistance; }
    [GlobalSetup] public void Setup() { _moved = Change == "none" ? 0 : Change == "move one" ? 1 : Change == "move 1%" ? Units / 100 : Units / 10; Create(Units); if (_moved != 0) Move(Units / 2); }
    [Benchmark(Baseline = true)] public void DefaultEcs()
    {
        MoveDefault(_moved); var pool = Default.GetComponents<Wounds>();
        foreach (var target in DefaultTargets) { ref var wounds = ref pool[target]; wounds.Taken += Power - wounds.Resistance; }
    }
    [Benchmark] public void List()
    {
        Move(_moved);
        foreach (var target in Listed) { ref var wounds = ref target.Get<Wounds>(); wounds.Taken += Power - wounds.Resistance; }
    }
    [Benchmark] public void Pass() { Move(_moved); var job = new Hurt { Power = Power }; Listed.Run<Wounds, Hurt>(ref job, false); }
    [Benchmark] public void Prefetch()
    {
        Move(_moved);
        foreach (var target in World.Prefetch<Wounds>(Targets)) { ref var wounds = ref target.Get<Wounds>(); wounds.Taken += Power - wounds.Resistance; }
    }
    [Benchmark] public void Changes() => Move(_moved);
}
