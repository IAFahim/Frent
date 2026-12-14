```

BenchmarkDotNet v0.14.0, Ubuntu 24.04.5 LTS (Noble Numbat)
Intel Xeon Processor 2.10GHz, 1 CPU, 4 logical and 4 physical cores
.NET SDK 10.0.116
  [Host] : .NET 10.0.16 (10.0.1626.57010), X64 RyuJIT AVX-512F+CD+BW+DQ+VL+VBMI
  H2H    : .NET 10.0.16 (10.0.1626.57010), X64 RyuJIT AVX-512F+CD+BW+DQ+VL+VBMI

Job=H2H  InvocationCount=1  IterationCount=15  
IterationTime=250ms  LaunchCount=2  UnrollFactor=1  
WarmupCount=3  Categories=QueryWide  

```
| Method           | N       | Mean          | Error         | StdDev        | Median        | Ratio | RatioSD | Gen0      | Gen1      | Gen2      | Allocated   | Alloc Ratio |
|----------------- |-------- |--------------:|--------------:|--------------:|--------------:|------:|--------:|----------:|----------:|----------:|------------:|------------:|
| FrentMaster      | 10000   |   2,523.94 μs |    399.289 μs |    546.552 μs |   2,876.14 μs |  1.05 |    0.32 |         - |         - |         - |   2390056 B |        1.00 |
| FrentBranch      | 10000   |   1,023.47 μs |    118.389 μs |    173.533 μs |     922.95 μs |  0.43 |    0.12 |         - |         - |         - |           - |        0.00 |
| FrentBranch_Bulk | 10000   |      26.49 μs |      2.863 μs |      3.919 μs |      24.94 μs |  0.01 |    0.00 |         - |         - |         - |           - |        0.00 |
|                  |         |               |               |               |               |       |         |           |           |           |             |             |
| FrentMaster      | 100000  |  25,918.07 μs |  4,335.240 μs |  6,354.539 μs |  22,743.45 μs |  1.05 |    0.34 |         - |         - |         - |  20861712 B |        1.00 |
| FrentBranch      | 100000  |  10,946.22 μs |    461.895 μs |    632.247 μs |  10,844.72 μs |  0.44 |    0.10 |         - |         - |         - |           - |        0.00 |
| FrentBranch_Bulk | 100000  |     296.60 μs |     28.324 μs |     41.517 μs |     294.23 μs |  0.01 |    0.00 |         - |         - |         - |           - |        0.00 |
|                  |         |               |               |               |               |       |         |           |           |           |             |             |
| FrentMaster      | 1000000 | 244,739.55 μs | 27,363.386 μs | 39,243.754 μs | 227,027.39 μs |  1.02 |    0.21 | 1000.0000 | 1000.0000 | 1000.0000 | 184473088 B |        1.00 |
| FrentBranch      | 1000000 | 126,401.26 μs | 10,509.890 μs | 15,072.971 μs | 123,650.25 μs |  0.53 |    0.09 |         - |         - |         - |           - |        0.00 |
| FrentBranch_Bulk | 1000000 |   4,390.77 μs |    427.270 μs |    639.517 μs |   4,111.01 μs |  0.02 |    0.00 |         - |         - |         - |           - |        0.00 |
