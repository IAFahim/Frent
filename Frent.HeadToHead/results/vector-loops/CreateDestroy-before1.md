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
| FrentNative | 10000   |    201.3 μs |  11.57 μs |  17.31 μs |         - |
|             |         |             |           |           |           |
| FrentNative | 100000  |  2,222.7 μs |  30.88 μs |  46.22 μs |         - |
|             |         |             |           |           |           |
| FrentNative | 1000000 | 30,628.5 μs | 532.64 μs | 797.23 μs |         - |
