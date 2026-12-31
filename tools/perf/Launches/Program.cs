using System.Diagnostics;
using System.Reflection;
using System.Runtime.CompilerServices;

// One process of tools/perf/launches.sh: "Class.Method" and "Param=Value" for the members to fix, for every other
// [Params] value a line. A line holds the method's time in microseconds with the stack moved by 0, 16, 32 and 48 bytes
// (the best of some rounds in turn): different times in one line are vectors kept in a frame that crosses a cache line
// (audit-vector-loops, "No vector lives over a call"); lines that differ from process to process and not within one have
// another cause (where the process put its code or memory, what its profile saw).
int dot = args[0].LastIndexOf('.');
var type = BenchmarkRunner.Find(typeof(EasyEcs.Benchmark.KernelBenchmark).Assembly, args[0][..dot]);
var method = BenchmarkRunner.Benchmarks(type, [args[0][(dot + 1)..]]).Single();
var wanted = args.Skip(1).Select(a => a.Split('=')).ToArray();
foreach (var values in BenchmarkRunner.Combinations(type, all => all))
{
    if (!wanted.All(w => values.Any(v => v.Member.Name == w[0] && $"{v.Value}" == w[1]))) continue;
    var instance = BenchmarkRunner.Create(type, values);
    var run = Moved.Bind(method, instance);
    for (int warmup = 0; warmup < 4; warmup++) // each followed by a pause, in which the next tier is compiled
    {
        Moved.Time(run, 100);
        Thread.Sleep(150);
    }

    var best = new double[4];
    Array.Fill(best, double.MaxValue);
    for (int round = 0; round < 8; round++)
        for (int k = 0; k < best.Length; k++)
            best[k] = Math.Min(best[k], Moved.Run(k * 16, run));
    Console.WriteLine($"{args[0]}[{string.Join(", ", values.Select(v => $"{v.Member.Name}={v.Value}"))}] {string.Join(' ', best.Select(b => $"{b,9:F2}"))}");
    BenchmarkRunner.Cleanup(instance);
}

static class Moved
{
    public static Action Bind(MethodInfo method, object instance) => method.ReturnType == typeof(void)
        ? method.CreateDelegate<Action>(instance)
        : (Action)typeof(Moved).GetMethod(nameof(Discard))!.MakeGenericMethod(method.ReturnType).Invoke(null, [method, instance])!;

    public static Action Discard<T>(MethodInfo method, object instance)
    {
        var run = method.CreateDelegate<Func<T>>(instance);
        return () => run();
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    public static unsafe double Run(int bytes, Action run)
    {
        byte* moved = stackalloc byte[bytes + 64];
        moved[0] = 1;
        return Time(run, 20);
    }

    /// <summary>Microseconds per call of <paramref name="run"/>, over <paramref name="milliseconds"/>.</summary>
    [MethodImpl(MethodImplOptions.NoInlining)]
    public static double Time(Action run, int milliseconds)
    {
        long start = Stopwatch.GetTimestamp();
        int calls = 0;
        do
        {
            run();
            calls++;
        } while (Stopwatch.GetElapsedTime(start).TotalMilliseconds < milliseconds);
        return Stopwatch.GetElapsedTime(start).TotalMicroseconds / calls;
    }
}
