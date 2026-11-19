namespace ArggonStores.Domain.Entities;

/// <summary>
/// Allowlisted Ley 24.240 art. 10 ter constancia template keys (#745 B2 / #1180 coordination).
/// Validation trusts the stored <c>TemplateKey</c> column against <see cref="Allowed"/>;
/// Legal art10ter.v1 copy does not embed a machine marker in the body.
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
    /// Optional machine marker used only by the placeholder renderer (<c>templateKey=…</c>).
    /// Not required in ContentBody — Legal art10ter.v1 has no marker (Reviewer N3 / #1180).
    /// </summary>
    public static string EmbedMarker(string key) => "templateKey=" + key;
}
