# Runtime/Plugins

`Frent.Native.dll` is built from `Frent.Native` in this repository, and `Frent.Native.stamp` says from which sources. After a
change there, build it again from the repository root and commit both:

```sh
Frent.Unity/build-plugins.sh native              # Release, with the source generator in Runtime/Analyzers
Frent.Unity/build-plugins.sh --check native      # do the DLLs match the sources?
CONFIG=Debug Frent.Unity/build-plugins.sh native # with FRENT_NATIVE_CHECKS
Frent.Unity/build-plugins.sh clean               # removes the copied DLLs again
```

The script builds a temporary copy of `Frent.Native`, so no `bin/` or `obj/` folder lands in the core's folder.

- Use the netstandard2.1 build with `-p:FrentBurst=true`, as the script does. Without that property Burst code cannot read a
  component type, and jobs that do run as managed code. The net8.0 and net10.0 builds take other code paths (`Unsafe.InitBlockUnaligned`, `Buffer.MemoryCopy`, `NativeMemory`) that Burst may reject or that pull in BCL externs.
- Release turns `FRENT_NATIVE_CHECKS` off. Use a Debug build (`CONFIG=Debug`) while you develop if you want the core's bounds and liveness checks inside jobs.
- The DLL refers to `Unity.Burst`, which the Burst package brings. It has no other dependency, so nothing else goes in this
  folder. (`Frent.Native/Burst` is a stand-in to compile against. Never copy its `Unity.Burst.dll` here.)
- Every asmdef in this package names the DLL in `precompiledReferences`, so its file name must stay `Frent.Native.dll`.
- Keep Unity's default plugin settings: Any Platform, Auto Reference on, Validate References on.
- Every file here needs its `.meta` in Git too: a package installed from a Git URL cannot be changed, and Unity ignores files of it that have none.
- After you replace the DLL, restart the Editor before you measure anything: Burst can keep running jobs it compiled from the old DLL.
