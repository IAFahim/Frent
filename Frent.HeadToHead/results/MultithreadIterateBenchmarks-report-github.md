```

BenchmarkDotNet v0.14.0, Ubuntu 24.04.5 LTS (Noble Numbat)
Intel Xeon Processor 2.30GHz, 1 CPU, 4 logical and 4 physical cores
.NET SDK 10.0.116
  [Host] : .NET 10.0.16 (10.0.1626.57010), X64 RyuJIT AVX-512F+CD+BW+DQ+VL+VBMI
  H2H    : .NET 10.0.16 (10.0.1626.57010), X64 RyuJIT AVX-512F+CD+BW+DQ+VL+VBMI

Job=H2H  IterationCount=10  IterationTime=250ms  
LaunchCount=2  WarmupCount=3  Categories=MultithreadIterate  

```
| Method                 | N       | Mean       | Error       | StdDev      | Ratio | RatioSD | Allocated | Alloc Ratio |
|----------------------- |-------- |-----------:|------------:|------------:|------:|--------:|----------:|------------:|
| FrentMaster            | 10000   |  14.617 μs |   0.7365 μs |   0.8481 μs |  1.00 |    0.08 |         - |          NA |
| FrentBranch            | 10000   |  12.936 μs |   0.7950 μs |   0.9155 μs |  0.89 |    0.08 |         - |          NA |
| FrentBranch_NativeView | 10000   |  16.419 μs |   0.6605 μs |   0.7606 μs |  1.13 |    0.08 |    2155 B |          NA |
| FrentNative            | 10000   |  12.385 μs |   2.5666 μs |   2.8528 μs |  0.85 |    0.20 |         - |          NA |
| Arch                   | 10000   |  12.725 μs |   0.7423 μs |   0.8549 μs |  0.87 |    0.08 |         - |          NA |
| Friflo                 | 10000   |   6.640 μs |   0.5247 μs |   0.5832 μs |  0.46 |    0.05 |         - |          NA |
|                        |         |            |             |             |       |         |           |             |
| FrentMaster            | 100000  |  82.323 μs |  12.2021 μs |  14.0520 μs |  1.03 |    0.27 |         - |          NA |
| FrentBranch            | 100000  |  63.345 μs |   6.4798 μs |   7.4622 μs |  0.80 |    0.18 |         - |          NA |
| FrentBranch_NativeView | 100000  |  90.252 μs |   8.8913 μs |   9.5136 μs |  1.13 |    0.26 |    2103 B |          NA |
| FrentNative            | 100000  |  70.973 μs |   7.9490 μs |   9.1541 μs |  0.89 |    0.21 |         - |          NA |
| Arch                   | 100000  |  70.329 μs |   9.8208 μs |  11.3096 μs |  0.88 |    0.23 |         - |          NA |
| Friflo                 | 100000  |  43.995 μs |   5.0850 μs |   5.6520 μs |  0.55 |    0.13 |         - |          NA |
|                        |         |            |             |             |       |         |           |             |
| FrentMaster            | 1000000 | 630.349 μs |  53.7037 μs |  61.8452 μs |  1.01 |    0.14 |         - |          NA |
| FrentBranch            | 1000000 | 570.182 μs |  43.5370 μs |  50.1373 μs |  0.91 |    0.12 |         - |          NA |
| FrentBranch_NativeView | 1000000 | 497.325 μs |  43.0277 μs |  49.5507 μs |  0.80 |    0.11 |    2149 B |          NA |
| FrentNative            | 1000000 | 769.032 μs |  68.6267 μs |  76.2783 μs |  1.23 |    0.17 |         - |          NA |
| Arch                   | 1000000 | 688.446 μs | 109.5605 μs | 126.1701 μs |  1.10 |    0.22 |         - |          NA |
| Friflo                 | 1000000 | 525.823 μs |  48.1636 μs |  55.4652 μs |  0.84 |    0.12 |         - |          NA |
