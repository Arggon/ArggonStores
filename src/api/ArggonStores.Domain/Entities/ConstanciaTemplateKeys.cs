namespace ArggonStores.Domain.Entities;






public static class ConstanciaTemplateKeys
{

    public const string Placeholder = "constancia.placeholder.v1";


    public const string Art10TerV1 = "constancia.art10ter.v1";

    public static readonly IReadOnlySet<string> Allowed =
        new HashSet<string>(StringComparer.Ordinal) { Placeholder, Art10TerV1 };





    public static string EmbedMarker(string key) => "templateKey=" + key;
}
