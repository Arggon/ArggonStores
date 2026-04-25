using ArggonStores.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace ArggonStores.Infrastructure.Data;

public class PosDbContextFactory : IDesignTimeDbContextFactory<PosDbContext>
{
    public PosDbContext CreateDbContext(string[] args)
    {
        var connectionString = "Host=localhost;Database=arggon_pos;Username=pos_admin;Password=pos_dev_password";

        var optionsBuilder = new DbContextOptionsBuilder<PosDbContext>()
            .UseNpgsql(connectionString)
            .ConfigureWarnings(w => w.Ignore(RelationalEventId.PendingModelChangesWarning));

        return new PosDbContext(optionsBuilder.Options);
    }
}