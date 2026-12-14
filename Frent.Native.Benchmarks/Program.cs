// Frent.Native.Benchmarks - BenchmarkDotNet suite for change filters.
// Usage: dotnet run -c Release --project Frent.Native.Benchmarks -- --filter '*' [--job short|Dry]
using BenchmarkDotNet.Running;

namespace Frent.Native.Benchmarks;

public static class Program
{
    public static void Main(string[] args) => BenchmarkSwitcher.FromAssembly(typeof(Program).Assembly).Run(args);
}
