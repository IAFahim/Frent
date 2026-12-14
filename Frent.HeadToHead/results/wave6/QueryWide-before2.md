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
| FrentMaster | 10000   |   2.045 ms |  0.1278 ms |  0.1873 ms |   1.959 ms |  1.01 |    0.12 |         - |         - |         - |   2.28 MB |        1.00 |
| FrentBranch | 10000   |   2.803 ms |  0.4564 ms |  0.6832 ms |   2.424 ms |  1.38 |    0.35 |         - |         - |         - |   1.34 MB |        0.59 |
|             |         |            |            |            |            |       |         |           |           |           |           |             |
| FrentMaster | 100000  |  24.168 ms |  2.4115 ms |  3.5347 ms |  22.600 ms |  1.02 |    0.20 |         - |         - |         - |   19.9 MB |        1.00 |
| FrentBranch | 100000  |  25.852 ms |  2.5383 ms |  3.5584 ms |  24.499 ms |  1.09 |    0.21 |         - |         - |         - |   12.4 MB |        0.62 |
|             |         |            |            |            |            |       |         |           |           |           |           |             |
| FrentMaster | 1000000 | 249.191 ms | 27.2020 ms | 39.0123 ms | 233.716 ms |  1.02 |    0.21 | 1000.0000 | 1000.0000 | 1000.0000 | 175.93 MB |        1.00 |
| FrentBranch | 1000000 | 259.355 ms | 27.6649 ms | 41.4075 ms | 249.586 ms |  1.06 |    0.22 |         - |         - |         - | 115.93 MB |        0.66 |
