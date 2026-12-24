using System.Security.Claims;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.EntityFrameworkCore;
using SimpleMarketplace.Data;
using SimpleMarketplace.Models;

namespace SimpleMarketplace.Services;

public class NotificationService
{
    private readonly IDbContextFactory<MarketplaceDbContext> _contextFactory;
    private readonly AuthenticationStateProvider _authenticationStateProvider;

    public NotificationService(
        IDbContextFactory<MarketplaceDbContext> contextFactory,
        AuthenticationStateProvider authenticationStateProvider)
    {
        _contextFactory = contextFactory;
        _authenticationStateProvider = authenticationStateProvider;
    }

    public event Action? OnChanged;

    public void NotifyChanged() => OnChanged?.Invoke();

    public async Task<int> GetUnreadCountAsync()
    {
        var userId = await GetUserIdAsync();
        await using var dbContext = await _contextFactory.CreateDbContextAsync();
        return await dbContext.Notifications.CountAsync(item => item.UserId == userId && item.ReadAt == null);
    }

    public async Task<List<MarketplaceNotification>> GetMineAsync()
    {
        var userId = await GetUserIdAsync();
        await using var dbContext = await _contextFactory.CreateDbContextAsync();
        return await dbContext.Notifications
            .AsNoTracking()
            .Where(notification => notification.UserId == userId)
            .OrderByDescending(notification => notification.CreatedAt)
            .Take(100)
            .ToListAsync();
    }

    public async Task MarkAsReadAsync(int notificationId)
    {
        var userId = await GetUserIdAsync();
        await using var dbContext = await _contextFactory.CreateDbContextAsync();
        var notification = await dbContext.Notifications.FirstOrDefaultAsync(item =>
            item.Id == notificationId && item.UserId == userId);
        if (notification == null || notification.ReadAt.HasValue)
        {
            return;
        }

        notification.ReadAt = DateTime.UtcNow;
        await dbContext.SaveChangesAsync();
        NotifyChanged();
    }

    private async Task<string> GetUserIdAsync()
    {
        var authState = await _authenticationStateProvider.GetAuthenticationStateAsync();
        var userId = authState.User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (string.IsNullOrWhiteSpace(userId))
        {
            throw new UnauthorizedAccessException("Please log in to view notifications.");
        }

        return userId;
    }
}
