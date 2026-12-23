using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.AspNetCore.Mvc.ModelBinding.Validation;
using Microsoft.EntityFrameworkCore;
using SimpleMarketplace.Models;

namespace SimpleMarketplace.Data;

public class MarketplaceDbContext : IdentityDbContext<ApplicationUser>
{
    public MarketplaceDbContext(
        DbContextOptions<MarketplaceDbContext> options)
        : base(options)
    {
    }
    public DbSet<Product> Products { get; set; } 

    public DbSet<Order> Orders { get; set; }

    public DbSet<OrderItem> OrderItems { get; set; }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

        modelBuilder.Entity<Product>()
            .Property(p => p.Price)
            .HasPrecision(18, 2);

        // Order monetary values
        modelBuilder.Entity<Order>()
            .Property(order => order.TotalAmount)
            .HasPrecision(18, 2);

        // OrderItem monetary values
        modelBuilder.Entity<OrderItem>()
            .Property(item => item.UnitPrice)
            .HasPrecision(18, 2);

        modelBuilder.Entity<OrderItem>()
            .Property(item => item.Subtotal)
            .HasPrecision(18, 2);

        //One Order has many OrderItems
        modelBuilder.Entity<Order>()
            .HasMany(order => order.OrderItems)
            .WithOne()
            .HasForeignKey(item => item.OrderId)
            .OnDelete(DeleteBehavior.Cascade);

        //Each OrderItem references one Product.
        modelBuilder.Entity<OrderItem>()
            .HasOne<Product>()
            .WithMany()
            .HasForeignKey(item => item.ProductId)
            .OnDelete(DeleteBehavior.Restrict);

        modelBuilder.Entity<Order>()
            .HasIndex(order => order.OrderNumber)
            .IsUnique();

        modelBuilder.Entity<Order>()
            .Property(order => order.PaymentStatus)
            .HasMaxLength(30)
            .IsRequired()
            .HasDefaultValue("Unpaid");

        modelBuilder.Entity<Order>()
            .HasOne(order => order.User)
            .WithMany()
            .HasForeignKey(order => order.UserId)
            .OnDelete(DeleteBehavior.SetNull);
    }
}
