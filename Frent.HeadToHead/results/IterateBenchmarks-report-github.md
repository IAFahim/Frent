```

BenchmarkDotNet v0.14.0, Ubuntu 24.04.5 LTS (Noble Numbat)
Intel Xeon Processor 2.30GHz, 1 CPU, 4 logical and 4 physical cores
.NET SDK 10.0.116
  [Host] : .NET 10.0.16 (10.0.1626.57010), X64 RyuJIT AVX-512F+CD+BW+DQ+VL+VBMI
  H2H    : .NET 10.0.16 (10.0.1626.57010), X64 RyuJIT AVX-512F+CD+BW+DQ+VL+VBMI

Job=H2H  IterationCount=10  IterationTime=250ms  
LaunchCount=2  WarmupCount=3  Categories=Iterate  

```
| Method                 | N       | Mean         | Error       | StdDev      | Ratio | RatioSD | Allocated | Alloc Ratio |
|----------------------- |-------- |-------------:|------------:|------------:|------:|--------:|----------:|------------:|
| FrentMaster            | 10000   |     8.853 μs |   0.1895 μs |   0.2106 μs |  1.00 |    0.03 |         - |          NA |
| FrentBranch            | 10000   |    10.874 μs |   2.1063 μs |   2.3411 μs |  1.23 |    0.26 |         - |          NA |
| FrentBranch_NativeView | 10000   |     9.368 μs |   0.2601 μs |   0.2783 μs |  1.06 |    0.04 |         - |          NA |
| FrentNative            | 10000   |     9.548 μs |   0.3410 μs |   0.3790 μs |  1.08 |    0.05 |         - |          NA |
| Arch                   | 10000   |    12.867 μs |   3.0358 μs |   3.3743 μs |  1.45 |    0.37 |         - |          NA |
| Friflo                 | 10000   |     8.391 μs |   0.1385 μs |   0.1482 μs |  0.95 |    0.03 |         - |          NA |
|                        |         |              |             |             |       |         |           |             |
| FrentMaster            | 100000  |   132.897 μs |  19.8184 μs |  22.8229 μs |  1.02 |    0.23 |         - |          NA |
| FrentBranch            | 100000  |   104.757 μs |   3.2624 μs |   3.6261 μs |  0.81 |    0.12 |         - |          NA |
| FrentBranch_NativeView | 100000  |   127.002 μs |   5.9261 μs |   6.5869 μs |  0.98 |    0.15 |         - |          NA |
| FrentNative            | 100000  |   144.784 μs |  20.8078 μs |  23.1278 μs |  1.12 |    0.24 |         - |          NA |
| Arch                   | 100000  |   193.164 μs |  36.8919 μs |  41.0052 μs |  1.49 |    0.38 |         - |          NA |
| Friflo                 | 100000  |   108.708 μs |  18.1608 μs |  19.4319 μs |  0.84 |    0.19 |         - |          NA |
|                        |         |              |             |             |       |         |           |             |
| FrentMaster            | 1000000 | 1,314.206 μs |  59.7727 μs |  68.8343 μs |  1.00 |    0.07 |         - |          NA |
| FrentBranch            | 1000000 | 1,231.791 μs |  48.8775 μs |  52.2984 μs |  0.94 |    0.06 |         - |          NA |
| FrentBranch_NativeView | 1000000 | 1,252.436 μs |  96.6556 μs | 111.3088 μs |  0.96 |    0.10 |         - |          NA |
| FrentNative            | 1000000 | 1,242.541 μs | 122.7879 μs | 136.4784 μs |  0.95 |    0.11 |         - |          NA |
| Arch                   | 1000000 | 1,712.731 μs | 107.7207 μs | 119.7313 μs |  1.31 |    0.11 |         - |          NA |
| Friflo                 | 1000000 | 1,399.114 μs | 237.7510 μs | 264.2596 μs |  1.07 |    0.20 |         - |          NA |
