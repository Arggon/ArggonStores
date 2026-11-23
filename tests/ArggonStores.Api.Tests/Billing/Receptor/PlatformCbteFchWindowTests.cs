using ArggonStores.Application.Billing.Invoicing;
using ArggonStores.Application.Billing.Receptor;

namespace ArggonStores.Tests.Billing.Receptor;





public class PlatformCbteFchWindowTests
{
    private static readonly DateTime Now = new(2026, 11, 20, 15, 0, 0, DateTimeKind.Utc);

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

        Assert.Null(PlatformCbteFchWindow.ResolveIssueDate(
            new DateOnly(2026, 11, 1),
            new DateOnly(2026, 11, 8),
            Now));
    }

    [Fact]
    public void ResolveIssueDate_CreatedAtOverload_DelegatesToArtDate()
    {

        var created = new DateTime(2026, 11, 10, 2, 30, 0, DateTimeKind.Utc);
        Assert.Null(PlatformCbteFchWindow.ResolveIssueDate(created, null, Now));
        Assert.Equal(
            PlatformCbteFchWindow.ResolveIssueDate(PlatformCbteFchWindow.ToIssueDate(created), null, Now),
            PlatformCbteFchWindow.ResolveIssueDate(created, null, Now));
    }
}
