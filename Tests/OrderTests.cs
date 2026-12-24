using SimpleMarketplace.Models;
using SimpleMarketplace.Services;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace SimpleMarketplace.Tests;

public class OrderTests
{
    [Fact]
    public async Task CheckoutCreatesOrderUsingCurrentPricesAndClearsSavedCart()
    {
        await using var database = await TestDatabase.CreateAsync();
        await database.AddUserAsync("buyer-1", "buyer@example.com");
        var storeId = await database.AddStoreAsync("buyer-1");
        var product = new Product
        {
            Name = "Coffee",
            Description = "Ground coffee",
            Price = 5000,
            StockQuantity = 10,
            SellerId = "buyer-1",
            StoreId = storeId
        };
        await using (var dbContext = database.CreateContext())
        {
            dbContext.Products.Add(product);
            await dbContext.SaveChangesAsync();
        }

        var authProvider = new TestAuthenticationStateProvider("buyer-1");
        var cartService = new CartService(database.Factory, authProvider);
        await cartService.AddToCartAsync(product.Id);
        var cartItems = await cartService.GetItemsAsync();
        cartItems[0].UnitPrice = 1;

        var orderService = new OrderService(database.Factory, authProvider, cartService);
        var orderId = await orderService.CreateOrderAsync(ValidDeliveryInformation(), cartItems);

        var order = await orderService.GetByIdAsync(orderId);
        Assert.NotNull(order);
        Assert.Equal("buyer-1", order.UserId);
        Assert.Equal(5000, order.TotalAmount);
        var orderItem = Assert.Single(order.OrderItems);
        Assert.Equal(5000, orderItem.UnitPrice);
        await using (var dbContext = database.CreateContext())
        {
            var savedProduct = await dbContext.Products.SingleAsync();
            Assert.Equal(10m, savedProduct.StockQuantity);
            Assert.Equal(1m, savedProduct.ReservedStock);
            Assert.Equal(2, await dbContext.Notifications.CountAsync());
        }
        Assert.Empty(await cartService.GetItemsAsync());
        var sellerOrders = await orderService.GetSellerOrdersAsync();
        var sellerOrder = Assert.Single(sellerOrders);
        Assert.Equal(5000, sellerOrder.SellerTotal);
        await orderService.UpdateSellerOrderStatusAsync(sellerOrder.StoreOrderId, "Processing");
        Assert.Equal("Processing", (await orderService.GetByIdAsync(orderId))!.Status);

        var notificationService = new NotificationService(database.Factory, authProvider);
        var notifications = await notificationService.GetMineAsync();
        Assert.Contains(notifications, notification => notification.Title == "Order update");
        var unreadNotification = notifications.First(notification => notification.ReadAt == null);
        await notificationService.MarkAsReadAsync(unreadNotification.Id);
        Assert.NotNull((await notificationService.GetMineAsync())
            .Single(notification => notification.Id == unreadNotification.Id).ReadAt);
    }

    [Fact]
    public async Task CheckoutRejectsInvalidDeliveryAndLeavesCartSaved()
    {
        await using var database = await TestDatabase.CreateAsync();
        await database.AddUserAsync("buyer-1", "buyer@example.com");
        var storeId = await database.AddStoreAsync("buyer-1");
        var product = new Product { Name = "Tea", Description = "Green tea", Price = 2000, StockQuantity = 2, SellerId = "buyer-1", StoreId = storeId };
        await using (var dbContext = database.CreateContext())
        {
            dbContext.Products.Add(product);
            await dbContext.SaveChangesAsync();
        }

        var authProvider = new TestAuthenticationStateProvider("buyer-1");
        var cartService = new CartService(database.Factory, authProvider);
        await cartService.AddToCartAsync(product.Id);
        var orderService = new OrderService(database.Factory, authProvider, cartService);
        var invalidDelivery = ValidDeliveryInformation();
        invalidDelivery.PhoneNumber = "";
        var savedCartItems = await cartService.GetItemsAsync();

        await Assert.ThrowsAsync<System.ComponentModel.DataAnnotations.ValidationException>(
            () => orderService.CreateOrderAsync(invalidDelivery, savedCartItems));
        Assert.Single(await cartService.GetItemsAsync());

        await Assert.ThrowsAsync<InvalidOperationException>(
            () => orderService.CreateOrderAsync(ValidDeliveryInformation(), []));
    }

