# Frent.Perf: master vs unmanaged-core after wave 2

Measured 2026-12-14 on a 4-vCPU Xeon VM (.NET 10), machine otherwise idle. Three runs of each, interleaved
(master, branch, master, branch, ...). "median" is the median of the three per-run medians, "min" the lowest
per-run minimum. Run-to-run noise on this VM is 20-40% on the medians, so treat differences under about 1.3x as ties.

| Scenario | master median | branch median | master min | branch min |
|---|---:|---:|---:|---:|
| Create 2 comp (ns/entity) | 74.1 | 69.9 | 51.4 | 54.7 |
| Create 3 comp | 60.9 | 71.1 | 54.2 | 64.5 |
| Iterate, Inline | 3.70 | 3.65 | 2.91 | 2.98 |
| Iterate, chunks (spans) | 4.05 | 4.06 | 2.69 | 2.93 |
| Iterate, world.Update() | 4.07 | 4.10 | 2.95 | 2.96 |
| Get, sequential (ns/op) | 7.25 | 8.44 | 6.54 | 7.22 |
| Get, shuffled | 49.9 | 50.1 | 26.1 | 29.3 |
| Has, shuffled | 17.7 | 18.0 | 10.7 | 9.0 |
| Add (archetype move) | 37.2 | 42.5 | 28.1 | 27.0 |
| Remove (archetype move) | 41.5 | 38.9 | 29.1 | 30.0 |
| Add+Remove pair | 87.8 | 49.7 | 54.5 | 46.6 |
| Destroy | 19.9 | 19.4 | 16.0 | 16.5 |

| Memory, 1M entities (B/entity) | master GC live | branch GC live | master RssAnon | branch RssAnon |
|---|---:|---:|---:|---:|
| 2 components (24 B payload) | 48.2 | 16.8 | 62.2 | 72.8 |
| 3 components (40 B payload) | 65.0 | 16.8 | 94.6 | 88.8 |

The remaining 16.8 B/entity of GC heap is the managed `EntityLocation` table (16 B per entity); moving it to native
memory is stage 2.
