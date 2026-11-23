using System.Text.RegularExpressions;

namespace ArggonStores.Web.Tests;















public class DesignTokenContrastTest
{
    private static readonly Regex ColorTokenRegex = new(
        @"--color-(?<name>[a-z0-9-]+):\s*(?<hex>#[0-9a-fA-F]{6});",
        RegexOptions.Compiled);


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

        var tokens = LoadColorTokens();
        AssertMeetsAA("on-primary/primary", ContrastRatio(Token(tokens, "on-primary"), Token(tokens, "primary")));

        AssertMeetsAA("on-primary/primary-container", ContrastRatio(Token(tokens, "on-primary"), Token(tokens, "primary-container")));
    }

    [Fact]
    public void Primary_AsTextOnWhite_MeetsAA()
    {


        var tokens = LoadColorTokens();
        AssertMeetsAA("primary/surface-container-lowest", ContrastRatio(Token(tokens, "primary"), Token(tokens, "surface-container-lowest")));
    }

    [Fact]
    public void SecondaryOnDark_OnInverseSurface_MeetsAA()
    {




        var tokens = LoadColorTokens();
        AssertMeetsAA("secondary-on-dark/inverse-surface", ContrastRatio(Token(tokens, "secondary-on-dark"), Token(tokens, "inverse-surface")));

        var hoverSurface = Blend(Token(tokens, "secondary"), 0.10, Token(tokens, "inverse-surface"));
        AssertMeetsAA("secondary-on-dark/inverse-surface+secondary/10", ContrastRatio(Token(tokens, "secondary-on-dark"), hoverSurface));
    }

    [Fact]
    public void PrimaryFixed_OnDarkChromeActiveStates_MeetsAA()
    {




        var tokens = LoadColorTokens();
        var activePill = Blend(Token(tokens, "primary"), 0.15, Token(tokens, "chrome-dark"));
        AssertMeetsAA("primary-fixed/chrome-dark+primary/15", ContrastRatio(Token(tokens, "primary-fixed"), activePill));
        AssertMeetsAA("primary-fixed/chrome-dark", ContrastRatio(Token(tokens, "primary-fixed"), Token(tokens, "chrome-dark")));
        AssertMeetsAA("primary-fixed/chrome-dark-hover", ContrastRatio(Token(tokens, "primary-fixed"), Token(tokens, "chrome-dark-hover")));
    }

    [Fact]
    public void OnPrimaryFixed_OnPrimaryFixedSurfaces_MeetsAA()
    {









        var tokens = LoadColorTokens();
        AssertMeetsAA("on-primary-fixed/primary-fixed", ContrastRatio(Token(tokens, "on-primary-fixed"), Token(tokens, "primary-fixed")));
        AssertMeetsAA("on-primary-fixed/primary-fixed-dim", ContrastRatio(Token(tokens, "on-primary-fixed"), Token(tokens, "primary-fixed-dim")));






        var panel = Blend("#F7F9FB", 0.85, Token(tokens, "chrome-dark"));
        AssertMeetsAA("on-primary-fixed/panel+primary/10", ContrastRatio(Token(tokens, "on-primary-fixed"), Blend(Token(tokens, "primary"), 0.10, panel)));
        AssertMeetsAA("on-primary-fixed/panel+primary/20", ContrastRatio(Token(tokens, "on-primary-fixed"), Blend(Token(tokens, "primary"), 0.20, panel)));
    }

    [Fact]
    public void OnPrimaryFixed_FixedSurfaceSweep_MeetsAA()
    {












        var tokens = LoadColorTokens();
        AssertMeetsAA("on-primary-fixed/primary-fixed", ContrastRatio(Token(tokens, "on-primary-fixed"), Token(tokens, "primary-fixed")));
        AssertMeetsAA("on-primary-fixed/primary-fixed-dim", ContrastRatio(Token(tokens, "on-primary-fixed"), Token(tokens, "primary-fixed-dim")));









        AssertMeetsAA("on-primary-fixed/gradient-near+primary-fixed-dim", ContrastRatio(Token(tokens, "on-primary-fixed"), Token(tokens, "primary-fixed-dim")));
        AssertMeetsAA("on-primary-fixed/gradient-far+primary-fixed", ContrastRatio(Token(tokens, "on-primary-fixed"), Token(tokens, "primary-fixed")));
    }

    [Fact]
    public void OnPrimaryFixed_IconSurfaces_MeetNonTextAA()
    {






        var tokens = LoadColorTokens();
        AssertMeetsNonTextAA("on-primary-fixed/primary-fixed-dim", ContrastRatio(Token(tokens, "on-primary-fixed"), Token(tokens, "primary-fixed-dim")));
    }

    [Fact]
    public void OnSecondaryContainer_OnWarningToastSurfaces_MeetsAA()
    {





        var tokens = LoadColorTokens();
        AssertMeetsAA("on-secondary-container/secondary-container", ContrastRatio(Token(tokens, "on-secondary-container"), Token(tokens, "secondary-container")));


        AssertMeetsAA("on-secondary-container/secondary", ContrastRatio(Token(tokens, "on-secondary-container"), Token(tokens, "secondary")));
    }

    [Fact]
    public void OnSuccess_PositiveAmountSurfaces_MeetsAA()
    {






        var tokens = LoadColorTokens();
        AssertMeetsAA("on-success/success", ContrastRatio(Token(tokens, "on-success"), Token(tokens, "success")));
        AssertMeetsAA("on-success/surface-container", ContrastRatio(Token(tokens, "on-success"), Token(tokens, "surface-container")));
        AssertMeetsAA("on-success/surface-container-lowest", ContrastRatio(Token(tokens, "on-success"), Token(tokens, "surface-container-lowest")));
    }

    [Fact]
    public void DocumentedExistingPairs_StayAA()
    {

        var tokens = LoadColorTokens();
        AssertMeetsAA("on-secondary/secondary", ContrastRatio(Token(tokens, "on-secondary"), Token(tokens, "secondary")));

        AssertMeetsAA("on-secondary/secondary-container", ContrastRatio(Token(tokens, "on-secondary"), Token(tokens, "secondary-container")));
        AssertMeetsAA("on-dark-muted/chrome-dark", ContrastRatio(Token(tokens, "on-dark-muted"), Token(tokens, "chrome-dark")));
        AssertMeetsAA("on-dark-muted/chrome-dark-hover", ContrastRatio(Token(tokens, "on-dark-muted"), Token(tokens, "chrome-dark-hover")));
    }
}
