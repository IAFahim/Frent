```

BenchmarkDotNet v0.14.0, Ubuntu 24.04.5 LTS (Noble Numbat)
Intel Xeon Processor 2.30GHz, 1 CPU, 4 logical and 4 physical cores
.NET SDK 10.0.116
  [Host] : .NET 10.0.16 (10.0.1626.57010), X64 RyuJIT AVX-512F+CD+BW+DQ+VL+VBMI
  H2H    : .NET 10.0.16 (10.0.1626.57010), X64 RyuJIT AVX-512F+CD+BW+DQ+VL+VBMI

Job=H2H  InvocationCount=1  IterationCount=15  
IterationTime=250ms  LaunchCount=2  UnrollFactor=1  
WarmupCount=3  Categories=CreateDestroyBulk  

```
| Method      | N       | Mean         | Error        | StdDev       | Gen0      | Gen1      | Gen2      | Allocated  |
|------------ |-------- |-------------:|-------------:|-------------:|----------:|----------:|----------:|-----------:|
| FrentNative | 10000   |     46.48 μs |     3.685 μs |     5.165 μs |         - |         - |         - |          - |
| Arch        | 10000   |    162.53 μs |    10.750 μs |    15.418 μs |         - |         - |         - |   776432 B |
| Friflo      | 10000   |    379.62 μs |    14.066 μs |    20.173 μs |         - |         - |         - |  1059752 B |
|             |         |              |              |              |           |           |           |            |
| FrentNative | 100000  |    354.06 μs |    13.663 μs |    20.027 μs |         - |         - |         - |          - |
| Arch        | 100000  |  1,943.54 μs |   158.966 μs |   222.848 μs |         - |         - |         - |  7335368 B |
| Friflo      | 100000  |  4,524.89 μs |   142.827 μs |   209.353 μs | 1000.0000 | 1000.0000 | 1000.0000 |  8954848 B |
|             |         |              |              |              |           |           |           |            |
| FrentNative | 1000000 | 11,839.62 μs | 1,132.365 μs | 1,624.004 μs |         - |         - |         - |          - |
| Arch        | 1000000 | 36,558.96 μs | 1,826.864 μs | 2,677.794 μs |         - |         - |         - | 69281432 B |
| Friflo      | 1000000 | 46,463.99 μs | 2,992.858 μs | 4,479.569 μs | 1000.0000 | 1000.0000 | 1000.0000 | 76430792 B |
