# [Frent](https://itsbuggingme.github.io/Frent/)

[![NuGet](https://img.shields.io/nuget/v/Frent.svg)](https://www.nuget.org/packages/Frent/) [![NuGet](https://img.shields.io/nuget/dt/Frent.svg)](https://www.nuget.org/packages/Frent/) ![GitHub commit activity (branch)](https://img.shields.io/github/commit-activity/m/itsBuggingMe/Frent/master) [![Help](https://img.shields.io/discord/1341196126291759188?label=help&color=5865F2&logo=discord)](https://discord.gg/TPWQQEvtg4) ![GitHub Repo stars](https://img.shields.io/github/stars/ItsBuggingMe/Frent)

A high-performance, low-memory, archetype-based **[EC](https://itsbuggingme.github.io/Frent/docs/ecf.html) framework/[ECS](https://github.com/SanderMertens/ecs-faq)** library for C#.

*Whaaaat?! Aren't there enough ECS libraries out there!*

While Frent's implementation is a hybrid archetype- and sparse-set-based ECS, that's not why Frent was made. Frent is primarily an **EC framework**—an Entity Component framework—that lets you use composition for code reuse rather than inheritance with minimal boilerplate. Write components that include behavior, lifetime management, and events while enjoying all the performance benefits of an ECS.

Want to write systems anyway? Frent also has a Systems API that lets you query entities in the style of an ECS.

> [!WARNING]
> Frent is still in beta and is not completely stable.

## Documentation

- **Frent:** the [docs site](https://itsbuggingme.github.io/Frent/index.html) and the [Interactive Demo](https://itsbuggingme.github.io/Frent/interactive-game.html).
- **Frent.Native**, the unmanaged ECS core with jobs and a Unity package: start at [docs/native](docs/native/index.md). The pages, in reading order:

<!-- native-doc-pages -->

**Start here**

- [Overview](docs/native/index.md): what Frent.Native is, when to use it, and its status
- [Installation](docs/native/installation.md): reference the library on .NET, or install the Unity package
- [Getting started](docs/native/getting-started.md): a world, entities, a query and a job, step by step
- [Core concepts](docs/native/concepts.md): archetypes, chunks, entity handles, versions, threads and limits

**Guides**

- [Components](docs/native/components.md): tags, enableable components, buffers, shared, chunk and cleanup components
- [Queries](docs/native/queries.md): building queries, typed queries, change filters, singletons and bulk changes
- [Jobs](docs/native/jobs.md): per-entity and per-chunk jobs, parallel and async jobs, lookups, the IJobEntity generator
- [Command buffers](docs/native/command-buffers.md): deferred structural changes from the main thread and from jobs
- [Systems](docs/native/systems.md): systems, the scheduler, groups, ordering and playback points
- [Job safety](docs/native/job-safety.md): the checks a Debug build makes, and what they miss
- [Prefabs and blob assets](docs/native/prefabs-and-blobs.md): prefabs, linked entity groups and read-only blob assets
- [Transforms](docs/native/transforms.md): the transform hierarchy and its math types
- [Saving and loading](docs/native/serialization.md): saving and loading a world or part of one

**Unity**

- [Unity](docs/native/unity.md): the com.frent.native package: scheduling, systems, Burst rules, Editor safety

**Reference**

- [Performance](docs/native/performance.md): measured numbers from the result files in the repository
- [Moving from Frent to Frent.Native](docs/native/migration.md): moving code from managed Frent to Frent.Native
- [Frent.Native API reference](docs/native/api-reference.md): every public type and member

<!-- /native-doc-pages -->
## Quick Example

```csharp
using System;
using Frent;
using Frent.Components;
using System.Numerics;

using World world = new World();
Entity entity = world.Create<Position, Velocity>(new(Vector2.Zero), new(Vector2.One));

// Call Update to run the update functions of your components.
world.Update();

// Position is (1, 1)
Console.WriteLine(entity.Get<Position>());

record struct Position(Vector2 Value);
record struct Velocity(Vector2 Delta) : IUpdate<Position>
{
    public void Update(ref Position position) => position.Value += Delta;
}
```

Wanna learn more? Dive into the [docs](https://itsbuggingme.github.io/Frent/index.html) or check out the [Interactive Demo](https://itsbuggingme.github.io/Frent/interactive-game.html)!

There are also samples for [MonoGame](https://github.com/itsBuggingMe/Frent/blob/master/Frent.Sample/Asteroids/AsteroidsGame.cs), [Unity](https://github.com/itsBuggingMe/Frent.Unity.Sample), and [Godot](https://github.com/itsBuggingMe/FrentGodotSample).

## Performance

Frent is a lot faster than most C# ECS implementations - [Benchmark](https://github.com/Doraku/Ecs.CSharp.Benchmark).

## Features
- [x]  Tiny entity struct the size of 8 bytes
- [x]  Up to 127 components per entity
- [x]  `struct` & `class` as components
- [x]  Pass in uniform data automatically, such as `deltaTime`
- [x]  AOT Compatible & Zero reflection
- [x]  Links (Entity relationships)
- [x]  Tags
- [x]  Events
- [x]  Command buffer
- [x]  Multithreading
- [x]  Seamless storage in sparse sets or archetypes
- [x]  Automatic structural change management
- [x]  Create entities anytime - no command buffer
- [x] `EntityMarshal` and `WorldMarshal` for even faster speeds!

## Contributing

Wanna help?

Report bugs, suggest APIs, and give general [feedback](https://github.com/itsBuggingMe/Frent/issues?q=is%3Aissue%20state%3Aopen%20label%3A%22open%20for%20feedback%22).
Just open an issue before starting a large feature.
