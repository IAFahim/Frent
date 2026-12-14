# Bytes per entity (Position + Velocity, 24 B of component data)

- Date (UTC): 2026-12-14 15:06; .NET 10.0.16, Ubuntu 24.04.5 LTS, X64, 4 logical CPUs, CPU: Intel(R) Xeon(R) Processor @ 2.30GHz
- Each cell: a fresh child process creates one entity (warm-up), samples, creates N more with the per-entity API, samples again; delta / N. Median of 7 child processes. Wall time 18 s.
- **GC heap** = `GC.GetTotalMemory(true)` delta (managed objects only). **RssAnon** = `/proc/self/status` RssAnon delta: resident anonymous memory, GC heap *and* native memory (NativeMemory/malloc), so it is the column that compares managed and unmanaged storage. **GC committed** = `GCMemoryInfo.TotalCommittedBytes` delta.
- Growth policy is included: a library that doubles its arrays may hold up to 2x the live data right after a resize. At N = 10k, RssAnon moves in 4 KiB pages and GC segment commits, so small differences there are noise.

## GC heap delta (B/entity)

| N | Frent master | Frent branch | Frent.Native | Arch | Friflo |
|---:|---:|---:|---:|---:|---:|
| 10,000 | 75.0 | 25.8 | 0.0 | 49.7 | 83.5 |
| 100,000 | 60.3 | 20.9 | 0.0 | 52.3 | 68.0 |
| 1,000,000 | 48.2 | 16.8 | 0.0 | 52.7 | 54.5 |

## RssAnon delta (B/entity)

| N | Frent master | Frent branch | Frent.Native | Arch | Friflo |
|---:|---:|---:|---:|---:|---:|
| 10,000 | 261.3 | 278.9 | 28.7 | 146.6 | 327.3 |
| 100,000 | 109.0 | 104.2 | 58.3 | 116.1 | 123.4 |
| 1,000,000 | 61.4 | 72.6 | 38.6 | 71.2 | 69.5 |

## GC committed delta (B/entity)

| N | Frent master | Frent branch | Frent.Native | Arch | Friflo |
|---:|---:|---:|---:|---:|---:|
| 10,000 | 154.4 | 59.4 | 7.0 | 144.6 | 180.6 |
| 100,000 | 109.2 | 42.6 | 0.7 | 115.5 | 115.7 |
| 1,000,000 | 61.4 | 33.6 | 0.1 | 70.9 | 69.8 |

