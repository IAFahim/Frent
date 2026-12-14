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
| Method      | N       | Mean       | Error      | StdDev     | Ratio | RatioSD | Gen0      | Gen1      | Gen2      | Allocated | Alloc Ratio |
|------------ |-------- |-----------:|-----------:|-----------:|------:|--------:|----------:|----------:|----------:|----------:|------------:|
| FrentMaster | 10000   |   2.001 ms |  0.0888 ms |  0.1245 ms |  1.00 |    0.08 |         - |         - |         - |   2.28 MB |        1.00 |
| FrentBranch | 10000   |   2.550 ms |  0.3607 ms |  0.5173 ms |  1.28 |    0.27 |         - |         - |         - |   1.34 MB |        0.59 |
|             |         |            |            |            |       |         |           |           |           |           |             |
| FrentMaster | 100000  |  24.916 ms |  3.0610 ms |  4.4868 ms |  1.03 |    0.25 |         - |         - |         - |   19.9 MB |        1.00 |
| FrentBranch | 100000  |  23.968 ms |  2.4310 ms |  3.4079 ms |  0.99 |    0.21 |         - |         - |         - |   12.4 MB |        0.62 |
|             |         |            |            |            |       |         |           |           |           |           |             |
| FrentMaster | 1000000 | 263.010 ms | 27.9160 ms | 41.7833 ms |  1.02 |    0.22 | 1000.0000 | 1000.0000 | 1000.0000 | 175.93 MB |        1.00 |
| FrentBranch | 1000000 | 260.565 ms | 32.1395 ms | 48.1049 ms |  1.01 |    0.24 |         - |         - |         - | 115.93 MB |        0.66 |
