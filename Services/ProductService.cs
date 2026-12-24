using System.Security.Claims;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.EntityFrameworkCore;
using SimpleMarketplace.Data;
using SimpleMarketplace.Models;

namespace SimpleMarketplace.Services;

public class ProductService
{
    private readonly IDbContextFactory<MarketplaceDbContext> _contextFactory;
    private readonly AuthenticationStateProvider _authenticationStateProvider;

    public ProductService(
        IDbContextFactory<MarketplaceDbContext> contextFactory,
        AuthenticationStateProvider authenticationStateProvider)
    {
        _contextFactory = contextFactory;
        _authenticationStateProvider = authenticationStateProvider;
    }

    public async Task<List<Product>> GetAllAsync()
    {
        await using var dbContext = await _contextFactory.CreateDbContextAsync();
        var products = await dbContext.Products
            .AsNoTracking()
            .Include(product => product.Category)
            .Include(product => product.Variants)
            .Where(product => !product.IsDeleted)
            .Where(product => product.StoreId != null && !product.Store!.IsSuspended)
            .Where(product => !product.CategoryId.HasValue || product.Category!.IsActive)
            .Where(product => product.IsVariantProduct
                ? product.Variants.Any(variant => variant.IsActive && variant.StockQuantity > variant.ReservedStock)
                : product.StockQuantity > product.ReservedStock)
            .ToListAsync();
        await SetSellerDisplayNamesAsync(dbContext, products);
        return products;
    }

    public async Task<List<Product>> SearchAsync(
        string? searchText,
        int? categoryId,
        decimal? minimumPrice,
        decimal? maximumPrice)
    {
        await using var dbContext = await _contextFactory.CreateDbContextAsync();
        var query = dbContext.Products
            .AsNoTracking()
            .Include(product => product.Category)
            .Include(product => product.Variants)
            .Where(product => !product.IsDeleted)
            .Where(product => product.StoreId != null && !product.Store!.IsSuspended)
            .Where(product => !product.CategoryId.HasValue || product.Category!.IsActive);
        query = query.Where(product => product.IsVariantProduct
            ? product.Variants.Any(variant => variant.IsActive && variant.StockQuantity > variant.ReservedStock)
            : product.StockQuantity > product.ReservedStock);

        if (!string.IsNullOrWhiteSpace(searchText))
        {
            var term = searchText.Trim().ToLower();
            query = query.Where(product =>
                product.Name.ToLower().Contains(term) ||
                product.Description.ToLower().Contains(term));
        }

        if (categoryId.HasValue)
        {
            query = query.Where(product => product.CategoryId == categoryId.Value);
        }

        query = query.Where(product => product.IsVariantProduct
            ? product.Variants.Any(variant => variant.IsActive &&
                (!minimumPrice.HasValue || variant.Price >= minimumPrice.Value) &&
                (!maximumPrice.HasValue || variant.Price <= maximumPrice.Value))
            : (!minimumPrice.HasValue || product.Price >= minimumPrice.Value) &&
              (!maximumPrice.HasValue || product.Price <= maximumPrice.Value));

        var products = await query.OrderBy(product => product.Name).ToListAsync();
        await SetSellerDisplayNamesAsync(dbContext, products);
        return products;
    }

    public async Task<List<Product>> GetSellerProductsAsync(bool includeDeleted = false)
    {
        var sellerId = await GetSellerIdAsync();
        await using var dbContext = await _contextFactory.CreateDbContextAsync();
        var storeId = await dbContext.Stores
            .Where(store => store.OwnerId == sellerId)
            .Select(store => (int?)store.Id)
            .FirstOrDefaultAsync();
        if (!storeId.HasValue)
        {
            return new List<Product>();
        }

        return await dbContext.Products
            .AsNoTracking()
            .Include(product => product.Category)
            .Include(product => product.Variants)
            .Where(product => product.StoreId == storeId && product.IsDeleted == includeDeleted)
            .OrderBy(product => product.Name)
            .ToListAsync();
    }

