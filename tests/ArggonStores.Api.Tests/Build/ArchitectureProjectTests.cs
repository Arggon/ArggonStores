using System.Xml.Linq;
using Xunit;

namespace ArggonStores.Tests.Build;

/// <summary>
/// Architecture boundary tests (Clean Architecture):
/// - Application may depend only on Domain (and the shared DTO project).
/// - Domain may depend on nothing from the other layers.
/// Enforced by scanning the csproj files for forbidden ProjectReference /
/// PackageReference entries (spec-application-dependency-isolation-006).
/// </summary>
public class ArchitectureProjectTests
{
    // bin/Debug/net10.0 -> tests/ArggonStores.Api.Tests -> tests -> repo root
    private static readonly string RepoRoot = Path.GetFullPath(
        Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", ".."));

    /// <summary>
    /// NuGet packages that pull infrastructure concerns (persistence, hosting,
    /// orchestration) into a layer that must stay persistence-agnostic.
    /// </summary>
    private static readonly string[] InfraPackageMarkers =
    [
        "Aspire",
        "Npgsql",
        "ArggonStores.Infrastructure",
        "ArggonStores.Api",
    ];

    [Fact]
    public void Application_DoesNotReferenceInfrastructureOrApi()
    {
        var projectFile = XDocument.Load(ApplicationProjectPath);

        var violations = GetReferences(projectFile)
            .Where(r => ForbiddenForApplication(r))
            .ToList();

        Assert.True(violations.Count == 0,
            $"ArggonStores.Application violates Clean Architecture boundaries " +
            $"(Application may only reference ArggonStores.Domain and ArggonStores.Shared). " +
            $"Forbidden references found:\n  - {string.Join("\n  - ", violations)}");
    }

    [Fact]
    public void Domain_DoesNotReferenceOtherLayers()
    {
        var projectFile = XDocument.Load(DomainProjectPath);

        var violations = GetReferences(projectFile)
            .Where(r => ForbiddenForDomain(r))
            .ToList();

        Assert.True(violations.Count == 0,
            $"ArggonStores.Domain violates Clean Architecture boundaries " +
            $"(Domain must not reference Application, Infrastructure, Api, or any NuGet package). " +
            $"Forbidden references found:\n  - {string.Join("\n  - ", violations)}");
    }

    private static string ApplicationProjectPath => ApiProjectPath("ArggonStores.Application");

    private static string DomainProjectPath => ApiProjectPath("ArggonStores.Domain");

    private static string ApiProjectPath(string projectName) => Path.Combine(
        RepoRoot, "src", "api", projectName, $"{projectName}.csproj");

    private static IEnumerable<string> GetReferences(XDocument projectFile)
    {
        // Handles both plain and MSBuild-namespace-qualified elements,
        // matching the pattern used in SharedProjectTests.
        foreach (var name in new[] { "ProjectReference", "PackageReference" })
        {
            var elements = projectFile.Descendants(name)
                .Concat(projectFile.Descendants("{http://schemas.microsoft.com/developer/msbuild/2003}" + name));

            foreach (var element in elements)
            {
                var include = element.Attribute("Include")?.Value;
                if (include is not null)
                {
                    yield return $"{name}: {include}";
                }
            }
        }
    }

    private static bool ForbiddenForApplication(string reference)
    {
        // No project references to Infrastructure or Api, ever.
        if (reference.Contains("ArggonStores.Infrastructure", StringComparison.OrdinalIgnoreCase) ||
            reference.Contains("ArggonStores.Api", StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        // No infrastructure-flavored NuGet packages (persistence/hosting concerns).
        if (reference.StartsWith("PackageReference:", StringComparison.Ordinal) &&
            InfraPackageMarkers.Any(marker =>
                reference.Contains(marker, StringComparison.OrdinalIgnoreCase)))
        {
            return true;
        }

        return false;
    }

    private static bool ForbiddenForDomain(string reference) =>
        reference.Contains("ArggonStores.Application", StringComparison.OrdinalIgnoreCase) ||
        reference.Contains("ArggonStores.Infrastructure", StringComparison.OrdinalIgnoreCase) ||
        reference.Contains("ArggonStores.Api", StringComparison.OrdinalIgnoreCase) ||
        reference.StartsWith("PackageReference:", StringComparison.Ordinal);
}
