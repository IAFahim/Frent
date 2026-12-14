using Frent.Unmanaged;

namespace Frent;

partial class World
{
    /// <summary>
    /// Takes a <see cref="NativeEntityLookup"/> snapshot of where every entity of this world lives, for random access
    /// to unmanaged components from jobs. Main thread only. Dispose it before the world.
    /// </summary>
    /// <exception cref="ObjectDisposedException">The world is disposed.</exception>
    public NativeEntityLookup CreateNativeEntityLookup()
    {
        if (_isDisposed)
            throw new ObjectDisposedException(nameof(World));
        return NativeEntityLookup.Create(this);
    }
}
