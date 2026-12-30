using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using Frent.Native;

namespace Unity.Entities
{
    public enum TypeCategory : byte
    {
        ComponentData = 0,
        BufferData = 1,
        ISharedComponentData = 2,
        UnityEngineObject = 3
    }

    public struct TypeIndex : IEquatable<TypeIndex>, IComparable<TypeIndex>
    {
        public int Value;
        public static TypeIndex Null => new TypeIndex { Value = 0 };
        public readonly bool IsZeroSized => TypeManager.GetTypeInfo(this).IsZeroSized;
        public readonly bool IsBuffer => Frent.Native.TypeRegistry.Get(Value).IsBuffer;
        public readonly bool Equals(TypeIndex other) => Value == other.Value;
        public override readonly bool Equals(object? obj) => obj is TypeIndex o && Equals(o);
        public override readonly int GetHashCode() => Value;
        public readonly int CompareTo(TypeIndex other) => Value.CompareTo(other.Value);
        public static bool operator ==(TypeIndex a, TypeIndex b) => a.Value == b.Value;
        public static bool operator !=(TypeIndex a, TypeIndex b) => a.Value != b.Value;
        public static implicit operator int(TypeIndex t) => t.Value;
        public static implicit operator TypeIndex(int v) => new TypeIndex { Value = v };
    }

    public struct SystemTypeIndex : IEquatable<SystemTypeIndex>
    {
        public int Value;
        public static SystemTypeIndex Null => new SystemTypeIndex { Value = 0 };
        public readonly bool IsManaged => false;
        public readonly bool Equals(SystemTypeIndex other) => Value == other.Value;
        public override readonly bool Equals(object? obj) => obj is SystemTypeIndex o && Equals(o);
        public override readonly int GetHashCode() => Value;
        public static bool operator ==(SystemTypeIndex a, SystemTypeIndex b) => a.Value == b.Value;
        public static bool operator !=(SystemTypeIndex a, SystemTypeIndex b) => !a.Equals(b);
    }

    public struct TypeInfo
    {
        public TypeIndex TypeIndex;
        public TypeCategory Category;
        public int ElementSize;
        public int AlignmentInBytes;
        public int BufferCapacity;
        public int TypeSize;
        public bool IsZeroSized;
        public bool EnableableType;
        public bool IsCleanupComponent;
        public ulong StableTypeHash;

        public readonly int SizeInChunk => Category == TypeCategory.BufferData ? sizeof(long) * 2 + BufferCapacity * ElementSize : TypeSize;
    }

    public static class TypeManager
    {
        public const int MaximumTypesCount = 65536;

        private static readonly ConcurrentDictionary<int, Type> s_typeByIndex = new();
        private static readonly ConcurrentDictionary<ulong, int> s_indexByStableHash = new();
        private static readonly ConcurrentDictionary<int, TypeInfo> s_infoByIndex = new();
        private static readonly ConcurrentDictionary<int, Type> s_systemTypeByIndex = new();
        private static readonly ConcurrentDictionary<Type, int> s_systemIndexByType = new();
        private static int s_nextSystemIndex;

        public static void Initialize() { }

        public static ulong ComputeStableTypeHash(Type type)
        {
            string name = type.AssemblyQualifiedName ?? type.FullName ?? type.Name;
            ulong hash = 14695981039346656037UL;
            for (int i = 0; i < name.Length; i++)
            {
                hash ^= name[i];
                hash *= 1099511628211UL;
            }
            return hash;
        }

        private static TypeInfo Register(Type type, Frent.Native.ComponentType ct)
        {
            ulong hash = ComputeStableTypeHash(type);
            s_typeByIndex[ct.TypeIndex] = type;
            s_indexByStableHash[hash] = ct.TypeIndex;
            TypeCategory cat = ct.IsBuffer ? TypeCategory.BufferData
                : ct.IsShared ? TypeCategory.ISharedComponentData
                : TypeCategory.ComponentData;
            int elemSize = ct.IsBuffer ? ct.ElementSize : ct.Size;
            int typeSize = ct.IsBuffer ? ct.Size : ct.Size;
            var info = new TypeInfo
            {
                TypeIndex = ct.TypeIndex,
                Category = cat,
                ElementSize = elemSize,
                AlignmentInBytes = ct.Alignment > 0 ? ct.Alignment : 1,
                BufferCapacity = ct.IsBuffer ? ct.BufferInlineCapacity : 0,
                TypeSize = typeSize,
                IsZeroSized = ct.Size == 0,
                EnableableType = ct.IsEnableable,
                IsCleanupComponent = ct.IsCleanup,
                StableTypeHash = hash
            };
            s_infoByIndex[ct.TypeIndex] = info;
            return info;
        }

        public static TypeIndex GetTypeIndex<T>() where T : unmanaged
        {
            Frent.Native.ComponentType ct = ComponentType<T>.Value;
            if (!s_infoByIndex.ContainsKey(ct.TypeIndex))
                Register(typeof(T), ct);
            return new TypeIndex { Value = ct.TypeIndex };
        }

        public static TypeIndex GetTypeIndex(Type type)
        {
            Frent.Native.ComponentType ct = Frent.Native.ComponentType.FromType(type);
            if (!s_infoByIndex.ContainsKey(ct.TypeIndex))
                Register(type, ct);
            return new TypeIndex { Value = ct.TypeIndex };
        }

        public static TypeInfo GetTypeInfo(TypeIndex typeIndex)
        {
            if (s_infoByIndex.TryGetValue(typeIndex.Value, out TypeInfo info))
                return info;
            var ct = Frent.Native.TypeRegistry.Get(typeIndex.Value);
            var type = ct.IsValid ? Frent.Native.ComponentType.GetManagedType(ct.TypeIndex) : null;
            if (type == null)
                throw new InvalidOperationException($"TypeIndex {typeIndex.Value} is not registered in TypeManager.");
            return Register(type, ct);
        }

        public static Type? GetType(TypeIndex typeIndex)
        {
            if (s_typeByIndex.TryGetValue(typeIndex.Value, out Type? type)) return type;
            var ct = Frent.Native.TypeRegistry.Get(typeIndex.Value);
            type = ct.IsValid ? Frent.Native.ComponentType.GetManagedType(ct.TypeIndex) : null;
            if (type != null) Register(type, ct);
            return type;
        }

        public static TypeIndex GetTypeIndexFromStableTypeHash(ulong stableTypeHash)
            => s_indexByStableHash.TryGetValue(stableTypeHash, out int idx) ? new TypeIndex { Value = idx } : TypeIndex.Null;

        public static SystemTypeIndex GetSystemTypeIndex<T>() where T : struct, ISystem
            => GetSystemTypeIndex(typeof(T));

        public static SystemTypeIndex GetSystemTypeIndex(Type type)
        {
            int idx = s_systemIndexByType.GetOrAdd(type, t =>
            {
                int next = System.Threading.Interlocked.Increment(ref s_nextSystemIndex);
                s_systemTypeByIndex[next] = t;
                return next;
            });
            return new SystemTypeIndex { Value = idx };
        }

        public static Type? GetSystemType(SystemTypeIndex index)
            => s_systemTypeByIndex.TryGetValue(index.Value, out Type? t) ? t : null;
    }
}
