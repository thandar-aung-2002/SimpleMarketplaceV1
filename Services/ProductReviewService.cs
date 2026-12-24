using System.Security.Claims;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.EntityFrameworkCore;
using SimpleMarketplace.Data;
using SimpleMarketplace.Models;

namespace SimpleMarketplace.Services;

public class ProductReviewService
{
    private readonly IDbContextFactory<MarketplaceDbContext> _contextFactory;
    private readonly AuthenticationStateProvider _authenticationStateProvider;

    public ProductReviewService(
        IDbContextFactory<MarketplaceDbContext> contextFactory,
        AuthenticationStateProvider authenticationStateProvider)
    {
        _contextFactory = contextFactory;
        _authenticationStateProvider = authenticationStateProvider;
    }

    public async Task<List<ProductReview>> GetForProductAsync(int productId)
    {
        await using var dbContext = await _contextFactory.CreateDbContextAsync();
        return await dbContext.ProductReviews
            .AsNoTracking()
            .Where(review => review.ProductId == productId)
            .OrderByDescending(review => review.CreatedAt)
            .ToListAsync();
    }

    public async Task SubmitAsync(int productId, int rating, string comment)
    {
        var authState = await _authenticationStateProvider.GetAuthenticationStateAsync();
        var user = authState.User;
        var userId = user.FindFirstValue(ClaimTypes.NameIdentifier);
        if (string.IsNullOrWhiteSpace(userId))
        {
            throw new UnauthorizedAccessException("Please log in to leave a review.");
        }

        comment = comment?.Trim() ?? "";
        if (rating is < 1 or > 5 || comment.Length is < 1 or > 1000)
        {
            throw new InvalidOperationException("Add a rating from 1 to 5 and a comment of up to 1,000 characters.");
        }

        await using var dbContext = await _contextFactory.CreateDbContextAsync();
        var productExists = await dbContext.Products.AnyAsync(
            product => product.Id == productId && !product.IsDeleted);
        if (!productExists)
        {
            throw new InvalidOperationException("This product is no longer available.");
        }

        var hasOrderedProduct = await dbContext.Orders.AnyAsync(order =>
            order.UserId == userId &&
            order.OrderItems.Any(item => item.ProductId == productId));
        if (!hasOrderedProduct)
        {
            throw new InvalidOperationException("You can review a product after placing an order for it.");
        }

        var review = await dbContext.ProductReviews.FirstOrDefaultAsync(item =>
            item.ProductId == productId && item.UserId == userId);
        var reviewerName = user.FindFirstValue(ClaimTypes.Name) ?? "Marketplace buyer";
        if (reviewerName.Length > 100)
        {
            reviewerName = reviewerName[..100];
        }
        if (review == null)
        {
            dbContext.ProductReviews.Add(new ProductReview
            {
                ProductId = productId,
                UserId = userId,
                ReviewerName = reviewerName,
                Rating = rating,
                Comment = comment,
                CreatedAt = DateTime.UtcNow
            });
        }
        else
        {
            review.ReviewerName = reviewerName;
            review.Rating = rating;
            review.Comment = comment;
            review.UpdatedAt = DateTime.UtcNow;
        }

        await dbContext.SaveChangesAsync();
    }
}
