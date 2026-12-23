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

        public OrderService(
            IDbContextFactory<MarketplaceDbContext> contextFactory,
            AuthenticationStateProvider authenticationStateProvider)
        {
            _contextFactory = contextFactory;
            _authenticationStateProvider = authenticationStateProvider;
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
                .GroupBy(item => item.ProductId)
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
                await dbContext.Database.BeginTransactionAsync();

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
                PaymentStatus = "Unpaid"
            };

            var productIds = cartItems
                .Select(item => item.ProductId)
                .Distinct()
                .ToList();

            var products = await dbContext.Products
                .Where(product =>
                    productIds.Contains(product.Id) &&
                    !product.IsDeleted)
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

                if (product.Price <= 0)
                {
                    throw new InvalidOperationException(
                        "A product has an invalid price.");
                }

                totalAmount += product.Price * cartItem.Quantity;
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

                var orderItem = new OrderItem
                {
                    ProductId = product.Id,
                    ProductName = product.Name,
                    UnitPrice = product.Price,
                    Quantity = cartItem.Quantity,
                    Subtotal = product.Price * cartItem.Quantity
                };

                order.OrderItems.Add(orderItem);
            }

            dbContext.Orders.Add(order);

            await dbContext.SaveChangesAsync();

            await transaction.CommitAsync();

            return order.Id;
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

            return await dbContext.Orders
                .Include(order => order.OrderItems)
                .Include(order => order.User)
                .FirstOrDefaultAsync(order =>
                    order.Id == id &&
                    order.UserId == userId);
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
                .Where(order => order.UserId == userId)
                .OrderByDescending(order => order.CreatedAt)
                .ToListAsync();
        }
    }
}
