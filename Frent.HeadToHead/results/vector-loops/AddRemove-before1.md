```

BenchmarkDotNet v0.14.0, Ubuntu 24.04.5 LTS (Noble Numbat)
Intel Xeon Processor, 1 CPU, 4 logical and 4 physical cores
.NET SDK 10.0.116
  [Host] : .NET 10.0.16 (10.0.1626.57010), X64 RyuJIT AVX-512F+CD+BW+DQ+VL+VBMI
  H2H    : .NET 10.0.16 (10.0.1626.57010), X64 RyuJIT AVX-512F+CD+BW+DQ+VL+VBMI

Job=H2H  InvocationCount=1  IterationCount=15  
IterationTime=250ms  LaunchCount=2  UnrollFactor=1  
WarmupCount=3  Categories=AddRemove  

```
| Method      | N       | Mean        | Error       | StdDev      | Allocated |
|------------ |-------- |------------:|------------:|------------:|----------:|
| FrentNative | 10000   |    351.4 μs |     9.30 μs |    13.63 μs |         - |
|             |         |             |             |             |           |
| FrentNative | 100000  |  3,509.2 μs |    20.96 μs |    29.39 μs |         - |
|             |         |             |             |             |           |
| FrentNative | 1000000 | 54,592.6 μs | 2,587.65 μs | 3,873.08 μs |         - |
