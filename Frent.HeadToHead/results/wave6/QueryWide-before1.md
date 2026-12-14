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
| Method      | N       | Mean       | Error      | StdDev     | Median     | Ratio | RatioSD | Gen0      | Gen1      | Gen2      | Allocated | Alloc Ratio |
|------------ |-------- |-----------:|-----------:|-----------:|-----------:|------:|--------:|----------:|----------:|----------:|----------:|------------:|
| FrentMaster | 10000   |   1.925 ms |  0.0477 ms |  0.0684 ms |   1.902 ms |  1.00 |    0.05 |         - |         - |         - |   2.28 MB |        1.00 |
| FrentBranch | 10000   |   3.136 ms |  0.2229 ms |  0.3336 ms |   3.117 ms |  1.63 |    0.18 |         - |         - |         - |   1.34 MB |        0.59 |
|             |         |            |            |            |            |       |         |           |           |           |           |             |
| FrentMaster | 100000  |  24.686 ms |  3.2852 ms |  4.7116 ms |  21.818 ms |  1.03 |    0.26 |         - |         - |         - |   19.9 MB |        1.00 |
| FrentBranch | 100000  |  27.445 ms |  3.9962 ms |  5.8575 ms |  25.256 ms |  1.15 |    0.30 |         - |         - |         - |   12.4 MB |        0.62 |
|             |         |            |            |            |            |       |         |           |           |           |           |             |
| FrentMaster | 1000000 | 252.922 ms | 25.6888 ms | 36.8421 ms | 242.438 ms |  1.02 |    0.19 | 1000.0000 | 1000.0000 | 1000.0000 | 175.93 MB |        1.00 |
| FrentBranch | 1000000 | 227.932 ms | 12.7759 ms | 18.7267 ms | 222.653 ms |  0.92 |    0.14 |         - |         - |         - | 115.93 MB |        0.66 |
