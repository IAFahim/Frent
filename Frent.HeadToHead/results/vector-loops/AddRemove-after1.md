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
| FrentNative | 10000   |    347.3 μs |     7.97 μs |    11.93 μs |    349.4 μs |         - |
|             |         |             |             |             |             |           |
| FrentNative | 100000  |  3,489.9 μs |    26.63 μs |    37.33 μs |  3,484.4 μs |         - |
|             |         |             |             |             |             |           |
| FrentNative | 1000000 | 53,687.7 μs | 2,048.37 μs | 3,065.90 μs | 55,283.4 μs |         - |
