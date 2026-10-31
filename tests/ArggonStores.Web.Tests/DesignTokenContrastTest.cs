using System.Text.RegularExpressions;

namespace ArggonStores.Web.Tests;

/// <summary>
/// Pins the WCAG 2.1 AA contrast of the design-token pairs measured by
/// bug-contrast-failures. The ratios are computed here from the token hex
/// values as declared in <c>Styles/app.css</c> (the single source of truth the
/// Tailwind bundle is generated from), so a future token tweak that drops a
/// pair back under its threshold fails the build instead of shipping.
///
/// Thresholds: 4.5:1 for text (WCAG 1.4.3), 3:1 for non-text UI graphics
/// (WCAG 1.4.11 — icon-only surfaces, asserted by the facts that say so).
/// Text pairs below are normal-size text on their surface — none qualifies
/// for the 3:1 large-text minimum. Backgrounds built from alpha utilities are
/// modeled as the blended solid color (the "primary/15 over chrome-dark"
/// active-nav pill), matching what the QA harness measures on the rendered DOM.
/// </summary>
public class DesignTokenContrastTest
{
    private static readonly Regex ColorTokenRegex = new(
        @"--color-(?<name>[a-z0-9-]+):\s*(?<hex>#[0-9a-fA-F]{6});",
        RegexOptions.Compiled);

    // WCAG 2.1 relative luminance / contrast ratio.
    private static double LinearChannel(int channel)
    {
        var c = channel / 255.0;
        return c <= 0.03928 ? c / 12.92 : Math.Pow((c + 0.055) / 1.055, 2.4);
    }

    private static double Luminance(string hex)
    {
        var value = hex.TrimStart('#');
        return 0.2126 * LinearChannel(Convert.ToInt32(value[..2], 16))
             + 0.7152 * LinearChannel(Convert.ToInt32(value.Substring(2, 2), 16))
             + 0.0722 * LinearChannel(Convert.ToInt32(value.Substring(4, 2), 16));
    }

    private static double ContrastRatio(string foreground, string background)
    {
        var (light, dark) = Luminance(foreground) >= Luminance(background)
            ? (Luminance(foreground), Luminance(background))
            : (Luminance(background), Luminance(foreground));
        return (light + 0.05) / (dark + 0.05);
    }

    /// <summary>Solid equivalent of an alpha utility (e.g. bg-primary/15) over a base surface.</summary>
    private static string Blend(string foreground, double alpha, string background)
    {
        static int Channel(string hex, int index) =>
            Convert.ToInt32(hex.TrimStart('#').Substring(index * 2, 2), 16);

        return '#' + string.Concat(Enumerable.Range(0, 3).Select(i =>
            ((int)Math.Round(alpha * Channel(foreground, i) + (1 - alpha) * Channel(background, i)))
                .ToString("x2")));
    }

