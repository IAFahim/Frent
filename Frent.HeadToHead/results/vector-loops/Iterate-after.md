```

BenchmarkDotNet v0.14.0, Ubuntu 24.04.5 LTS (Noble Numbat)
Intel Xeon Processor, 1 CPU, 4 logical and 4 physical cores
.NET SDK 10.0.116
  [Host] : .NET 10.0.16 (10.0.1626.57010), X64 RyuJIT AVX-512F+CD+BW+DQ+VL+VBMI
  H2H    : .NET 10.0.16 (10.0.1626.57010), X64 RyuJIT AVX-512F+CD+BW+DQ+VL+VBMI

Job=H2H  IterationCount=10  IterationTime=250ms  
LaunchCount=2  WarmupCount=3  Categories=Iterate  

```
| Method                 | N       | Mean         | Error      | StdDev     | Median       | Ratio | RatioSD | Allocated | Alloc Ratio |
|----------------------- |-------- |-------------:|-----------:|-----------:|-------------:|------:|--------:|----------:|------------:|
| FrentMaster            | 10000   |     8.677 μs |  0.0388 μs |  0.0432 μs |     8.643 μs |  1.00 |    0.01 |         - |          NA |
| FrentBranch            | 10000   |     8.093 μs |  0.0663 μs |  0.0710 μs |     8.144 μs |  0.93 |    0.01 |         - |          NA |
| FrentBranch_NativeView | 10000   |     9.382 μs |  0.1090 μs |  0.1255 μs |     9.381 μs |  1.08 |    0.02 |         - |          NA |
| FrentNative            | 10000   |     2.368 μs |  0.0098 μs |  0.0112 μs |     2.368 μs |  0.27 |    0.00 |         - |          NA |
| Arch                   | 10000   |     8.692 μs |  0.0060 μs |  0.0066 μs |     8.692 μs |  1.00 |    0.00 |         - |          NA |
| Friflo                 | 10000   |     7.864 μs |  0.1142 μs |  0.1270 μs |     7.959 μs |  0.91 |    0.01 |         - |          NA |
|                        |         |              |            |            |              |       |         |           |             |
| FrentMaster            | 100000  |    99.633 μs |  0.6487 μs |  0.7210 μs |    99.569 μs |  1.00 |    0.01 |         - |          NA |
| FrentBranch            | 100000  |    92.597 μs |  1.0844 μs |  1.2054 μs |    93.610 μs |  0.93 |    0.01 |         - |          NA |
| FrentBranch_NativeView | 100000  |   100.296 μs |  2.7254 μs |  2.9161 μs |   100.312 μs |  1.01 |    0.03 |         - |          NA |
| FrentNative            | 100000  |    54.098 μs |  0.7582 μs |  0.8428 μs |    53.515 μs |  0.54 |    0.01 |         - |          NA |
| Arch                   | 100000  |   122.455 μs |  0.6211 μs |  0.6904 μs |   121.907 μs |  1.23 |    0.01 |         - |          NA |
| Friflo                 | 100000  |    94.015 μs |  1.3248 μs |  1.4176 μs |    93.526 μs |  0.94 |    0.02 |         - |          NA |
|                        |         |              |            |            |              |       |         |           |             |
| FrentMaster            | 1000000 | 1,074.700 μs |  3.1594 μs |  3.5117 μs | 1,074.750 μs |  1.00 |    0.00 |         - |          NA |
| FrentBranch            | 1000000 |   974.474 μs | 23.7277 μs | 26.3733 μs |   952.054 μs |  0.91 |    0.02 |         - |          NA |
| FrentBranch_NativeView | 1000000 | 1,071.237 μs | 16.7056 μs | 17.8749 μs | 1,070.817 μs |  1.00 |    0.02 |         - |          NA |
| FrentNative            | 1000000 |   847.253 μs |  1.4583 μs |  1.5604 μs |   846.703 μs |  0.79 |    0.00 |         - |          NA |
| Arch                   | 1000000 | 1,330.725 μs |  6.2233 μs |  7.1668 μs | 1,329.288 μs |  1.24 |    0.01 |         - |          NA |
| Friflo                 | 1000000 | 1,015.371 μs | 23.7926 μs | 27.3996 μs | 1,014.499 μs |  0.94 |    0.03 |         - |          NA |
