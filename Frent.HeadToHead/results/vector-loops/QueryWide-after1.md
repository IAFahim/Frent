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
| FrentNative | 10000   |  3.488 μs | 0.6436 μs | 0.9230 μs |         - |
|             |         |           |           |           |           |
| FrentNative | 100000  |  8.144 μs | 0.2725 μs | 0.3820 μs |         - |
|             |         |           |           |           |           |
| FrentNative | 1000000 | 63.585 μs | 6.5752 μs | 9.6378 μs |         - |