    public async Task<List<Category>> GetCategoriesAsync()
    {
        await using var dbContext = await _contextFactory.CreateDbContextAsync();
        return await dbContext.Categories
            .AsNoTracking()
            .Where(category => category.IsActive)
            .OrderBy(category => category.Name)
            .ToListAsync();
    }

    public async Task CreateAsync(Product product)
    {
        var sellerId = await GetSellerIdAsync();
        if (product.IsVariantProduct)
        {
            product.Price = 0;
            product.StockQuantity = 0;
            product.LowStockThreshold = 0;
        }
        ValidateProduct(product);

        await using var dbContext = await _contextFactory.CreateDbContextAsync();
        var store = await dbContext.Stores.FirstOrDefaultAsync(item => item.OwnerId == sellerId)
            ?? throw new InvalidOperationException("Create your store before listing products.");
        await ValidateCategoryAsync(dbContext, product.CategoryId);
        product.SellerId = sellerId;
        product.StoreId = store.Id;
        dbContext.Products.Add(product);
        await dbContext.SaveChangesAsync();
        if (!product.IsVariantProduct)
        {
            dbContext.InventoryMovements.Add(new InventoryMovement
            {
                ProductId = product.Id,
                PreviousOnHand = 0,
                QuantityChange = product.StockQuantity,
                ResultingOnHand = product.StockQuantity,
                PreviousReserved = 0,
                ResultingReserved = 0,
                MovementType = "InitialStock",
                Reason = "Initial listing stock",
                ResponsibleUserId = sellerId,
                CreatedAt = DateTime.UtcNow
            });
            await InventoryService.SynchronizeAlertsAsync(dbContext, product);
            await dbContext.SaveChangesAsync();
        }
    }

    public async Task<Product?> GetByIdAsync(int id)
    {
        await using var dbContext = await _contextFactory.CreateDbContextAsync();
        var product = await dbContext.Products
            .AsNoTracking()
            .Include(product => product.Category)
            .Include(product => product.Variants)
            .Include(product => product.Store)
            .FirstOrDefaultAsync(product => product.Id == id && !product.IsDeleted &&
                product.StoreId != null && !product.Store!.IsSuspended);
        if (product != null)
        {
            await SetSellerDisplayNamesAsync(dbContext, new[] { product });
        }
        return product;
    }

    public async Task<Product?> GetSellerProductByIdAsync(int id)
    {
        var sellerId = await GetSellerIdAsync();
        await using var dbContext = await _contextFactory.CreateDbContextAsync();
        var storeId = await dbContext.Stores.Where(store => store.OwnerId == sellerId)
            .Select(store => (int?)store.Id).FirstOrDefaultAsync();
        if (!storeId.HasValue)
        {
            return null;
        }
        return await dbContext.Products
            .AsNoTracking()
            .Include(product => product.Category)
            .Include(product => product.Variants)
            .FirstOrDefaultAsync(product => product.Id == id && product.StoreId == storeId);
    }

    public async Task UpdateAsync(Product product, string? stockAdjustmentReason = null)
    {
        var sellerId = await GetSellerIdAsync();
        ValidateProduct(product);

        await using var dbContext = await _contextFactory.CreateDbContextAsync();
        await using var transaction = await dbContext.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable);
        var storeId = await dbContext.Stores.Where(store => store.OwnerId == sellerId)
            .Select(store => (int?)store.Id).FirstOrDefaultAsync();
        var existingProduct = storeId.HasValue
            ? await dbContext.Products.Include(item => item.Variants)
                .FirstOrDefaultAsync(item => item.Id == product.Id && item.StoreId == storeId)
            : null;
        if (existingProduct == null)
        {
            throw new InvalidOperationException("You can only update your own products.");
        }

