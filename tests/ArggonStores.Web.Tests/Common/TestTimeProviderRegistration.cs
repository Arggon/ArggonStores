using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;

namespace ArggonStores.Web.Tests.Common;










public static class TestTimeProviderRegistration
{


    public static IServiceCollection AddTimeProvider(this IServiceCollection services, TimeProvider? timeProvider = null)
    {
        services.AddSingleton(timeProvider ?? TimeProvider.System);
        return services;
    }




    public static IServiceCollection AddTimeProvider(this IServiceCollection services, FakeTimeProvider fakeTimeProvider)
    {
        services.AddSingleton<TimeProvider>(fakeTimeProvider);
        return services;
    }
}
