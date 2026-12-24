using System.Security.Claims;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.EntityFrameworkCore;
using SimpleMarketplace.Data;
using SimpleMarketplace.Models;

namespace SimpleMarketplace.Services;

public sealed class CancellationRequestService(
    IDbContextFactory<MarketplaceDbContext> contextFactory,
    AuthenticationStateProvider authenticationStateProvider,
    NotificationService notificationService)
{
    public async Task RequestBuyerCancellationAsync(int storeOrderId, string reason)
    {
        var buyerId = await GetUserIdAsync();
        reason = NormalizeReason(reason);
        await using var db = await contextFactory.CreateDbContextAsync();
        await using var transaction = await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable);
        var storeOrder = await db.StoreOrders.Include(item => item.Order).Include(item => item.Store)
            .FirstOrDefaultAsync(item => item.Id == storeOrderId && item.Order!.UserId == buyerId)
            ?? throw new InvalidOperationException("You can request cancellation only for your own StoreOrders.");
        ValidateCancelableStatus(storeOrder.Status);
        if (await db.CancellationRequests.AnyAsync(item => item.StoreOrderId == storeOrderId))
            throw new InvalidOperationException("A cancellation request has already been submitted for this StoreOrder.");

        db.CancellationRequests.Add(new CancellationRequest
        {
            OrderId = storeOrder.OrderId,
            StoreOrderId = storeOrder.Id,
            RequesterUserId = buyerId,
            RequesterRole = "Buyer",
            Reason = reason,
            Status = "Pending",
            CreatedAt = DateTime.UtcNow
        });
        AddNotifications(db, storeOrder, buyerId, storeOrder.Store!.OwnerId, "Cancellation request received",
            $"The buyer requested cancellation of StoreOrder #{storeOrder.Id}. Reason: {reason}");
        await db.SaveChangesAsync();
        await transaction.CommitAsync();
        notificationService.NotifyChanged();
    }

    public async Task RequestSellerCancellationAsync(int storeOrderId, string reason)
    {
        var sellerId = await GetUserIdAsync();
        reason = NormalizeReason(reason);
        await using var db = await contextFactory.CreateDbContextAsync();
        await using var transaction = await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable);
        var storeOrder = await db.StoreOrders.Include(item => item.Order).Include(item => item.Store)
            .FirstOrDefaultAsync(item => item.Id == storeOrderId && item.Store!.OwnerId == sellerId)
            ?? throw new InvalidOperationException("You can request cancellation only for your own StoreOrders.");
        if (storeOrder.Status != "Processing")
            throw new InvalidOperationException("Seller cancellation requests are available for accepted StoreOrders before shipment.");
        if (await db.CancellationRequests.AnyAsync(item => item.StoreOrderId == storeOrderId))
            throw new InvalidOperationException("A cancellation request has already been submitted for this StoreOrder.");

        db.CancellationRequests.Add(new CancellationRequest
        {
            OrderId = storeOrder.OrderId,
            StoreOrderId = storeOrder.Id,
            RequesterUserId = sellerId,
            RequesterRole = "Seller",
            Reason = reason,
            Status = "Pending",
            CreatedAt = DateTime.UtcNow
        });
        AddNotifications(db, storeOrder, sellerId, storeOrder.Order!.UserId, "Cancellation request received",
            $"The seller requested cancellation of StoreOrder #{storeOrder.Id}. Reason: {reason}");
        await db.SaveChangesAsync();
        await transaction.CommitAsync();
        notificationService.NotifyChanged();
    }

    public async Task ResolveAsync(long requestId, bool approve)
    {
        var sellerId = await GetUserIdAsync();
        await using var db = await contextFactory.CreateDbContextAsync();
        await using var transaction = await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable);
        var request = await db.CancellationRequests
            .Include(item => item.StoreOrder).ThenInclude(item => item!.Order)
            .Include(item => item.StoreOrder).ThenInclude(item => item!.Store)
            .FirstOrDefaultAsync(item => item.Id == requestId && item.StoreOrder!.Store!.OwnerId == sellerId)
            ?? throw new InvalidOperationException("You can resolve only cancellation requests for your own store.");
        if (request.Status != "Pending") throw new InvalidOperationException("This cancellation request has already been resolved.");
        var storeOrder = request.StoreOrder!;
        ValidateCancelableStatus(storeOrder.Status);

        if (approve)
        {
            var items = await db.OrderItems.Where(item => item.StoreOrderId == storeOrder.Id).ToListAsync();
            foreach (var orderItem in items)
            {
                var product = await db.Products.FirstAsync(item => item.Id == orderItem.ProductId);
                ProductVariant? variant = orderItem.VariantId.HasValue
                    ? await db.ProductVariants.FirstAsync(item => item.Id == orderItem.VariantId.Value)
                    : null;
                var reserved = variant?.ReservedStock ?? product.ReservedStock;
                var stock = variant?.StockQuantity ?? product.StockQuantity;
                if (reserved < orderItem.Quantity)
                    throw new InvalidOperationException("The reservation no longer matches this StoreOrder.");
                if (variant == null) product.ReservedStock -= orderItem.Quantity;
                else variant.ReservedStock -= orderItem.Quantity;
                db.InventoryMovements.Add(new InventoryMovement
                {
                    ProductId = product.Id,
                    VariantId = variant?.Id,
                    PreviousOnHand = stock,
                    QuantityChange = 0,
                    ResultingOnHand = stock,
                    PreviousReserved = reserved,
                    ResultingReserved = reserved - orderItem.Quantity,
                    MovementType = "CancellationRelease",
                    Reason = $"Approved cancellation request #{request.Id}",
                    ResponsibleUserId = sellerId,
                    RelatedOrderId = storeOrder.OrderId,
                    CreatedAt = DateTime.UtcNow
                });
                if (variant == null) await InventoryService.SynchronizeAlertsAsync(db, product);
                else await InventoryService.SynchronizeVariantAlertsAsync(db, product, variant);
            }
            storeOrder.Status = "Cancelled";
            foreach (var item in items) item.Status = "Cancelled";
            await UpdateOrderStatusAsync(db, storeOrder.OrderId);
        }

        request.Status = approve ? "Approved" : "Rejected";
        request.ResolvedAt = DateTime.UtcNow;
        request.ResolvedByUserId = sellerId;
        AddNotifications(db, storeOrder, storeOrder.Order!.UserId, storeOrder.Store!.OwnerId,
            approve ? "Cancellation approved" : "Cancellation rejected",
            approve
                ? $"StoreOrder #{storeOrder.Id} was cancelled. Its reservation has been released."
                : $"The cancellation request for StoreOrder #{storeOrder.Id} was rejected. Order fulfillment continues.");
        await db.SaveChangesAsync();
        await transaction.CommitAsync();
        notificationService.NotifyChanged();
    }

    public async Task<List<CancellationRequest>> GetForAdminAsync()
    {
        var auth = await authenticationStateProvider.GetAuthenticationStateAsync();
        if (!auth.User.IsInRole("Admin")) throw new UnauthorizedAccessException("Administrator access is required.");
        await using var db = await contextFactory.CreateDbContextAsync();
        return await db.CancellationRequests.AsNoTracking().Include(item => item.Order)
            .Include(item => item.StoreOrder).ThenInclude(item => item!.Store)
            .OrderByDescending(item => item.CreatedAt).Take(500).ToListAsync();
    }

    public async Task<List<CancellationRequest>> GetForMyStoreAsync()
    {
        var userId = await GetUserIdAsync();
        await using var db = await contextFactory.CreateDbContextAsync();
        return await db.CancellationRequests.AsNoTracking()
            .Include(item => item.Order)
            .Include(item => item.StoreOrder).ThenInclude(item => item!.Store)
            .Where(item => item.StoreOrder != null && item.StoreOrder.Store!.OwnerId == userId)
            .OrderByDescending(item => item.CreatedAt).Take(500).ToListAsync();
    }

    public async Task<List<CancellationRequest>> GetForBuyerOrderAsync(int orderId)
    {
        var buyerId = await GetUserIdAsync();
        await using var db = await contextFactory.CreateDbContextAsync();
        return await db.CancellationRequests.AsNoTracking()
            .Include(item => item.StoreOrder).ThenInclude(item => item!.Store)
            .Where(item => item.OrderId == orderId && item.Order!.UserId == buyerId)
            .OrderBy(item => item.CreatedAt).ToListAsync();
    }

    private static void ValidateCancelableStatus(string status)
    {
        if (status is not ("Pending" or "Processing"))
            throw new InvalidOperationException("Cancellation is available only before shipment and before another final outcome.");
    }

    private static async Task UpdateOrderStatusAsync(MarketplaceDbContext db, int orderId)
    {
        var storeOrders = await db.StoreOrders.Where(item => item.OrderId == orderId).ToListAsync();
        var order = await db.Orders.FirstAsync(item => item.Id == orderId);
        order.Status = storeOrders.Count > 0 && storeOrders.All(item => item.Status is "Delivered" or "Rejected" or "Cancelled")
            ? "Completed"
            : storeOrders.Any(item => item.Status == "Shipped") ? "Shipped"
            : storeOrders.Any(item => item.Status == "Processing") ? "Processing" : "Pending";
    }

    private static void AddNotifications(
        MarketplaceDbContext db,
        StoreOrder storeOrder,
        string? buyerId,
        string? sellerId,
        string title,
        string message)
    {
        var recipients = new[] { buyerId, sellerId }.Where(id => !string.IsNullOrWhiteSpace(id)).Distinct();
        foreach (var userId in recipients)
            db.Notifications.Add(new MarketplaceNotification
            {
                UserId = userId!, Title = title, Message = message,
                CreatedAt = DateTime.UtcNow, RelatedOrderId = storeOrder.OrderId
            });
    }

    private async Task<string> GetUserIdAsync()
    {
        var auth = await authenticationStateProvider.GetAuthenticationStateAsync();
        return auth.User.FindFirstValue(ClaimTypes.NameIdentifier)
            ?? throw new UnauthorizedAccessException("Sign in to submit a cancellation request.");
    }

    private static string NormalizeReason(string reason)
    {
        reason = reason?.Trim() ?? "";
        if (reason.Length is < 3 or > 1000) throw new InvalidOperationException("Enter a cancellation reason between 3 and 1,000 characters.");
        return reason;
    }
}
