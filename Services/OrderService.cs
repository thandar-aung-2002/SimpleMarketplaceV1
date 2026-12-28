using System.ComponentModel.DataAnnotations;
using Microsoft.EntityFrameworkCore;
using SimpleMarketplace.Data;
using SimpleMarketplace.Models;
using Microsoft.AspNetCore.Components.Authorization;
using System.Security.Claims;

namespace SimpleMarketplace.Services
{
    public class OrderService
    {
        private readonly IDbContextFactory<MarketplaceDbContext> _contextFactory;

        private readonly AuthenticationStateProvider _authenticationStateProvider;
        private readonly CartService _cartService;
        private readonly NotificationService? _notificationService;

        public OrderService(
            IDbContextFactory<MarketplaceDbContext> contextFactory,
            AuthenticationStateProvider authenticationStateProvider,
            CartService cartService,
            NotificationService? notificationService = null)
        {
            _contextFactory = contextFactory;
            _authenticationStateProvider = authenticationStateProvider;
            _cartService = cartService;
            _notificationService = notificationService;
        }

        public async Task<int> CreateOrderAsync(
            DeliveryInformation deliveryInformation,
            List<CartItem> cartItems)
        {
            var authState =
                await _authenticationStateProvider.GetAuthenticationStateAsync();

            var currentUser = authState.User;

            var userId = currentUser.FindFirstValue(ClaimTypes.NameIdentifier);

            if (string.IsNullOrEmpty(userId))
            {
                throw new UnauthorizedAccessException(
                    "You must be logged in to place an order.");
            }

            if (cartItems == null || cartItems.Count == 0)
            {
                throw new InvalidOperationException(
                    "Cannot create an order with an empty cart.");
            }
            if (cartItems
                .GroupBy(item => new { item.ProductId, item.VariantId })
                .Any(group => group.Count() > 1))
            {
                throw new InvalidOperationException(
                    "The cart contains duplicate products.");
            }
            if (cartItems.Any(item => item.ProductId <= 0))
            {
                throw new InvalidOperationException(
                    "Invalid product ID.");
            }
            if (deliveryInformation == null)
            {
                throw new InvalidOperationException(
                    "Delivery information is required.");
            }
            var validationContext = new ValidationContext(deliveryInformation);

            Validator.ValidateObject(
                deliveryInformation,
                validationContext,
                validateAllProperties: true);

            await using var dbContext =
                await _contextFactory.CreateDbContextAsync();

            await using var transaction =
                await dbContext.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable);

            var order = new Order
            {
                OrderNumber = Guid.NewGuid().ToString("N"),
                UserId = userId,
                RecipientName = deliveryInformation.RecipientName,
                PhoneNumber = deliveryInformation.PhoneNumber,
                RegionOrState = deliveryInformation.RegionOrState,
                Township = deliveryInformation.Township,
                DeliveryAddress = deliveryInformation.Address,
                CreatedAt = DateTime.UtcNow,
                Status = "Pending",
            };
            var reservationMovements = new List<InventoryMovement>();

            var productIds = cartItems
                .Select(item => item.ProductId)
                .Distinct()
                .ToList();

            var products = await dbContext.Products
                .Include(product => product.Variants)
                .Where(product =>
                    productIds.Contains(product.Id) &&
                    !product.IsDeleted && product.StoreId != null &&
                    !product.Store!.IsSuspended)
                .ToDictionaryAsync(product => product.Id);

            if(products.Count != productIds.Count)
            {
                throw new InvalidOperationException(
                    "One or more products are no longer available.");
            }

            if (cartItems.Any(item => item.Quantity <= 0 || item.Quantity > 1000))
            {
                throw new InvalidOperationException(
                    "Product quantities must be between 1 and 1000.");
            }

            decimal totalAmount = 0;

