```

BenchmarkDotNet v0.14.0, Ubuntu 24.04.5 LTS (Noble Numbat)
Intel Xeon Processor, 1 CPU, 4 logical and 4 physical cores
.NET SDK 10.0.116
  [Host] : .NET 10.0.16 (10.0.1626.57010), X64 RyuJIT AVX-512F+CD+BW+DQ+VL+VBMI
  H2H    : .NET 10.0.16 (10.0.1626.57010), X64 RyuJIT AVX-512F+CD+BW+DQ+VL+VBMI

Job=H2H  IterationCount=10  IterationTime=250ms  
LaunchCount=2  WarmupCount=3  Categories=MultithreadIterate  

```
| Method                 | N       | Mean       | Error      | StdDev     | Ratio | RatioSD | Allocated | Alloc Ratio |
|----------------------- |-------- |-----------:|-----------:|-----------:|------:|--------:|----------:|------------:|
| FrentMaster            | 10000   |  10.111 μs |  0.3052 μs |  0.3514 μs |  1.00 |    0.05 |         - |          NA |
| FrentBranch            | 10000   |  10.389 μs |  0.3829 μs |  0.4256 μs |  1.03 |    0.05 |         - |          NA |
| FrentBranch_NativeView | 10000   |  10.800 μs |  0.1558 μs |  0.1732 μs |  1.07 |    0.04 |    2205 B |          NA |
| FrentNative            | 10000   |   3.100 μs |  0.2028 μs |  0.2169 μs |  0.31 |    0.02 |         - |          NA |
| Arch                   | 10000   |   8.925 μs |  0.4042 μs |  0.4655 μs |  0.88 |    0.05 |         - |          NA |
| Friflo                 | 10000   |   4.048 μs |  0.2646 μs |  0.2717 μs |  0.40 |    0.03 |         - |          NA |
|                        |         |            |            |            |       |         |           |             |
| FrentMaster            | 100000  |  42.726 μs |  3.1502 μs |  3.6278 μs |  1.01 |    0.12 |         - |          NA |
| FrentBranch            | 100000  |  43.665 μs |  5.2154 μs |  6.0061 μs |  1.03 |    0.16 |         - |          NA |
| FrentBranch_NativeView | 100000  |  51.083 μs |  4.1322 μs |  4.5929 μs |  1.20 |    0.15 |    2144 B |          NA |
| FrentNative            | 100000  |   9.556 μs |  0.3400 μs |  0.3638 μs |  0.23 |    0.02 |         - |          NA |
| Arch                   | 100000  |  56.387 μs |  3.8863 μs |  4.4755 μs |  1.33 |    0.15 |         - |          NA |
| Friflo                 | 100000  |  24.548 μs |  2.5770 μs |  2.9677 μs |  0.58 |    0.08 |         - |          NA |
|                        |         |            |            |            |       |         |           |             |
| FrentMaster            | 1000000 | 432.484 μs | 35.7899 μs | 41.2157 μs |  1.01 |    0.13 |         - |          NA |
| FrentBranch            | 1000000 | 352.686 μs | 18.2352 μs | 19.5114 μs |  0.82 |    0.09 |         - |          NA |
| FrentBranch_NativeView | 1000000 | 296.573 μs | 10.7116 μs | 11.4613 μs |  0.69 |    0.07 |    2163 B |          NA |
| FrentNative            | 1000000 | 200.430 μs |  5.1386 μs |  5.4982 μs |  0.47 |    0.05 |         - |          NA |
| Arch                   | 1000000 | 439.240 μs | 21.9747 μs | 24.4248 μs |  1.02 |    0.11 |         - |          NA |
| Friflo                 | 1000000 | 276.931 μs | 13.4304 μs | 14.9279 μs |  0.65 |    0.07 |         - |          NA |
