using Frent.Core;
using Frent.Unmanaged;

namespace Frent.Systems;

partial class Query
{
    /// <summary>
    /// Creates a <see cref="NativeQueryView"/> over the archetypes that match this query, with one slot per component in
    /// <paramref name="components"/>, in that order. Main thread only. Dispose the view.
    /// </summary>
    /// <param name="components">Unmanaged, non-sparse component types.</param>
    /// <param name="rowsPerBatch">Largest number of rows in one batch of the view.</param>
    /// <exception cref="NotSupportedException">The query has sparse rules.</exception>
    /// <exception cref="ArgumentException">A type is sparse or contains managed references, or no type is named.</exception>
    public NativeQueryView CreateNativeView(ReadOnlySpan<ComponentID> components, int rowsPerBatch = NativeQueryView.DefaultRowsPerBatch)
        => NativeQueryView.Create(Impl, components, rowsPerBatch);


    /// <summary>
    /// Creates a <see cref="NativeQueryView"/> over the archetypes that match this query: <typeparamref name="T1"/> is slot 0.
    /// Main thread only. Dispose the view.
    /// </summary>
    /// <param name="rowsPerBatch">Largest number of rows in one batch of the view.</param>
    /// <exception cref="NotSupportedException">The query has sparse rules.</exception>
    /// <exception cref="ArgumentException">A type is a sparse component.</exception>
    public NativeQueryView CreateNativeView<T1>(int rowsPerBatch = NativeQueryView.DefaultRowsPerBatch)
        where T1 : unmanaged
    {
        ReadOnlySpan<ComponentID> components = [Component<T1>.ID];
        return NativeQueryView.Create(Impl, components, rowsPerBatch);
    }

    /// <summary>
    /// Creates a <see cref="NativeQueryView"/> over the archetypes that match this query: <typeparamref name="T1"/> is slot 0, <typeparamref name="T2"/> is slot 1.
    /// Main thread only. Dispose the view.
    /// </summary>
    /// <param name="rowsPerBatch">Largest number of rows in one batch of the view.</param>
    /// <exception cref="NotSupportedException">The query has sparse rules.</exception>
    /// <exception cref="ArgumentException">A type is a sparse component.</exception>
    public NativeQueryView CreateNativeView<T1, T2>(int rowsPerBatch = NativeQueryView.DefaultRowsPerBatch)
        where T1 : unmanaged
        where T2 : unmanaged
    {
        ReadOnlySpan<ComponentID> components = [Component<T1>.ID, Component<T2>.ID];
        return NativeQueryView.Create(Impl, components, rowsPerBatch);
    }

    /// <summary>
    /// Creates a <see cref="NativeQueryView"/> over the archetypes that match this query: <typeparamref name="T1"/> is slot 0, <typeparamref name="T2"/> is slot 1, <typeparamref name="T3"/> is slot 2.
    /// Main thread only. Dispose the view.
    /// </summary>
    /// <param name="rowsPerBatch">Largest number of rows in one batch of the view.</param>
    /// <exception cref="NotSupportedException">The query has sparse rules.</exception>
    /// <exception cref="ArgumentException">A type is a sparse component.</exception>
    public NativeQueryView CreateNativeView<T1, T2, T3>(int rowsPerBatch = NativeQueryView.DefaultRowsPerBatch)
        where T1 : unmanaged
        where T2 : unmanaged
        where T3 : unmanaged
    {
        ReadOnlySpan<ComponentID> components = [Component<T1>.ID, Component<T2>.ID, Component<T3>.ID];
        return NativeQueryView.Create(Impl, components, rowsPerBatch);
    }

    /// <summary>
    /// Creates a <see cref="NativeQueryView"/> over the archetypes that match this query: <typeparamref name="T1"/> is slot 0, <typeparamref name="T2"/> is slot 1, <typeparamref name="T3"/> is slot 2, <typeparamref name="T4"/> is slot 3.
    /// Main thread only. Dispose the view.
    /// </summary>
    /// <param name="rowsPerBatch">Largest number of rows in one batch of the view.</param>
    /// <exception cref="NotSupportedException">The query has sparse rules.</exception>
    /// <exception cref="ArgumentException">A type is a sparse component.</exception>
    public NativeQueryView CreateNativeView<T1, T2, T3, T4>(int rowsPerBatch = NativeQueryView.DefaultRowsPerBatch)
        where T1 : unmanaged
        where T2 : unmanaged
        where T3 : unmanaged
        where T4 : unmanaged
    {
        ReadOnlySpan<ComponentID> components = [Component<T1>.ID, Component<T2>.ID, Component<T3>.ID, Component<T4>.ID];
        return NativeQueryView.Create(Impl, components, rowsPerBatch);
    }
}
