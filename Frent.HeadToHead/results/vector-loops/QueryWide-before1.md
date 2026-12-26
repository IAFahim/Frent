```

BenchmarkDotNet v0.14.0, Ubuntu 24.04.5 LTS (Noble Numbat)
Intel Xeon Processor, 1 CPU, 4 logical and 4 physical cores
.NET SDK 10.0.116
  [Host] : .NET 10.0.16 (10.0.1626.57010), X64 RyuJIT AVX-512F+CD+BW+DQ+VL+VBMI
  H2H    : .NET 10.0.16 (10.0.1626.57010), X64 RyuJIT AVX-512F+CD+BW+DQ+VL+VBMI

Job=H2H  InvocationCount=1  IterationCount=15  
IterationTime=250ms  LaunchCount=2  UnrollFactor=1  
WarmupCount=3  Categories=QueryWide  

```
| Method      | N       | Mean      | Error     | StdDev    | Allocated |
|------------ |-------- |----------:|----------:|----------:|----------:|
| FrentNative | 10000   |  3.004 μs | 0.1881 μs | 0.2637 μs |         - |
|             |         |           |           |           |           |
| FrentNative | 100000  |  8.177 μs | 0.5900 μs | 0.8648 μs |         - |
|             |         |           |           |           |           |
| FrentNative | 1000000 | 43.783 μs | 2.0287 μs | 3.0365 μs |         - |
