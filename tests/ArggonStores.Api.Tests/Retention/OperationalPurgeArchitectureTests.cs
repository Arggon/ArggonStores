using System.Text.RegularExpressions;

namespace ArggonStores.Tests.Retention;

/// <summary>
/// Architect arch tests for #1003b: archive DbSet allowlist, no destructive RunAsPlatform,
/// explicit StoreId on purge deletes.
/// </summary>
public class OperationalPurgeArchitectureTests
{
    private static readonly string RepoRoot = Path.GetFullPath(
        Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", ".."));

    private static readonly string[] ArchiveDbSetNames =
    [
        "FiscalArchiveBillingCharges",
        "FiscalArchiveBillingEvents",
        "FiscalArchiveMpPayments",
        "StoreLegalHoldEvents",
        "OperationalPurgeStepAudits",
        "OperationalPurgeAuthorizations",
    ];

    // Relative paths under src/ allowed to reference archive / legal-hold / purge-audit DbSets.
    private static readonly string[] ArchiveReferenceAllowlist =
    [
        "src/api/ArggonStores.Infrastructure/Data/PosDbContext.cs",
        "src/api/ArggonStores.Infrastructure/Data/Configurations/Retention/",
        "src/api/ArggonStores.Infrastructure/Retention/",
        "src/api/ArggonStores.Infrastructure/Migrations/",
        "src/api/ArggonStores.Domain/Entities/",
    ];

    [Fact]
    public void FiscalArchive_DbSet_References_AreAllowlisted()
    {
        var srcRoot = Path.Combine(RepoRoot, "src");
        var offenders = new List<string>();
        foreach (var file in Directory.EnumerateFiles(srcRoot, "*.cs", SearchOption.AllDirectories))
        {
            var relative = Path.GetRelativePath(RepoRoot, file).Replace('\\', '/');
            if (ArchiveReferenceAllowlist.Any(a =>
                    relative.Equals(a.TrimEnd('/'), StringComparison.OrdinalIgnoreCase)
                    || relative.StartsWith(a, StringComparison.OrdinalIgnoreCase)))
                continue;

            var text = File.ReadAllText(file);
            foreach (var name in ArchiveDbSetNames)
            {
                if (text.Contains(name, StringComparison.Ordinal))
                    offenders.Add($"{relative}: {name}");
            }
        }

        Assert.True(offenders.Count == 0,
            "Archive/legal-hold/purge-audit DbSets must stay on allowlisted paths (Security §8.2 / Architect):\n  - "
            + string.Join("\n  - ", offenders));
    }

    [Fact]
    public void OperationalPurge_DestructivePaths_Never_Call_RunAsPlatform()
    {
        var files = new[]
        {
            Path.Combine(RepoRoot, "src/api/ArggonStores.Application/Retention/OperationalPurgeProcessor.cs"),
            Path.Combine(RepoRoot, "src/api/ArggonStores.Infrastructure/Retention/OperationalPurgeRepository.cs"),
        };
        foreach (var file in files)
        {
            Assert.True(File.Exists(file), $"Missing {file}");
            var text = File.ReadAllText(file);
            Assert.DoesNotContain("RunAsPlatform", text, StringComparison.Ordinal);
            Assert.DoesNotContain("IgnoreQueryFilters", text, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void OperationalPurgeRepository_DeleteBatch_AlwaysMentions_StoreId()
    {
        var file = Path.Combine(RepoRoot, "src/api/ArggonStores.Infrastructure/Retention/OperationalPurgeRepository.cs");
        var text = File.ReadAllText(file);
        var methodStart = text.IndexOf("private async Task<int> DeleteBatchCoreAsync", StringComparison.Ordinal);
        Assert.True(methodStart >= 0);
        var methodEnd = text.IndexOf("public async Task TombstoneStoreAsync", methodStart, StringComparison.Ordinal);
        Assert.True(methodEnd > methodStart);
        var body = text[methodStart..methodEnd];
        // Every ExecuteDelete path must include storeId predicate text.
        var deletes = Regex.Matches(body, @"ExecuteDeleteAsync");
        Assert.True(deletes.Count >= 10, $"Expected many ExecuteDeleteAsync call sites, found {deletes.Count}");
        Assert.Contains("storeId", body, StringComparison.Ordinal);
        // No bare ExecuteDelete without StoreId in the same case block — coarse: storeId appears more than delete count.
        Assert.True(Regex.Matches(body, @"storeId").Count >= deletes.Count);
    }

    [Fact]
    public void HostedService_PlatformReason_IsAllowlistedConstant()
    {
        var file = Path.Combine(RepoRoot, "src/api/ArggonStores.Api/Services/OperationalPurgeService.cs");
        var text = File.ReadAllText(file);
        Assert.Contains("operational-purge-candidate-sweep", text, StringComparison.Ordinal);
        Assert.Contains("RunAsPlatform(PlatformSweepReason)", text, StringComparison.Ordinal);
        Assert.Contains("RunAs(storeId, StoreProcessReason)", text, StringComparison.Ordinal);
    }

    [Fact]
    public void RetentionOptions_HasNo_BreakGlass_Arming()
    {
        var file = Path.Combine(RepoRoot, "src/api/ArggonStores.Application/Retention/RetentionOptions.cs");
        var text = File.ReadAllText(file);
        Assert.DoesNotContain("BreakGlass", text, StringComparison.Ordinal);
    }

    [Fact]
    public void DeleteOrder_Omits_OrderAttentionHistory_WhileKeepPolicy()
    {
        var file = Path.Combine(RepoRoot, "src/api/ArggonStores.Infrastructure/Retention/OperationalPurgeRepository.cs");
        var text = File.ReadAllText(file);
        // DeleteOrder array must not list OAH while Legal KEEP is active.
        var start = text.IndexOf("public IReadOnlyList<string> DeleteOrder", StringComparison.Ordinal);
        var end = text.IndexOf("public async Task<IReadOnlyList<Guid>> ListCandidateStoreIdsAsync", start, StringComparison.Ordinal);
        Assert.True(start >= 0 && end > start);
        var body = text[start..end];
        Assert.DoesNotContain("\"OrderAttentionHistory\"", body, StringComparison.Ordinal);
        Assert.Contains("OperationalPurgeOahPolicy", text, StringComparison.Ordinal);
    }

    [Fact]
    public void OperationalPurgeAuthorizationService_MintsUnder_RunAs_StoreId_NoBypass()
    {
        var file = Path.Combine(
            RepoRoot,
            "src/api/ArggonStores.Application/Retention/OperationalPurgeAuthorizationService.cs");
        Assert.True(File.Exists(file), $"Missing {file}");
        var src = File.ReadAllText(file);

        Assert.Contains(
            "RunAs(storeId, \"operational-purge-authorization-mint\")",
            src,
            StringComparison.Ordinal);

        // Invocation sites only — ignore the "never …" doc comment.
        var withoutComments = Regex.Replace(
            src,
            @"//.*?$|/\*.*?\*/",
            "",
            RegexOptions.Multiline | RegexOptions.Singleline);
        Assert.DoesNotContain("RunAsPlatform(", withoutComments, StringComparison.Ordinal);
        Assert.DoesNotContain("IgnoreQueryFilters", withoutComments, StringComparison.Ordinal);
    }
}
