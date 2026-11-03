namespace ArggonStores.Tests.Build;

/// <summary>
/// #973 PD2 / Security #1019 / ADR-0008: platform subscription webhook may
/// <c>RunAsPlatform</c> only to resolve store by <c>MpPreapprovalId</c>; every
/// inbox / charge / subscription / hook write stays under <c>RunAs(storeId)</c>.
/// </summary>
public class PlatformSubscriptionWebhookArchitectureTests
{
    private static readonly string RepoRoot = Path.GetFullPath(
        Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", ".."));

    private static readonly string ControllerRelative =
        "src/api/ArggonStores.Api/Controllers/PlatformMercadoPagoSubscriptionWebhookController.cs";

    private static string ControllerText()
    {
        var path = Path.Combine(RepoRoot, ControllerRelative.Replace('/', Path.DirectorySeparatorChar));
        Assert.True(File.Exists(path), path);
        return File.ReadAllText(path);
    }

    [Fact]
    public void Allowlist_IncludesPlatformSubscriptionWebhookController()
    {
        var path = Path.Combine(RepoRoot, "tests/ArggonStores.Api.Tests/Build/RunAsPlatformAllowlistTests.cs");
        var text = File.ReadAllText(path);
        Assert.Contains(ControllerRelative, text, StringComparison.Ordinal);
    }

    [Fact]
    public void RunAsPlatform_OnlyResolvesStoreByMpPreapprovalId()
    {
        var text = ControllerText();

        // Exactly one platform reason, resolve-only.
        Assert.Equal(
            2,
            CountOccurrences(text, "RunAsPlatform(\"subscription-webhook-resolve-preapproval\")"));
        Assert.DoesNotContain("RunAsPlatform(\"", text.Replace(
            "RunAsPlatform(\"subscription-webhook-resolve-preapproval\")",
            "___",
            StringComparison.Ordinal));

        // Each RunAsPlatform block contains only the FindStoreId lookup (no writes).
        foreach (var block in ExtractUsingBlocks(text, "RunAsPlatform"))
        {
            Assert.Contains("FindStoreIdByMpPreapprovalIdAsync", block, StringComparison.Ordinal);
            Assert.DoesNotContain("TryInsertPlatformSubscriptionInboxAsync", block, StringComparison.Ordinal);
            Assert.DoesNotContain("ApplyAuthorizedPaymentAsync", block, StringComparison.Ordinal);
            Assert.DoesNotContain("ApplyPreapprovalAsync", block, StringComparison.Ordinal);
            Assert.DoesNotContain("SaveChanges", block, StringComparison.Ordinal);
            Assert.DoesNotContain("ExecuteInTransactionAsync", block, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void Writes_RunUnderStoreScopedRunAs()
    {
        var text = ControllerText();

        Assert.Contains("RunAs(storeId.Value, \"subscription-webhook-apply-payment\")", text, StringComparison.Ordinal);
        Assert.Contains("RunAs(storeId.Value, \"subscription-webhook-apply-preapproval\")", text, StringComparison.Ordinal);

        foreach (var block in ExtractUsingBlocks(text, "RunAs(storeId"))
        {
            Assert.Contains("TryInsertPlatformSubscriptionInboxAsync", block, StringComparison.Ordinal);
            Assert.True(
                block.Contains("ApplyAuthorizedPaymentAsync", StringComparison.Ordinal)
                || block.Contains("ApplyPreapprovalAsync", StringComparison.Ordinal),
                "store-scoped RunAs must apply payment or preapproval");
        }

        // No IgnoreQueryFilters bypass on this path.
        Assert.DoesNotContain("IgnoreQueryFilters", text, StringComparison.Ordinal);
    }

    private static int CountOccurrences(string haystack, string needle)
    {
        var count = 0;
        for (var i = 0; (i = haystack.IndexOf(needle, i, StringComparison.Ordinal)) >= 0; i += needle.Length)
            count++;
        return count;
    }

    /// <summary>Naive brace-matched <c>using (...)</c> body extractor for architecture asserts.</summary>
    private static IReadOnlyList<string> ExtractUsingBlocks(string text, string usingCallPrefix)
    {
        var blocks = new List<string>();
        var search = "using (_tenant." + usingCallPrefix;
        // Also accept _tenantContext for future-proofing — controller uses _tenant.
        var alt = "using (_tenantContext." + usingCallPrefix;
        foreach (var marker in new[] { search, alt })
        {
            var start = 0;
            while (true)
            {
                var idx = text.IndexOf(marker, start, StringComparison.Ordinal);
                if (idx < 0)
                    break;
                var openBrace = text.IndexOf('{', idx);
                if (openBrace < 0)
                    break;
                var depth = 0;
                var i = openBrace;
                for (; i < text.Length; i++)
                {
                    if (text[i] == '{') depth++;
                    else if (text[i] == '}')
                    {
                        depth--;
                        if (depth == 0)
                        {
                            i++;
                            break;
                        }
                    }
                }
                blocks.Add(text[openBrace..i]);
                start = i;
            }
        }
        Assert.NotEmpty(blocks);
        return blocks;
    }
}
