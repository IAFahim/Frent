using System;

namespace Frent.Native
{
    /// <summary>
    /// A lookup that can hand out a copy with a safety marker in it. Lets <see cref="SafetyLayout{T}"/> mark lookups inside
    /// a job struct without reflecting over Frent's own private fields, which AOT compilers do not keep accessors for.
    /// </summary>
    internal interface ISafetyMarkable
    {
        object WithSafetyMarker(int typeIndex, int flags);
    }

    /// <summary>A command buffer (or parallel writer) that can hand out a copy pointing at a marker address.</summary>
    internal interface IEcbMarkable
    {
        object WithEcbMarker(IntPtr data);
    }
}
