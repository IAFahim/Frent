using Frent.Unmanaged;

namespace Frent;

partial class World
{
    /// <summary>
    /// Returns a <see cref="NativeEntityLookup"/> over this world's live entity table, for random access to unmanaged
    /// components from jobs. O(1), allocates nothing, and stays usable until the world is disposed.
    /// </summary>
    /// <exception cref="ObjectDisposedException">The world is disposed.</exception>
    public NativeEntityLookup CreateNativeEntityLookup()
    {
        if (_isDisposed)
            throw new ObjectDisposedException(nameof(World));
        return NativeEntityLookup.Create(this);
    }
}
