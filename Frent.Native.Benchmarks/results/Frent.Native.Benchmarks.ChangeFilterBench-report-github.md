```

BenchmarkDotNet v0.14.0, Ubuntu 24.04.5 LTS (Noble Numbat)
Intel Xeon Processor 2.10GHz, 1 CPU, 4 logical and 4 physical cores
.NET SDK 10.0.116
  [Host]   : .NET 10.0.16 (10.0.1626.57010), X64 RyuJIT AVX-512F+CD+BW+DQ+VL+VBMI
  ShortRun : .NET 10.0.16 (10.0.1626.57010), X64 RyuJIT AVX-512F+CD+BW+DQ+VL+VBMI

Job=ShortRun  IterationCount=3  LaunchCount=1  
WarmupCount=3  

```
| Method                                 | N       | Layout    | Mean        | Error       | StdDev    | Ratio | RatioSD | Allocated | Alloc Ratio |
|--------------------------------------- |-------- |---------- |------------:|------------:|----------:|------:|--------:|----------:|------------:|
| **WritesOnly**                             | **1000000** | **Spread**    |    **90.46 μs** |   **126.30 μs** |  **6.923 μs** |  **0.05** |    **0.00** |         **-** |          **NA** |
| Unfiltered_ForEach                     | 1000000 | Spread    | 1,716.65 μs |   517.21 μs | 28.350 μs |  1.00 |    0.02 |         - |          NA |
| ChangeFiltered_ForEach                 | 1000000 | Spread    | 1,699.12 μs | 1,555.27 μs | 85.250 μs |  0.99 |    0.05 |         - |          NA |
| ChangeFiltered_CalculateEntityCount    | 1000000 | Spread    |   112.67 μs |   202.43 μs | 11.096 μs |  0.07 |    0.01 |         - |          NA |
| Unfiltered_ScheduleParallelForEach     | 1000000 | Spread    |   926.83 μs |   715.34 μs | 39.210 μs |  0.54 |    0.02 |         - |          NA |
| ChangeFiltered_ScheduleParallelForEach | 1000000 | Spread    |   850.86 μs |   364.09 μs | 19.957 μs |  0.50 |    0.01 |         - |          NA |
|                                        |         |           |             |             |           |       |         |           |             |
| **WritesOnly**                             | **1000000** | **Clustered** |    **32.94 μs** |    **79.26 μs** |  **4.345 μs** |  **0.02** |    **0.00** |         **-** |          **NA** |
| Unfiltered_ForEach                     | 1000000 | Clustered | 1,633.94 μs | 1,341.58 μs | 73.537 μs |  1.00 |    0.06 |         - |          NA |
| ChangeFiltered_ForEach                 | 1000000 | Clustered |    57.31 μs |    88.59 μs |  4.856 μs |  0.04 |    0.00 |         - |          NA |
| ChangeFiltered_CalculateEntityCount    | 1000000 | Clustered |    50.62 μs |    22.54 μs |  1.236 μs |  0.03 |    0.00 |         - |          NA |
| Unfiltered_ScheduleParallelForEach     | 1000000 | Clustered |   966.98 μs |   834.53 μs | 45.743 μs |  0.59 |    0.03 |         - |          NA |
| ChangeFiltered_ScheduleParallelForEach | 1000000 | Clustered |    88.57 μs |    47.93 μs |  2.627 μs |  0.05 |    0.00 |         - |          NA |
