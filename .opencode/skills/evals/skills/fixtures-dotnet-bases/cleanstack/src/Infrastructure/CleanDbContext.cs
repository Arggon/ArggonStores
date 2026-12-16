using Clean.Domain;
using Microsoft.EntityFrameworkCore;

namespace Clean.Infrastructure;

public class CleanDbContext : DbContext
{
    public CleanDbContext(DbContextOptions<CleanDbContext> options) : base(options)
    {
    }

    public DbSet<Order> Orders => Set<Order>();
    public DbSet<Invoice> Invoices => Set<Invoice>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<Order>().HasKey(o => o.Id);
        modelBuilder.Entity<Invoice>().HasKey(i => i.Id);
        modelBuilder.Entity<Order>().Property(o => o.RowVersion).IsRowVersion();
        modelBuilder.Entity<Invoice>().Property(i => i.RowVersion).IsRowVersion();
    }
}
