using Frent.Core;
using Frent.Systems;

namespace Frent.Unmanaged;

// Row loops over a NativeQueryView. Slot n of the view is passed as argument n of the action, so create the view with
// the same types in the same order. Archetypes that lack one of the components (the query did not require it) are
// skipped. These are the loops the Unity job wrappers call from Execute.
unsafe partial struct NativeQueryView
{

    /// <summary>
    /// Calls <paramref name="action"/> for every row of batch <paramref name="batchIndex"/>. Job-callable.
    /// </summary>
    public readonly void ForEachInBatch<TAction, T1>(int batchIndex, ref TAction action)
        where TAction : struct, IAction<T1>
        where T1 : unmanaged
    {
        NativeRowBatch batch = GetBatch(batchIndex);
        NativeArchetypeView archetype = GetArchetype(batch.ArchetypeIndex);
        T1* c1 = archetype.GetComponents<T1>(0);
        if (c1 == null)
            return;
        int end = batch.StartRow + batch.Count;
        for (int row = batch.StartRow; row < end; row++)
            action.Run(ref c1[row]);
    }

    /// <summary>
    /// Calls <paramref name="action"/> for every row of the view on the calling thread, batch by batch.
    /// </summary>
    public readonly void ForEach<TAction, T1>(ref TAction action)
        where TAction : struct, IAction<T1>
        where T1 : unmanaged
    {
        int batches = BatchCount;
        for (int b = 0; b < batches; b++)
            ForEachInBatch<TAction, T1>(b, ref action);
    }

    /// <summary>
    /// Calls <paramref name="action"/> for every row of batch <paramref name="batchIndex"/> with the row's entity. Job-callable.
    /// </summary>
    public readonly void ForEachWithEntityInBatch<TAction, T1>(int batchIndex, ref TAction action)
        where TAction : struct, IEntityAction<T1>
        where T1 : unmanaged
    {
        NativeRowBatch batch = GetBatch(batchIndex);
        NativeArchetypeView archetype = GetArchetype(batch.ArchetypeIndex);
        T1* c1 = archetype.GetComponents<T1>(0);
        if (c1 == null)
            return;
        EntityIDOnly* ids = archetype.Header->Entities;
        int end = batch.StartRow + batch.Count;
        for (int row = batch.StartRow; row < end; row++)
            action.Run(new Entity(_worldID, ids[row].Version, ids[row].ID), ref c1[row]);
    }

    /// <summary>
    /// Calls <paramref name="action"/> for every row of the view with the row's entity on the calling thread, batch by batch.
    /// </summary>
    public readonly void ForEachWithEntity<TAction, T1>(ref TAction action)
        where TAction : struct, IEntityAction<T1>
        where T1 : unmanaged
    {
        int batches = BatchCount;
        for (int b = 0; b < batches; b++)
            ForEachWithEntityInBatch<TAction, T1>(b, ref action);
    }

    /// <summary>
    /// Calls <paramref name="action"/> for every row of batch <paramref name="batchIndex"/>. Job-callable.
    /// </summary>
    public readonly void ForEachInBatch<TAction, T1, T2>(int batchIndex, ref TAction action)
        where TAction : struct, IAction<T1, T2>
        where T1 : unmanaged
        where T2 : unmanaged
    {
        NativeRowBatch batch = GetBatch(batchIndex);
        NativeArchetypeView archetype = GetArchetype(batch.ArchetypeIndex);
        T1* c1 = archetype.GetComponents<T1>(0);
        T2* c2 = archetype.GetComponents<T2>(1);
        if (c1 == null || c2 == null)
            return;
        int end = batch.StartRow + batch.Count;
        for (int row = batch.StartRow; row < end; row++)
            action.Run(ref c1[row], ref c2[row]);
    }

    /// <summary>
    /// Calls <paramref name="action"/> for every row of the view on the calling thread, batch by batch.
    /// </summary>
    public readonly void ForEach<TAction, T1, T2>(ref TAction action)
        where TAction : struct, IAction<T1, T2>
        where T1 : unmanaged
        where T2 : unmanaged
    {
        int batches = BatchCount;
        for (int b = 0; b < batches; b++)
            ForEachInBatch<TAction, T1, T2>(b, ref action);
    }

