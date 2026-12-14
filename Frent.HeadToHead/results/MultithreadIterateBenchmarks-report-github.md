```

BenchmarkDotNet v0.14.0, Ubuntu 24.04.5 LTS (Noble Numbat)
Intel Xeon Processor 2.10GHz, 1 CPU, 4 logical and 4 physical cores
.NET SDK 10.0.116
  [Host] : .NET 10.0.16 (10.0.1626.57010), X64 RyuJIT AVX-512F+CD+BW+DQ+VL+VBMI
  H2H    : .NET 10.0.16 (10.0.1626.57010), X64 RyuJIT AVX-512F+CD+BW+DQ+VL+VBMI

Job=H2H  IterationCount=10  IterationTime=250ms  
LaunchCount=2  WarmupCount=3  Categories=MultithreadIterate  

```
| Method                 | N       | Mean       | Error       | StdDev      | Ratio | RatioSD | Allocated | Alloc Ratio |
|----------------------- |-------- |-----------:|------------:|------------:|------:|--------:|----------:|------------:|
| FrentMaster            | 10000   |  14.536 μs |   0.5650 μs |   0.6280 μs |  1.00 |    0.06 |         - |          NA |
| FrentBranch            | 10000   |  14.600 μs |   0.5862 μs |   0.6516 μs |  1.01 |    0.06 |         - |          NA |
| FrentBranch_NativeView | 10000   |  18.327 μs |   0.8861 μs |   0.9849 μs |  1.26 |    0.09 |    2154 B |          NA |
| FrentNative            | 10000   |  10.601 μs |   0.7193 μs |   0.7995 μs |  0.73 |    0.06 |         - |          NA |
| Arch                   | 10000   |  14.647 μs |   0.4482 μs |   0.4982 μs |  1.01 |    0.05 |         - |          NA |
| Friflo                 | 10000   |   7.187 μs |   0.7095 μs |   0.7591 μs |  0.50 |    0.06 |         - |          NA |
|                        |         |            |             |             |       |         |           |             |
| FrentMaster            | 100000  |  85.553 μs |   7.6193 μs |   8.4688 μs |  1.01 |    0.14 |         - |          NA |
| FrentBranch            | 100000  |  93.005 μs |  19.4703 μs |  22.4220 μs |  1.10 |    0.28 |         - |          NA |
| FrentBranch_NativeView | 100000  | 106.029 μs |   6.4267 μs |   6.8765 μs |  1.25 |    0.14 |    2099 B |          NA |
| FrentNative            | 100000  |  47.838 μs |   3.3336 μs |   3.5669 μs |  0.56 |    0.07 |         - |          NA |
| Arch                   | 100000  |  99.917 μs |   7.0405 μs |   8.1079 μs |  1.18 |    0.15 |         - |          NA |
| Friflo                 | 100000  |  55.464 μs |   4.3507 μs |   4.8358 μs |  0.65 |    0.08 |         - |          NA |
|                        |         |            |             |             |       |         |           |             |
| FrentMaster            | 1000000 | 932.630 μs | 138.4927 μs | 159.4884 μs |  1.03 |    0.23 |         - |          NA |
| FrentBranch            | 1000000 | 780.535 μs |  43.0748 μs |  47.8775 μs |  0.86 |    0.14 |         - |          NA |
| FrentBranch_NativeView | 1000000 | 594.478 μs |  49.1229 μs |  56.5700 μs |  0.65 |    0.12 |    2186 B |          NA |
| FrentNative            | 1000000 | 499.321 μs |  47.7631 μs |  55.0041 μs |  0.55 |    0.10 |         - |          NA |
| Arch                   | 1000000 | 872.150 μs | 100.8078 μs | 116.0905 μs |  0.96 |    0.19 |         - |          NA |
| Friflo                 | 1000000 | 607.991 μs | 100.9201 μs | 107.9834 μs |  0.67 |    0.16 |         - |          NA |
