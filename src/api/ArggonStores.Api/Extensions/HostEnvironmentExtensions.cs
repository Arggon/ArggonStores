using Microsoft.Extensions.Hosting;

namespace ArggonStores.Api.Extensions;

/// <summary>
/// Shared environment gates used by Program.cs MercadoPago fail-fast and
/// <see cref="Options.PosSettingsValidator"/> (FallbackEnabled custody check).
/// </summary>
public static class HostEnvironmentExtensions
{
    /// <summary>
    /// True for any host that is neither Development nor Testing — Production,
    /// Staging, and custom non-dev names. Matches the Program.cs MercadoPago
    /// credential gate (<c>!IsDevelopment() &amp;&amp; !IsEnvironment("Testing")</c>).
    /// </summary>
    public static bool IsProductionLike(this IHostEnvironment environment) =>
        !environment.IsDevelopment() && !environment.IsEnvironment("Testing");
}
