using Microsoft.EntityFrameworkCore;
using SimpleMarketplace.Models;
using SimpleMarketplace.Services;
using Xunit;

namespace SimpleMarketplace.Tests;

public sealed class CheckoutInventoryTests
{
    [Fact]
    public async Task CheckoutReservesStockAndNotificationCountDropsWhenRead()
    {
        await using var database = await CreateDatabaseAsync();
        var product = await AddSimpleProductAsync(database, 8m);
        var buyerAuth = new TestAuthenticationStateProvider("buyer-1");
        var cart = new CartService(database.Factory, buyerAuth);
        await cart.AddToCartAsync(product.Id);
        await cart.SetQuantityAsync(product.Id, null, 3);
        var orderService = new OrderService(database.Factory, buyerAuth, cart);
        var orderId = await orderService.CreateOrderAsync(OrderTests.ValidDeliveryInformation(), await cart.GetItemsAsync());

        await using (var db = database.CreateContext())
        {
            var saved = await db.Products.SingleAsync(item => item.Id == product.Id);
            Assert.Equal(8m, saved.StockQuantity);
            Assert.Equal(3m, saved.ReservedStock);
            Assert.Contains(await db.InventoryMovements.ToListAsync(), item => item.MovementType == "Reservation" && item.RelatedOrderId == orderId);
        }

        var notifications = new NotificationService(database.Factory, buyerAuth);
        Assert.Equal(1, await notifications.GetUnreadCountAsync());
        var notification = Assert.Single(await notifications.GetMineAsync());
        await notifications.MarkAsReadAsync(notification.Id);
        Assert.Equal(0, await notifications.GetUnreadCountAsync());
    }

    [Fact]
    public async Task SellerStockAdjustmentProtectsReservationAndRecordsReason()
    {
        await using var database = await CreateDatabaseAsync();
        var product = await AddSimpleProductAsync(database, 10m);
        var buyerAuth = new TestAuthenticationStateProvider("buyer-1");
        var cart = new CartService(database.Factory, buyerAuth);
        await cart.AddToCartAsync(product.Id);
        await cart.SetQuantityAsync(product.Id, null, 4);
        var orderService = new OrderService(database.Factory, buyerAuth, cart);
        await orderService.CreateOrderAsync(OrderTests.ValidDeliveryInformation(), await cart.GetItemsAsync());

        var inventory = new InventoryService(database.Factory, new TestAuthenticationStateProvider("seller-1"));
        await Assert.ThrowsAsync<InvalidOperationException>(() => inventory.AdjustStockAsync(product.Id, 3, "Count correction"));
        await inventory.AdjustStockAsync(product.Id, 7, "Physical stock recount");

        await using var db = database.CreateContext();
        var saved = await db.Products.SingleAsync(item => item.Id == product.Id);
        Assert.Equal(7m, saved.StockQuantity);
        Assert.Equal(4m, saved.ReservedStock);
        var movement = await db.InventoryMovements.SingleAsync(item => item.MovementType == "ManualAdjustment");
        Assert.Equal(-3m, movement.QuantityChange);
        Assert.Equal("Physical stock recount", movement.Reason);
        Assert.Equal("seller-1", movement.ResponsibleUserId);
    }

