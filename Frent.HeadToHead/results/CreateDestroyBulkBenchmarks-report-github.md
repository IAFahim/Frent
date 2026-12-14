```

BenchmarkDotNet v0.14.0, Ubuntu 24.04.5 LTS (Noble Numbat)
Intel Xeon Processor 2.10GHz, 1 CPU, 4 logical and 4 physical cores
.NET SDK 10.0.116
  [Host] : .NET 10.0.16 (10.0.1626.57010), X64 RyuJIT AVX-512F+CD+BW+DQ+VL+VBMI
  H2H    : .NET 10.0.16 (10.0.1626.57010), X64 RyuJIT AVX-512F+CD+BW+DQ+VL+VBMI

Job=H2H  InvocationCount=1  IterationCount=15  
IterationTime=250ms  LaunchCount=2  UnrollFactor=1  
WarmupCount=3  Categories=CreateDestroyBulk  

```
| Method      | N       | Mean         | Error        | StdDev      | Gen0      | Gen1      | Gen2      | Allocated  |
|------------ |-------- |-------------:|-------------:|------------:|----------:|----------:|----------:|-----------:|
| FrentNative | 10000   |     63.80 μs |    12.002 μs |    17.21 μs |         - |         - |         - |          - |
| Arch        | 10000   |    177.66 μs |     8.842 μs |    11.80 μs |         - |         - |         - |   776432 B |
| Friflo      | 10000   |    473.56 μs |    49.789 μs |    71.41 μs |         - |         - |         - |  1060424 B |
|             |         |              |              |             |           |           |           |            |
| FrentNative | 100000  |    684.70 μs |    93.925 μs |   140.58 μs |         - |         - |         - |          - |
| Arch        | 100000  |  3,217.65 μs |   233.063 μs |   341.62 μs |         - |         - |         - |  7335368 B |
| Friflo      | 100000  |  6,493.41 μs |   205.663 μs |   294.96 μs | 1000.0000 | 1000.0000 | 1000.0000 |  8955520 B |
|             |         |              |              |             |           |           |           |            |
| FrentNative | 1000000 | 15,947.25 μs | 1,217.195 μs | 1,821.84 μs |         - |         - |         - |          - |
| Arch        | 1000000 | 37,721.51 μs | 3,012.562 μs | 4,509.06 μs |         - |         - |         - | 69281432 B |
| Friflo      | 1000000 | 64,045.12 μs | 4,852.866 μs | 7,263.54 μs | 1000.0000 | 1000.0000 | 1000.0000 | 76430744 B |
