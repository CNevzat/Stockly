using Microsoft.EntityFrameworkCore;
using Stockly.Domain;
namespace Stockly.Infrastructure;

public sealed class InventoryDbContext(DbContextOptions<InventoryDbContext> options) : DbContext(options)
{
    public DbSet<ProductImage> ProductImages => Set<ProductImage>();
    public DbSet<Product> Products => Set<Product>();
    public DbSet<Category> Categories => Set<Category>();
    public DbSet<Location> Locations => Set<Location>();
    public DbSet<AttributeDefinition> Attributes => Set<AttributeDefinition>();
    public DbSet<CategoryAttribute> CategoryAttributes => Set<CategoryAttribute>();
    public DbSet<ProductAttribute> ProductAttributes => Set<ProductAttribute>();
    public DbSet<StockBalance> Balances => Set<StockBalance>();
    public DbSet<StockMovement> Movements => Set<StockMovement>();
    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<ProductImage>().HasOne<Product>().WithMany().HasForeignKey(x => x.ProductId).OnDelete(DeleteBehavior.Cascade);
        modelBuilder.Entity<ProductImage>().HasIndex(x => new { x.ProductId, x.IsCover });
        var product = modelBuilder.Entity<Product>();
        product.HasKey(x => x.Id);
        product.HasIndex(x => x.Code).IsUnique();
        product.Property(x => x.Code).IsRequired();
        product.Property(x => x.Name).IsRequired().HasMaxLength(200);
        product.HasOne<Category>().WithMany().HasForeignKey(x => x.CategoryId).OnDelete(DeleteBehavior.Restrict);
        modelBuilder.Entity<Category>().HasOne<Category>().WithMany().HasForeignKey(x => x.ParentId).OnDelete(DeleteBehavior.Restrict);
        modelBuilder.Entity<Location>().HasOne<Location>().WithMany().HasForeignKey(x => x.ParentId).OnDelete(DeleteBehavior.Restrict);
        modelBuilder.Entity<Location>().HasData(new Location { Id = Location.UnspecifiedId, Name = "Konumu belirtilmemiş" });
        modelBuilder.Entity<AttributeDefinition>().HasIndex(x => x.NormalizedName).IsUnique();
        var template = modelBuilder.Entity<CategoryAttribute>();
        template.HasKey(x => new { x.CategoryId, x.AttributeId });
        template.HasOne<Category>().WithMany().HasForeignKey(x => x.CategoryId).OnDelete(DeleteBehavior.Cascade);
        template.HasOne<AttributeDefinition>().WithMany().HasForeignKey(x => x.AttributeId).OnDelete(DeleteBehavior.Restrict);
        var value = modelBuilder.Entity<ProductAttribute>();
        value.HasKey(x => new { x.ProductId, x.AttributeId });
        value.HasOne<Product>().WithMany().HasForeignKey(x => x.ProductId).OnDelete(DeleteBehavior.Cascade);
        value.HasOne<AttributeDefinition>().WithMany().HasForeignKey(x => x.AttributeId).OnDelete(DeleteBehavior.Restrict);
        var balance = modelBuilder.Entity<StockBalance>();
        balance.HasKey(x => new { x.ProductId, x.LocationId });
        balance.ToTable(t => t.HasCheckConstraint("CK_Balances_Quantity", "Quantity >= 0"));
        balance.HasOne<Product>().WithMany().HasForeignKey(x => x.ProductId).OnDelete(DeleteBehavior.Cascade);
        balance.HasOne<Location>().WithMany().HasForeignKey(x => x.LocationId).OnDelete(DeleteBehavior.Restrict);
        var movement = modelBuilder.Entity<StockMovement>();
        movement.HasOne<Product>().WithMany().HasForeignKey(x => x.ProductId).OnDelete(DeleteBehavior.Cascade);
        movement.HasOne<Location>().WithMany().HasForeignKey(x => x.LocationId).OnDelete(DeleteBehavior.Restrict);
        movement.HasOne<Location>().WithMany().HasForeignKey(x => x.DestinationId).OnDelete(DeleteBehavior.Restrict);
        movement.HasIndex(x => new { x.ProductId, x.CreatedUtc });
    }
}
