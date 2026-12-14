#if !NET5_0_OR_GREATER
using System;

namespace Frent.Native
{
    /// <summary>
    /// Marks a static method that native code calls through a function pointer. IL2CPP (and Mono's full AOT) look for an
    /// attribute with this name, in any namespace, before they will create a function pointer for a delegate.
    /// </summary>
    [AttributeUsage(AttributeTargets.Method)]
    internal sealed class MonoPInvokeCallbackAttribute : Attribute
    {
        public MonoPInvokeCallbackAttribute(Type delegateType) { DelegateType = delegateType; }

        public Type DelegateType { get; }
    }
}
#endif