    /// <summary>
    /// Calls <paramref name="action"/> for every row of batch <paramref name="batchIndex"/> with the row's entity. Job-callable.
    /// </summary>
    public readonly void ForEachWithEntityInBatch<TAction, T1, T2>(int batchIndex, ref TAction action)
        where TAction : struct, IEntityAction<T1, T2>
        where T1 : unmanaged
        where T2 : unmanaged
    {
        NativeRowBatch batch = GetBatch(batchIndex);
        NativeArchetypeView archetype = GetArchetype(batch.ArchetypeIndex);
        T1* c1 = archetype.GetComponents<T1>(0);
        T2* c2 = archetype.GetComponents<T2>(1);
        if (c1 == null || c2 == null)
            return;
        EntityIDOnly* ids = archetype.Header->Entities;
        int end = batch.StartRow + batch.Count;
        for (int row = batch.StartRow; row < end; row++)
            action.Run(new Entity(_worldID, ids[row].Version, ids[row].ID), ref c1[row], ref c2[row]);
    }

    /// <summary>
    /// Calls <paramref name="action"/> for every row of the view with the row's entity on the calling thread, batch by batch.
    /// </summary>
    public readonly void ForEachWithEntity<TAction, T1, T2>(ref TAction action)
        where TAction : struct, IEntityAction<T1, T2>
        where T1 : unmanaged
        where T2 : unmanaged
    {
        int batches = BatchCount;
        for (int b = 0; b < batches; b++)
            ForEachWithEntityInBatch<TAction, T1, T2>(b, ref action);
    }

    /// <summary>
    /// Calls <paramref name="action"/> for every row of batch <paramref name="batchIndex"/>. Job-callable.
    /// </summary>
    public readonly void ForEachInBatch<TAction, T1, T2, T3>(int batchIndex, ref TAction action)
        where TAction : struct, IAction<T1, T2, T3>
        where T1 : unmanaged
        where T2 : unmanaged
        where T3 : unmanaged
    {
        NativeRowBatch batch = GetBatch(batchIndex);
        NativeArchetypeView archetype = GetArchetype(batch.ArchetypeIndex);
        T1* c1 = archetype.GetComponents<T1>(0);
        T2* c2 = archetype.GetComponents<T2>(1);
        T3* c3 = archetype.GetComponents<T3>(2);
        if (c1 == null || c2 == null || c3 == null)
            return;
        int end = batch.StartRow + batch.Count;
        for (int row = batch.StartRow; row < end; row++)
            action.Run(ref c1[row], ref c2[row], ref c3[row]);
    }

    /// <summary>
    /// Calls <paramref name="action"/> for every row of the view on the calling thread, batch by batch.
    /// </summary>
    public readonly void ForEach<TAction, T1, T2, T3>(ref TAction action)
        where TAction : struct, IAction<T1, T2, T3>
        where T1 : unmanaged
        where T2 : unmanaged
        where T3 : unmanaged
    {
        int batches = BatchCount;
        for (int b = 0; b < batches; b++)
            ForEachInBatch<TAction, T1, T2, T3>(b, ref action);
    }

    /// <summary>
    /// Calls <paramref name="action"/> for every row of batch <paramref name="batchIndex"/> with the row's entity. Job-callable.
    /// </summary>
    public readonly void ForEachWithEntityInBatch<TAction, T1, T2, T3>(int batchIndex, ref TAction action)
        where TAction : struct, IEntityAction<T1, T2, T3>
        where T1 : unmanaged
        where T2 : unmanaged
        where T3 : unmanaged
    {
        NativeRowBatch batch = GetBatch(batchIndex);
        NativeArchetypeView archetype = GetArchetype(batch.ArchetypeIndex);
        T1* c1 = archetype.GetComponents<T1>(0);
        T2* c2 = archetype.GetComponents<T2>(1);
        T3* c3 = archetype.GetComponents<T3>(2);
        if (c1 == null || c2 == null || c3 == null)
            return;
        EntityIDOnly* ids = archetype.Header->Entities;
        int end = batch.StartRow + batch.Count;
        for (int row = batch.StartRow; row < end; row++)
            action.Run(new Entity(_worldID, ids[row].Version, ids[row].ID), ref c1[row], ref c2[row], ref c3[row]);
    }

