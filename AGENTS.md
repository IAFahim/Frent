# Frent / Frent.Native / com.frent.native

Start here: read `/home/i/GitHub/unity-cli-skill/skills/unity-cli-field-notes/SKILL.md` (pull with `git -C /home/i/GitHub/unity-cli-skill pull --ff-only` before any Unity work) and follow its owner rules, plus `unity-dots` and `unity-cli`.

## What this repository is

- `Frent/` — Upstream-compatible managed C# EC framework (archetype + sparse-set, components may hold managed references and behavior). Keep changes strictly isolated from `Frent.Native`.
- `Frent.Native/` — Unmanaged archetype ECS core targeting `netstandard2.1`, `net8.0`, and `net10.0` with zero package dependencies. Entities live in 16 KiB contiguous native chunks with 8-byte handles, change versions, enableable components, dynamic buffers, shared components, chunk components, cleanup components, prefabs, `LinkedEntityGroup`, blob assets, parallel command buffers, and Burst-safe main-thread APIs (`-p:FrentBurst=true`).
- `Frent.Native.Generator/` — Roslyn incremental source generator for `Frent.Native` (`IJobEntity`, `ForEach` vector kernels, Unity job registration, and Unity load-time component type registration).
- `Frent.Native.Entities/` + `Frent.Native.Entities.Generator/` — Modern unmanaged Unity 7 ECS API surface (`ISystem`, `IJobEntity`, `IJobChunk`, `SystemAPI.Query`, `EntityCommandBuffer`, `Unity.Collections`, `Unity.Mathematics`, `Unity.Burst.Intrinsics`, `Unity.Jobs`, `Unity.Transforms`, `.frentscene` loader) backed directly by `Frent.Native` chunks so one UPM package compiles unmodified against real Unity `7000.0.0b2` (`com.unity.entities` `7.0.0`, Burst `2.0.0`) and standalone `.NET 10`.
- `Frent.Unity/com.frent.native/` — UPM package for Unity 7 running `Frent.Native` jobs on Unity's Job System with Burst `2.0.0`, including precompiled `Runtime/Plugins/Frent.Native.dll` and `Runtime/Analyzers/Frent.Native.Generator.dll` (plus `.stamp` files), optional `Entities/` integration, and `Editor/Entities/FrentSceneExporter.cs` (`.frentscene` baked Scene / `SubScene` exporter).
- `Frent.Native.Entities.StudioCompat/` — Compiles unmodified Studio runtime libraries against `Frent.Native.Entities` on `.NET 10`.

## Hard rules

- **Newest Unity 7 editor only**; one Unity process at a time guarded by `/home/i/GitHub/_work/unity.lock` (`mkdir` + `trap 'rmdir ...' EXIT`). Never kill an Editor you did not start.
- **Zero code comments** in new or edited C# files (except required `///` XML docs in `Frent.Native` where `GenerateDocumentationFile` + `-warnaserror` enforces `CS1591`).
- **Zero warnings, zero errors** (`-warnaserror` on .NET builds; 0 `error CS`, 0 own-package warnings incl. `UAL0010`/`UAL0013`, 0 Burst errors in Unity 7).
- **No mutable statics** for gameplay/world state; state lives in worlds, singletons, or components.
- **Never hand-write Unity-serialized files** (`.unity`, `.prefab`, `.asset`, `.mat`, `.meta`). Let Unity generate them.
- **Never point a Unity `file:` dependency directly at `/home/i/GitHub/studio-new`** (Unity 7 writes `*.gen.csproj` into `file:` packages). Copy to scratch and delete afterwards.
- **Always rebuild & stamp plugins** after editing `Frent.Native/` or `Frent.Native.Generator/`: `bash Frent.Unity/build-plugins.sh native && bash Frent.Unity/build-plugins.sh --check native`.
- **Remotes**: push to `fork` (`IAFahim/Frent` -> `master`), never `origin` (`itsBuggingMe/Frent`), never `--force`.
- **Commits**: user-only author (`IAFahim`), no AI co-author lines.

## Verification commands

```sh
dotnet build Frent.Native/Frent.Native.csproj -c Release -warnaserror
dotnet build Frent.Native.Entities/Frent.Native.Entities.csproj -c Release -warnaserror
dotnet build Frent.Native.Entities.Generator/Frent.Native.Entities.Generator.csproj -c Release -warnaserror
bash Frent.Unity/build-plugins.sh --check native
dotnet test Frent.Native.Tests/Frent.Native.Tests.csproj -c Release
dotnet test Frent.Native.Tests/Frent.Native.Tests.csproj -c Debug
dotnet test Frent.Native.Generator.Tests/Frent.Native.Generator.Tests.csproj -c Release -warnaserror
dotnet test Frent.Native.Entities.Tests/Frent.Native.Entities.Tests.csproj -c Release -warnaserror
dotnet test Frent.Native.Entities.StudioCompat.Tests/StudioCompat.Tests.csproj -c Release
DOTNET_ROLL_FORWARD=Major dotnet test Frent.Native.Docs/Samples/Samples.csproj -c Release
DOTNET_ROLL_FORWARD=Major dotnet test Frent.Native.Docs/EntitiesSamples/EntitiesSamples.csproj -c Release
DOTNET_ROLL_FORWARD=Major dotnet run --project Frent.Native.Docs/UnitySamples/UnitySamples.csproj -c Release -p:UnityCollectionsChecks=true
DOTNET_ROLL_FORWARD=Major dotnet run --project Frent.Native.Docs/UnitySamples/UnitySamples.csproj -c Release -p:UnityCollectionsChecks=false
bash Frent.Unity/CompileCheck/build.sh compile
bash Frent.Unity/CompileCheck/build.sh smoke
dotnet build Frent/Frent.csproj -c Release -warnaserror -p:GeneratePackageOnBuild=false
dotnet test Frent.Tests/Frent.Tests.csproj -c Release
```
