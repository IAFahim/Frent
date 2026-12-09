# Frent baseline, 2026-12-09

Original upstream `itsBuggingMe/Frent` and fork `IAFahim/Frent` both resolved to master commit [88e388a](https://github.com/itsBuggingMe/Frent/commit/88e388ad3de7b2d7f5add30d97136d7db94b5732), Git tree `4123d8b78b06369589c179bfefdbe86c4766f0e9`. The measured runtime and generator sources were unmodified. No Unity comparison, post-change speedup or unmanaged-storage claim.

## Reproduce

Apply only this benchmark directory to the pinned tree. From the repository root, with .NET SDK 10.0.401:

```sh
export DOTNET_PROCESSOR_COUNT=4 FRENT_BDN_ISOLATED=1
dotnet build Frent.Baseline/Frent.Baseline.csproj -m:1 -c Release -p:GeneratePackageOnBuild=false
dotnet Frent.Baseline/bin/Release/net10.0/Frent.Baseline.dll --check
dotnet Frent.Baseline/bin/Release/net10.0/Frent.Baseline.dll --filter '*'
```

BenchmarkDotNet 0.14.0, Release, out-of-process .NET 10.0.12 x64 RyuJIT; concurrent workstation GC; Linux (Debian 13), virtual AMD EPYC 9V74, nine logical CPUs visible to OS, four reported to .NET. Three warmup and seven requested measured iterations, one process launch per workload, target 180 ms. All ten workloads executed. Process priority was not elevated. Results are per batch, **not per entity**. All timings are means.

| Workload | Entities visited | Mean µs | SD µs | Managed B/batch reported by BDN |
|---|---:|---:|---:|---:|
| Iterate one int component | 16,384 | 36.04 | 0.356 | — |
| Iterate two and sum both | 16,384 | 44.87 | 1.751 | — |
| Iterate four and sum all | 16,384 | 38.73 | 0.982 | — |
| Cached required A, excluded Skip | 8,192 of 16,384 | 18.05 | 0.488 | — |
| Create entities with A | 16,384 | 439.2 | 17.69 | 845,616 |
| Destroy entities with A | 16,384 | 1,178.0 | 51.12 | — |
| Add Extra | 16,384 | 3,696.9 | 92.27 | 362,600 |
| Remove Extra | 16,384 | 2,585.9 | 36.24 | — |
| Single-thread update, add one to a counter | 16,384 | 7.389 | 0.0637 | — |
| Parallel update, same operation | 16,384 | 4.728 | 0.4026 | — |

Off-clock setup creates the world and initial entities for each structural operation. Create and Add grow previously empty destinations; these are **not** warmed-capacity allocation figures. Iteration setup forces one timed invocation per measurement for the four structural rows; BDN flagged those measurement intervals as short. Those rows also shifted materially in a separate in-process smoke run: use fresh out-of-process baseline/candidate pairs with the same settings and longer samples before claiming a speedup. Reads reuse cached queries; updates include dispatch/synchronization. `--check` compares the four timed traversal sums with independent expectations, then verifies whole-batch membership, payloads, and update results for the four structural and two update methods over 16,384 entities. Six planted interior faults confirm that the checker rejects missing or incorrect work. A dash is BDN's displayed allocation result; it is not proof of absolute zero on arbitrary workers or runtimes.

Untouched net10.0 core clean rebuild with warnings promoted to errors fails CS1591 for `QueryIterationExtensions.Delegate<T>` (line 24) and `Inline<TAction, T>` (line 53). This does not prevent running the unchanged base for measurement and is not a passing strict build.

Source-size baseline via `git ls-tree -r --name-only HEAD -- Frent Frent.Generator Frent.Variadic.Generator` and counting nonblank lines in checked-in UTF-8 files: 13,278 core C# + 1,236 generator C# + 552 variadic-generator C# = **15,066** C# lines. Seven generation templates add 610 (15,676 C# + templates); three project files add 74 (15,750 total). Generated build outputs are excluded. Keep the same denominator for subsequent comparisons.

Full BDN tables: [iteration](results/Reads.csv), [structural](results/Structural.csv), [updates](results/Updates.csv).
