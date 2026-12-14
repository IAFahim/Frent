```

BenchmarkDotNet v0.14.0, Ubuntu 24.04.5 LTS (Noble Numbat)
Intel Xeon Processor 2.10GHz, 1 CPU, 4 logical and 4 physical cores
.NET SDK 10.0.116
  [Host] : .NET 10.0.16 (10.0.1626.57010), X64 RyuJIT AVX-512F+CD+BW+DQ+VL+VBMI
  H2H    : .NET 10.0.16 (10.0.1626.57010), X64 RyuJIT AVX-512F+CD+BW+DQ+VL+VBMI

Job=H2H  InvocationCount=1  IterationCount=15  
IterationTime=250ms  LaunchCount=2  UnrollFactor=1  
WarmupCount=3  Categories=QueryWide  

```
| Method           | N       | Mean          | Error         | StdDev        | Median        | Ratio | RatioSD | Gen0      | Gen1      | Gen2      | Allocated   | Alloc Ratio |
|----------------- |-------- |--------------:|--------------:|--------------:|--------------:|------:|--------:|----------:|----------:|----------:|------------:|------------:|
| FrentMaster      | 10000   |   1,989.91 μs |    168.929 μs |    242.273 μs |   1,892.98 μs |  1.01 |    0.16 |         - |         - |         - |   2390056 B |        1.00 |
| FrentBranch      | 10000   |   1,147.81 μs |     98.566 μs |    141.360 μs |   1,126.79 μs |  0.58 |    0.09 |         - |         - |         - |           - |        0.00 |
| FrentBranch_Bulk | 10000   |      34.90 μs |      4.351 μs |      6.100 μs |      36.70 μs |  0.02 |    0.00 |         - |         - |         - |           - |        0.00 |
|                  |         |               |               |               |               |       |         |           |           |           |             |             |
| FrentMaster      | 100000  |  23,997.56 μs |  2,688.014 μs |  3,940.056 μs |  21,962.75 μs |  1.02 |    0.23 |         - |         - |         - |  20861712 B |        1.00 |
| FrentBranch      | 100000  |  11,555.91 μs |  1,499.587 μs |  2,244.511 μs |  10,556.61 μs |  0.49 |    0.12 |         - |         - |         - |           - |        0.00 |
| FrentBranch_Bulk | 100000  |     243.06 μs |     36.942 μs |     55.293 μs |     222.47 μs |  0.01 |    0.00 |         - |         - |         - |           - |        0.00 |
|                  |         |               |               |               |               |       |         |           |           |           |             |             |
| FrentMaster      | 1000000 | 233,472.84 μs | 11,601.918 μs | 16,639.125 μs | 229,589.54 μs |  1.00 |    0.10 | 1000.0000 | 1000.0000 | 1000.0000 | 184473088 B |        1.00 |
| FrentBranch      | 1000000 | 120,389.09 μs |  8,483.412 μs | 12,166.656 μs | 115,464.13 μs |  0.52 |    0.06 |         - |         - |         - |           - |        0.00 |
| FrentBranch_Bulk | 1000000 |   4,361.70 μs |    241.543 μs |    354.051 μs |   4,341.62 μs |  0.02 |    0.00 |         - |         - |         - |           - |        0.00 |
