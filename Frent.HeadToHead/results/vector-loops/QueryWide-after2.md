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
| FrentNative | 10000   |  2.955 μs | 0.2739 μs | 0.3929 μs |         - |
|             |         |           |           |           |           |
| FrentNative | 100000  |  7.332 μs | 0.3486 μs | 0.4999 μs |         - |
|             |         |           |           |           |           |
| FrentNative | 1000000 | 43.405 μs | 1.8770 μs | 2.6920 μs |         - |
