using System.Collections.Generic;

namespace ArggonStores.Domain.Entities;

/// <summary>
/// Allowlisted Ley 24.240 art. 10 ter constancia template keys (#745 B2 / #1180 coordination).
/// Renderer and domain validator share <see cref="EmbedMarker"/> so ContentBody must carry
/// an allowed key in that exact format.
/// </summary>
public static class ConstanciaTemplateKeys
{
    /// <summary>Machine-readable placeholder seam until Legal copy lands.</summary>
    public const string Placeholder = "constancia.placeholder.v1";

    /// <summary>Legal art. 10 ter v1 Argentine-Spanish template (#1180).</summary>
    public const string Art10TerV1 = "constancia.art10ter.v1";

    public static readonly IReadOnlySet<string> Allowed =
        new HashSet<string>(StringComparer.Ordinal) { Placeholder, Art10TerV1 };

    /// <summary>
    /// Exact body embedding format checked by <see cref="SubscriptionConstancia.EnsureTemplateRenderedBody"/>
    /// and emitted by template renderers (e.g. <c>templateKey=constancia.placeholder.v1</c>).
    /// </summary>
    public static string EmbedMarker(string key) => "templateKey=" + key;
}
