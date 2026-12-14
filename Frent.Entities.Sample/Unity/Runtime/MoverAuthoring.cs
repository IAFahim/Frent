using Unity.Entities;
using UnityEngine;

namespace Movement
{
    public sealed class MoverAuthoring : MonoBehaviour
    {
        public Vector3 Velocity = Vector3.right;

        sealed class MoverBaker : Baker<MoverAuthoring>
        {
            public override void Bake(MoverAuthoring authoring)
            {
                var entity = GetEntity(TransformUsageFlags.Dynamic);
                AddComponent(entity, new Velocity { Value = authoring.Velocity });
            }
        }
    }
}
