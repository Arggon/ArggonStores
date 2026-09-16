using ArggonStores.Web.Components.UI;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
#if !DEBUG
using Microsoft.Extensions.Logging.Testing;
#endif

namespace ArggonStores.Web.Tests.Components.UI;

/// <summary>
/// Shared denylist helper behind the ui/attribute-splat-hardening contract
/// (issues #299 and #18): the release filtering/logging path lives here, so it
/// is tested once instead of once per component.
/// </summary>
public class SplatGuardTest
{
    private static readonly Dictionary<string, object> Sample = new()
    {
        ["data-testid"] = "x",
        ["class"] = "w-full",
    };

    [Fact]
    public void Filter_WithOnAttribute_DropsIt()
    {
        var withOnClick = new Dictionary<string, object>(Sample) { ["onclick"] = "evil()" };
#if DEBUG
        var logger = NullLogger.Instance;
        Assert.Throws<InvalidOperationException>(() =>
            SplatGuard.Filter(withOnClick, "Test", logger).ContainsKey("onclick"));
#else
        var logger = new FakeLogger();
        var filtered = SplatGuard.Filter(withOnClick, "Test", logger);
        Assert.False(filtered.ContainsKey("onclick"));
        Assert.Single(logger.Collector.GetSnapshot(), r => r.Level == LogLevel.Warning);
#endif
    }

    [Fact]
    public void Filter_WithAllowedAttributes_KeepsThem()
    {
        var filtered = SplatGuard.Filter(
            new Dictionary<string, object>
            {
                ["data-testid"] = "checkout-submit",
                ["aria-label"] = "Confirm",
                ["id"] = "x",
                ["title"] = "t",
                ["style"] = "width:100%",
            },
            "Test",
            NullLogger.Instance);

        Assert.Equal(5, filtered.Count);
        Assert.Equal("checkout-submit", filtered["data-testid"]);
    }

    [Fact]
    public void Filter_DropsClass_CaseInsensitively()
    {
        foreach (var key in new[] { "class", "Class", "CLASS" })
        {
            var filtered = SplatGuard.Filter(
                new Dictionary<string, object> { [key] = "w-full" },
                "Test",
                NullLogger.Instance);

            Assert.Empty(filtered);
        }
    }

    [Fact]
    public void Filter_WithNullOrEmpty_ReturnsEmptyInstance()
    {
        Assert.Empty(SplatGuard.Filter(null, "Test", NullLogger.Instance));
        Assert.Empty(SplatGuard.Filter(new Dictionary<string, object>(), "Test", NullLogger.Instance));
    }

    [Fact]
    public void Filter_DoesNotAliasCallerDictionary()
    {
        var source = new Dictionary<string, object> { ["data-testid"] = "x" };

        var filtered = SplatGuard.Filter(source, "Test", NullLogger.Instance);
        filtered["extra"] = "y";

        Assert.False(source.ContainsKey("extra"));
    }

    [Fact]
    public void FindClass_IsCaseInsensitive()
    {
        Assert.Equal("w-full", SplatGuard.FindClass(new Dictionary<string, object> { ["Class"] = "w-full" }));
        Assert.Equal("w-full", SplatGuard.FindClass(new Dictionary<string, object> { ["CLASS"] = "w-full" }));
        Assert.Null(SplatGuard.FindClass(new Dictionary<string, object> { ["data-testid"] = "x" }));
        Assert.Null(SplatGuard.FindClass(null));
    }

#if !DEBUG
    /// <summary>
    /// Release-path coverage that the #299 design documented as an accepted
    /// gap for Button: the shared helper makes the LogWarning branch testable
    /// here via <c>FakeLogger</c> whenever the suite runs in Release.
    /// </summary>
    [Fact]
    public void Filter_InRelease_LogsWarningScrubbed_AndDropsAttribute()
    {
        var logger = new FakeLogger();

        var filtered = SplatGuard.Filter(
            new Dictionary<string, object> { ["oncli\nck"] = "evil()", ["data-testid"] = "x" },
            "Input",
            logger);

        Assert.False(filtered.ContainsKey("oncli\nck"));
        Assert.True(filtered.ContainsKey("data-testid"));

        var record = Assert.Single(logger.Collector.GetSnapshot());
        Assert.Equal(LogLevel.Warning, record.Level);
        Assert.Equal("Input", record.StructuredState?.FirstOrDefault(kv => kv.Key == "ComponentName").Value);
        var attributeKey = record.StructuredState?.FirstOrDefault(kv => kv.Key == "AttributeKey").Value;
        Assert.NotNull(attributeKey);
        Assert.DoesNotContain('\n', attributeKey);
        Assert.DoesNotContain('\r', attributeKey);
    }
#endif
}