    [Fact]
    public async Task UserCanOnlyReadTheirOwnOrders()
    {
        await using var database = await TestDatabase.CreateAsync();
        await database.AddUserAsync("buyer-1", "buyer1@example.com");
        await database.AddUserAsync("buyer-2", "buyer2@example.com");
        var storeId = await database.AddStoreAsync("buyer-1");
        var product = new Product
        {
            Name = "Mug",
            Description = "Ceramic mug",
            Price = 3000,
            StockQuantity = 2,
            SellerId = "buyer-1",
            StoreId = storeId
        };
        await using (var dbContext = database.CreateContext())
        {
            dbContext.Products.Add(product);
            await dbContext.SaveChangesAsync();
        }

        var firstAuth = new TestAuthenticationStateProvider("buyer-1");
        var firstCart = new CartService(database.Factory, firstAuth);
        await firstCart.AddToCartAsync(product.Id);
        var firstOrderService = new OrderService(database.Factory, firstAuth, firstCart);
        var orderId = await firstOrderService.CreateOrderAsync(
            ValidDeliveryInformation(), await firstCart.GetItemsAsync());

        var secondAuth = new TestAuthenticationStateProvider("buyer-2");
        var secondCart = new CartService(database.Factory, secondAuth);
        var secondOrderService = new OrderService(database.Factory, secondAuth, secondCart);

        Assert.Null(await secondOrderService.GetByIdAsync(orderId));
        Assert.Empty(await secondOrderService.GetAllAsync());
        Assert.Equal(orderId, (await firstOrderService.GetAllAsync()).Single().Id);
        var storeOrderId = (await firstOrderService.GetSellerOrdersAsync()).Single().StoreOrderId;
        await Assert.ThrowsAsync<UnauthorizedAccessException>(
            () => secondOrderService.UpdateSellerOrderStatusAsync(storeOrderId, "Processing"));
    }

    [Fact]
    public async Task CheckoutRejectsInsufficientStockWithoutCreatingOrderOrClearingCart()
    {
        await using var database = await TestDatabase.CreateAsync();
        await database.AddUserAsync("buyer-1", "buyer@example.com");
        var storeId = await database.AddStoreAsync("buyer-1");
        var product = new Product
        {
            Name = "Limited item",
            Description = "Only one available",
            Price = 1000,
            StockQuantity = 1,
            SellerId = "buyer-1",
            StoreId = storeId
        };
        await using (var dbContext = database.CreateContext())
        {
            dbContext.Products.Add(product);
            await dbContext.SaveChangesAsync();
        }

        var authProvider = new TestAuthenticationStateProvider("buyer-1");
        var cartService = new CartService(database.Factory, authProvider);
        await cartService.AddToCartAsync(product.Id);
        var cartItems = await cartService.GetItemsAsync();
        cartItems[0].Quantity = 2;
        var orderService = new OrderService(database.Factory, authProvider, cartService);

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            orderService.CreateOrderAsync(
                new DeliveryInformation
                {
                    RecipientName = "Buyer",
                    PhoneNumber = "+959123456789",
                    RegionOrState = "Yangon",
                    Township = "Kamayut",
                    Address = "Test Street"
                },
                cartItems));

        Assert.Single(await cartService.GetItemsAsync());
        await using var verifyContext = database.CreateContext();
        Assert.Empty(await verifyContext.Orders.ToListAsync());
        Assert.Equal(1, (await verifyContext.Products.SingleAsync()).StockQuantity);
    }

    internal static DeliveryInformation ValidDeliveryInformation() => new()
    {
        RecipientName = "Test Buyer",
        PhoneNumber = "+959123456789",
        RegionOrState = "Yangon",
        Township = "Kamayut",
        Address = "123 Test Street"
    };
}
