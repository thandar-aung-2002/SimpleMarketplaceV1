using System.Security.Claims;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.EntityFrameworkCore;
using SimpleMarketplace.Data;
using SimpleMarketplace.Models;

namespace SimpleMarketplace.Services;

public class CartService
{
    private readonly IDbContextFactory<MarketplaceDbContext> _contextFactory;
    private readonly AuthenticationStateProvider _authenticationStateProvider;

    public CartService(
        IDbContextFactory<MarketplaceDbContext> contextFactory,
        AuthenticationStateProvider authenticationStateProvider)
    {
        _contextFactory = contextFactory;
        _authenticationStateProvider = authenticationStateProvider;
    }

    public event Action? OnCartChanged;

    public void NotifyCartChanged() => OnCartChanged?.Invoke();

    public async Task<List<CartItem>> GetItemsAsync()
    {
        var userId = await GetUserIdAsync();
        await using var dbContext = await _contextFactory.CreateDbContextAsync();

        var items = await dbContext.CartItems
            .AsNoTracking()
            .Where(item => item.UserId == userId)
            .OrderBy(item => item.Id)
            .ToListAsync();
        var productIds = items.Select(item => item.ProductId).ToList();
        var sellers = await dbContext.Products
            .AsNoTracking()
            .Where(product => productIds.Contains(product.Id) && product.StoreId != null)
            .Join(dbContext.Stores.AsNoTracking(), product => product.StoreId, store => store.Id,
                (product, store) => new { ProductId = product.Id, StoreId = store.Id, store.OwnerId, store.Name, store.IsSuspended })
            .ToDictionaryAsync(item => item.ProductId);
        foreach (var item in items)
        {
            if (sellers.TryGetValue(item.ProductId, out var seller))
            {
                item.StoreId = seller.StoreId;
                item.SellerId = seller.OwnerId;
                item.SellerDisplayName = seller.Name;
            }
        }
        var variantIds = items.Where(item => item.VariantId.HasValue)
            .Select(item => item.VariantId!.Value).ToList();
        if (variantIds.Count > 0)
        {
            var variantNames = await dbContext.ProductVariants.AsNoTracking()
                .Where(variant => variantIds.Contains(variant.Id))
                .ToDictionaryAsync(variant => variant.Id, variant => variant.Name);
            foreach (var item in items)
            {
                if (item.VariantId.HasValue && variantNames.TryGetValue(item.VariantId.Value, out var variantName))
                    item.VariantName = variantName;
            }
        }
        return items;
    }

    public async Task AddToCartAsync(int productId, int? variantId = null)
    {
        var userId = await GetUserIdAsync();
        await using var dbContext = await _contextFactory.CreateDbContextAsync();

        var product = await dbContext.Products
            .Include(item => item.Variants)
            .FirstOrDefaultAsync(item => item.Id == productId && !item.IsDeleted &&
                item.StoreId != null && !item.Store!.IsSuspended);

        if (product == null || (!product.IsVariantProduct && product.Price <= 0) ||
            string.IsNullOrWhiteSpace(product.Name))
        {
            throw new InvalidOperationException("This product is no longer available.");
        }

        ProductVariant? variant = null;
        if (product.IsVariantProduct)
        {
            if (!variantId.HasValue)
                throw new InvalidOperationException("Choose a product option before adding this item to your cart.");
            variant = product.Variants.FirstOrDefault(item => item.Id == variantId && item.IsActive);
            if (variant == null)
                throw new InvalidOperationException("This product option is no longer available.");
        }
        else if (variantId.HasValue)
        {
            throw new InvalidOperationException("This simple product does not have selectable options.");
        }

        var availableStock = variant?.AvailableStock ?? product.AvailableStock;
        var price = variant?.Price ?? product.Price;
        if (availableStock < 1)
        {
            throw new InvalidOperationException("At least one whole unit must be available to add this product.");
        }

        var cartItem = await dbContext.CartItems
            .FirstOrDefaultAsync(item => item.UserId == userId && item.ProductId == productId && item.VariantId == variantId);

        if (cartItem == null)
        {
            dbContext.CartItems.Add(new CartItem
            {
                UserId = userId,
                ProductId = product.Id,
                VariantId = variantId,
                ProductName = product.Name,
                UnitPrice = price,
                Quantity = 1
            });
        }
        else
        {
                if (cartItem.Quantity >= 1000m || cartItem.Quantity + 1m > availableStock)
            {
                throw new InvalidOperationException(
                        "Your cart already has the available stock for this product.");
            }

            cartItem.ProductName = product.Name;
            cartItem.UnitPrice = price;
            cartItem.Quantity++;
        }

        await dbContext.SaveChangesAsync();
        OnCartChanged?.Invoke();
    }

    public Task IncreaseQuantityAsync(int productId, int? variantId = null) => ChangeQuantityAsync(productId, variantId, 1);

