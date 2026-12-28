using System.Numerics;

namespace ContainerOutlines;

/// <summary>
/// The containers classified by the last simulation pass, in a form the frame callback can read without touching the world: each container's id,
/// position and outline colour. Swapped whole by the simulation thread, read by the host thread.
/// </summary>
public sealed class OutlineState
{
    /// <summary>One container to outline: its placement id, where it stands and the colour to outline it with.</summary>
    public readonly record struct Entry(string Id, Vector3 Position, Vector4 Colour);

    /// <summary>The last classification; empty until the first pass.</summary>
    volatile Entry[] _entries = [];

    /// <summary>The entries of the last classification (never null).</summary>
    public Entry[] Entries => _entries;

    /// <summary>Replaces the classification with <paramref name="entries"/>.</summary>
    public void Set(Entry[] entries) => _entries = entries;
}
