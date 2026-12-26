# Installation

<!-- on-this-page -->
**On this page:**

- [.NET](#net)
- [Unity](#unity)
<!-- /on-this-page -->

Frent.Native is not published as a NuGet package yet. Use it from a clone of the repository, on the `unmanaged-core`
branch.

## .NET

Reference the project from yours:

```xml
<ItemGroup>
  <ProjectReference Include="path/to/Frent/Frent.Native/Frent.Native.csproj" />
</ItemGroup>
```

Or build a local package with `dotnet pack Frent.Native -c Release` and add the folder that holds the `.nupkg` as a
package source.

- **Target frameworks:** `netstandard2.1`, `net8.0` and `net10.0`. No package dependencies.
- **Unsafe code:** chunk jobs and some samples use pointers. Set `<AllowUnsafeBlocks>true</AllowUnsafeBlocks>` in a
  project that writes `IChunkJob`s or reads `ChunkView` columns.
- **Namespaces:** `Frent.Native` for the core, `Frent.Native.Transforms` and `Frent.Native.Mathematics` for the
  transform hierarchy.

### Debug and Release builds of the library

The checks are compiled into Frent.Native itself, so they follow the configuration Frent.Native is built in, not yours.

| Build | Defines | What you get |
|---|---|---|
| Debug | `FRENT_NATIVE_CHECKS`, `FRENT_SAFETY` | index, entity liveness and read-only checks, and job conflict detection ([Job safety](job-safety.md)) |
| Release | none | no checks, no branches for them on hot paths |

`JobSafety.Enabled` tells you at run time which one you have. Develop against Debug and ship Release.

### The source generator

`Frent.Native.Generator` makes the loops of your `IForEach` jobs [up to several times as fast](performance.md#foreach-loops)
in Release builds, without a change to the jobs, and writes the chunk loop for `partial struct X : IJobEntity`
([Jobs](jobs.md#generated-per-entity-jobs)). Everything except `IJobEntity` works without it. Add it as an analyzer:

```xml
<ItemGroup>
  <ProjectReference Include="path/to/Frent/Frent.Native.Generator/Frent.Native.Generator.csproj"
                    OutputItemType="Analyzer" ReferenceOutputAssembly="false" />
</ItemGroup>
```

It targets `netstandard2.0` and Microsoft.CodeAnalysis 4.3.0. The assembly that declares the jobs needs
`AllowUnsafeBlocks` and C# 9 or newer; without them `IForEach` jobs keep their plain loop, and an `IJobEntity` job gets
the error FNJE015.

## Unity

The package `com.frent.native` lives in `Frent.Unity/com.frent.native`. It needs Unity 7. The Package Manager brings the
Burst, Collections and Mathematics packages it uses; the Entities package is optional.

1. Build Frent.Native and its source generator into the package:

   ```sh
   Frent.Unity/build-plugins.sh native
   ```

   `CONFIG=Debug` builds Frent.Native with its own bounds and liveness checks inside jobs. Only the `netstandard2.1`
   build goes to Unity.

2. Add the package to your project's `Packages/manifest.json` as a local path:

   ```json
   {
     "dependencies": {
       "com.frent.native": "file:/absolute/path/to/Frent/Frent.Unity/com.frent.native"
     },
     "testables": [ "com.frent.native" ]
   }
   ```

   `testables` makes the package's tests show up in the Test Runner (the project needs `com.unity.test-framework`).

3. An assembly definition of yours that uses Frent references `Frent.Native.Unity`, `Unity.Burst`, `Unity.Collections` and
   `Unity.Mathematics`, turns on *Allow 'unsafe' code*, and, if it overrides its references, lists `Frent.Native.dll`.
   With Entities, add `Frent.Native.Unity.Entities`. Scripts without an assembly definition see the package by themselves
   and need *Allow 'unsafe' code* in the Player settings.

A Git URL does not work yet, because the DLLs are not in the repository.

`Frent.Unity/com.frent.views` is a different package, for Burst jobs over a managed Frent `World`. You do not need it
for Frent.Native.

<!-- pager -->

---

Previous: [Overview](index.md) · [All pages](index.md) · Next: [Getting started](getting-started.md)