            foreach (var cartItem in cartItems)
            {
                var product = products[cartItem.ProductId];
                var variant = product.IsVariantProduct
                    ? product.Variants.FirstOrDefault(item => item.Id == cartItem.VariantId && item.IsActive)
                    : null;
                if (product.IsVariantProduct && variant == null || !product.IsVariantProduct && cartItem.VariantId.HasValue)
                    throw new InvalidOperationException($"The selected option for {product.Name} is no longer available.");

                var price = variant?.Price ?? product.Price;
                var availableStock = variant?.AvailableStock ?? product.AvailableStock;
                if (price <= 0)
                {
                    throw new InvalidOperationException(
                        "A product has an invalid price.");
                }

                if (availableStock < cartItem.Quantity)
                {
                    throw new InvalidOperationException(
                        $"Only {availableStock:0.###} {product.Unit} of {product.Name}{(variant == null ? "" : $" ({variant.Name})")} are currently available.");
                }

                totalAmount += price * cartItem.Quantity;
            }
            if (totalAmount <= 0 || totalAmount > 9999999999999999.99m)
            {
                throw new InvalidOperationException(
                    "The order total is outside the supported range.");
            }

            order.TotalAmount = totalAmount;

            foreach (var cartItem in cartItems)
            {
                var product = products[cartItem.ProductId];
                var variant = product.IsVariantProduct
                    ? product.Variants.First(item => item.Id == cartItem.VariantId && item.IsActive)
                    : null;
                var price = variant?.Price ?? product.Price;
                var stock = variant?.StockQuantity ?? product.StockQuantity;
                var reserved = variant?.ReservedStock ?? product.ReservedStock;

                var orderItem = new OrderItem
                {
                    ProductId = product.Id,
                    VariantId = variant?.Id,
                    VariantName = variant?.Name,
                    SellerId = product.SellerId,
                    StoreId = product.StoreId,
                    ProductName = product.Name,
                    UnitPrice = price,
                    Quantity = cartItem.Quantity,
                    Subtotal = price * cartItem.Quantity
                };

                order.OrderItems.Add(orderItem);
                if (variant == null)
                    product.ReservedStock += cartItem.Quantity;
                else
                    variant.ReservedStock += cartItem.Quantity;
                reservationMovements.Add(new InventoryMovement
                {
                    ProductId = product.Id,
                    VariantId = variant?.Id,
                    PreviousOnHand = stock,
                    QuantityChange = 0,
                    ResultingOnHand = stock,
                    PreviousReserved = reserved,
                    ResultingReserved = reserved + cartItem.Quantity,
                    MovementType = "Reservation",
                    Reason = $"Reservation for order {order.OrderNumber}",
                    ResponsibleUserId = userId,
                    CreatedAt = DateTime.UtcNow
                });
                if (variant == null)
                    await InventoryService.SynchronizeAlertsAsync(dbContext, product);
                else
                    await InventoryService.SynchronizeVariantAlertsAsync(dbContext, product, variant);
            }

            foreach (var storeGroup in order.OrderItems.GroupBy(item => item.StoreId!.Value))
            {
                var storeOrder = new StoreOrder
                {
                    StoreId = storeGroup.Key,
                    Status = "Pending",
                    CreatedAt = order.CreatedAt
                };
                foreach (var item in storeGroup)
                {
                    storeOrder.Items.Add(item);
                }
                order.StoreOrders.Add(storeOrder);
            }

            dbContext.Orders.Add(order);

            await dbContext.SaveChangesAsync();
            foreach (var movement in reservationMovements)
            {
                movement.RelatedOrderId = order.Id;
                dbContext.InventoryMovements.Add(movement);
            }

            var notificationTime = DateTime.UtcNow;
            dbContext.Notifications.Add(new MarketplaceNotification
            {
                UserId = userId,
                Title = "Order placed",
                Message = $"Your order {order.OrderNumber} was placed successfully.",
                CreatedAt = notificationTime,
                RelatedOrderId = order.Id
            });

