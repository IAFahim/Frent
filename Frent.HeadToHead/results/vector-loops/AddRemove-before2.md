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
| Method      | N       | Mean        | Error       | StdDev      | Median      | Allocated |
|------------ |-------- |------------:|------------:|------------:|------------:|----------:|
| FrentNative | 10000   |    354.0 μs |    12.68 μs |    18.98 μs |    342.7 μs |         - |
|             |         |             |             |             |             |           |
| FrentNative | 100000  |  3,498.6 μs |    29.58 μs |    42.42 μs |  3,500.4 μs |         - |
|             |         |             |             |             |             |           |
| FrentNative | 1000000 | 46,905.3 μs | 3,017.99 μs | 4,517.19 μs | 46,683.8 μs |         - |
