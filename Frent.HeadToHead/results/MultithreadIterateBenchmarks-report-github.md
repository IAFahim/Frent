```

BenchmarkDotNet v0.14.0, Ubuntu 24.04.5 LTS (Noble Numbat)
Intel Xeon Processor 2.30GHz, 1 CPU, 4 logical and 4 physical cores
.NET SDK 10.0.116
  [Host] : .NET 10.0.16 (10.0.1626.57010), X64 RyuJIT AVX-512F+CD+BW+DQ+VL+VBMI
  H2H    : .NET 10.0.16 (10.0.1626.57010), X64 RyuJIT AVX-512F+CD+BW+DQ+VL+VBMI

Job=H2H  IterationCount=10  IterationTime=250ms  
LaunchCount=2  WarmupCount=3  Categories=MultithreadIterate  

```
| Method                 | N       | Mean       | Error      | StdDev     | Ratio | RatioSD | Allocated | Alloc Ratio |
|----------------------- |-------- |-----------:|-----------:|-----------:|------:|--------:|----------:|------------:|
| FrentMaster            | 10000   |  13.697 μs |  0.7233 μs |  0.8329 μs |  1.00 |    0.08 |         - |          NA |
| FrentBranch            | 10000   |  13.615 μs |  0.6805 μs |  0.7564 μs |  1.00 |    0.08 |         - |          NA |
| FrentBranch_NativeView | 10000   |  15.288 μs |  0.8383 μs |  0.9318 μs |  1.12 |    0.09 |    2187 B |          NA |
| FrentNative            | 10000   |  10.194 μs |  0.3953 μs |  0.4394 μs |  0.75 |    0.05 |         - |          NA |
| Arch                   | 10000   |  12.330 μs |  1.0628 μs |  1.2239 μs |  0.90 |    0.10 |         - |          NA |
| Friflo                 | 10000   |   6.336 μs |  0.7521 μs |  0.8661 μs |  0.46 |    0.07 |         - |          NA |
|                        |         |            |            |            |       |         |           |             |
| FrentMaster            | 100000  |  68.438 μs |  9.1584 μs | 10.5468 μs |  1.02 |    0.22 |         - |          NA |
| FrentBranch            | 100000  |  63.720 μs |  4.5751 μs |  5.0852 μs |  0.95 |    0.16 |         - |          NA |
| FrentBranch_NativeView | 100000  |  95.378 μs | 11.7238 μs | 13.5012 μs |  1.43 |    0.29 |    2079 B |          NA |
| FrentNative            | 100000  |  61.733 μs |  6.0372 μs |  6.9525 μs |  0.92 |    0.17 |         - |          NA |
| Arch                   | 100000  |  81.772 μs |  5.8449 μs |  6.7310 μs |  1.22 |    0.21 |         - |          NA |
| Friflo                 | 100000  |  38.218 μs |  5.6869 μs |  5.8400 μs |  0.57 |    0.12 |         - |          NA |
|                        |         |            |            |            |       |         |           |             |
| FrentMaster            | 1000000 | 676.268 μs | 56.5642 μs | 65.1394 μs |  1.01 |    0.14 |         - |          NA |
| FrentBranch            | 1000000 | 546.930 μs | 72.8212 μs | 74.7820 μs |  0.82 |    0.14 |         - |          NA |
| FrentBranch_NativeView | 1000000 | 522.454 μs | 31.3138 μs | 36.0610 μs |  0.78 |    0.09 |    2184 B |          NA |
| FrentNative            | 1000000 | 740.548 μs | 40.9889 μs | 47.2029 μs |  1.11 |    0.13 |         - |          NA |
| Arch                   | 1000000 | 533.958 μs | 33.9342 μs | 36.3092 μs |  0.80 |    0.10 |         - |          NA |
| Friflo                 | 1000000 | 508.894 μs | 39.7058 μs | 45.7252 μs |  0.76 |    0.10 |         - |          NA |
