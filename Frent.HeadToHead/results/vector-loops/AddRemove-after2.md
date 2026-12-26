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
| FrentNative | 10000   |    346.9 μs |     8.35 μs |    11.71 μs |         - |
|             |         |             |             |             |           |
| FrentNative | 100000  |  3,500.0 μs |    23.62 μs |    34.62 μs |         - |
|             |         |             |             |             |           |
| FrentNative | 1000000 | 53,666.8 μs | 2,430.94 μs | 3,638.52 μs |         - |
