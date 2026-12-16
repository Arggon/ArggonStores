using BenchmarkDotNet.Attributes;
using BenchmarkDotNet.Running;
using Clean.Api;
using Clean.Domain;

namespace Clean.Benchmarks;

[MemoryDiagnoser]
public class ReportBenchmarks
{
    private readonly ReportService _service = new();
    private readonly IReadOnlyList<Order> _orders = new[]
    {
        new Order { Id = Guid.NewGuid(), CustomerName = "Ada", Total = 42m }
    };

    [Benchmark]
    public string BuildReport() => _service.BuildReport(_orders);
}

public static class Program
{
    public static void Main(string[] args) => BenchmarkRunner.Run<ReportBenchmarks>();
}
