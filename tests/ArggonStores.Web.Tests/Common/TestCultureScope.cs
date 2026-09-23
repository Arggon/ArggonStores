using System.Globalization;

namespace ArggonStores.Web.Tests.Common;

/// <summary>
/// Runs <paramref name="body"/> with the process-global current culture (and the
/// default-thread culture, so components rendering off the calling thread see it too) set to
/// <paramref name="cultureName"/>, restoring both afterwards.
/// </summary>
/// <remarks>
/// Tests that mutate the culture this way must join the non-parallel
/// <c>CultureSensitiveCollection</c> (spec-test-suite-determinism-129).
/// </remarks>
internal static class TestCultureScope
{
    public static void Run(string cultureName, Action body)
    {
        var originalCulture = CultureInfo.CurrentCulture;
        var originalDefaultCulture = CultureInfo.DefaultThreadCurrentCulture;
        try
        {
            var culture = (CultureInfo)CultureInfo.GetCultureInfo(cultureName).Clone();
            CultureInfo.CurrentCulture = culture;
            CultureInfo.DefaultThreadCurrentCulture = culture;

            body();
        }
        finally
        {
            CultureInfo.CurrentCulture = originalCulture;
            CultureInfo.DefaultThreadCurrentCulture = originalDefaultCulture;
        }
    }

    public static async Task RunAsync(string cultureName, Func<Task> body)
    {
        var originalCulture = CultureInfo.CurrentCulture;
        var originalDefaultCulture = CultureInfo.DefaultThreadCurrentCulture;
        try
        {
            var culture = (CultureInfo)CultureInfo.GetCultureInfo(cultureName).Clone();
            CultureInfo.CurrentCulture = culture;
            CultureInfo.DefaultThreadCurrentCulture = culture;

            await body();
        }
        finally
        {
            CultureInfo.CurrentCulture = originalCulture;
            CultureInfo.DefaultThreadCurrentCulture = originalDefaultCulture;
        }
    }
}
