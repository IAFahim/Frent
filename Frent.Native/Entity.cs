using System;

namespace Frent.Native
{
    /// <summary>
    /// An 8-byte handle to an entity in a <see cref="NativeWorld"/>: a slot index plus a version that is bumped every time
    /// the slot is freed, so stale handles are detected. Version 0 is never a live version.
    /// Entities with a negative <see cref="Index"/> are deferred entities created by an <see cref="EntityCommandBuffer"/>;
    /// they are remapped to real entities during playback.
    /// </summary>
    public readonly struct Entity : IEquatable<Entity>
    {
        /// <summary>Slot in the world's entity table (negative for deferred command-buffer entities).</summary>
        public readonly int Index;

        /// <summary>Version of the slot this handle refers to. 0 is never live.</summary>
        public readonly int Version;

        /// <summary>Creates an entity handle from raw parts.</summary>
        public Entity(int index, int version)
        {
            Index = index;
            Version = version;
        }

        /// <summary>The null entity (index 0, version 0). Never refers to a live entity.</summary>
        public static Entity Null => default;

        /// <summary>True when this is <see cref="Null"/>.</summary>
        public bool IsNull => Index == 0 & Version == 0;

        /// <summary>True when this is a deferred entity created by an <see cref="EntityCommandBuffer"/> that has not been played back.</summary>
        public bool IsDeferred => Index < 0;

        /// <inheritdoc/>
        public bool Equals(Entity other) => Index == other.Index & Version == other.Version;

        /// <inheritdoc/>
        public override bool Equals(object? obj) => obj is Entity e && Equals(e);

        /// <inheritdoc/>
        public override int GetHashCode() => Index * 397 ^ Version;

        /// <summary>Equality by index and version.</summary>
        public static bool operator ==(Entity a, Entity b) => a.Equals(b);

        /// <summary>Inequality by index and version.</summary>
        public static bool operator !=(Entity a, Entity b) => !a.Equals(b);

        /// <inheritdoc/>
        public override string ToString() => IsDeferred ? $"Entity(deferred {-Index - 1})" : $"Entity({Index}:{Version})";
    }
}