            var sellerIds = products.Values
                .Select(product => product.SellerId)
                .Where(sellerId => !string.IsNullOrWhiteSpace(sellerId))
                .Distinct()
                .ToList();
            foreach (var sellerId in sellerIds)
            {
                var sellerProductCount = products.Values.Count(product => product.SellerId == sellerId);
                dbContext.Notifications.Add(new MarketplaceNotification
                {
                    UserId = sellerId!,
                    Title = "New sale",
                    Message = $"Order {order.OrderNumber} includes {sellerProductCount} of your listing(s).",
                    CreatedAt = notificationTime,
                    RelatedOrderId = order.Id
                });
            }

            var savedCartItems = await dbContext.CartItems
                .Where(item => item.UserId == userId)
                .ToListAsync();
            dbContext.CartItems.RemoveRange(savedCartItems);

            await dbContext.SaveChangesAsync();

            await transaction.CommitAsync();
            _cartService.NotifyCartChanged();
            _notificationService?.NotifyChanged();

            return order.Id;
        }

        public async Task UpdateSellerOrderStatusAsync(int storeOrderId, string newStatus)
        {
            var authState = await _authenticationStateProvider.GetAuthenticationStateAsync();
            var sellerId = authState.User.FindFirstValue(ClaimTypes.NameIdentifier);
            if (string.IsNullOrWhiteSpace(sellerId))
            {
                throw new UnauthorizedAccessException("You must be logged in to update sales.");
            }

            await using var dbContext = await _contextFactory.CreateDbContextAsync();
            await using var transaction = await dbContext.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable);
            var storeId = await dbContext.Stores
                .Where(store => store.OwnerId == sellerId)
                .Select(store => (int?)store.Id)
                .FirstOrDefaultAsync();
            if (!storeId.HasValue)
            {
                throw new UnauthorizedAccessException("Create a store before managing seller orders.");
            }
            var storeOrder = await dbContext.StoreOrders
                .Include(item => item.Order)
                .Include(item => item.Items)
                .FirstOrDefaultAsync(item => item.Id == storeOrderId && item.StoreId == storeId);
            if (storeOrder?.Order == null)
            {
                throw new InvalidOperationException("You can only update your own store orders.");
            }

            var validTransition = (storeOrder.Status, newStatus) switch
            {
                ("Pending", "Processing" or "Rejected") => true,
                ("Processing", "Shipped") => true,
                _ => false
            };
            if (!validTransition)
            {
                throw new InvalidOperationException("That order status change is not allowed.");
            }

            if (await dbContext.CancellationRequests.AnyAsync(item =>
                    item.StoreOrderId == storeOrderId && item.Status == "Pending"))
                throw new InvalidOperationException("Resolve the pending cancellation request before changing this StoreOrder's fulfillment status.");

            if (newStatus is "Rejected" or "Shipped")
            {
                foreach (var orderItem in storeOrder.Items)
                {
                    var product = await dbContext.Products.FirstAsync(item => item.Id == orderItem.ProductId);
                    var variant = orderItem.VariantId.HasValue
                        ? await dbContext.ProductVariants.FirstAsync(item => item.Id == orderItem.VariantId.Value)
                        : null;
                    var stock = variant?.StockQuantity ?? product.StockQuantity;
                    var reserved = variant?.ReservedStock ?? product.ReservedStock;
                    if (reserved < orderItem.Quantity)
                    {
                        throw new InvalidOperationException("The product reservation no longer matches this store order.");
                    }
                    if (newStatus == "Shipped" && stock < orderItem.Quantity)
                    {
                        throw new InvalidOperationException("On-hand stock is below the reserved quantity. Review inventory before shipping.");
                    }

                    if (newStatus == "Shipped")
                    {
                        if (variant == null) product.StockQuantity -= orderItem.Quantity;
                        else variant.StockQuantity -= orderItem.Quantity;
                    }
                    if (variant == null) product.ReservedStock -= orderItem.Quantity;
                    else variant.ReservedStock -= orderItem.Quantity;
                    dbContext.InventoryMovements.Add(new InventoryMovement
                    {
                        ProductId = product.Id,
                        VariantId = variant?.Id,
                        PreviousOnHand = stock,
                        QuantityChange = newStatus == "Shipped" ? -orderItem.Quantity : 0,
                        ResultingOnHand = variant?.StockQuantity ?? product.StockQuantity,
                        PreviousReserved = reserved,
                        ResultingReserved = variant?.ReservedStock ?? product.ReservedStock,
                        MovementType = newStatus == "Shipped" ? "Shipment" : "ReservationRelease",
                        Reason = newStatus == "Shipped"
                            ? $"Shipment for order {storeOrder.Order.OrderNumber}"
                            : $"Reservation released after store rejection for order {storeOrder.Order.OrderNumber}",
                        ResponsibleUserId = sellerId,
                        RelatedOrderId = storeOrder.OrderId,
                        CreatedAt = DateTime.UtcNow
                    });
                    if (variant == null)
                        await InventoryService.SynchronizeAlertsAsync(dbContext, product);
                    else
                        await InventoryService.SynchronizeVariantAlertsAsync(dbContext, product, variant);
                }
            }

