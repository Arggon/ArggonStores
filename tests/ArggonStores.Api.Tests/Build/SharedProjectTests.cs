using System.Xml.Linq;
using Xunit;

namespace ArggonStores.Tests.Build;

public class SharedProjectTests
{
    private static readonly string SharedProjectPath = Path.GetFullPath(
        Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", "src", "shared", "ArggonStores.Shared", "ArggonStores.Shared.csproj"));

    [Fact]
    public void SharedProject_HasNoNuGetPackageReferences()
    {
        var projectFile = XDocument.Load(SharedProjectPath);
        var packageRefs = projectFile.Descendants("{http://schemas.microsoft.com/developer/msbuild/2003}PackageReference")
            .Concat(projectFile.Descendants("PackageReference"))
            .ToList();

        Assert.Empty(packageRefs);
    }
}
