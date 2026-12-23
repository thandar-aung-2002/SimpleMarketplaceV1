using Microsoft.EntityFrameworkCore;
using SimpleMarketplace.Data;
using SimpleMarketplace.Models;

namespace SimpleMarketplace.Services;

public class ProductService
{
    private readonly IDbContextFactory<MarketplaceDbContext> _contextFactory;
    
    public ProductService(
        IDbContextFactory<MarketplaceDbContext> contextFactory)
    {
        _contextFactory = contextFactory;
    }
    
    public async Task<List<Product>> GetAllAsync()
    {
        await using var dbContext =
            await _contextFactory.CreateDbContextAsync();

        return await dbContext.Products
            .AsNoTracking()
            .Where(p => !p.IsDeleted)
            .ToListAsync();
    }

    public async Task<List<Product>> GetDeletedAsync()
    {
        await using var dbContext =
            await _contextFactory.CreateDbContextAsync();

        return await dbContext.Products
            .AsNoTracking()
            .Where(p => p.IsDeleted)
            .ToListAsync();
    }

    public async Task CreateAsync(Product product)
    {
        await using var dbContext =
            await _contextFactory.CreateDbContextAsync();

        dbContext.Products.Add(product);

        await dbContext.SaveChangesAsync();
    }

    public async Task<Product?> GetByIdAsync(int id)
    {
        await using var dbContext =
            await _contextFactory.CreateDbContextAsync();

        return await dbContext.Products
            .AsNoTracking()
            .FirstOrDefaultAsync(p => p.Id == id);
    }

    public async Task UpdateAsync(Product product)
    {
        await using var dbContext =
            await _contextFactory.CreateDbContextAsync();

        dbContext.Products.Update(product);

        await dbContext.SaveChangesAsync();
    }

    public async Task DeleteAsync(int id)
    {
        await using var dbContext =
            await _contextFactory.CreateDbContextAsync();

        var product = await dbContext.Products
            .FirstOrDefaultAsync(p => p.Id == id);

        if(product == null)
        {
            return;
        }

        product.IsDeleted = true;

        await dbContext.SaveChangesAsync();
    }

    public async Task RestoreAsync(int id)
    {
        await using var dbContext =
            await _contextFactory.CreateDbContextAsync();

        var product = await dbContext.Products
            .FirstOrDefaultAsync(p => p.Id == id);

        if(product == null)
        {
            return;
        }

        product.IsDeleted = false;

        await dbContext.SaveChangesAsync();
    }
}
