# Shared component benchmarks

ShortRun (3 iterations, wide error bars). `dotnet run -c Release -- --filter '*Shared*' --job short`.

```
.NET SDK 10.0.116
BenchmarkDotNet v0.14.0, Ubuntu 24.04.5 LTS (Noble Numbat)
Intel Xeon Processor 2.30GHz, 1 CPU, 4 logical and 4 physical cores
```

## Iteration

| Method                                                    | Values | Mean         | Error        | StdDev       | Ratio | RatioSD | Allocated | Alloc Ratio |
|---------------------------------------------------------- |------- |-------------:|-------------:|-------------:|------:|--------:|----------:|------------:|
| **&#39;naive: all 100k, compare per-entity TeamId&#39;**              | **16**     |  **89,383.9 ns** | **148,201.1 ns** |  **8,123.40 ns** |  **1.01** |    **0.11** |         **-** |          **NA** |
| &#39;shared filter on one value, ForEach&#39;                     | 16     |   6,153.9 ns |   1,248.8 ns |     68.45 ns |  0.07 |    0.01 |         - |          NA |
| &#39;shared filter on one value, RunChunks&#39;                   | 16     |   8,235.6 ns |  25,528.9 ns |  1,399.32 ns |  0.09 |    0.02 |         - |          NA |
| &#39;SetSharedComponentFilter over all values + ForEach each&#39; | 16     | 147,488.9 ns | 293,546.8 ns | 16,090.29 ns |  1.66 |    0.20 |         - |          NA |
| &#39;no filter: all 100k, ForEach&#39;                            | 16     | 143,519.4 ns | 448,765.8 ns | 24,598.37 ns |  1.61 |    0.27 |         - |          NA |
| &#39;no filter: ChunkView.GetSharedComponent per chunk&#39;       | 16     |   1,175.4 ns |     685.0 ns |     37.55 ns |  0.01 |    0.00 |         - |          NA |
|                                                           |        |              |              |              |       |         |           |             |
| **&#39;naive: all 100k, compare per-entity TeamId&#39;**              | **256**    |  **92,716.4 ns** | **121,952.1 ns** |  **6,684.60 ns** | **1.004** |    **0.09** |         **-** |          **NA** |
| &#39;shared filter on one value, ForEach&#39;                     | 256    |     381.7 ns |     250.1 ns |     13.71 ns | 0.004 |    0.00 |         - |          NA |
| &#39;shared filter on one value, RunChunks&#39;                   | 256    |     472.4 ns |     424.1 ns |     23.25 ns | 0.005 |    0.00 |         - |          NA |
| &#39;SetSharedComponentFilter over all values + ForEach each&#39; | 256    | 175,731.4 ns | 707,701.0 ns | 38,791.48 ns | 1.902 |    0.38 |         - |          NA |
| &#39;no filter: all 100k, ForEach&#39;                            | 256    | 132,612.2 ns |  41,439.1 ns |  2,271.42 ns | 1.435 |    0.10 |         - |          NA |
| &#39;no filter: ChunkView.GetSharedComponent per chunk&#39;       | 256    |   2,080.1 ns |   2,200.1 ns |    120.60 ns | 0.023 |    0.00 |         - |          NA |

## PerEntity

| Method                                         | Mean      | Error       | StdDev    | Ratio | RatioSD | Allocated | Alloc Ratio |
|----------------------------------------------- |----------:|------------:|----------:|------:|--------:|----------:|------------:|
| &#39;per-entity SetComponent&lt;TeamId&gt; (no move)&#39;    |  4.073 ns |   0.3236 ns | 0.0177 ns |  1.00 |    0.01 |         - |          NA |
| &#39;SetSharedComponent(e, v) (move)&#39;              | 36.245 ns | 138.8873 ns | 7.6129 ns |  8.90 |    1.62 |         - |          NA |
| &#39;AddSharedComponent(e, v)+Remove&#39;              | 58.577 ns | 160.9432 ns | 8.8218 ns | 14.38 |    1.88 |         - |          NA |
| &#39;ECB SetComponent&lt;TeamId&gt;(e, v)&#39;               |  9.493 ns |   2.9694 ns | 0.1628 ns |  2.33 |    0.04 |         - |          NA |
| &#39;ECB SetSharedComponent(e, v) x10k + playback&#39; | 83.553 ns |  53.1572 ns | 2.9137 ns | 20.51 |    0.62 |         - |          NA |

## Bulk

| Method                                      | Mean      | Error     | StdDev    | Ratio | RatioSD | Allocated | Alloc Ratio |
|-------------------------------------------- |----------:|----------:|----------:|------:|--------:|----------:|------------:|
| &#39;per-entity TeamId column write, 100k&#39;      | 45.974 μs | 13.692 μs | 0.7505 μs |  1.00 |    0.02 |         - |          NA |
| &#39;SetSharedComponent(query, v) relabel 100k&#39; |  2.328 μs |  2.142 μs | 0.1174 μs |  0.05 |    0.00 |         - |          NA |
| &#39;AddSharedComponent(query, v)+Remove, 100k&#39; |  6.331 μs | 35.930 μs | 1.9695 μs |  0.14 |    0.04 |         - |          NA |
| &#39;tag add+remove by query, 100k&#39;             |  5.734 μs | 11.243 μs | 0.6162 μs |  0.12 |    0.01 |         - |          NA |

All rows allocate 0 B/op.