    public Task DecreaseQuantityAsync(int productId, int? variantId = null) => ChangeQuantityAsync(productId, variantId, -1);

    public async Task SetQuantityAsync(int productId, int? variantId, int quantity)
    {
        var userId = await GetUserIdAsync();
        await using var dbContext = await _contextFactory.CreateDbContextAsync();
        var item = await dbContext.CartItems.FirstOrDefaultAsync(cartItem =>
            cartItem.UserId == userId && cartItem.ProductId == productId && cartItem.VariantId == variantId)
            ?? throw new InvalidOperationException("That product is no longer in your cart.");
        if (quantity <= 0)
        {
            dbContext.CartItems.Remove(item);
        }
        else
        {
            if (quantity > 1000m) throw new InvalidOperationException("You cannot add more than 1,000 units of the same product.");
            var product = await dbContext.Products.Include(product => product.Variants)
                .FirstOrDefaultAsync(product => product.Id == productId && !product.IsDeleted &&
                    product.StoreId != null && !product.Store!.IsSuspended)
                ?? throw new InvalidOperationException("This product is no longer available.");
            var variant = product.IsVariantProduct
                ? product.Variants.FirstOrDefault(candidate => candidate.Id == variantId && candidate.IsActive)
                : null;
            if (product.IsVariantProduct && variant == null)
                throw new InvalidOperationException("This product option is no longer available.");
            var availableStock = variant?.AvailableStock ?? product.AvailableStock;
            if (quantity > availableStock)
                throw new InvalidOperationException($"Only {availableStock:0.###} {product.Unit} are currently available.");
            item.Quantity = quantity;
            item.UnitPrice = variant?.Price ?? product.Price;
        }
        await dbContext.SaveChangesAsync();
        OnCartChanged?.Invoke();
    }

    private async Task ChangeQuantityAsync(int productId, int? variantId, int change)
    {
        var userId = await GetUserIdAsync();
        await using var dbContext = await _contextFactory.CreateDbContextAsync();

        var item = await dbContext.CartItems
            .FirstOrDefaultAsync(cartItem =>
                cartItem.UserId == userId && cartItem.ProductId == productId && cartItem.VariantId == variantId);

        if (item == null)
        {
            throw new InvalidOperationException(
                "That product is no longer in your cart. Refresh the page and try again.");
        }

        if (change > 0 && item.Quantity >= 1000)
        {
            throw new InvalidOperationException(
                "You cannot add more than 1,000 of the same product.");
        }

        if (change > 0)
        {
            var product = await dbContext.Products.Include(item => item.Variants).FirstOrDefaultAsync(product =>
                product.Id == productId && !product.IsDeleted && product.StoreId != null &&
                !product.Store!.IsSuspended);
            var variant = product?.Variants.FirstOrDefault(item => item.Id == variantId && item.IsActive);
            var invalidVariant = product?.IsVariantProduct == true && variant == null;
            var availableStock = product?.IsVariantProduct == true
                ? variant?.AvailableStock ?? 0
                : product?.AvailableStock ?? 0;
            if (product == null || invalidVariant || item.Quantity + 1 > availableStock)
            {
                throw new InvalidOperationException(
                    "Your cart already has the available stock for this product.");
            }
        }

        item.Quantity += change;
        if (item.Quantity <= 0)
        {
            dbContext.CartItems.Remove(item);
        }

        await dbContext.SaveChangesAsync();
        OnCartChanged?.Invoke();
    }

    public async Task RemoveFromCartAsync(int productId, int? variantId = null)
    {
        var userId = await GetUserIdAsync();
        await using var dbContext = await _contextFactory.CreateDbContextAsync();

        var item = await dbContext.CartItems
            .FirstOrDefaultAsync(cartItem =>
                cartItem.UserId == userId && cartItem.ProductId == productId && cartItem.VariantId == variantId);

        if (item == null)
        {
            throw new InvalidOperationException(
                "That product is no longer in your cart. Refresh the page and try again.");
        }

        dbContext.CartItems.Remove(item);
        await dbContext.SaveChangesAsync();
        OnCartChanged?.Invoke();
    }

    public async Task ClearCartAsync()
    {
        var userId = await GetUserIdAsync();
        await using var dbContext = await _contextFactory.CreateDbContextAsync();

        var items = await dbContext.CartItems
            .Where(item => item.UserId == userId)
            .ToListAsync();

        dbContext.CartItems.RemoveRange(items);
        await dbContext.SaveChangesAsync();
        OnCartChanged?.Invoke();
    }

    private async Task<string> GetUserIdAsync()
    {
        var authState = await _authenticationStateProvider.GetAuthenticationStateAsync();
        var userId = authState.User.FindFirstValue(ClaimTypes.NameIdentifier);

        if (string.IsNullOrWhiteSpace(userId))
        {
            throw new UnauthorizedAccessException("Please log in to use your cart.");
        }

        return userId;
    }
}
