namespace ArggonStores.Web.Layouts;

/// <summary>
/// Section name of PosLayout's layout-root overlay outlet (bug #689): overlays
/// owned by drawer-hosted components render there so the drawer's mobile
/// translate cannot become their containing block.
/// </summary>
public static class PosOverlaySection
{
    public const string Name = "pos-overlays";
}
