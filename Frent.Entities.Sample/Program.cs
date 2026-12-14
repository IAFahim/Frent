using System;
using Movement;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Transforms;

using var world = new World("Server");
world.AddSystemsFrom<Velocity>();

var entities = world.EntityManager;
var mover = entities.CreateEntity();
entities.AddComponentData(mover, LocalTransform.Identity);
entities.AddComponentData(mover, new Velocity { Value = new float3(4, 0, 0) });

world.Update(0.25f);
Console.WriteLine(entities.GetComponentData<LocalTransform>(mover).Position.x);
