# Runtime/Plugins

Put the precompiled `Frent.Native.dll` here. This package ships no copy of it.

Build it from the repository root for netstandard2.1, the only target Unity should load:

```sh
Frent.Unity/build-plugins.sh native              # Release
CONFIG=Debug Frent.Unity/build-plugins.sh native # with FRENT_NATIVE_CHECKS
Frent.Unity/build-plugins.sh clean               # removes the copied DLLs again
```

The script builds a temporary copy of `Frent.Native`, so no `bin/` or `obj/` folder lands in the core's folder. By hand:

```sh
dotnet build Frent.Native/Frent.Native.csproj -c Release -f netstandard2.1
cp Frent.Native/bin/Release/netstandard2.1/Frent.Native.dll Frent.Unity/com.frent.native/Runtime/Plugins/
```

- Use the netstandard2.1 build. The net8.0 and net10.0 builds take other code paths (`Unsafe.InitBlockUnaligned`, `Buffer.MemoryCopy`, `NativeMemory`) that Burst may reject or that pull in BCL externs.
- Release turns `FRENT_NATIVE_CHECKS` off. Use a Debug build (`CONFIG=Debug`) while you develop if you want the core's bounds and liveness checks inside jobs.
- `Frent.Native` has no package dependencies, so nothing else goes in this folder.
- Every asmdef in this package names the DLL in `precompiledReferences`, so its file name must stay `Frent.Native.dll`.
- Keep Unity's default plugin settings: Any Platform, Auto Reference on, Validate References on.
- Unity writes `Frent.Native.dll.meta` on first import. Commit it together with the DLL if you install the package from a Git URL, because an immutable install ignores files that have no `.meta`.
- After you replace the DLL, restart the Editor before you measure anything: Burst can keep running jobs it compiled from the old DLL.
