// Frent.Native.Benchmarks - BenchmarkDotNet suite for Frent.Native's chunk and shared components.
// Usage (from the repo root):
//   dotnet run -c Release --project Frent.Native.Benchmarks -- --filter '*Chunk*'
//   dotnet run -c Release --project Frent.Native.Benchmarks -- --filter '*Chunk*' --job short
//   dotnet run -c Release --project Frent.Native.Benchmarks -- --list flat
using BenchmarkDotNet.Running;

namespace Frent.Native.Benchmarks;

public static class Program
{
    public static void Main(string[] args) => BenchmarkSwitcher.FromAssembly(typeof(Program).Assembly).Run(args);
}