    /// <summary>
    /// Calls <paramref name="action"/> for every row of the view with the row's entity on the calling thread, batch by batch.
    /// </summary>
    public readonly void ForEachWithEntity<TAction, T1, T2, T3>(ref TAction action)
        where TAction : struct, IEntityAction<T1, T2, T3>
        where T1 : unmanaged
        where T2 : unmanaged
        where T3 : unmanaged
    {
        int batches = BatchCount;
        for (int b = 0; b < batches; b++)
            ForEachWithEntityInBatch<TAction, T1, T2, T3>(b, ref action);
    }

    /// <summary>
    /// Calls <paramref name="action"/> for every row of batch <paramref name="batchIndex"/>. Job-callable.
    /// </summary>
    public readonly void ForEachInBatch<TAction, T1, T2, T3, T4>(int batchIndex, ref TAction action)
        where TAction : struct, IAction<T1, T2, T3, T4>
        where T1 : unmanaged
        where T2 : unmanaged
        where T3 : unmanaged
        where T4 : unmanaged
    {
        NativeRowBatch batch = GetBatch(batchIndex);
        NativeArchetypeView archetype = GetArchetype(batch.ArchetypeIndex);
        T1* c1 = archetype.GetComponents<T1>(0);
        T2* c2 = archetype.GetComponents<T2>(1);
        T3* c3 = archetype.GetComponents<T3>(2);
        T4* c4 = archetype.GetComponents<T4>(3);
        if (c1 == null || c2 == null || c3 == null || c4 == null)
            return;
        int end = batch.StartRow + batch.Count;
        for (int row = batch.StartRow; row < end; row++)
            action.Run(ref c1[row], ref c2[row], ref c3[row], ref c4[row]);
    }

    /// <summary>
    /// Calls <paramref name="action"/> for every row of the view on the calling thread, batch by batch.
    /// </summary>
    public readonly void ForEach<TAction, T1, T2, T3, T4>(ref TAction action)
        where TAction : struct, IAction<T1, T2, T3, T4>
        where T1 : unmanaged
        where T2 : unmanaged
        where T3 : unmanaged
        where T4 : unmanaged
    {
        int batches = BatchCount;
        for (int b = 0; b < batches; b++)
            ForEachInBatch<TAction, T1, T2, T3, T4>(b, ref action);
    }

    /// <summary>
    /// Calls <paramref name="action"/> for every row of batch <paramref name="batchIndex"/> with the row's entity. Job-callable.
    /// </summary>
    public readonly void ForEachWithEntityInBatch<TAction, T1, T2, T3, T4>(int batchIndex, ref TAction action)
        where TAction : struct, IEntityAction<T1, T2, T3, T4>
        where T1 : unmanaged
        where T2 : unmanaged
        where T3 : unmanaged
        where T4 : unmanaged
    {
        NativeRowBatch batch = GetBatch(batchIndex);
        NativeArchetypeView archetype = GetArchetype(batch.ArchetypeIndex);
        T1* c1 = archetype.GetComponents<T1>(0);
        T2* c2 = archetype.GetComponents<T2>(1);
        T3* c3 = archetype.GetComponents<T3>(2);
        T4* c4 = archetype.GetComponents<T4>(3);
        if (c1 == null || c2 == null || c3 == null || c4 == null)
            return;
        EntityIDOnly* ids = archetype.Header->Entities;
        int end = batch.StartRow + batch.Count;
        for (int row = batch.StartRow; row < end; row++)
            action.Run(new Entity(_worldID, ids[row].Version, ids[row].ID), ref c1[row], ref c2[row], ref c3[row], ref c4[row]);
    }

    /// <summary>
    /// Calls <paramref name="action"/> for every row of the view with the row's entity on the calling thread, batch by batch.
    /// </summary>
    public readonly void ForEachWithEntity<TAction, T1, T2, T3, T4>(ref TAction action)
        where TAction : struct, IEntityAction<T1, T2, T3, T4>
        where T1 : unmanaged
        where T2 : unmanaged
        where T3 : unmanaged
        where T4 : unmanaged
    {
        int batches = BatchCount;
        for (int b = 0; b < batches; b++)
            ForEachWithEntityInBatch<TAction, T1, T2, T3, T4>(b, ref action);
    }
}
