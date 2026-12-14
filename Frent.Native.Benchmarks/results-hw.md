# Hardware-trick pass (claude/hw-speed)

Machine: 4-core Intel Xeon 2.3 GHz KVM guest (AVX-512), .NET 10, Release. The VM is noisy (±20% run to run),
so every kept change was measured old-vs-new interleaved on the same box, at least twice. Benchmarks: `HwBench.cs`
(`dotnet run -c Release --project Frent.Native.Benchmarks -- --filter '*Hw*'`).

## Kept

### Masked ForEach walks enabled bits a word at a time
Enableable-component queries used to find each enabled run with `NextRun` and call the row loop once per run, so a
random mask paid one call per handful of rows. Now each 64-bit mask word is handled with tzcnt/popcnt: a contiguous
word extends the current run (runs merge across words), a scattered word visits its set bits with `m &= m - 1`.
Same path for single-thread and `ScheduleParallelForEach`.

ns per entity, 1M entities, mean of two interleaved rounds:

| Mask pattern | ForEach before | ForEach after | Parallel before | Parallel after |
|---|---:|---:|---:|---:|
| All enabled | ~1.4 | ~1.4 | 0.37 | 0.38 |
| Half blocks | 0.99 | 0.89 | 0.31 | 0.26 |
| Random 50% | 3.24 | 1.45 (2.2x) | 0.89 | 0.36 (2.5x) |
| Sparse 10% | 1.14 | 0.81 (1.4x) | 0.32 | 0.26 |
| Dense 90% | 2.45 | 1.75 (1.4x) | 0.65 | 0.44 (1.5x) |

### Command buffer sort-key records carry their run's count and length
Each sort-key record is now 13 bytes (`op, key, commands, bytes`), closed when the next key starts or at playback.
Playback jumps record to record instead of decoding every command to find run ends, and a set-only buffer with no
jobs pending applies straight from the sorted runs without building the per-entity index.

ns per command, record + playback (BenchmarkDotNet `HwCommandBufferBench`):

| Case | Before | After |
|---|---:|---:|
| Parallel record, per-thread writers | 20.7 | 10.0 (2.1x) |
| Parallel record, lanes | 30.1 | 21.6 |
| Single writer | 28.9 | 18.7 |

## Tried and dropped

- **Software prefetch of the next chunk** (first lines, or the whole 16 KiB chunk to L1/L2): head-only was within
  noise; whole-chunk was 20–25% slower at 100K entities and 20–50% slower at 1M, and only 10–18% faster at 4M
  (data far beyond cache). The hardware prefetchers already stream chunks; the threshold is machine-specific.
- **Scheduler partition counters padded to 128 B instead of 64 B**: no difference beyond noise (adjacent-line
  prefetch was not causing false sharing here).
- **Batched structural playback (Add/Remove) in the command buffer**: 55 ns per command, profile is per-entity
  row moves (copy in, swap-back copy out) on cold memory. A whole-archetype bulk move would be faster but changes
  final row order versus one-by-one playback; left for a separate change.

## Already in place before this pass (checked, nothing to add)
64 B column alignment and 16 KiB chunks, THP-advised 2 MiB slabs, archetype create cache, tzcnt/popcnt enable
evaluation, padded per-partition cursors, work-stealing partitions with core affinity, ForEach rows unrolled 4x.
Per-entity create (~19 ns) and destroy (~14 ns) are dominated by stores to fresh pages and the swap-back copy.
Native memory is ~37.7 B per entity for a 24 B payload.
