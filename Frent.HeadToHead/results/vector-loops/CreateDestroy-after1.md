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
| Method      | N       | Mean        | Error     | StdDev    | Allocated |
|------------ |-------- |------------:|----------:|----------:|----------:|
| FrentNative | 10000   |    257.6 μs |  44.31 μs |  64.95 μs |         - |
|             |         |             |           |           |           |
| FrentNative | 100000  |  2,194.2 μs |  33.92 μs |  50.78 μs |         - |
|             |         |             |           |           |           |
| FrentNative | 1000000 | 27,954.6 μs | 577.37 μs | 864.19 μs |         - |
