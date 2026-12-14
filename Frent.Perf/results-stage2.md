# Frent.Perf: native entity table (stage 2)

Measured 2026-12-14 on the shared 4-vCPU Xeon VM (.NET 10), with other agents running. Three runs of each build,
interleaved (master, branch before, branch after, master, ...), all from prebuilt binaries. "median" is the median of
the three per-run medians, "min" the lowest per-run minimum. Run-to-run noise on this VM is 20-50% on the medians of
the random-access and structural rows, so treat differences under about 1.3x as ties; the min columns are steadier.

- master: `f7ded64`
- before: `4e49321` (wave 2: native columns and rows, managed `EntityLocation` table)
- after: this branch (native, paged `EntityLocation` table; see below)

| Scenario | master median | before median | after median | master min | before min | after min |
|---|---:|---:|---:|---:|---:|---:|
| Create 2 comp (ns/entity) | 70.4 | 74.0 | 39.0 | 55.7 | 57.8 | 31.9 |
| Create 3 comp | 57.9 | 80.5 | 50.7 | 52.0 | 67.7 | 47.9 |
| Iterate, reference loop (not Frent) | 3.25 | 3.26 | 1.72 | 2.90 | 2.82 | 1.33 |
| Iterate, Inline | 3.28 | 3.20 | 1.41 | 2.91 | 2.90 | 1.22 |
| Iterate, chunks (spans) | 3.16 | 3.42 | 1.85 | 2.75 | 2.81 | 1.35 |
| Iterate, world.Update() | 3.35 | 3.59 | 1.51 | 2.50 | 2.99 | 1.23 |
| Get, sequential (ns/op) | 7.26 | 8.00 | 8.52 | 6.32 | 6.46 | 7.80 |
| Get, shuffled | 32.0 | 35.5 | 40.5 | 24.7 | 27.0 | 25.6 |
| Has, shuffled | 15.1 | 12.5 | 13.4 | 9.5 | 10.1 | 10.8 |
| Add (archetype move) | 34.5 | 30.2 | 29.9 | 27.4 | 27.4 | 27.9 |
| Remove (archetype move) | 32.4 | 32.9 | 33.8 | 30.4 | 29.6 | 30.7 |
| Add+Remove pair | 84.8 | 49.9 | 74.0 | 55.6 | 46.2 | 48.9 |
| Destroy | 18.1 | 16.9 | 19.2 | 16.5 | 16.0 | 17.5 |

Three earlier interleaved sets (same method, intermediate builds of this branch) put the "after" Get-shuffled median
at 34.3, 36.9 and 57.4 ns and the Add+Remove pair at 54.5, 51.8 and 50.0 ns, so those two medians above are noise.
A focused Get/Has loop (4 interleaved runs, 40 iterations each) gave, as median / min in ns: Get sequential
7.6 / 6.5 (master), 8.1 / 6.5 (before), 8.3 / 7.0 (after); Get shuffled 34.9 / 25.1, 55.9 / 24.9, 42.7 / 28.7;
Has shuffled 12.7 / 10.0, 17.7 / 10.0, 16.3 / 10.8.

The iteration rows, including the plain-array reference loop that does not touch Frent, are about twice as fast in
the "after" process. The likely cause is the harness's full blocking GC before every iteration: with the managed
table the GC walks 1M archetype references (16 MB) and evicts the component data from cache; with nothing to scan it
does not. Treat this as a property of the harness and the process, not of Frent's iteration code, which did not change.

| Memory, 1M entities (B/entity) | master GC live | before GC live | after GC live | master RssAnon | before RssAnon | after RssAnon |
|---|---:|---:|---:|---:|---:|---:|
| 2 components (24 B payload) | 48.2 | 16.8 | 0.0 | 62.3 | 72.8 | 44.3 |
| 3 components (40 B payload) | 65.0 | 16.8 | 0.0 | 95.1 | 88.7 | 60.3 |
| 2 components, N = 1.1M | 87.7 | 30.5 | 0.0 | 103.8 | 87.1 | 49.1 |
| 3 components, N = 1.1M | 118.2 | 30.5 | 0.0 | 156.1 | 116.7 | 65.3 |

The 1.1M rows use the same child process (`--mem-child mem2|mem3 1100000`); 1.1M is just past a power of two, the
worst case for doubling growth.

## What changed

- `EntityLocation` is 12 blittable bytes: archetype registry slot, row, flags, version. The world's table of them
  (`NativeEntityTable`) is in native memory, in 1024-entry pages (12 KB) that never move, under a small page
  directory. A `ref EntityLocation` therefore stays valid across entity creation (with the managed table it pointed
  into a stale copy after a resize), growth never copies locations, and slack is under one page.
- `ArchetypeRegistry` gives every archetype of a live world a process-wide slot. Frent code maps slot -> archetype
  (plus its component index table and columns, so `Get`/`Has` need no extra dependent load); unmanaged code maps
  slot -> `ArchetypeHeader*` through a native paged directory whose addresses never change. Slots are released when
  the world is disposed.
- A world-id -> page directory table lets `Entity.Get`/`Has` reach the location without loading the `World` object.
- `NativeEntityLookup` reads the live table: O(1) to create, no allocation, valid across frames and structural
  changes, `IsValid()` false once the world is disposed.
- Column and entity-row growth no longer zero the new tail.

## Why the 2-component RSS was above master, and what fixed it

Before this change, at 1M entities with 2 components: RssAnon 72.8 B/entity = GC committed 33.6 + native 39.2.
The GC part was the managed 16-byte location table (16.8 B live) plus as much again of committed but free GC heap
left behind by its doubling resizes. The native part was 32 B of columns and rows per entity, at a capacity of
2^20 rows (4.9% slack), all of it touched because every resize zeroed the new tail.

After: the GC part is gone (0.1 B), the location table costs 12.6 B (12 B rounded up to whole pages) and columns plus
rows cost about 31.6 B, the rows actually written. Columns still double (cheap creates, at most log2(N) copies);
instead of a 1.5x policy, growth no longer writes to the new capacity, so on allocators that map large blocks on
demand (glibc's mmap path here) unused capacity is not resident. That is why the 1.1M rows, just past a doubling,
stay near the 1M figures (49 B vs master's 104 B).
