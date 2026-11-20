namespace ArggonStores.E2E.Tests;

/// <summary>
/// Tests that mutate process-global environment variables
/// (<c>Parameters__pos-http-port</c> / <c>Parameters__pos_http_port</c>) must not run in
/// parallel with other collections, so the mutated value cannot leak into another AppHost
/// build and flake it (same shape as the API suite's <c>CultureSensitiveCollection</c>).
/// </summary>
[CollectionDefinition(Name, DisableParallelization = true)]
public sealed class AppHostEnvironmentVariableCollection
{
    public const string Name = nameof(AppHostEnvironmentVariableCollection);
}
