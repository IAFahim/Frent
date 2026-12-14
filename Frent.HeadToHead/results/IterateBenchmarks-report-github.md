```

BenchmarkDotNet v0.14.0, Ubuntu 24.04.5 LTS (Noble Numbat)
Intel Xeon Processor 2.30GHz, 1 CPU, 4 logical and 4 physical cores
.NET SDK 10.0.116
  [Host] : .NET 10.0.16 (10.0.1626.57010), X64 RyuJIT AVX-512F+CD+BW+DQ+VL+VBMI
  H2H    : .NET 10.0.16 (10.0.1626.57010), X64 RyuJIT AVX-512F+CD+BW+DQ+VL+VBMI

Job=H2H  IterationCount=10  IterationTime=250ms  
LaunchCount=2  WarmupCount=3  Categories=Iterate  

```
| Method                 | N       | Mean         | Error       | StdDev      | Median       | Ratio | RatioSD | Allocated | Alloc Ratio |
|----------------------- |-------- |-------------:|------------:|------------:|-------------:|------:|--------:|----------:|------------:|
| FrentMaster            | 10000   |    11.685 μs |   1.8645 μs |   2.1472 μs |    12.497 μs |  1.04 |    0.28 |         - |          NA |
| FrentBranch            | 10000   |     9.542 μs |   0.5523 μs |   0.6138 μs |     9.778 μs |  0.85 |    0.18 |         - |          NA |
| FrentBranch_NativeView | 10000   |    10.133 μs |   1.8710 μs |   2.0019 μs |     9.398 μs |  0.90 |    0.25 |         - |          NA |
| FrentNative            | 10000   |     9.948 μs |   1.1384 μs |   1.2654 μs |     9.363 μs |  0.88 |    0.21 |         - |          NA |
| Arch                   | 10000   |     9.392 μs |   0.8252 μs |   0.9502 μs |     8.988 μs |  0.83 |    0.19 |         - |          NA |
| Friflo                 | 10000   |     8.437 μs |   0.1987 μs |   0.2041 μs |     8.358 μs |  0.75 |    0.15 |         - |          NA |
|                        |         |              |             |             |              |       |         |           |             |
| FrentMaster            | 100000  |   103.331 μs |   4.6975 μs |   4.8240 μs |   105.216 μs |  1.00 |    0.07 |         - |          NA |
| FrentBranch            | 100000  |   102.068 μs |   5.3041 μs |   5.8955 μs |   102.555 μs |  0.99 |    0.07 |         - |          NA |
| FrentBranch_NativeView | 100000  |   127.283 μs |  20.4667 μs |  23.5694 μs |   122.049 μs |  1.23 |    0.23 |         - |          NA |
| FrentNative            | 100000  |   120.703 μs |  10.4365 μs |  12.0187 μs |   126.909 μs |  1.17 |    0.13 |         - |          NA |
| Arch                   | 100000  |   140.412 μs |  20.8694 μs |  22.3300 μs |   135.041 μs |  1.36 |    0.22 |         - |          NA |
| Friflo                 | 100000  |   108.567 μs |   4.6989 μs |   4.8254 μs |   110.469 μs |  1.05 |    0.07 |         - |          NA |
|                        |         |              |             |             |              |       |         |           |             |
| FrentMaster            | 1000000 | 1,224.176 μs |  64.6049 μs |  71.8082 μs | 1,207.128 μs |  1.00 |    0.08 |         - |          NA |
| FrentBranch            | 1000000 | 1,196.644 μs |  37.8856 μs |  43.6291 μs | 1,187.367 μs |  0.98 |    0.07 |         - |          NA |
| FrentBranch_NativeView | 1000000 | 1,589.605 μs | 360.9949 μs | 401.2449 μs | 1,279.095 μs |  1.30 |    0.33 |         - |          NA |
| FrentNative            | 1000000 | 1,420.290 μs | 151.9478 μs | 168.8896 μs | 1,352.129 μs |  1.16 |    0.15 |         - |          NA |
| Arch                   | 1000000 | 2,077.654 μs | 519.3135 μs | 577.2156 μs | 2,343.446 μs |  1.70 |    0.47 |         - |          NA |
| Friflo                 | 1000000 | 1,194.659 μs | 150.1155 μs | 166.8530 μs | 1,184.934 μs |  0.98 |    0.15 |         - |          NA |
