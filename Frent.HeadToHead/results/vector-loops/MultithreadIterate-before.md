```

BenchmarkDotNet v0.14.0, Ubuntu 24.04.5 LTS (Noble Numbat)
Intel Xeon Processor, 1 CPU, 4 logical and 4 physical cores
.NET SDK 10.0.116
  [Host] : .NET 10.0.16 (10.0.1626.57010), X64 RyuJIT AVX-512F+CD+BW+DQ+VL+VBMI
  H2H    : .NET 10.0.16 (10.0.1626.57010), X64 RyuJIT AVX-512F+CD+BW+DQ+VL+VBMI

Job=H2H  IterationCount=10  IterationTime=250ms  
LaunchCount=2  WarmupCount=3  Categories=MultithreadIterate  

```
| Method      | N       | Mean       | Error      | StdDev     | Ratio | RatioSD | Allocated | Alloc Ratio |
|------------ |-------- |-----------:|-----------:|-----------:|------:|--------:|----------:|------------:|
| FrentMaster | 10000   |  10.511 μs |  0.3568 μs |  0.4109 μs |  1.00 |    0.05 |         - |          NA |
| FrentNative | 10000   |   6.107 μs |  1.0242 μs |  1.1794 μs |  0.58 |    0.11 |         - |          NA |
|             |         |            |            |            |       |         |           |             |
| FrentMaster | 100000  |  35.168 μs |  2.1146 μs |  2.2626 μs |  1.00 |    0.09 |         - |          NA |
| FrentNative | 100000  |  22.627 μs |  0.2096 μs |  0.2242 μs |  0.65 |    0.04 |         - |          NA |
|             |         |            |            |            |       |         |           |             |
| FrentMaster | 1000000 | 374.780 μs | 29.1746 μs | 32.4275 μs |  1.01 |    0.12 |         - |          NA |
| FrentNative | 1000000 | 276.035 μs |  8.6193 μs |  9.2225 μs |  0.74 |    0.06 |         - |          NA |