    [Fact]
    public async Task RejectionReleasesReservationAndShipmentDeductsOnHandStock()
    {
        await using var database = await CreateDatabaseAsync();
        var product = await AddSimpleProductAsync(database, 10m);
        var buyerAuth = new TestAuthenticationStateProvider("buyer-1");
        var cart = new CartService(database.Factory, buyerAuth);
        await cart.AddToCartAsync(product.Id);
        await cart.SetQuantityAsync(product.Id, null, 2);
        var buyerOrders = new OrderService(database.Factory, buyerAuth, cart);
        var orderId = await buyerOrders.CreateOrderAsync(OrderTests.ValidDeliveryInformation(), await cart.GetItemsAsync());
        var sellerOrders = new OrderService(database.Factory, new TestAuthenticationStateProvider("seller-1"), cart);
        var sellerOrder = Assert.Single(await sellerOrders.GetSellerOrdersAsync());

        await sellerOrders.UpdateSellerOrderStatusAsync(sellerOrder.StoreOrderId, "Rejected");
        await using (var db = database.CreateContext())
        {
            var saved = await db.Products.SingleAsync(item => item.Id == product.Id);
            Assert.Equal(10m, saved.StockQuantity);
            Assert.Equal(0m, saved.ReservedStock);
            Assert.Contains(await db.InventoryMovements.ToListAsync(), item => item.MovementType == "ReservationRelease" && item.RelatedOrderId == orderId);
        }

        await cart.AddToCartAsync(product.Id);
        await cart.SetQuantityAsync(product.Id, null, 3);
        var secondOrderId = await buyerOrders.CreateOrderAsync(OrderTests.ValidDeliveryInformation(), await cart.GetItemsAsync());
        var nextStoreOrder = Assert.Single(await sellerOrders.GetSellerOrdersAsync(), item => item.OrderId == secondOrderId);
        await sellerOrders.UpdateSellerOrderStatusAsync(nextStoreOrder.StoreOrderId, "Processing");
        await sellerOrders.UpdateSellerOrderStatusAsync(nextStoreOrder.StoreOrderId, "Shipped");

        await using var verify = database.CreateContext();
        var shippedProduct = await verify.Products.SingleAsync(item => item.Id == product.Id);
        Assert.Equal(7m, shippedProduct.StockQuantity);
        Assert.Equal(0m, shippedProduct.ReservedStock);
        Assert.Contains(await verify.InventoryMovements.ToListAsync(), item => item.MovementType == "Shipment" && item.RelatedOrderId == secondOrderId);
    }

    [Fact]
    public async Task VariantCheckoutReservesEachSelectedVariantIndependently()
    {
        await using var database = await CreateDatabaseAsync();
        var storeId = await database.CreateContext().Stores.Where(item => item.OwnerId == "seller-1").Select(item => item.Id).SingleAsync();
        var product = new Product
        {
            Name = "Tea pack", Description = "Choose size", IsVariantProduct = true,
            SellerId = "seller-1", StoreId = storeId, Unit = "piece"
        };
        await using (var db = database.CreateContext())
        {
            db.Products.Add(product);
            await db.SaveChangesAsync();
        }
        var sellerProducts = new ProductService(database.Factory, new TestAuthenticationStateProvider("seller-1"));
        var small = await sellerProducts.AddVariantAsync(product.Id, "Small", "TEA-S", 2000, 4, 1);
        var large = await sellerProducts.AddVariantAsync(product.Id, "Large", "TEA-L", 3500, 5, 1);

        var buyerAuth = new TestAuthenticationStateProvider("buyer-1");
        var cart = new CartService(database.Factory, buyerAuth);
        await cart.AddToCartAsync(product.Id, small.Id);
        await cart.AddToCartAsync(product.Id, large.Id);
        Assert.All(await cart.GetItemsAsync(), item => Assert.Equal(1, item.Quantity));
        var orders = new OrderService(database.Factory, buyerAuth, cart);
        var orderId = await orders.CreateOrderAsync(OrderTests.ValidDeliveryInformation(), await cart.GetItemsAsync());

        await using var verify = database.CreateContext();
        var orderedVariants = await verify.OrderItems.Where(item => item.OrderId == orderId).ToListAsync();
        Assert.Equal(2, orderedVariants.Count);
        Assert.Contains(orderedVariants, item => item.VariantId == small.Id && item.UnitPrice == 2000);
        Assert.Contains(orderedVariants, item => item.VariantId == large.Id && item.UnitPrice == 3500);
        Assert.Equal(1m, (await verify.ProductVariants.SingleAsync(item => item.Id == small.Id)).ReservedStock);
        Assert.Equal(1m, (await verify.ProductVariants.SingleAsync(item => item.Id == large.Id)).ReservedStock);
    }

