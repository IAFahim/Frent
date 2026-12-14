# Frent.Native.Docs

Code behind the Frent.Native pages in `docs/native`. Every C# block on those pages is copied from a `#region` in one of
these projects, and the projects build and run.

| Project | What it holds | Run it |
|---|---|---|
| `Samples` | the Frent.Native samples, plus `DocSnippetTests`, which checks that every block on the pages equals its region | `dotnet test Frent.Native.Docs/Samples` |
| `ManagedSamples` | the managed Frent side of the migration guide | `dotnet test Frent.Native.Docs/ManagedSamples` |
| `UnitySamples` | the `com.frent.native` samples, run on .NET against the Unity fakes of `Frent.Unity/CompileCheck/Smoke` | `dotnet run -c Release --project Frent.Native.Docs/UnitySamples -p:UnityCollectionsChecks=true` (and `=false`) |
| `ApiReference` | writes `docs/native/api-reference.md` from the public types and XML doc comments | `dotnet run -c Release --project Frent.Native.Docs/ApiReference -- docs/native/api-reference.md` |

A page marks each block with `<!-- snippet: File.cs#region -->`; the path is relative to `Samples`. After changing a
sample, refresh the pages with

```sh
FRENT_DOCS_UPDATE=1 dotnet test Frent.Native.Docs/Samples
```

`UnitySamples` targets `net8.0`; on a machine with only a newer runtime, set `DOTNET_ROLL_FORWARD=Major`.