    private static Dictionary<string, string> LoadColorTokens()
    {
        // Same repo-root walk as IndexHtmlScriptTagsTest/StaticWebAppConfigTests:
        // works locally and in CI regardless of the test output layout.
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "ArggonStores.slnx")))
        {
            dir = dir.Parent;
        }

        Assert.NotNull(dir);
        var path = Path.Combine(dir!.FullName, "src", "blazor", "ArggonStores.Web", "Styles", "app.css");
        Assert.True(File.Exists(path), $"Styles/app.css not found at {path}");

        var tokens = ColorTokenRegex.Matches(File.ReadAllText(path))
            .ToDictionary(m => m.Groups["name"].Value, m => m.Groups["hex"].Value);
        Assert.NotEmpty(tokens);
        return tokens;
    }

    private static string Token(Dictionary<string, string> tokens, string name)
    {
        Assert.True(tokens.TryGetValue(name, out var hex), $"--color-{name} is missing from Styles/app.css");
        return hex!;
    }

    private static void AssertMeetsAA(string pair, double ratio) =>
        Assert.True(ratio >= 4.5, $"{pair} contrast {ratio:0.00}:1 is below the WCAG AA text minimum 4.5:1 (bug-contrast-failures)");

    private static void AssertMeetsNonTextAA(string pair, double ratio) =>
        Assert.True(ratio >= 3.0, $"{pair} contrast {ratio:0.00}:1 is below the WCAG 1.4.11 non-text UI minimum 3:1 (task-primaryfixed-surface-sweep)");

    [Fact]
    public void OnPrimary_OnPrimaryAndItsContainer_MeetsAA()
    {
        // Storefront CTA fill pair, measured 4.41:1 before the fix.
        var tokens = LoadColorTokens();
        AssertMeetsAA("on-primary/primary", ContrastRatio(Token(tokens, "on-primary"), Token(tokens, "primary")));
        // Hover/pressed surface of the same CTAs and the gradient button's far stop.
        AssertMeetsAA("on-primary/primary-container", ContrastRatio(Token(tokens, "on-primary"), Token(tokens, "primary-container")));
    }

    [Fact]
    public void Primary_AsTextOnWhite_MeetsAA()
    {
        // Same physical ratio as the CTA pair from the other side: links, prices,
        // active states on surface-container-lowest cards.
        var tokens = LoadColorTokens();
        AssertMeetsAA("primary/surface-container-lowest", ContrastRatio(Token(tokens, "primary"), Token(tokens, "surface-container-lowest")));
    }

    [Fact]
    public void SecondaryOnDark_OnInverseSurface_MeetsAA()
    {
        // #pos-clear-cart "Vaciar carrito" on the inverse-surface cart footer,
        // measured 1.96:1 before the fix. --color-secondary must stay dark (it is
        // the filled danger-button background under white text), so dark surfaces
        // use the light companion token instead.
        var tokens = LoadColorTokens();
        AssertMeetsAA("secondary-on-dark/inverse-surface", ContrastRatio(Token(tokens, "secondary-on-dark"), Token(tokens, "inverse-surface")));
        // The button's hover pill is bg-secondary/10 over inverse-surface.
        var hoverSurface = Blend(Token(tokens, "secondary"), 0.10, Token(tokens, "inverse-surface"));
        AssertMeetsAA("secondary-on-dark/inverse-surface+secondary/10", ContrastRatio(Token(tokens, "secondary-on-dark"), hoverSurface));
    }

    [Fact]
    public void PrimaryFixed_OnDarkChromeActiveStates_MeetsAA()
    {
        // Manager sidebar active nav pill and role badge, measured 3.46:1 with
        // text-primary before the fix. Primary itself can never pass here: white
        // CTA text caps its luminance below what a dark-chrome background needs,
        // so active states on dark chrome use the fixed (surface-independent) tone.
        var tokens = LoadColorTokens();
        var activePill = Blend(Token(tokens, "primary"), 0.15, Token(tokens, "chrome-dark"));
        AssertMeetsAA("primary-fixed/chrome-dark+primary/15", ContrastRatio(Token(tokens, "primary-fixed"), activePill));
        AssertMeetsAA("primary-fixed/chrome-dark", ContrastRatio(Token(tokens, "primary-fixed"), Token(tokens, "chrome-dark")));
        AssertMeetsAA("primary-fixed/chrome-dark-hover", ContrastRatio(Token(tokens, "primary-fixed"), Token(tokens, "chrome-dark-hover")));
    }

    [Fact]
    public void OnPrimaryFixed_OnPrimaryFixedSurfaces_MeetsAA()
    {
        // Tinted primary-family button SURFACES pair on-primary-fixed with the tint
        // (originally the pending-orders detail-modal buttons, measured 3.73:1 on
        // primary-fixed and 2.85:1 on primary-fixed-dim with text-primary,
        // bug-pendingorders-contrast; that action row moved to the standard
        // bg-primary palette in bug-modal-style-incongruences — the pairing rule
        // stands for every tinted surface that stays, e.g. the checkout-card
        // gradient and the status chips). Per M3, on-primary-fixed is the text
        // tone for both primary-fixed and primary-fixed-dim backgrounds; the
        // chips/buttons are normal-size text, so 4.5:1 applies.
        var tokens = LoadColorTokens();
        AssertMeetsAA("on-primary-fixed/primary-fixed", ContrastRatio(Token(tokens, "on-primary-fixed"), Token(tokens, "primary-fixed")));
        AssertMeetsAA("on-primary-fixed/primary-fixed-dim", ContrastRatio(Token(tokens, "on-primary-fixed"), Token(tokens, "primary-fixed-dim")));
        // The pairing rule also covers primary-family tint utilities over a glass
        // panel (glass-modal since bug-pos-pending-orders-detail-modal-light-background:
        // rgba(247,249,251,0.85) over a blurred backdrop). Assumption: the
        // 0.85-alpha glass base #F7F9FB is modeled as blended over chrome-dark,
        // the darkest realistic backdrop behind the panel — the real backdrop is
        // a lighter blurred scrim, so this is a conservative (worst-case) panel.
        var panel = Blend("#F7F9FB", 0.85, Token(tokens, "chrome-dark"));
        AssertMeetsAA("on-primary-fixed/panel+primary/10", ContrastRatio(Token(tokens, "on-primary-fixed"), Blend(Token(tokens, "primary"), 0.10, panel)));
        AssertMeetsAA("on-primary-fixed/panel+primary/20", ContrastRatio(Token(tokens, "on-primary-fixed"), Blend(Token(tokens, "primary"), 0.20, panel)));
    }

    [Fact]
    public void OnPrimaryFixed_FixedSurfaceSweep_MeetsAA()
    {
        // task-primaryfixed-surface-sweep: the remaining bg-primary-fixed(-dim)
        // surfaces that still paired with text-primary, each measured with
        // text-primary before the swap. All are normal-size text (text-xs
        // chips/buttons, a text-[10px] badge), so 4.5:1 applies.
        //
        // Orders.razor "Completar" buttons + "Fulfilled" status chip:
        // 2.85:1 on primary-fixed-dim, 3.73:1 on the hover:bg-primary-fixed stop.
        // Dashboard.razor turnover "up" chip + movement type chips (desktop and
        // mobile variants): 3.73:1 on primary-fixed, 2.85:1 on primary-fixed-dim.
        // PosAddItemModalLayout.razor "En stock" badge: 3.73:1 on primary-fixed.
        // OrderStatusDisplay.GetPaymentStatusBadgeClass("Paid") ("Pagado" badge
        // on Orders + the pending-orders sidebar): 3.73:1 on primary-fixed.
        var tokens = LoadColorTokens();
        AssertMeetsAA("on-primary-fixed/primary-fixed", ContrastRatio(Token(tokens, "on-primary-fixed"), Token(tokens, "primary-fixed")));
        AssertMeetsAA("on-primary-fixed/primary-fixed-dim", ContrastRatio(Token(tokens, "on-primary-fixed"), Token(tokens, "primary-fixed-dim")));

        // CheckoutPaymentModal.razor card CTA gradient. Before: white
        // (on-primary) read 1.69:1 on the from-primary-fixed-dim near stop
        // (4.82:1 on the to-primary far stop). A text-only swap to
        // on-primary-fixed fails the old far stop (3.56:1 on primary) — one
        // text tone cannot serve stops on both sides of the family (the
        // bug-contrast-failures analysis), so the far stop moved into the same
        // light fixed family: from-primary-fixed-dim to-primary-fixed with
        // text-on-primary-fixed passes at both ends.
        AssertMeetsAA("on-primary-fixed/gradient-near+primary-fixed-dim", ContrastRatio(Token(tokens, "on-primary-fixed"), Token(tokens, "primary-fixed-dim")));
        AssertMeetsAA("on-primary-fixed/gradient-far+primary-fixed", ContrastRatio(Token(tokens, "on-primary-fixed"), Token(tokens, "primary-fixed")));
    }

    [Fact]
    public void OnPrimaryFixed_IconSurfaces_MeetNonTextAA()
    {
        // task-primaryfixed-surface-sweep: icon-only surfaces on primary-family
        // tints follow the WCAG 1.4.11 non-text minimum (3:1), not 4.5:1.
        // SalesHistory.razor receipt_long icon and Orders.razor "Completados"
        // check_circle icon sat on bg-primary-fixed-dim with text-primary at
        // 2.85:1 — below even the 3:1 UI minimum. The on-primary-fixed swap
        // clears both thresholds.
        var tokens = LoadColorTokens();
        AssertMeetsNonTextAA("on-primary-fixed/primary-fixed-dim", ContrastRatio(Token(tokens, "on-primary-fixed"), Token(tokens, "primary-fixed-dim")));
    }

    [Fact]
    public void OnSecondaryContainer_OnWarningToastSurfaces_MeetsAA()
    {
        // Toast.razor ToastType.Warning renders text-on-secondary-container on
        // bg-secondary-container (bug-toast-missing-token): before the token was
        // defined the utility generated nothing and the text inherited an
        // arbitrary color. Token() itself fails the build if the token is ever
        // removed from Styles/app.css, so the silent-utility trap cannot return.
        var tokens = LoadColorTokens();
        AssertMeetsAA("on-secondary-container/secondary-container", ContrastRatio(Token(tokens, "on-secondary-container"), Token(tokens, "secondary-container")));
        // The dismiss button's hover swaps the surface to bg-secondary while the
        // text token stays on-secondary-container.
        AssertMeetsAA("on-secondary-container/secondary", ContrastRatio(Token(tokens, "on-secondary-container"), Token(tokens, "secondary")));
    }

    [Fact]
    public void OnSuccess_PositiveAmountSurfaces_MeetsAA()
    {
        // bug-modal-style-incongruences: ShiftReportModal's raw text-green-500
        // pay-in amounts moved to text-on-success. on-success is the TEXT tone:
        // it must pass AA on the row surface (bg-surface-container) and the
        // white ModalSheet panel; success is the light positive surface it
        // pairs with (same container/on-container shape as the warning pair).
        // Token() fails the build if either token is ever removed.
        var tokens = LoadColorTokens();
        AssertMeetsAA("on-success/success", ContrastRatio(Token(tokens, "on-success"), Token(tokens, "success")));
        AssertMeetsAA("on-success/surface-container", ContrastRatio(Token(tokens, "on-success"), Token(tokens, "surface-container")));
        AssertMeetsAA("on-success/surface-container-lowest", ContrastRatio(Token(tokens, "on-success"), Token(tokens, "surface-container-lowest")));
    }

    [Fact]
    public void DocumentedExistingPairs_StayAA()
    {
        // Invariants documented in DESIGN.md that the fix must not disturb.
        var tokens = LoadColorTokens();
        AssertMeetsAA("on-secondary/secondary", ContrastRatio(Token(tokens, "on-secondary"), Token(tokens, "secondary")));
        // danger-button hover keeps white text on secondary-container.
        AssertMeetsAA("on-secondary/secondary-container", ContrastRatio(Token(tokens, "on-secondary"), Token(tokens, "secondary-container")));
        AssertMeetsAA("on-dark-muted/chrome-dark", ContrastRatio(Token(tokens, "on-dark-muted"), Token(tokens, "chrome-dark")));
        AssertMeetsAA("on-dark-muted/chrome-dark-hover", ContrastRatio(Token(tokens, "on-dark-muted"), Token(tokens, "chrome-dark-hover")));
    }
}
