using Xunit;

namespace ArggonStores.Web.Tests;

/// <summary>
/// Tests that mutate the process-global <see cref="System.Globalization.CultureInfo.CurrentCulture"/>
/// must run without parallelization so they cannot flake against other collections.
/// </summary>
[CollectionDefinition(nameof(CultureSensitiveCollection), DisableParallelization = true)]
public sealed class CultureSensitiveCollection;
