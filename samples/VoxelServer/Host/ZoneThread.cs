using EasyEcs;

namespace VoxelServer;

// Not part of the lesson: a thread that ticks one zone when asked. The parallel work of both zones runs on the one set of
// helper threads EasyEcs keeps per process.
public sealed class ZoneThread : IDisposable
{
    readonly World _zone;
    readonly Thread _thread;
    readonly SemaphoreSlim _go = new(0), _done = new(0);
    volatile bool _stop;

    public ZoneThread(World zone)
    {
        _zone = zone;
        _thread = new Thread(Run) { IsBackground = true, Name = "zone" };
        _thread.Start();
    }

    // The bytes the thread allocated so far, as of its last tick.
    public long Allocated { get; private set; }

    public void Start() => _go.Release();

    public void Wait() => _done.Wait();

    void Run()
    {
        while (true)
        {
            _go.Wait();
            if (_stop) return;
            Server.Tick(_zone);
            Allocated = GC.GetAllocatedBytesForCurrentThread();
            _done.Release();
        }
    }

    public void Dispose()
    {
        _stop = true;
        _go.Release();
        _thread.Join();
        _go.Dispose();
        _done.Dispose();
    }
}
