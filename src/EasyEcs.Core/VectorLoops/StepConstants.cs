using System.ComponentModel;
using System.Numerics;
using System.Runtime.CompilerServices;

namespace EasyEcs;

/// <summary>
/// The broadcast elements an unrolled loop's steps read (the nearest of sixteen beacons), kept in the frame over a run on
/// ARM64 instead of broadcast again every vector (SystemGenerator.HeldSteps, D199). Used by the generated loops.
/// </summary>
/// <typeparam name="T">The lanes' type.</typeparam>
[InlineArray(32), EditorBrowsable(EditorBrowsableState.Never)]
public struct StepConstants<T> where T : struct
{
    private Vector<T> _first;
}
