using System.Globalization;

namespace ArggonStores.Web.Tests.Common;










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