            storeOrder.Status = newStatus;
            foreach (var storeOrderItem in storeOrder.Items)
            {
                storeOrderItem.Status = newStatus;
            }
            await UpdateCustomerOrderStatusAsync(dbContext, storeOrder.Order);

            if (!string.IsNullOrWhiteSpace(storeOrder.Order.UserId))
            {
                dbContext.Notifications.Add(new MarketplaceNotification
                {
                    UserId = storeOrder.Order.UserId,
                    Title = "Order update",
                    Message = $"Your order from store {storeOrder.StoreId} is now {newStatus.ToLowerInvariant()}.",
                    CreatedAt = DateTime.UtcNow,
                    RelatedOrderId = storeOrder.OrderId
                });
            }

            await dbContext.SaveChangesAsync();
            await transaction.CommitAsync();
            _notificationService?.NotifyChanged();
        }

        public async Task<Order?> GetByIdAsync(int id)
        {
            var authState =
                await _authenticationStateProvider.GetAuthenticationStateAsync();

            var currentUser = authState.User;

            var userId = currentUser.FindFirstValue(
                ClaimTypes.NameIdentifier);

            if (string.IsNullOrEmpty(userId))
            {
                throw new UnauthorizedAccessException(
                    "You must be logged in to view this order.");
            }

            await using var dbContext =
                await _contextFactory.CreateDbContextAsync();

            var order = await dbContext.Orders
                .Include(order => order.OrderItems)
                .Include(order => order.StoreOrders)
                    .ThenInclude(storeOrder => storeOrder.Items)
                .Include(order => order.StoreOrders)
                    .ThenInclude(storeOrder => storeOrder.Store)
                .Include(order => order.User)
                .FirstOrDefaultAsync(order =>
                    order.Id == id &&
                    order.UserId == userId);
            if (order != null)
            {
                await SetSellerDisplayNamesAsync(dbContext, order.OrderItems);
            }
            return order;
        }

        public async Task ConfirmStoreOrderDeliveredAsync(int storeOrderId)
        {
            var authState = await _authenticationStateProvider.GetAuthenticationStateAsync();
            var userId = authState.User.FindFirstValue(ClaimTypes.NameIdentifier);
            if (string.IsNullOrWhiteSpace(userId))
            {
                throw new UnauthorizedAccessException("Sign in to confirm delivery.");
            }

            await using var dbContext = await _contextFactory.CreateDbContextAsync();
            var storeOrder = await dbContext.StoreOrders
                .Include(item => item.Order)
                .Include(item => item.Items)
                .FirstOrDefaultAsync(item => item.Id == storeOrderId && item.Order!.UserId == userId)
                ?? throw new InvalidOperationException("You can only confirm delivery for your own orders.");
            if (storeOrder.Status != "Shipped")
            {
                throw new InvalidOperationException("Only shipped store orders can be marked delivered.");
            }

            storeOrder.Status = "Delivered";
            foreach (var item in storeOrder.Items) item.Status = "Delivered";
            await UpdateCustomerOrderStatusAsync(dbContext, storeOrder.Order!);
            await dbContext.SaveChangesAsync();
        }

        public async Task<List<Order>> GetAllAsync()
        {
            var authState =
                await _authenticationStateProvider.GetAuthenticationStateAsync();

            var currentUser = authState.User;

            var userId = currentUser.FindFirstValue(ClaimTypes.NameIdentifier);

            if (string.IsNullOrEmpty(userId))
            {
                throw new UnauthorizedAccessException(
                    "You must be logged in to view your orders.");
            }

            await using var dbContext =
                await _contextFactory.CreateDbContextAsync();

            return await dbContext.Orders
                .Include(order => order.OrderItems)
                .Where(order => order.UserId == userId)
                .OrderByDescending(order => order.CreatedAt)
                .ToListAsync();
        }

        public async Task<List<SellerOrderSummary>> GetSellerOrdersAsync()
        {
            var authState = await _authenticationStateProvider.GetAuthenticationStateAsync();
            var sellerId = authState.User.FindFirstValue(ClaimTypes.NameIdentifier);
            if (string.IsNullOrWhiteSpace(sellerId))
            {
                throw new UnauthorizedAccessException(
                    "You must be logged in to view seller orders.");
            }

            await using var dbContext = await _contextFactory.CreateDbContextAsync();
            var storeId = await dbContext.Stores
                .Where(store => store.OwnerId == sellerId)
                .Select(store => (int?)store.Id)
                .FirstOrDefaultAsync();
            if (!storeId.HasValue)
            {
                return new List<SellerOrderSummary>();
            }
            var storeOrders = await dbContext.StoreOrders
                .AsNoTracking()
                .Where(storeOrder => storeOrder.StoreId == storeId)
                .Include(storeOrder => storeOrder.Order)
                .Include(storeOrder => storeOrder.Store)
                .Include(storeOrder => storeOrder.Items)
                .OrderByDescending(storeOrder => storeOrder.CreatedAt)
                .ToListAsync();

            return storeOrders.Select(storeOrder => new SellerOrderSummary
            {
                OrderId = storeOrder.OrderId,
                StoreOrderId = storeOrder.Id,
                StoreName = storeOrder.Store?.Name ?? "Your store",
                OrderNumber = storeOrder.Order?.OrderNumber ?? "",
                CreatedAt = storeOrder.CreatedAt,
                Status = storeOrder.Status,
                RecipientName = storeOrder.Order?.RecipientName ?? "",
                PhoneNumber = storeOrder.Order?.PhoneNumber ?? "",
                RegionOrState = storeOrder.Order?.RegionOrState ?? "",
                Township = storeOrder.Order?.Township ?? "",
                DeliveryAddress = storeOrder.Order?.DeliveryAddress ?? "",
                Items = storeOrder.Items
            }).ToList();
        }

        public async Task<SellerOrderSummary?> GetSellerOrderAsync(int storeOrderId)
        {
            var authState = await _authenticationStateProvider.GetAuthenticationStateAsync();
            var sellerId = authState.User.FindFirstValue(ClaimTypes.NameIdentifier);
            if (string.IsNullOrWhiteSpace(sellerId))
                throw new UnauthorizedAccessException("You must be logged in to view seller orders.");

            await using var dbContext = await _contextFactory.CreateDbContextAsync();
            var storeOrder = await dbContext.StoreOrders
                .AsNoTracking()
                .Include(item => item.Order)
                .Include(item => item.Store)
                .Include(item => item.Items)
                .FirstOrDefaultAsync(item => item.Id == storeOrderId && item.Store!.OwnerId == sellerId);
            if (storeOrder?.Order == null) return null;

            return new SellerOrderSummary
            {
                OrderId = storeOrder.OrderId,
                StoreOrderId = storeOrder.Id,
                StoreName = storeOrder.Store?.Name ?? "Your store",
                OrderNumber = storeOrder.Order.OrderNumber,
                CreatedAt = storeOrder.CreatedAt,
                Status = storeOrder.Status,
                RecipientName = storeOrder.Order.RecipientName,
                PhoneNumber = storeOrder.Order.PhoneNumber,
                RegionOrState = storeOrder.Order.RegionOrState,
                Township = storeOrder.Order.Township,
                DeliveryAddress = storeOrder.Order.DeliveryAddress,
                Items = storeOrder.Items
            };
        }

        public async Task<SellerOrderSummary?> GetSellerOrderByOrderIdAsync(int orderId)
        {
            var authState = await _authenticationStateProvider.GetAuthenticationStateAsync();
            var sellerId = authState.User.FindFirstValue(ClaimTypes.NameIdentifier);
            if (string.IsNullOrWhiteSpace(sellerId))
                throw new UnauthorizedAccessException("You must be logged in to view seller orders.");

            await using var dbContext = await _contextFactory.CreateDbContextAsync();
            var storeOrder = await dbContext.StoreOrders
                .AsNoTracking()
                .Include(item => item.Order)
                .Include(item => item.Store)
                .Include(item => item.Items)
                .FirstOrDefaultAsync(item => item.OrderId == orderId && item.Store!.OwnerId == sellerId);
            if (storeOrder?.Order == null) return null;

            return new SellerOrderSummary
            {
                OrderId = storeOrder.OrderId,
                StoreOrderId = storeOrder.Id,
                StoreName = storeOrder.Store?.Name ?? "Your store",
                OrderNumber = storeOrder.Order.OrderNumber,
                CreatedAt = storeOrder.CreatedAt,
                Status = storeOrder.Status,
                RecipientName = storeOrder.Order.RecipientName,
                PhoneNumber = storeOrder.Order.PhoneNumber,
                RegionOrState = storeOrder.Order.RegionOrState,
                Township = storeOrder.Order.Township,
                DeliveryAddress = storeOrder.Order.DeliveryAddress,
                Items = storeOrder.Items
            };
        }

        private static async Task UpdateCustomerOrderStatusAsync(
            MarketplaceDbContext dbContext,
            Order order)
        {
            var storeOrders = await dbContext.StoreOrders
                .Where(item => item.OrderId == order.Id)
                .ToListAsync();
            var allFinal = storeOrders.Count > 0 && storeOrders.All(item =>
                item.Status is "Delivered" or "Rejected" or "Cancelled");
            order.Status = allFinal
                ? "Completed"
                : storeOrders.Any(item => item.Status == "Shipped")
                    ? "Shipped"
                    : storeOrders.Any(item => item.Status == "Processing")
                        ? "Processing"
                        : "Pending";
        }

        private static async Task SetSellerDisplayNamesAsync(
            MarketplaceDbContext dbContext,
            IEnumerable<OrderItem> items)
        {
            var itemList = items.ToList();
            var storeIds = itemList.Select(item => item.StoreId)
                .Where(storeId => storeId.HasValue)
                .Select(storeId => storeId!.Value)
                .Distinct()
                .ToList();
            if (storeIds.Count == 0)
            {
                return;
            }

            var sellers = await dbContext.Stores.AsNoTracking()
                .Where(store => storeIds.Contains(store.Id))
                .ToDictionaryAsync(store => store.Id, store => store.Name);
            foreach (var item in itemList)
            {
                if (item.StoreId.HasValue && sellers.TryGetValue(item.StoreId.Value, out var name))
                {
                    item.SellerDisplayName = string.IsNullOrWhiteSpace(name)
                        ? "Marketplace seller"
                        : name;
                }
            }
        }
    }
}