    [Fact]
    public async Task CancellationApprovalIsStoreScopedAndReleasesOnlyItsReservation()
    {
        await using var database = await CreateDatabaseAsync();
        var sellerTwoStore = await database.AddStoreAsync("seller-2");
        var firstProduct = await AddSimpleProductAsync(database, 5m, "seller-1");
        var secondProduct = new Product
        {
            Name = "Second store item", Description = "Test", Price = 100, StockQuantity = 5,
            SellerId = "seller-2", StoreId = sellerTwoStore
        };
        await using (var db = database.CreateContext()) { db.Products.Add(secondProduct); await db.SaveChangesAsync(); }
        var buyerAuth = new TestAuthenticationStateProvider("buyer-1");
        var cart = new CartService(database.Factory, buyerAuth);
        await cart.AddToCartAsync(firstProduct.Id);
        await cart.AddToCartAsync(secondProduct.Id);
        var buyerOrders = new OrderService(database.Factory, buyerAuth, cart);
        var orderId = await buyerOrders.CreateOrderAsync(OrderTests.ValidDeliveryInformation(), await cart.GetItemsAsync());
        var storedOrder = await buyerOrders.GetByIdAsync(orderId);
        Assert.Equal(2, storedOrder!.StoreOrders.Count);
        var storeOneOrder = storedOrder.StoreOrders.Single(item => item.StoreId == firstProduct.StoreId);
        var storeTwoOrder = storedOrder.StoreOrders.Single(item => item.StoreId == sellerTwoStore);
        var buyerCancellation = new CancellationRequestService(database.Factory, buyerAuth, new NotificationService(database.Factory, buyerAuth));
        var sellerOneAuth = new TestAuthenticationStateProvider("seller-1");
        var sellerOneCancellation = new CancellationRequestService(database.Factory, sellerOneAuth, new NotificationService(database.Factory, sellerOneAuth));
        var sellerOneOrders = new OrderService(database.Factory, sellerOneAuth, new CartService(database.Factory, sellerOneAuth));
        await buyerCancellation.RequestBuyerCancellationAsync(storeOneOrder.Id, "Buyer changed plans");
        await Assert.ThrowsAsync<InvalidOperationException>(() => sellerOneOrders.UpdateSellerOrderStatusAsync(storeOneOrder.Id, "Processing"));

        var request = Assert.Single(await sellerOneCancellation.GetForMyStoreAsync());
        var sellerTwoAuth = new TestAuthenticationStateProvider("seller-2");
        var sellerTwoCancellation = new CancellationRequestService(database.Factory, sellerTwoAuth, new NotificationService(database.Factory, sellerTwoAuth));
        await Assert.ThrowsAsync<InvalidOperationException>(() => sellerTwoCancellation.ResolveAsync(request.Id, true));
        await sellerOneCancellation.ResolveAsync(request.Id, true);

        await using var verify = database.CreateContext();
        Assert.Equal("Cancelled", (await verify.StoreOrders.SingleAsync(item => item.Id == storeOneOrder.Id)).Status);
        Assert.Equal("Pending", (await verify.StoreOrders.SingleAsync(item => item.Id == storeTwoOrder.Id)).Status);
        Assert.Equal(0m, (await verify.Products.SingleAsync(item => item.Id == firstProduct.Id)).ReservedStock);
        Assert.Equal(1m, (await verify.Products.SingleAsync(item => item.Id == secondProduct.Id)).ReservedStock);
        Assert.Equal(2, await verify.Notifications.CountAsync(item => item.Title == "Cancellation approved"));
    }

