using System.Globalization;
using System.Runtime.CompilerServices;

namespace ArggonStores.Web.Tests;

internal static class TestCulture
{
    [ModuleInitializer]
    internal static void NormalizeToInvariantCulture()
    {
        CultureInfo.DefaultThreadCurrentCulture = CultureInfo.InvariantCulture;
        CultureInfo.DefaultThreadCurrentUICulture = CultureInfo.InvariantCulture;
    }
}
