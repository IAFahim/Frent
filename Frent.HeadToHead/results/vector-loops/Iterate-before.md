```

BenchmarkDotNet v0.14.0, Ubuntu 24.04.5 LTS (Noble Numbat)
Intel Xeon Processor, 1 CPU, 4 logical and 4 physical cores
.NET SDK 10.0.116
  [Host] : .NET 10.0.16 (10.0.1626.57010), X64 RyuJIT AVX-512F+CD+BW+DQ+VL+VBMI
  H2H    : .NET 10.0.16 (10.0.1626.57010), X64 RyuJIT AVX-512F+CD+BW+DQ+VL+VBMI

Job=H2H  IterationCount=10  IterationTime=250ms  
LaunchCount=2  WarmupCount=3  Categories=Iterate  

```
| Method      | N       | Mean         | Error      | StdDev     | Median       | Ratio | RatioSD | Allocated | Alloc Ratio |
|------------ |-------- |-------------:|-----------:|-----------:|-------------:|------:|--------:|----------:|------------:|
| FrentMaster | 10000   |     8.638 μs |  0.0428 μs |  0.0457 μs |     8.636 μs |  1.00 |    0.01 |         - |          NA |
| FrentNative | 10000   |     7.625 μs |  0.0127 μs |  0.0141 μs |     7.624 μs |  0.88 |    0.00 |         - |          NA |
|             |         |              |            |            |              |       |         |           |             |
| FrentMaster | 100000  |   100.392 μs |  1.1391 μs |  1.1698 μs |   101.372 μs |  1.00 |    0.02 |         - |          NA |
| FrentNative | 100000  |    98.226 μs |  0.2375 μs |  0.2640 μs |    98.239 μs |  0.98 |    0.01 |         - |          NA |
|             |         |              |            |            |              |       |         |           |             |
| FrentMaster | 1000000 | 1,081.989 μs |  6.6409 μs |  7.3813 μs | 1,085.169 μs |  1.00 |    0.01 |         - |          NA |
| FrentNative | 1000000 | 1,012.236 μs | 11.3247 μs | 13.0415 μs | 1,012.783 μs |  0.94 |    0.01 |         - |          NA |
