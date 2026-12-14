# Runtime/Plugins

Put the precompiled `Frent.dll` here, with the netstandard2.1 dependencies it loads. This package ships no copy.

Build it from the repository root for netstandard2.1, the only target Unity should load, and copy the output with its
dependencies:

```sh
Frent.Unity/build-plugins.sh views   # dotnet publish of a temporary copy of Frent, then copies the DLLs listed below
Frent.Unity/build-plugins.sh clean   # removes the copied DLLs again
```

The script fails if the publish output gains or loses a DLL, so the list below and the script stay in step. By hand:

```sh
dotnet publish Frent/Frent.csproj -c Release -f netstandard2.1 -o /tmp/frent-ns21
cp /tmp/frent-ns21/*.dll Frent.Unity/com.frent.views/Runtime/Plugins/
```

On 2026-12-14 the publish folder holds `Frent.dll` and these dependencies (read from `Frent.deps.json`):
`CommunityToolkit.HighPerformance`, `Microsoft.Bcl.AsyncInterfaces`, `Microsoft.Bcl.HashCode`,
`System.Collections.Immutable`, `System.IO.Pipelines`, `System.Runtime.CompilerServices.Unsafe`,
`System.Text.Encodings.Web` and `System.Text.Json`.

- Unity already ships some of these (`System.Runtime.CompilerServices.Unsafe`, often `System.Collections.Immutable`
  through another package). If the Editor reports a duplicate assembly, delete that copy from this folder.
- Use the netstandard2.1 build. The net8.0 and later builds take other code paths (`NativeMemory`) and are not meant
  for Unity.
- Every asmdef in this package names `Frent.dll` in `precompiledReferences`, so its file name must stay `Frent.dll`.
- Keep Unity's default plugin settings: Any Platform, Auto Reference on, Validate References on.
- Unity writes a `.meta` per DLL on first import. Commit them together with the DLLs if you install the package from
  a Git URL, because an immutable install ignores files that have no `.meta`.
- After you replace the DLL, restart the Editor before you measure anything: Burst can keep running jobs it compiled
  from the old DLL.
