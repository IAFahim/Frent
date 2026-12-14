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
| FrentNative | 10000   |     52.56 μs |     6.244 μs |     8.955 μs |         - |         - |         - |          - |
| Arch        | 10000   |    172.65 μs |    15.198 μs |    22.748 μs |         - |         - |         - |   776432 B |
| Friflo      | 10000   |    366.48 μs |    11.711 μs |    17.166 μs |         - |         - |         - |  1059752 B |
|             |         |              |              |              |           |           |           |            |
| FrentNative | 100000  |    479.76 μs |    25.779 μs |    36.972 μs |         - |         - |         - |          - |
| Arch        | 100000  |  2,116.70 μs |   121.180 μs |   177.625 μs |         - |         - |         - |  7335368 B |
| Friflo      | 100000  |  4,543.20 μs |    60.389 μs |    84.657 μs | 1000.0000 | 1000.0000 | 1000.0000 |  8955520 B |
|             |         |              |              |              |           |           |           |            |
| FrentNative | 1000000 |  8,735.03 μs | 1,299.501 μs | 1,863.705 μs |         - |         - |         - |          - |
| Arch        | 1000000 | 26,473.81 μs |   557.818 μs |   800.006 μs |         - |         - |         - | 69281432 B |
| Friflo      | 1000000 | 48,093.29 μs | 2,701.945 μs | 4,044.144 μs | 1000.0000 | 1000.0000 | 1000.0000 | 76430768 B |
