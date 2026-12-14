# Frent.Native.Perf results: `serialize` (world serialization)

- Date (UTC): 2026-12-14 15:36
- .NET 10.0.16, Ubuntu 24.04.5 LTS, X64, 4 logical CPUs, CPU: Intel(R) Xeon(R) Processor @ 2.10GHz
- N = 1,000,000 entities per iteration; harness wall time 14.6s
- Same harness as results-native.md (>= 600 ms warmup, median of 11 iterations, full GC before each iteration outside timing).
- `MB/s` = stream bytes / median time (1 MB = 10^6 bytes). Reads into a fresh world include its chunk and entity-table page faults.
- `alloc B/op` is managed allocation per entity (the serializer's small per-archetype bookkeeping; WriteToArray adds the byte[]).

| Scenario | API | entities | stream bytes | median ns/entity | min | max | MB/s (median) | alloc B/op |
|---|---|---:|---:|---:|---:|---:|---:|---:|
| s. Write P+V+R | `WorldSerializer.Write(world, writer), checksum on (writer reused)` | 1,000,000 | 48,000,312 | 24.26 | 20.12 | 27.83 | 1979 | 0.20 |
| s. Write P+V+R | `WorldSerializer.Write(world, writer), checksum off` | 1,000,000 | 48,000,312 | 10.64 | 9.45 | 13.04 | 4509 | 0.20 |
| s. Write P+V+R | `WorldSerializer.WriteToArray(world) (fresh native buffer + byte[] copy)` | 1,000,000 | 48,000,312 | 48.97 | 47.06 | 52.32 | 980 | 48.20 |
| s. Read P+V+R | `WorldSerializer.Read into a fresh world, checksum verified` | 1,000,000 | 48,000,312 | 38.13 | 35.55 | 43.27 | 1259 | 0.20 |
| s. Read P+V+R | `WorldSerializer.Read into a fresh world, checksum not verified` | 1,000,000 | 48,000,312 | 25.68 | 23.52 | 28.27 | 1869 | 0.20 |
| s. Read P+V+R | `Read into a reused world (DestroyEntities(query) first, untimed), checksum verified` | 1,000,000 | 48,000,312 | 26.20 | 21.56 | 28.98 | 1832 | 0.20 |
| s. Write P+V+Entity ref | `WorldSerializer.Write(world, writer), checksum on (writer reused)` | 1,000,000 | 40,000,320 | 16.91 | 16.27 | 19.67 | 2365 | 0.20 |
| s. Write P+V+Entity ref | `WorldSerializer.Write(world, writer), checksum off` | 1,000,000 | 40,000,320 | 9.43 | 8.84 | 11.31 | 4242 | 0.20 |
| s. Write P+V+Entity ref | `WorldSerializer.WriteToArray(world) (fresh native buffer + byte[] copy)` | 1,000,000 | 40,000,320 | 45.24 | 40.51 | 48.44 | 884 | 40.20 |
| s. Read P+V+Entity ref | `WorldSerializer.Read into a fresh world, checksum verified` | 1,000,000 | 40,000,320 | 55.29 | 54.18 | 65.96 | 723 | 0.20 |
| s. Read P+V+Entity ref | `WorldSerializer.Read into a fresh world, checksum not verified` | 1,000,000 | 40,000,320 | 57.80 | 46.31 | 62.49 | 692 | 0.20 |
| s. Read P+V+Entity ref | `Read into a reused world (DestroyEntities(query) first, untimed), checksum verified` | 1,000,000 | 40,000,320 | 41.20 | 38.25 | 44.66 | 971 | 0.20 |

## Notes

- 4-core VM shared with other agents during the run (load average about 1.2 to 1.7): single runs vary by 10 to 25%. For example
  the two "Read P+V+Entity ref into a fresh world" rows (checksum verified 55.3, not verified 57.8 ns/entity) are within
  noise of each other; an earlier run of the same build measured 61.9 and 47.6. Medians are what to compare.
- Stream size: 48 bytes per entity for P+V+R (8-byte saved entity id + 40 bytes of components) plus about 300 bytes of
  header, type table and archetype block headers. The format adds no per-entity overhead beyond the saved id.
- Write with checksum off is a column memcpy out of every chunk (about 4.5 GB/s here). The checksum (one multiply per 8
  bytes in four lanes) costs about 10 to 14 ns per 48-byte entity on this machine; reads verify it by default.
- Read cost: bulk entity creation (comparable to `CreateEntities`, 12 ns/entity in results-prefab.md), one memcpy per
  column per chunk, page faults for a fresh world's chunks, the checksum. Entity references add a dense remap table (16
  bytes per saved id) and one random lookup per reference: about +15 ns/entity in the reference rows.
- `WriteToArray` adds a fresh native buffer (page faults) and a copy into a 48 MB managed array (LOH); stream to a
  reused `NativeByteWriter` for large worlds.
