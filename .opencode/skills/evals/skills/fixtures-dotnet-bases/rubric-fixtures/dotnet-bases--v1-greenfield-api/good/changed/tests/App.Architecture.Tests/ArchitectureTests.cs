using Orders.Domain;
using Xunit;

namespace Orders.Architecture.Tests;

public class ArchitectureTests
{
    [Fact]
    public void Domain_HasNoInfrastructureOrEfCoreReferences()
    {
        var referenced = typeof(Order).Assembly.GetReferencedAssemblies()
            .Select(a => a.Name ?? string.Empty)
            .ToArray();
        Assert.DoesNotContain(referenced, n => n.Contains("Infrastructure", StringComparison.Ordinal));
        Assert.DoesNotContain(referenced, n => n.Contains("EntityFrameworkCore", StringComparison.Ordinal));
    }
}
