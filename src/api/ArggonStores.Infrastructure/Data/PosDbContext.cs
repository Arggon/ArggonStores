using ArggonStores.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace ArggonStores.Infrastructure.Data;

public class PosDbContext : DbContext
{
    public PosDbContext(DbContextOptions<PosDbContext> options) : base(options) { }

    public DbSet<Product> Products => Set<Product>();
    public DbSet<Category> Categories => Set<Category>();
    public DbSet<Sale> Sales => Set<Sale>();
    public DbSet<SaleItem> SaleItems => Set<SaleItem>();
    public DbSet<StockMovement> StockMovements => Set<StockMovement>();
    public DbSet<User> Users => Set<User>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

        // ── Product ──────────────────────────────────────────────────────────
        modelBuilder.Entity<Product>(entity =>
        {
            entity.HasKey(p => p.Id);

            entity.Property(p => p.Barcode)
                .IsRequired()
                .HasMaxLength(50);

            entity.HasIndex(p => p.Barcode)
                .IsUnique();

            entity.Property(p => p.Name)
                .IsRequired()
                .HasMaxLength(200);

            entity.Property(p => p.Description)
                .HasMaxLength(1000);

            entity.Property(p => p.Price)
                .HasColumnType("decimal(18,2)");

            entity.Property(p => p.TaxRate)
                .HasColumnType("decimal(18,2)");

            entity.Property(p => p.Stock)
                .HasColumnType("decimal(18,3)");

            entity.Property(p => p.MinStock)
                .HasDefaultValue(10);

            entity.Property(p => p.UnitType)
                .HasConversion<int>();

            entity.Property(p => p.IsActive)
                .HasDefaultValue(true);

            entity.Property(p => p.CreatedAt)
                .IsRequired();

            entity.Property(p => p.UpdatedAt)
                .IsRequired();

            // many Product → one Category (required FK)
            entity.HasOne(p => p.Category)
                .WithMany(c => c.Products)
                .HasForeignKey(p => p.CategoryId)
                .IsRequired()
                .OnDelete(DeleteBehavior.Restrict);
        });

        // ── StockMovement ────────────────────────────────────────────────────
        modelBuilder.Entity<StockMovement>(entity =>
        {
            entity.ToTable("StockMovements");

            entity.HasKey(sm => sm.Id);

            entity.Property(sm => sm.Type)
                .HasConversion<int>();

            entity.Property(sm => sm.CreatedAt)
                .IsRequired();

            entity.Property(sm => sm.Notes)
                .HasMaxLength(500);

            entity.HasIndex(sm => sm.ProductId);

            entity.HasIndex(sm => sm.CreatedAt)
                .IsDescending(true);

            entity.HasOne(sm => sm.Product)
                .WithMany(p => p.StockMovements)
                .HasForeignKey(sm => sm.ProductId)
                .IsRequired()
                .OnDelete(DeleteBehavior.Cascade);

            entity.HasOne(sm => sm.User)
                .WithMany()
                .HasForeignKey(sm => sm.UserId)
                .IsRequired()
                .OnDelete(DeleteBehavior.Restrict);
        });

        // ── Category ─────────────────────────────────────────────────────────
        modelBuilder.Entity<Category>(entity =>
        {
            entity.HasKey(c => c.Id);

            entity.Property(c => c.Name)
                .IsRequired()
                .HasMaxLength(100);

            // self-referencing nullable FK
            entity.HasOne(c => c.ParentCategory)
                .WithMany(c => c.Children)
                .HasForeignKey(c => c.ParentCategoryId)
                .IsRequired(false)
                .OnDelete(DeleteBehavior.Restrict);
        });

        // ── User ─────────────────────────────────────────────────────────────
        modelBuilder.Entity<User>(entity =>
        {
            entity.HasKey(u => u.Id);

            entity.Property(u => u.Username)
                .IsRequired()
                .HasMaxLength(100);

            entity.HasIndex(u => u.Username)
                .IsUnique();

            entity.Property(u => u.PasswordHash)
                .IsRequired();

            entity.Property(u => u.FullName)
                .IsRequired()
                .HasMaxLength(200);

            entity.Property(u => u.Role)
                .HasConversion<int>();

            entity.Property(u => u.IsActive)
                .HasDefaultValue(true);

            entity.Property(u => u.CreatedAt)
                .IsRequired();
        });

        // ── Sale ─────────────────────────────────────────────────────────────
        modelBuilder.Entity<Sale>(entity =>
        {
            entity.HasKey(s => s.Id);

            entity.Property(s => s.ExternalId)
                .IsRequired();

            entity.HasIndex(s => s.ExternalId)
                .IsUnique();

            entity.Property(s => s.ReceiptNumber)
                .IsRequired()
                .HasMaxLength(50);

            entity.Property(s => s.SubTotal)
                .HasColumnType("decimal(18,2)");

            entity.Property(s => s.TaxTotal)
                .HasColumnType("decimal(18,2)");

            entity.Property(s => s.Total)
                .HasColumnType("decimal(18,2)");

            entity.Property(s => s.CashTendered)
                .HasColumnType("decimal(18,2)");

            entity.Property(s => s.ChangeGiven)
                .HasColumnType("decimal(18,2)");

            entity.Property(s => s.Status)
                .HasConversion<int>();

            entity.Property(s => s.CreatedAt)
                .IsRequired();

            // Sale → User (many-to-one via CashierId)
            entity.HasOne(s => s.Cashier)
                .WithMany()
                .HasForeignKey(s => s.CashierId)
                .IsRequired()
                .OnDelete(DeleteBehavior.Restrict);

            // Sale → SaleItems (one-to-many, cascade delete)
            entity.HasMany(s => s.Items)
                .WithOne(si => si.Sale)
                .HasForeignKey(si => si.SaleId)
                .IsRequired()
                .OnDelete(DeleteBehavior.Cascade);
        });

        // ── SaleItem ─────────────────────────────────────────────────────────
        modelBuilder.Entity<SaleItem>(entity =>
        {
            entity.HasKey(si => si.Id);

            entity.Property(si => si.ProductName)
                .IsRequired()
                .HasMaxLength(200);

            entity.Property(si => si.Barcode)
                .IsRequired()
                .HasMaxLength(50);

            entity.Property(si => si.UnitPrice)
                .HasColumnType("decimal(18,2)");

            entity.Property(si => si.Quantity)
                .HasColumnType("decimal(18,3)");

            entity.Property(si => si.TaxRate)
                .HasColumnType("decimal(18,2)");

            entity.Property(si => si.LineTotal)
                .HasColumnType("decimal(18,2)");

            entity.Property(si => si.Weight)
                .HasColumnType("decimal(18,3)");
        });
    }
}
