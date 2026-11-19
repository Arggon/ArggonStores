using ArggonStores.Application.Billing.Invoicing;
using ArggonStores.Application.Billing.Receptor;

namespace ArggonStores.Tests.Billing.Receptor;

/// <summary>
/// #1266 ops re-date: the explicit ART business-date overload of the window/10016 rule used by the
/// audited resolution and the processor. One rule, one constant.
/// </summary>
public class PlatformCbteFchWindowTests
{
    private static readonly DateTime Now = new(2026, 11, 20, 15, 0, 0, DateTimeKind.Utc); // ART 2026-11-20

    [Fact]
    public void ResolveIssueDate_OverrideInsideWindow_ReturnsOverride()
    {
        var resolved = PlatformCbteFchWindow.ResolveIssueDate(
            new DateOnly(2026, 11, 20),
            lastAuthorizedCbteFch: null,
            Now);

        Assert.Equal(new DateOnly(2026, 11, 20), resolved);
    }

    [Fact]
    public void ResolveIssueDate_OverrideOutsideWindow_ReturnsNull()
    {
        // 11 days before the ART today: the override itself must be rejected, never moved.
        Assert.Null(PlatformCbteFchWindow.ResolveIssueDate(new DateOnly(2026, 11, 9), null, Now));
    }

    [Fact]
    public void ResolveIssueDate_LastAuthorizedAfterOverride_StillWins_WhenInsideWindow()
    {
        var resolved = PlatformCbteFchWindow.ResolveIssueDate(
            new DateOnly(2026, 11, 15),
            new DateOnly(2026, 11, 18),
            Now);

        Assert.Equal(new DateOnly(2026, 11, 18), resolved);
    }

    [Fact]
    public void ResolveIssueDate_LastAuthorizedMovesOutsideWindow_ReturnsNull()
    {
        // 10016 rule: max(override, last authorized) must still be inside the window.
        Assert.Null(PlatformCbteFchWindow.ResolveIssueDate(
            new DateOnly(2026, 11, 1),
            new DateOnly(2026, 11, 8),
            Now));
    }

    [Fact]
    public void ResolveIssueDate_CreatedAtOverload_DelegatesToArtDate()
    {
        // 2026-11-10 02:30 UTC = 2026-11-09 23:30 ART → ART basis 2026-11-09 (outside by 11 days).
        var created = new DateTime(2026, 11, 10, 2, 30, 0, DateTimeKind.Utc);
        Assert.Null(PlatformCbteFchWindow.ResolveIssueDate(created, null, Now));
        Assert.Equal(
            PlatformCbteFchWindow.ResolveIssueDate(PlatformCbteFchWindow.ToIssueDate(created), null, Now),
            PlatformCbteFchWindow.ResolveIssueDate(created, null, Now));
    }
}
