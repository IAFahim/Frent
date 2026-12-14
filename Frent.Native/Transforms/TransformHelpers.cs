using System;
using Frent.Native.Mathematics;

namespace Frent.Native.Transforms
{
    /// <summary>
    /// Helpers for moving entities in the transform hierarchy. The pure functions (<see cref="ComputeLocalTransform"/>)
    /// are job-callable; the <see cref="NativeWorld"/> overloads run on the main thread.
    /// </summary>
    public static unsafe class TransformHelpers
    {
        /// <summary>
        /// The world matrix of <paramref name="entity"/> computed now from the components, walking up the
        /// <see cref="Parent"/> chain: <c>world(parent) * TRS(LocalTransform) * PostTransformMatrix</c>; a root without
        /// LocalTransform contributes its <see cref="LocalToWorld"/>. Unlike reading LocalToWorld, the result includes
        /// edits made since the transform systems last ran. Throws for a dead entity, a dead parent or a cycle.
        /// </summary>
        public static float4x4 ComputeWorldMatrix(NativeWorld world, Entity entity)
        {
            ComponentType lt = ComponentType<LocalTransform>.Value, ptm = ComponentType<PostTransformMatrix>.Value;
            ComponentType parent = ComponentType<Parent>.Value, ltw = ComponentType<LocalToWorld>.Value;
            float4x4 result = float4x4.identity;   // accumulated: local(entity) * ... applied from the left by ancestors
            bool first = true;
            int limit = world.EntityCount + 1;
            for (Entity e = entity; ; )
            {
                if (!world.Exists(e)) throw new ArgumentException("The entity or one of its ancestors does not exist.", nameof(entity));
                if (--limit < 0) throw new InvalidOperationException("The Parent chain has a cycle.");
                var t = (LocalTransform*)world.GetComponentPtr(e, lt);
                var p = (Parent*)world.GetComponentPtr(e, parent);
                float4x4 local;
                if (t != null) local = t->ToMatrix();
                else if (p == null)
                {
                    var m = (LocalToWorld*)world.GetComponentPtr(e, ltw);
                    local = m != null ? m->Value : float4x4.identity;
                    result = first ? local : math.mul(local, result);
                    return result;
                }
                else local = float4x4.identity;
                var post = (PostTransformMatrix*)world.GetComponentPtr(e, ptm);
                if (post != null) local = math.mul(local, post->Value);
                result = first ? local : math.mul(local, result);
                first = false;
                if (p == null) return result;
                e = p->Value;
            }
        }

        /// <summary>
        /// The <see cref="LocalTransform"/> that puts an entity with world matrix <paramref name="worldMatrix"/> under a
        /// parent with world matrix <paramref name="parentWorld"/>: <c>FromMatrix(inverse(parentWorld) * worldMatrix)</c>.
        /// Exact when both matrices are rotation, uniform scale and translation; otherwise the nearest uniform-scale
        /// transform (see <see cref="LocalTransform.FromMatrix"/>). Job-callable.
        /// </summary>
        public static LocalTransform ComputeLocalTransform(in float4x4 worldMatrix, in float4x4 parentWorld)
            => LocalTransform.FromMatrix(math.mul(math.inverse(parentWorld), worldMatrix));

        /// <summary>
        /// <see cref="ComputeLocalTransform(in float4x4, in float4x4)"/> for an entity that also has a
        /// <see cref="PostTransformMatrix"/> (kept as it is): <c>FromMatrix(inverse(parentWorld) * worldMatrix * inverse(postTransform))</c>.
        /// </summary>
        public static LocalTransform ComputeLocalTransform(in float4x4 worldMatrix, in float4x4 parentWorld, in float4x4 postTransform)
            => LocalTransform.FromMatrix(math.mul(math.mul(math.inverse(parentWorld), worldMatrix), math.inverse(postTransform)));

        /// <summary>
        /// Main thread: makes <paramref name="child"/> a child of <paramref name="newParent"/> (or a root, for
        /// <see cref="Entity.Null"/>) without moving it in the world: its <see cref="LocalTransform"/> is set from its
        /// current world matrix and the new parent's (both computed now with <see cref="ComputeWorldMatrix"/>, so edits made
        /// since the transform systems ran count), and its <see cref="Parent"/> is added, set or removed. Its
        /// PostTransformMatrix is kept. The <see cref="ParentSystem"/> updates the Child buffers on its next run. A child
        /// without LocalTransform only gets its Parent changed. Throws when <paramref name="newParent"/> is the child, one of
        /// its descendants, dead or pending cleanup.
        /// </summary>
        public static void SetParentKeepWorld(NativeWorld world, Entity child, Entity newParent)
        {
            if (!world.Exists(child)) throw new ArgumentException("The child does not exist.", nameof(child));
            if (!newParent.IsNull)
            {
                if (!world.Exists(newParent) || world.HasComponent<CleanupEntity>(newParent))
                    throw new ArgumentException("The new parent does not exist.", nameof(newParent));
                ComponentType parentType = ComponentType<Parent>.Value;
                int limit = world.EntityCount + 1;
                for (Entity x = newParent; ; )
                {
                    if (x == child) throw new InvalidOperationException("The new parent is the child or one of its descendants.");
                    var p = (Parent*)world.GetComponentPtr(x, parentType);
                    if (p == null || !world.Exists(p->Value) || --limit < 0) break;
                    x = p->Value;
                }
            }
            var lt = (LocalTransform*)world.GetComponentPtr(child, ComponentType<LocalTransform>.Value);
            if (lt != null)
            {
                float4x4 mine = ComputeWorldMatrix(world, child);
                float4x4 parentWorld = newParent.IsNull ? float4x4.identity : ComputeWorldMatrix(world, newParent);
                var post = (PostTransformMatrix*)world.GetComponentPtr(child, ComponentType<PostTransformMatrix>.Value);
                LocalTransform local = post != null
                    ? ComputeLocalTransform(mine, parentWorld, post->Value)
                    : ComputeLocalTransform(mine, parentWorld);
                world.SetComponent(child, local);
            }
            if (newParent.IsNull) world.RemoveComponent<Parent>(child);
            else if (world.HasComponent<Parent>(child)) world.SetComponent(child, new Parent { Value = newParent });
            else world.AddComponent(child, new Parent { Value = newParent });
        }
    }
}
