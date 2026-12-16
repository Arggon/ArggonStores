using Clean.Domain;
using Xunit;

namespace Clean.Architecture.Tests;

public class ArchitectureTests
{
    [Fact]
    public void Domain_HasNoInfrastructureOrEfCoreReferences()
    {
        var referenced = typeof(Order).Assembly.GetReferencedAssemblies()
            .Select(name => name.Name ?? string.Empty)
            .ToArray();

        Assert.DoesNotContain(referenced, name => name.Contains("Infrastructure", StringComparison.Ordinal));
        Assert.DoesNotContain(referenced, name => name.Contains("EntityFrameworkCore", StringComparison.Ordinal));
    }
}
