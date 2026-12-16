using System;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Text;

namespace EasyEcs.Native;

/// <summary>
/// <c>easyecs_last_error()</c>: the message of the calling thread's last failed call, NUL-terminated UTF-8 in a pinned
/// array of the thread's (the GC frees it with the thread, and never moves it). Like <c>errno</c>, a call that succeeds
/// leaves it as it was; the pointer stays valid until this thread's next failure. Failures are cold: the message is
/// formatted and the array grown only there.
/// </summary>
internal static unsafe class LastError
{
    [ThreadStatic] private static byte[] _message;
    [ThreadStatic] private static int _failures;

    /// <summary>How many failures this thread recorded: a call that failed meanwhile moved it (a host system's callback).</summary>
    public static int Failures => _failures;

    /// <summary>The thread's message as a string (cold: a failure's report).</summary>
    public static string Message => _message == null ? "" : Encoding.UTF8.GetString(_message, 0, Array.IndexOf(_message, (byte)0));

    private static readonly byte[] Empty = GC.AllocateArray<byte>(1, pinned: true); // "" before the thread's first failure

    /// <summary>The thread's message (never null).</summary>
    public static byte* Pointer => (byte*)Unsafe.AsPointer(ref MemoryMarshal.GetArrayDataReference(_message ?? Empty));

    /// <summary>Records <paramref name="status"/>'s message and returns the status, for <c>return Fail(...)</c>.</summary>
    [MethodImpl(MethodImplOptions.NoInlining)]
    public static int Set(int status, string message)
    {
        int length = Encoding.UTF8.GetByteCount(message);
        if (_message == null || _message.Length <= length) _message = GC.AllocateUninitializedArray<byte>(Math.Max(length + 1, 256), pinned: true);
        Encoding.UTF8.GetBytes(message, _message);
        _message[length] = 0;
        _failures++;
        return status;
    }

    /// <summary><see cref="NativeAbi.Failed"/> with <paramref name="exception"/>'s type and message, named by the export it escaped.</summary>
    [MethodImpl(MethodImplOptions.NoInlining)]
    public static int Set(string export, Exception exception) =>
        Set(NativeAbi.Failed, $"{export}: {exception.GetType().FullName}: {exception.Message}");

    /// <summary><see cref="NativeAbi.InvalidWorld"/>, naming the export and the handle.</summary>
    [MethodImpl(MethodImplOptions.NoInlining)]
    public static int InvalidWorld(string export, ulong world) =>
        Set(NativeAbi.InvalidWorld, $"{export}: 0x{world:x16} is not a world of this library (0, destroyed, or never created)");

    /// <summary><see cref="NativeAbi.InvalidArgument"/> with <paramref name="message"/>, named by the export.</summary>
    [MethodImpl(MethodImplOptions.NoInlining)]
    public static int InvalidArgument(string export, string message) => Set(NativeAbi.InvalidArgument, $"{export}: {message}");
}