    [Fact]
    public async Task RejectedSellerCancellationKeepsReservationAndAllowsShipment()
    {
        await using var database = await CreateDatabaseAsync();
        var product = await AddSimpleProductAsync(database, 6m);
        var buyerAuth = new TestAuthenticationStateProvider("buyer-1");
        var cart = new CartService(database.Factory, buyerAuth);
        await cart.AddToCartAsync(product.Id);
        await cart.SetQuantityAsync(product.Id, null, 2);
        var buyerOrders = new OrderService(database.Factory, buyerAuth, cart);
        var orderId = await buyerOrders.CreateOrderAsync(OrderTests.ValidDeliveryInformation(), await cart.GetItemsAsync());
        var sellerAuth = new TestAuthenticationStateProvider("seller-1");
        var sellerOrders = new OrderService(database.Factory, sellerAuth, new CartService(database.Factory, sellerAuth));
        var storeOrder = Assert.Single(await sellerOrders.GetSellerOrdersAsync(), item => item.OrderId == orderId);
        await sellerOrders.UpdateSellerOrderStatusAsync(storeOrder.StoreOrderId, "Processing");
        var sellerNotifications = new NotificationService(database.Factory, sellerAuth);
        var sellerCancellations = new CancellationRequestService(database.Factory, sellerAuth, sellerNotifications);
        await sellerCancellations.RequestSellerCancellationAsync(storeOrder.StoreOrderId, "Temporary stock concern");

        Assert.Equal(2, await sellerNotifications.GetUnreadCountAsync());
        var request = Assert.Single(await sellerCancellations.GetForMyStoreAsync());
        await sellerCancellations.ResolveAsync(request.Id, approve: false);
        await Assert.ThrowsAsync<InvalidOperationException>(() => sellerCancellations.RequestSellerCancellationAsync(storeOrder.StoreOrderId, "Duplicate request"));
        await sellerOrders.UpdateSellerOrderStatusAsync(storeOrder.StoreOrderId, "Shipped");

        await using var verify = database.CreateContext();
        Assert.Equal("Rejected", (await verify.CancellationRequests.SingleAsync()).Status);
        var savedProduct = await verify.Products.SingleAsync(item => item.Id == product.Id);
        Assert.Equal(4m, savedProduct.StockQuantity);
        Assert.Equal(0m, savedProduct.ReservedStock);
    }

    [Fact]
    public async Task LowStockAlertsFireOnEntryAndReentryOnly()
    {
        await using var database = await CreateDatabaseAsync();
        var product = await AddSimpleProductAsync(database, 8m);
        await using (var db = database.CreateContext())
        {
            var saved = await db.Products.SingleAsync(item => item.Id == product.Id);
            saved.LowStockThreshold = 2;
            await db.SaveChangesAsync();
        }
        var inventory = new InventoryService(database.Factory, new TestAuthenticationStateProvider("seller-1"));
        await inventory.AdjustStockAsync(product.Id, 2, "Low stock test");
        var alert = Assert.Single(await inventory.GetMyAlertsAsync());
        Assert.Equal("LowStock", alert.Type);
        await inventory.AdjustStockAsync(product.Id, 1, "Still low");
        Assert.Single(await inventory.GetMyAlertsAsync());
        await inventory.DismissAlertAsync(alert.Id);
        await inventory.AdjustStockAsync(product.Id, 4, "Restocked");
        Assert.Empty(await inventory.GetMyAlertsAsync());
        await inventory.AdjustStockAsync(product.Id, 2, "Low stock again");

        var history = await inventory.GetMyAlertsAsync(includeDismissed: true);
        Assert.Equal(2, history.Count);
        Assert.Single(history, item => item.IsActive && !item.IsDismissed);
        Assert.Single(history, item => !item.IsActive && item.IsDismissed);
    }

    private static async Task<TestDatabase> CreateDatabaseAsync()
    {
        var database = await TestDatabase.CreateAsync();
        await database.AddUserAsync("buyer-1", "buyer@example.com");
        await database.AddUserAsync("seller-1", "seller@example.com");
        await database.AddUserAsync("seller-2", "seller2@example.com");
        await database.AddStoreAsync("seller-1");
        return database;
    }

    private static async Task<Product> AddSimpleProductAsync(TestDatabase database, decimal stock, string sellerId = "seller-1")
    {
        await using var db = database.CreateContext();
        var storeId = await db.Stores.Where(item => item.OwnerId == sellerId).Select(item => item.Id).SingleAsync();
        var product = new Product
        {
            Name = $"Stock item {Guid.NewGuid():N}", Description = "Test item", Price = 1000,
            StockQuantity = stock, SellerId = sellerId, StoreId = storeId
        };
        db.Products.Add(product);
        await db.SaveChangesAsync();
        return product;
    }
}
