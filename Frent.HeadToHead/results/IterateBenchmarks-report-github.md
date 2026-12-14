```

BenchmarkDotNet v0.14.0, Ubuntu 24.04.5 LTS (Noble Numbat)
Intel Xeon Processor 2.10GHz, 1 CPU, 4 logical and 4 physical cores
.NET SDK 10.0.116
  [Host] : .NET 10.0.16 (10.0.1626.57010), X64 RyuJIT AVX-512F+CD+BW+DQ+VL+VBMI
  H2H    : .NET 10.0.16 (10.0.1626.57010), X64 RyuJIT AVX-512F+CD+BW+DQ+VL+VBMI

Job=H2H  IterationCount=10  IterationTime=250ms  
LaunchCount=2  WarmupCount=3  Categories=Iterate  

```
| Method                 | N       | Mean        | Error      | StdDev     | Ratio | RatioSD | Allocated | Alloc Ratio |
|----------------------- |-------- |------------:|-----------:|-----------:|------:|--------:|----------:|------------:|
| FrentMaster            | 10000   |    11.66 μs |   0.901 μs |   0.964 μs |  1.01 |    0.11 |         - |          NA |
| FrentBranch            | 10000   |    10.87 μs |   0.827 μs |   0.919 μs |  0.94 |    0.10 |         - |          NA |
| FrentBranch_NativeView | 10000   |    12.01 μs |   0.683 μs |   0.701 μs |  1.04 |    0.09 |         - |          NA |
| FrentNative            | 10000   |    10.58 μs |   0.624 μs |   0.693 μs |  0.91 |    0.09 |         - |          NA |
| Arch                   | 10000   |    13.60 μs |   2.443 μs |   2.813 μs |  1.17 |    0.25 |         - |          NA |
| Friflo                 | 10000   |    12.60 μs |   1.911 μs |   2.045 μs |  1.09 |    0.19 |         - |          NA |
|                        |         |             |            |            |       |         |           |             |
| FrentMaster            | 100000  |   155.65 μs |  19.575 μs |  22.543 μs |  1.02 |    0.20 |         - |          NA |
| FrentBranch            | 100000  |   137.30 μs |  16.973 μs |  18.865 μs |  0.90 |    0.17 |         - |          NA |
| FrentBranch_NativeView | 100000  |   166.56 μs |  13.804 μs |  15.343 μs |  1.09 |    0.17 |         - |          NA |
| FrentNative            | 100000  |   157.42 μs |  14.105 μs |  15.677 μs |  1.03 |    0.17 |         - |          NA |
| Arch                   | 100000  |   205.73 μs |  32.088 μs |  36.952 μs |  1.35 |    0.30 |         - |          NA |
| Friflo                 | 100000  |   136.61 μs |   9.004 μs |  10.007 μs |  0.89 |    0.13 |         - |          NA |
|                        |         |             |            |            |       |         |           |             |
| FrentMaster            | 1000000 | 2,293.49 μs | 560.283 μs | 575.369 μs |  1.06 |    0.36 |         - |          NA |
| FrentBranch            | 1000000 | 1,539.98 μs | 166.517 μs | 178.172 μs |  0.71 |    0.18 |         - |          NA |
| FrentBranch_NativeView | 1000000 | 1,648.94 μs | 177.874 μs | 182.663 μs |  0.76 |    0.19 |         - |          NA |
| FrentNative            | 1000000 | 1,873.41 μs | 487.065 μs | 541.372 μs |  0.86 |    0.32 |         - |          NA |
| Arch                   | 1000000 | 4,516.69 μs | 616.363 μs | 709.804 μs |  2.08 |    0.58 |         - |          NA |
| Friflo                 | 1000000 | 2,120.61 μs | 491.850 μs | 546.690 μs |  0.98 |    0.34 |         - |          NA |
