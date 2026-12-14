using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
#if FRENT_ENTITIES
using Unity.Mathematics;

namespace Unity.Transforms
#else
using Frent.Native.Mathematics;

namespace Frent.Native.Transforms
#endif
{
    /// <summary>
    /// Position, rotation and uniform scale of an entity relative to its <see cref="Parent"/> (or to the world when it has
    /// none). 32 bytes: Position (12), Scale (4), Rotation (16). The local matrix is <c>TRS(Position, Rotation, Scale)</c>,
    /// optionally followed by a <see cref="PostTransformMatrix"/>. Unity's LocalTransform has the same three fields; convert
    /// field by field.
    /// </summary>
    [StructLayout(LayoutKind.Sequential)]
    public struct LocalTransform
#if FRENT_ENTITIES
        : Unity.Entities.IComponentData
#endif
    {
        /// <summary>Translation.</summary>
        public float3 Position;
        /// <summary>Uniform scale.</summary>
        public float Scale;
        /// <summary>Rotation (unit quaternion).</summary>
        public quaternion Rotation;

        /// <summary>No translation, no rotation, scale 1.</summary>
        public static LocalTransform Identity => new LocalTransform { Position = default, Scale = 1f, Rotation = quaternion.identity };

        /// <summary>A transform with only a translation.</summary>
        public static LocalTransform FromPosition(float3 position) => new LocalTransform { Position = position, Scale = 1f, Rotation = quaternion.identity };
        /// <summary>A transform with only a translation.</summary>
        public static LocalTransform FromPosition(float x, float y, float z) => FromPosition(new float3(x, y, z));
        /// <summary>A transform with only a rotation.</summary>
        public static LocalTransform FromRotation(quaternion rotation) => new LocalTransform { Scale = 1f, Rotation = rotation };
        /// <summary>A transform with only a uniform scale.</summary>
        public static LocalTransform FromScale(float scale) => new LocalTransform { Scale = scale, Rotation = quaternion.identity };
        /// <summary>A transform with a translation and a rotation.</summary>
        public static LocalTransform FromPositionRotation(float3 position, quaternion rotation)
            => new LocalTransform { Position = position, Scale = 1f, Rotation = rotation };
        /// <summary>A transform with a translation, a rotation and a uniform scale.</summary>
        public static LocalTransform FromPositionRotationScale(float3 position, quaternion rotation, float scale)
            => new LocalTransform { Position = position, Scale = scale, Rotation = rotation };

        /// <summary>
        /// Decomposes an affine matrix whose 3x3 part is a rotation times a uniform scale. For a matrix with non-uniform
        /// scale or shear the result is an approximation (scale = length of the first column).
        /// </summary>
        public static LocalTransform FromMatrix(in float4x4 m)
        {
            float s = math.length(m.c0.xyz);
            float inv = s > 0f ? 1f / s : 0f;
            var r = new float3x3(m.c0.xyz * inv, m.c1.xyz * inv, m.c2.xyz * inv);
            return new LocalTransform { Position = m.c3.xyz, Scale = s, Rotation = new quaternion(r) };
        }

        /// <summary>The local matrix <c>TRS(Position, Rotation, Scale)</c>.</summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public readonly float4x4 ToMatrix() => float4x4.TRS(Position, Rotation, Scale);

        /// <summary>The inverse of <see cref="ToMatrix"/>.</summary>
        public readonly float4x4 ToInverseMatrix() => Inverse().ToMatrix();

        /// <summary>The inverse transform (exact: uniform scale composes without shear).</summary>
        public readonly LocalTransform Inverse()
        {
            quaternion inv = math.conjugate(Rotation);
            float invScale = 1f / Scale;
            return new LocalTransform { Position = math.rotate(inv, -Position) * invScale, Scale = invScale, Rotation = inv };
        }

        /// <summary>Transforms a point from this space to the parent space.</summary>
        public readonly float3 TransformPoint(float3 point) => Position + math.rotate(Rotation, point) * Scale;
        /// <summary>Transforms a point from the parent space to this space.</summary>
        public readonly float3 InverseTransformPoint(float3 point) => math.rotate(math.conjugate(Rotation), point - Position) / Scale;
        /// <summary>Rotates a direction from this space to the parent space (no scale).</summary>
        public readonly float3 TransformDirection(float3 direction) => math.rotate(Rotation, direction);
        /// <summary>Rotates a direction from the parent space to this space (no scale).</summary>
        public readonly float3 InverseTransformDirection(float3 direction) => math.rotate(math.conjugate(Rotation), direction);
        /// <summary>Rotates a rotation from this space to the parent space.</summary>
        public readonly quaternion TransformRotation(quaternion rotation) => math.mul(Rotation, rotation);
        /// <summary>
        /// Composes this transform with a child transform: the child's transform in this transform's parent space
        /// (<c>this.ToMatrix() * child.ToMatrix()</c>).
        /// </summary>
        public readonly LocalTransform TransformTransform(in LocalTransform child) => new LocalTransform
        {
            Position = TransformPoint(child.Position),
            Scale = Scale * child.Scale,
            Rotation = math.mul(Rotation, child.Rotation),
        };

        /// <summary>A copy with another position.</summary>
        public readonly LocalTransform WithPosition(float3 position) { var t = this; t.Position = position; return t; }
        /// <summary>A copy with another rotation.</summary>
        public readonly LocalTransform WithRotation(quaternion rotation) { var t = this; t.Rotation = rotation; return t; }
        /// <summary>A copy with another scale.</summary>
        public readonly LocalTransform WithScale(float scale) { var t = this; t.Scale = scale; return t; }
        /// <summary>A copy moved by <paramref name="translation"/> (in the parent space).</summary>
        public readonly LocalTransform Translate(float3 translation) { var t = this; t.Position += translation; return t; }
        /// <summary>A copy rotated by <paramref name="rotation"/> (applied after the current rotation, in the parent space).</summary>
        public readonly LocalTransform Rotate(quaternion rotation) { var t = this; t.Rotation = math.mul(rotation, Rotation); return t; }
        /// <summary>A copy whose scale is multiplied by <paramref name="scale"/>.</summary>
        public readonly LocalTransform ApplyScale(float scale) { var t = this; t.Scale *= scale; return t; }

        /// <summary>The local x axis in the parent space (unit length).</summary>
        public readonly float3 Right() => math.rotate(Rotation, new float3(1f, 0f, 0f));
        /// <summary>The local y axis in the parent space (unit length).</summary>
        public readonly float3 Up() => math.rotate(Rotation, new float3(0f, 1f, 0f));
        /// <summary>The local z axis in the parent space (unit length).</summary>
        public readonly float3 Forward() => math.rotate(Rotation, new float3(0f, 0f, 1f));

        /// <inheritdoc/>
        public override readonly string ToString() => $"LocalTransform(Position {Position}, Rotation {Rotation}, Scale {Scale})";
    }

#if !FRENT_ENTITIES
    /// <summary>
    /// An extra matrix applied after <see cref="LocalTransform"/>: the entity's local matrix is
    /// <c>LocalTransform.ToMatrix() * PostTransformMatrix.Value</c>. Use it for non-uniform scale (or shear). It is part of
    /// the entity's <see cref="LocalToWorld"/> and therefore also affects its children.
    /// </summary>
    [StructLayout(LayoutKind.Sequential)]
    public struct PostTransformMatrix
    {
        /// <summary>The matrix.</summary>
        public float4x4 Value;

        /// <summary>A non-uniform scale.</summary>
        public static PostTransformMatrix Scale(float3 scale) => new PostTransformMatrix { Value = float4x4.Scale(scale) };
    }

    /// <summary>
    /// The entity's world matrix, written by the <see cref="LocalToWorldSystem"/>: <c>LocalToWorld(parent) *
    /// LocalTransform.ToMatrix() * PostTransformMatrix</c> (missing parts count as identity). An entity without
    /// <see cref="LocalTransform"/> and without <see cref="Parent"/> keeps whatever its owner writes here (call
    /// <see cref="ChunkView.MarkChanged"/> or use <see cref="NativeWorld.SetComponent{T}(Entity, in T)"/> so its children see the change).
    /// </summary>
    [StructLayout(LayoutKind.Sequential)]
    public struct LocalToWorld
    {
        /// <summary>The world matrix.</summary>
        public float4x4 Value;

        /// <summary>World position (translation column).</summary>
        public readonly float3 Position => Value.c3.xyz;
        /// <summary>The local x axis in world space (scaled).</summary>
        public readonly float3 Right => Value.c0.xyz;
        /// <summary>The local y axis in world space (scaled).</summary>
        public readonly float3 Up => Value.c1.xyz;
        /// <summary>The local z axis in world space (scaled).</summary>
        public readonly float3 Forward => Value.c2.xyz;
        /// <summary>World rotation (from the normalized axes; meaningful when the matrix has no shear).</summary>
        public readonly quaternion Rotation
            => new quaternion(new float3x3(math.normalize(Value.c0.xyz), math.normalize(Value.c1.xyz), math.normalize(Value.c2.xyz)));
    }

    /// <summary>
    /// Opt-in tag for entities that do not move. The <see cref="LocalToWorldSystem"/> computes the LocalToWorld of a
    /// static entity when it first sees it and afterwards only when the entity's own chunk changes (its LocalTransform,
    /// PostTransformMatrix, Parent or Static column, for example after an edit, a reparent or a move to another chunk):
    /// a moving ancestor does not move it, and the walk skips its subtree unless something below changed. Its own
    /// children follow it as usual. Put it on level geometry and other fixed parts of a hierarchy, ideally on whole
    /// subtrees. A static root behaves like any root (recomputed when its own LocalTransform or PostTransformMatrix
    /// changes). Remove the tag (or edit the entity) to have it follow its parent again.
    /// </summary>
    public struct Static
    {
    }

    /// <summary>
    /// Makes the entity a child of <see cref="Value"/>. Add, set or remove it freely; the <see cref="ParentSystem"/> keeps
    /// the parents' <see cref="Child"/> buffers in step on its next update. The parent needs a <see cref="LocalToWorld"/>
    /// for the child's world matrix to be computed.
    /// </summary>
    [StructLayout(LayoutKind.Sequential)]
    public struct Parent
    {
        /// <summary>The parent entity.</summary>
        public Entity Value;
    }

    /// <summary>
    /// One child of the entity. The <see cref="ParentSystem"/> owns this buffer: it adds the buffer to an entity when the
    /// first child names it as <see cref="Parent"/>, keeps the children in the order they were attached, and removes the
    /// buffer when the last child leaves. Read it; do not write it. It is a cleanup buffer (<see cref="ICleanupComponent"/>):
    /// a destroyed parent keeps it until the ParentSystem has orphaned its children, which then frees the parent.
    /// </summary>
    [InternalBufferCapacity(8)]
    [StructLayout(LayoutKind.Sequential)]
    public struct Child : IBufferElementData, ICleanupComponent
    {
        /// <summary>The child entity.</summary>
        public Entity Value;
    }

    /// <summary>
    /// Bookkeeping of the <see cref="ParentSystem"/>: the parent whose <see cref="Child"/> buffer lists this entity. The
    /// system adds, updates and removes it; do not add, write or remove it yourself. It also records the entity it was
    /// written for, so a copy made by instantiating an entity (which copies every component) is recognized as not yet
    /// registered with its parent. It is a cleanup component (<see cref="ICleanupComponent"/>): a destroyed child keeps
    /// it until the ParentSystem has removed the child from its parent's buffer, which then frees the child.
    /// </summary>
    [StructLayout(LayoutKind.Sequential)]
    public struct PreviousParent : ICleanupComponent
    {
        /// <summary>The parent the entity is registered with.</summary>
        public Entity Value;
        internal int SelfIndex;   // the entity this was written for (plain ints, so instantiation never remaps them)
        internal int SelfVersion;

        internal readonly bool IsFor(Entity e) => SelfIndex == e.Index & SelfVersion == e.Version;

        internal PreviousParent(Entity parent, Entity self)
        {
            Value = parent;
            SelfIndex = self.Index;
            SelfVersion = self.Version;
        }
    }
#endif
}
