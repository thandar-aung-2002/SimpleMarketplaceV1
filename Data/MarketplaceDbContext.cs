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

    public DbSet<ProductVariant> ProductVariants { get; set; }

    public DbSet<InventoryMovement> InventoryMovements { get; set; }

    public DbSet<InventoryAlert> InventoryAlerts { get; set; }

    public DbSet<Store> Stores { get; set; }

    public DbSet<Order> Orders { get; set; }

    public DbSet<StoreOrder> StoreOrders { get; set; }

    public DbSet<CancellationRequest> CancellationRequests { get; set; }

    public DbSet<OrderItem> OrderItems { get; set; }

    public DbSet<CartItem> CartItems { get; set; }

    public DbSet<Category> Categories { get; set; }

    public DbSet<ProductReview> ProductReviews { get; set; }

    public DbSet<MarketplaceNotification> Notifications { get; set; }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

        modelBuilder.Entity<Product>()
            .Property(p => p.Price)
            .HasPrecision(18, 2);

        modelBuilder.Entity<Product>().Property(product => product.StockQuantity).HasPrecision(18, 3);
        modelBuilder.Entity<Product>().Property(product => product.ReservedStock).HasPrecision(18, 3);
        modelBuilder.Entity<Product>().Property(product => product.LowStockThreshold).HasPrecision(18, 3);
        modelBuilder.Entity<ProductVariant>().Property(variant => variant.Price).HasPrecision(18, 2);
        modelBuilder.Entity<ProductVariant>().Property(variant => variant.StockQuantity).HasPrecision(18, 3);
        modelBuilder.Entity<ProductVariant>().Property(variant => variant.ReservedStock).HasPrecision(18, 3);
        modelBuilder.Entity<ProductVariant>().Property(variant => variant.LowStockThreshold).HasPrecision(18, 3);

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

        modelBuilder.Entity<OrderItem>()
            .HasOne<Store>()
            .WithMany()
            .HasForeignKey(item => item.StoreId)
            .OnDelete(DeleteBehavior.Restrict);

        modelBuilder.Entity<OrderItem>()
            .HasOne<ProductVariant>()
            .WithMany()
            .HasForeignKey(item => item.VariantId)
            .OnDelete(DeleteBehavior.Restrict);

        modelBuilder.Entity<StoreOrder>()
            .HasOne(storeOrder => storeOrder.Order)
            .WithMany(order => order.StoreOrders)
            .HasForeignKey(storeOrder => storeOrder.OrderId)
            .OnDelete(DeleteBehavior.Cascade);

        modelBuilder.Entity<StoreOrder>()
            .HasOne(storeOrder => storeOrder.Store)
            .WithMany()
            .HasForeignKey(storeOrder => storeOrder.StoreId)
            .OnDelete(DeleteBehavior.Restrict);

        modelBuilder.Entity<StoreOrder>()
            .HasIndex(storeOrder => new { storeOrder.OrderId, storeOrder.StoreId })
            .IsUnique();

        modelBuilder.Entity<CancellationRequest>().HasOne(request => request.Order).WithMany()
            .HasForeignKey(request => request.OrderId).OnDelete(DeleteBehavior.Restrict);
        modelBuilder.Entity<CancellationRequest>().HasOne(request => request.StoreOrder).WithMany(storeOrder => storeOrder.CancellationRequests)
            .HasForeignKey(request => request.StoreOrderId).OnDelete(DeleteBehavior.Restrict);

        modelBuilder.Entity<OrderItem>()
            .HasOne(item => item.StoreOrder)
            .WithMany(storeOrder => storeOrder.Items)
            .HasForeignKey(item => item.StoreOrderId)
            .OnDelete(DeleteBehavior.Restrict);

        //One Order has many OrderItems
        modelBuilder.Entity<Order>()
            .HasMany(order => order.OrderItems)
            .WithOne(item => item.Order)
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
            .HasOne(order => order.User)
            .WithMany()
            .HasForeignKey(order => order.UserId)
            .OnDelete(DeleteBehavior.SetNull);

        modelBuilder.Entity<CartItem>()
            .HasIndex(item => new { item.UserId, item.ProductId, item.VariantId })
            .IsUnique();

        modelBuilder.Entity<CartItem>()
            .HasIndex(item => new { item.UserId, item.ProductId })
            .IsUnique()
            .HasFilter("[VariantId] IS NULL");

        modelBuilder.Entity<CartItem>()
            .Property(item => item.UnitPrice)
            .HasPrecision(18, 2);

        modelBuilder.Entity<CartItem>()
            .HasOne<ApplicationUser>()
            .WithMany()
            .HasForeignKey(item => item.UserId)
            .OnDelete(DeleteBehavior.Cascade);

        modelBuilder.Entity<CartItem>()
            .HasOne<Product>()
            .WithMany()
            .HasForeignKey(item => item.ProductId)
            .OnDelete(DeleteBehavior.Cascade);

        modelBuilder.Entity<CartItem>()
            .HasOne<ProductVariant>()
            .WithMany()
            .HasForeignKey(item => item.VariantId)
            .OnDelete(DeleteBehavior.Restrict);

        modelBuilder.Entity<Product>()
            .HasOne(product => product.Category)
            .WithMany()
            .HasForeignKey(product => product.CategoryId)
            .OnDelete(DeleteBehavior.SetNull);

        modelBuilder.Entity<Product>()
            .HasOne<ApplicationUser>()
            .WithMany()
            .HasForeignKey(product => product.SellerId)
            .OnDelete(DeleteBehavior.SetNull);

        modelBuilder.Entity<Store>()
            .HasIndex(store => store.OwnerId)
            .IsUnique();

        modelBuilder.Entity<Store>()
            .HasOne(store => store.Owner)
            .WithOne()
            .HasForeignKey<Store>(store => store.OwnerId)
            .OnDelete(DeleteBehavior.Restrict);

        modelBuilder.Entity<Product>()
            .HasOne(product => product.Store)
            .WithMany()
            .HasForeignKey(product => product.StoreId)
            .OnDelete(DeleteBehavior.Restrict);

        modelBuilder.Entity<Product>()
            .HasMany(product => product.Variants)
            .WithOne(variant => variant.Product)
            .HasForeignKey(variant => variant.ProductId)
            .OnDelete(DeleteBehavior.Restrict);

        modelBuilder.Entity<InventoryMovement>()
            .HasOne(movement => movement.Variant)
            .WithMany()
            .HasForeignKey(movement => movement.VariantId)
            .OnDelete(DeleteBehavior.Restrict);
        modelBuilder.Entity<InventoryAlert>()
            .HasOne(alert => alert.Variant)
            .WithMany()
            .HasForeignKey(alert => alert.VariantId)
            .OnDelete(DeleteBehavior.Restrict);

        modelBuilder.Entity<InventoryMovement>().Property(item => item.PreviousOnHand).HasPrecision(18, 3);
        modelBuilder.Entity<InventoryMovement>().Property(item => item.QuantityChange).HasPrecision(18, 3);
        modelBuilder.Entity<InventoryMovement>().Property(item => item.ResultingOnHand).HasPrecision(18, 3);
        modelBuilder.Entity<InventoryMovement>().Property(item => item.PreviousReserved).HasPrecision(18, 3);
        modelBuilder.Entity<InventoryMovement>().Property(item => item.ResultingReserved).HasPrecision(18, 3);
        modelBuilder.Entity<InventoryAlert>().Property(item => item.AvailableQuantity).HasPrecision(18, 3);

        modelBuilder.Entity<Category>()
            .HasIndex(category => category.Name)
            .IsUnique();

        modelBuilder.Entity<Category>().HasData(
            new Category { Id = 1, Name = "Electronics" },
            new Category { Id = 2, Name = "Home & Living" },
            new Category { Id = 3, Name = "Clothing" },
            new Category { Id = 4, Name = "Books" },
            new Category { Id = 5, Name = "Other" });

        modelBuilder.Entity<ProductReview>()
            .HasIndex(review => new { review.ProductId, review.UserId })
            .IsUnique();

        modelBuilder.Entity<ProductReview>()
            .HasOne<Product>()
            .WithMany()
            .HasForeignKey(review => review.ProductId)
            .OnDelete(DeleteBehavior.Cascade);

        modelBuilder.Entity<MarketplaceNotification>()
            .HasOne<ApplicationUser>()
            .WithMany()
            .HasForeignKey(notification => notification.UserId)
            .OnDelete(DeleteBehavior.Cascade);

        modelBuilder.Entity<MarketplaceNotification>()
            .HasIndex(notification => new { notification.UserId, notification.CreatedAt });
    }
}
