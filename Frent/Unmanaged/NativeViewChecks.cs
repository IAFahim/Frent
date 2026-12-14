using System.Runtime.CompilerServices;

namespace Frent.Unmanaged;

/// <summary>
/// Throw helpers for job-callable code. Every message is a constant string so that Burst can compile the throw.
/// </summary>
internal static class NativeViewChecks
{
    [MethodImpl(MethodImplOptions.NoInlining)]
    internal static void ThrowIndexOutOfRange() => throw new IndexOutOfRangeException("Index is outside the native view.");

    [MethodImpl(MethodImplOptions.NoInlining)]
    internal static void ThrowSizeMismatch() => throw new InvalidOperationException("Component size does not match the column requested from the native view.");

    [MethodImpl(MethodImplOptions.NoInlining)]
    internal static void ThrowNotCreated() => throw new InvalidOperationException("The native view was not created or was disposed.");

    [MethodImpl(MethodImplOptions.NoInlining)]
    internal static void ThrowMissingComponent() => throw new InvalidOperationException("The entity is not alive in this lookup or does not have the component.");
}