        if (product.IsVariantProduct != existingProduct.IsVariantProduct &&
            (existingProduct.Variants.Count > 0 || await dbContext.OrderItems.AnyAsync(item => item.ProductId == product.Id)))
        {
            throw new InvalidOperationException("A product type cannot change after variants or orders exist.");
        }
        if (!product.IsVariantProduct && product.StockQuantity < existingProduct.ReservedStock)
        {
            throw new InvalidOperationException(
                $"On-hand stock cannot be reduced below the {existingProduct.ReservedStock:0.###} reserved unit(s).");
        }
        if (!product.IsVariantProduct && product.StockQuantity != existingProduct.StockQuantity &&
            string.IsNullOrWhiteSpace(stockAdjustmentReason))
        {
            throw new InvalidOperationException("Enter a reason for changing the stock quantity.");
        }
        if (product.Unit != existingProduct.Unit && await dbContext.OrderItems.AnyAsync(
                item => item.ProductId == product.Id))
        {
            throw new InvalidOperationException("The unit cannot be changed after the product has been ordered.");
        }

        await ValidateCategoryAsync(dbContext, product.CategoryId);
        existingProduct.Name = product.Name.Trim();
        existingProduct.Description = product.Description.Trim();
        existingProduct.ImageUrl = product.ImageUrl?.Trim() ?? "";
        existingProduct.Price = product.IsVariantProduct ? 0 : product.Price;
        existingProduct.CategoryId = product.CategoryId;
        existingProduct.IsVariantProduct = product.IsVariantProduct;
        var previousStock = existingProduct.StockQuantity;
        existingProduct.StockQuantity = product.IsVariantProduct ? 0 : product.StockQuantity;
        existingProduct.LowStockThreshold = product.IsVariantProduct ? 0 : product.LowStockThreshold;
        existingProduct.Unit = product.Unit;
        if (!product.IsVariantProduct && previousStock != product.StockQuantity)
        {
            dbContext.InventoryMovements.Add(new InventoryMovement
            {
                ProductId = existingProduct.Id,
                PreviousOnHand = previousStock,
                QuantityChange = product.StockQuantity - previousStock,
                ResultingOnHand = product.StockQuantity,
                PreviousReserved = existingProduct.ReservedStock,
                ResultingReserved = existingProduct.ReservedStock,
                MovementType = "ManualAdjustment",
                Reason = stockAdjustmentReason!.Trim(),
                ResponsibleUserId = sellerId,
                CreatedAt = DateTime.UtcNow
            });
        }
        if (!product.IsVariantProduct)
        {
            await InventoryService.SynchronizeAlertsAsync(dbContext, existingProduct);
        }
        await dbContext.SaveChangesAsync();
        await transaction.CommitAsync();
    }

    public async Task<ProductVariant> AddVariantAsync(
        int productId,
        string name,
        string? sku,
        decimal price,
        decimal stock,
        decimal lowStockThreshold)
    {
        var ownerId = await GetSellerIdAsync();
        name = name?.Trim() ?? "";
        sku = string.IsNullOrWhiteSpace(sku) ? null : sku.Trim();
        ValidateVariant(name, sku, price, stock, lowStockThreshold);
        await using var dbContext = await _contextFactory.CreateDbContextAsync();
        var product = await dbContext.Products.Include(item => item.Variants)
            .FirstOrDefaultAsync(item => item.Id == productId && item.Store!.OwnerId == ownerId)
            ?? throw new InvalidOperationException("You can only manage variants for your own products.");
        if (!product.IsVariantProduct)
            throw new InvalidOperationException("This product is configured as a simple product.");
        if (sku != null && await dbContext.ProductVariants.AnyAsync(item => item.Product!.StoreId == product.StoreId && item.Sku == sku))
            throw new InvalidOperationException("That SKU is already used by a product in your store.");

        var variant = new ProductVariant
        {
            ProductId = productId,
            Name = name,
            Sku = sku,
            Price = price,
            StockQuantity = stock,
            LowStockThreshold = lowStockThreshold
        };
        dbContext.ProductVariants.Add(variant);
        await dbContext.SaveChangesAsync();
        dbContext.InventoryMovements.Add(new InventoryMovement
        {
            ProductId = productId,
            VariantId = variant.Id,
            PreviousOnHand = 0,
            QuantityChange = stock,
            ResultingOnHand = stock,
            PreviousReserved = 0,
            ResultingReserved = 0,
            MovementType = "InitialStock",
            Reason = "Initial variant stock",
            ResponsibleUserId = ownerId
        });
        await InventoryService.SynchronizeVariantAlertsAsync(dbContext, product, variant);
        await dbContext.SaveChangesAsync();
        return variant;
    }

    public async Task UpdateVariantAsync(
        int variantId,
        string name,
        string? sku,
        decimal price,
        decimal stock,
        decimal lowStockThreshold,
        string? stockAdjustmentReason)
    {
        var ownerId = await GetSellerIdAsync();
        name = name?.Trim() ?? "";
        sku = string.IsNullOrWhiteSpace(sku) ? null : sku.Trim();
        ValidateVariant(name, sku, price, stock, lowStockThreshold);
        await using var dbContext = await _contextFactory.CreateDbContextAsync();
        await using var transaction = await dbContext.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable);
        var variant = await dbContext.ProductVariants.Include(item => item.Product)
            .FirstOrDefaultAsync(item => item.Id == variantId && item.Product!.Store!.OwnerId == ownerId)
            ?? throw new InvalidOperationException("You can only manage variants for your own products.");
        if (stock < variant.ReservedStock)
            throw new InvalidOperationException($"On-hand stock cannot be reduced below {variant.ReservedStock:0.###} reserved units.");
        if (stock != variant.StockQuantity && string.IsNullOrWhiteSpace(stockAdjustmentReason))
            throw new InvalidOperationException("Enter a reason for changing the stock quantity.");
        if (sku != null && await dbContext.ProductVariants.AnyAsync(item => item.Id != variantId && item.Product!.StoreId == variant.Product!.StoreId && item.Sku == sku))
            throw new InvalidOperationException("That SKU is already used by a product in your store.");

        var previousStock = variant.StockQuantity;
        variant.Name = name;
        variant.Sku = sku;
        variant.Price = price;
        variant.StockQuantity = stock;
        variant.LowStockThreshold = lowStockThreshold;
        if (previousStock != stock)
        {
            dbContext.InventoryMovements.Add(new InventoryMovement
            {
                ProductId = variant.ProductId,
                VariantId = variant.Id,
                PreviousOnHand = previousStock,
                QuantityChange = stock - previousStock,
                ResultingOnHand = stock,
                PreviousReserved = variant.ReservedStock,
                ResultingReserved = variant.ReservedStock,
                MovementType = "ManualAdjustment",
                Reason = stockAdjustmentReason!.Trim(),
                ResponsibleUserId = ownerId
            });
        }
        await InventoryService.SynchronizeVariantAlertsAsync(dbContext, variant.Product!, variant);
        await dbContext.SaveChangesAsync();
        await transaction.CommitAsync();
    }

    public async Task DeactivateVariantAsync(int variantId)
    {
        var ownerId = await GetSellerIdAsync();
        await using var dbContext = await _contextFactory.CreateDbContextAsync();
        var variant = await dbContext.ProductVariants.Include(item => item.Product)
            .FirstOrDefaultAsync(item => item.Id == variantId && item.Product!.Store!.OwnerId == ownerId)
            ?? throw new InvalidOperationException("You can only manage variants for your own products.");
        variant.IsActive = false;
        await InventoryService.SynchronizeVariantAlertsAsync(dbContext, variant.Product!, variant);
        await dbContext.SaveChangesAsync();
    }

    public async Task DeleteAsync(int id) => await SetDeletedStateAsync(id, true);

    public async Task RestoreAsync(int id) => await SetDeletedStateAsync(id, false);

    private async Task SetDeletedStateAsync(int id, bool isDeleted)
    {
        var sellerId = await GetSellerIdAsync();
        await using var dbContext = await _contextFactory.CreateDbContextAsync();
        var storeId = await dbContext.Stores.Where(store => store.OwnerId == sellerId)
            .Select(store => (int?)store.Id).FirstOrDefaultAsync();
        var product = storeId.HasValue
            ? await dbContext.Products.FirstOrDefaultAsync(item => item.Id == id && item.StoreId == storeId)
            : null;

        if (product == null)
        {
            throw new InvalidOperationException("You can only manage your own products.");
        }

        product.IsDeleted = isDeleted;
        await dbContext.SaveChangesAsync();
    }

    private async Task<string> GetSellerIdAsync()
    {
        var authState = await _authenticationStateProvider.GetAuthenticationStateAsync();
        var sellerId = authState.User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (string.IsNullOrWhiteSpace(sellerId))
        {
            throw new UnauthorizedAccessException("Please log in to manage products.");
        }

        return sellerId;
    }

    private static async Task SetSellerDisplayNamesAsync(
        MarketplaceDbContext dbContext,
        IEnumerable<Product> products)
    {
        var productList = products.ToList();
        var sellerIds = productList
            .Select(product => product.SellerId)
            .Where(sellerId => !string.IsNullOrWhiteSpace(sellerId))
            .Distinct()
            .ToList();
        if (sellerIds.Count == 0)
        {
            return;
        }

        var sellers = await dbContext.Stores
            .AsNoTracking()
            .Where(store => sellerIds.Contains(store.OwnerId) && !store.IsSuspended)
            .ToDictionaryAsync(store => store.OwnerId, store => store.Name);
        foreach (var product in productList)
        {
            if (product.SellerId != null && sellers.TryGetValue(product.SellerId, out var name))
            {
                product.SellerDisplayName = string.IsNullOrWhiteSpace(name)
                    ? "Marketplace seller"
                    : name;
            }
        }
    }

    private static void ValidateProduct(Product product)
    {
        if (product == null || string.IsNullOrWhiteSpace(product.Name) ||
            string.IsNullOrWhiteSpace(product.Description) ||
            (!product.IsVariantProduct && product.Price <= 0) ||
            product.StockQuantity < 0 || product.StockQuantity > 1_000_000 || !HasThreeDecimalPlaces(product.StockQuantity) ||
            product.LowStockThreshold < 0 || product.LowStockThreshold > 1_000_000 || !HasThreeDecimalPlaces(product.LowStockThreshold) ||
            !InventoryUnits.All.Contains(product.Unit, StringComparer.Ordinal))
        {
            throw new InvalidOperationException("Enter valid product details, a predefined unit, and a valid stock quantity.");
        }
    }

    private static void ValidateVariant(string name, string? sku, decimal price, decimal stock, decimal lowStockThreshold)
    {
        if (name.Length is < 1 or > 100 || (sku?.Length ?? 0) > 64 || price <= 0 || price > 999_999_999 ||
            stock < 0 || stock > 1_000_000 || !HasThreeDecimalPlaces(stock) || lowStockThreshold < 0 || lowStockThreshold > 1_000_000 || !HasThreeDecimalPlaces(lowStockThreshold))
            throw new InvalidOperationException("Enter a variant name, valid SKU, price, stock, and low-stock threshold.");
    }

    private static bool HasThreeDecimalPlaces(decimal value) => decimal.Round(value, 3) == value;

    private static async Task ValidateCategoryAsync(
        MarketplaceDbContext dbContext,
        int? categoryId)
    {
        if (categoryId.HasValue && !await dbContext.Categories.AnyAsync(
                category => category.Id == categoryId && category.IsActive))
        {
            throw new InvalidOperationException("Choose an active product category.");
        }
    }
}
