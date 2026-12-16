using BenchmarkDotNet.Attributes;
using BenchmarkDotNet.Running;

namespace Orders.Benchmarks;

[MemoryDiagnoser]
public class OrderBenchmarks
{
    [Benchmark]
    public decimal Total() => 19.00m;
}

public static class Program
{
    public static void Main(string[] args) => BenchmarkRunner.Run<OrderBenchmarks>();
}
