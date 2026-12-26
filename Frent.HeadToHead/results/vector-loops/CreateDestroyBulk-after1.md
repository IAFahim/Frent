```

BenchmarkDotNet v0.14.0, Ubuntu 24.04.5 LTS (Noble Numbat)
Intel Xeon Processor, 1 CPU, 4 logical and 4 physical cores
.NET SDK 10.0.116
  [Host] : .NET 10.0.16 (10.0.1626.57010), X64 RyuJIT AVX-512F+CD+BW+DQ+VL+VBMI
  H2H    : .NET 10.0.16 (10.0.1626.57010), X64 RyuJIT AVX-512F+CD+BW+DQ+VL+VBMI

Job=H2H  InvocationCount=1  IterationCount=15  
IterationTime=250ms  LaunchCount=2  UnrollFactor=1  
WarmupCount=3  Categories=CreateDestroyBulk  

```
| Method      | N       | Mean        | Error      | StdDev     | Allocated |
|------------ |-------- |------------:|-----------:|-----------:|----------:|
| FrentNative | 10000   |    42.22 μs |   4.007 μs |   5.618 μs |         - |
|             |         |             |            |            |           |
| FrentNative | 100000  |   372.10 μs |  22.363 μs |  31.350 μs |         - |
|             |         |             |            |            |           |
| FrentNative | 1000000 | 6,112.74 μs | 478.209 μs | 715.761 μs |         - |
