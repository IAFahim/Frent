# Frent.AotTests: running the test suites the way Unity's player builds run them

Unity ships games through IL2CPP (and Mono on a few targets), to x64, ARM64, 32-bit ARM and single-threaded
WebAssembly. None of that runs in `dotnet test`. This project builds an NUnit suite (Frent.Native.Tests by default)
into a stand-alone program for those targets and runs it with a small NUnit-compatible runner (`AotRunner.cs`).

| Target | Stands in for | Build | Run |
|---|---|---|---|
| NativeAOT x64 | IL2CPP on desktop and consoles: no runtime code generation, trimming, only generic instantiations seen at build time | `dotnet publish Frent.AotTests -c Release -r linux-x64 -o out/x64` | `out/x64/Frent.Native.Tests` |
| NativeAOT ARM64 | IL2CPP on phones, Apple silicon, Switch | add `-r linux-arm64 -p:CppCompilerAndLinker=clang -p:ObjCopyName=llvm-objcopy` | `qemu-aarch64-static -L /usr/aarch64-linux-gnu ./Frent.Native.Tests` |
| NativeAOT 32-bit ARM | IL2CPP on older Android (ARMv7): 4-byte pointers | `-r linux-arm` (same clang options) | `qemu-arm-static -L /usr/arm-linux-gnueabihf ./Frent.Native.Tests` |
| browser-wasm | Unity WebGL without threads: 32-bit, one thread, Mono | `dotnet build Frent.AotTests -c Release -p:Wasm=true` (needs `dotnet workload install wasm-tools`) | `node Frent.AotTests/bin/Native/Release/net10.0/browser-wasm/AppBundle/main.mjs` |

`-c Debug` builds with `FRENT_SAFETY` (job safety checks). `-p:Suite=Managed` builds Frent.Tests instead.

Cross builds on Ubuntu need `clang lld llvm qemu-user-static gcc-aarch64-linux-gnu gcc-arm-linux-gnueabihf`; for 32-bit
ARM clang looks for `armv7-linux-gnueabihf-ld.bfd`, so link it to `arm-linux-gnueabihf-ld.bfd`. The plain (JIT) runtime
for 32-bit ARM crashes inside qemu on exception handling, which is why that row uses NativeAOT.

Runner options (arguments, or `AOT_TESTS_*` environment variables): a name filter as the first plain argument,
`--verbose=1`, `--trace=1` (print each test before it runs), `--after=<test>` (resume after a test that crashed the
process), `--skip=<test>|<test>`.

## What these runs found (and fixed)

- Component registration used `MakeGenericType` / `MakeGenericMethod`, so under ahead-of-time compilers no component
  type could be registered. Layouts now come from `ComponentType<T>` itself and a per-type ops table.
- Job safety checks reflected into Frent's own private fields, which AOT compilers do not keep; they use small internal
  interfaces now.
- Without threads (WebAssembly), scheduled jobs waited for thread-pool threads that never ran. `NativeJobs.IsMultithreaded`
  is probed once; when false, jobs run on the scheduling thread as soon as their dependencies are done, systems scheduled
  with `SystemScheduler.Schedule` run at once, and parallel loops use one thread. `NativeJobs.UseSingleThread()` forces it.
- On 32-bit, serialization wrote blob references back as 8 bytes and wiped the next field of the component.
- Shared component values were compared and hashed with their padding bytes. Compilers that keep struct fields in
  registers leave padding as junk (seen on 32-bit ARM), so equal values could split into two groups. Padding is now
  ignored for types whose fields can be read.
- `NativeAllocator.Default` on netstandard2.1 (the build Unity uses) passes static methods to native code; IL2CPP needs
  them marked `[MonoPInvokeCallback]`.

## What only Unity can confirm

- IL2CPP itself (these runs use NativeAOT as the nearest stand-in), Burst-compiled jobs, and the Unity package's own
  allocator and job integration.
- Nested user structs inside components are read through reflection (entity and blob field offsets, serialization
  layout hash, padding). NativeAOT needs them listed in `rd.xml`; IL2CPP keeps field metadata, but stripping
  (`Managed Stripping Level` High) may need a `link.xml` entry for those types.
- `ComponentType.FromType(Type)` for a type never used as `ComponentType<T>` needs runtime generic instantiation: IL2CPP
  supports that from Unity 2022.1 (full generic sharing); older versions get a clear exception.
- Whether a Unity WebGL build with threads enabled reports threads as usable (the probe starts one thread and waits up to
  two seconds for it to run).
- 32-bit ARM devices that fault on unaligned 8-byte loads: a few hashing loops read 8 bytes at a time from byte buffers.
  qemu does not fault on these, so only a device can tell.
