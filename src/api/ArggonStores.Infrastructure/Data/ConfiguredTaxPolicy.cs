using ArggonStores.Application.Common;
using Microsoft.Extensions.Configuration;

namespace ArggonStores.Infrastructure.Data;










public class ConfiguredTaxPolicy : ITaxPolicy
{
    private readonly IConfiguration _configuration;

    public ConfiguredTaxPolicy(IConfiguration configuration)
    {
        _configuration = configuration;
    }

    public bool TaxesEnabled =>
        _configuration.GetValue<bool?>("Features:Taxes:Enabled") ?? true;
}
