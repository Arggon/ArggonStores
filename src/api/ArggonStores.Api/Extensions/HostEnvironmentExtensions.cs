using Microsoft.Extensions.Hosting;

namespace ArggonStores.Api.Extensions;





public static class HostEnvironmentExtensions
{





    public static bool IsProductionLike(this IHostEnvironment environment) =>
        !environment.IsDevelopment() && !environment.IsEnvironment("Testing");
}
