```

BenchmarkDotNet v0.14.0, Ubuntu 24.04.5 LTS (Noble Numbat)
Intel Xeon Processor, 1 CPU, 4 logical and 4 physical cores
.NET SDK 10.0.116
  [Host] : .NET 10.0.16 (10.0.1626.57010), X64 RyuJIT AVX-512F+CD+BW+DQ+VL+VBMI
  H2H    : .NET 10.0.16 (10.0.1626.57010), X64 RyuJIT AVX-512F+CD+BW+DQ+VL+VBMI

Job=H2H  InvocationCount=1  IterationCount=15  
IterationTime=250ms  LaunchCount=2  UnrollFactor=1  
WarmupCount=3  Categories=CreateDestroy  

```
| Method      | N       | Mean        | Error       | StdDev      | Median      | Allocated |
|------------ |-------- |------------:|------------:|------------:|------------:|----------:|
| FrentNative | 10000   |    195.6 μs |     5.81 μs |     8.52 μs |    190.8 μs |         - |
|             |         |             |             |             |             |           |
| FrentNative | 100000  |  2,200.2 μs |    27.17 μs |    38.96 μs |  2,202.0 μs |         - |
|             |         |             |             |             |             |           |
| FrentNative | 1000000 | 29,995.6 μs | 1,223.19 μs | 1,830.81 μs | 29,441.1 μs |         - |
