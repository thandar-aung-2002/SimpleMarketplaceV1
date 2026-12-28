using System.Security.Claims;
using System.Globalization;
using System.IO.Compression;
using System.Security;
using System.Text;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.EntityFrameworkCore;
using SimpleMarketplace.Data;
using SimpleMarketplace.Models;

namespace SimpleMarketplace.Services;

public sealed class InventoryService(
    IDbContextFactory<MarketplaceDbContext> contextFactory,
    AuthenticationStateProvider authenticationStateProvider)
{
    public async Task<List<Product>> GetMyInventoryAsync()
    {
        var ownerId = await GetOwnerIdAsync();
        await using var dbContext = await contextFactory.CreateDbContextAsync();
        return await dbContext.Products.AsNoTracking()
            .Include(product => product.Variants)
            .Where(product => product.Store!.OwnerId == ownerId)
            .OrderBy(product => product.Name)
            .ToListAsync();
    }

    private async Task<List<Product>> GetInventoryByOwnerAsync(string ownerId)
    {
        await using var dbContext = await contextFactory.CreateDbContextAsync();

        return await dbContext.Products.AsNoTracking()
            .Include(product => product.Store)
            .Include(product => product.Variants)
            .Where(product => product.Store!.OwnerId == ownerId)
            .OrderBy(product => product.Name)
            .ToListAsync();
    }

    public async Task<List<Product>> GetAllInventoryForAdminAsync()
    {
        var authState = await authenticationStateProvider.GetAuthenticationStateAsync();
        if (authState.User.Identity?.IsAuthenticated != true || !authState.User.IsInRole("Admin"))
            throw new UnauthorizedAccessException("Administrator access is required.");
        await using var dbContext = await contextFactory.CreateDbContextAsync();
        return await dbContext.Products.AsNoTracking()
            .Include(product => product.Store)
            .Include(product => product.Variants)
            .OrderBy(product => product.Store!.Name).ThenBy(product => product.Name)
            .ToListAsync();
    }

    public async Task<byte[]> ExportInventoryAsync(
        bool admin,
        bool xlsx,
        ClaimsPrincipal user)
    {
        var ownerId = user.FindFirstValue(ClaimTypes.NameIdentifier);

        if (user.Identity?.IsAuthenticated != true ||
            string.IsNullOrEmpty(ownerId))
        {
            throw new UnauthorizedAccessException("Sign in required.");
        }

        if (admin && !user.IsInRole("Admin"))
        {
            throw new UnauthorizedAccessException(
                "Administrator access is required.");
        }

        List<Product> products;

        if (admin)
        {
            await using var dbContext = await contextFactory.CreateDbContextAsync();

            products = await dbContext.Products.AsNoTracking()
                .Include(product => product.Store)
                .Include(product => product.Variants)
                .OrderBy(product => product.Store!.Name)
                .ThenBy(product => product.Name)
                .ToListAsync();
            }
        else
        {
            products = await GetInventoryByOwnerAsync(ownerId);
        }
        var headers = new[] { "Store", "Product", "Variant", "Unit", "On hand", "Reserved", "Available", "Low stock threshold", "Active" };
        var rows = new List<string[]>();
        foreach (var product in products)
        {
            if (product.IsVariantProduct)
            {
                rows.AddRange(product.Variants.Select(variant => new[]
                {
                    product.Store?.Name ?? "", product.Name, variant.Name, product.Unit,
                    N(variant.StockQuantity), N(variant.ReservedStock), N(variant.AvailableStock),
                    N(variant.LowStockThreshold), variant.IsActive ? "Yes" : "No"
                }));
            }
            else
            {
                rows.Add(new[] { product.Store?.Name ?? "", product.Name, "", product.Unit,
                    N(product.StockQuantity), N(product.ReservedStock), N(product.AvailableStock),
                    N(product.LowStockThreshold), product.IsDeleted ? "No" : "Yes" });
            }
        }
        if (!xlsx) return Encoding.UTF8.GetPreamble().Concat(Encoding.UTF8.GetBytes(
            string.Join("\r\n", new[] { headers }.Concat(rows).Select(row => string.Join(",", row.Select(Csv)))))
        ).ToArray();
        (string Name, string[] Headers, List<string[]> Rows)[] workbook = { ("Inventory", headers, rows) };
        return BuildWorkbook(workbook);
    }

    public async Task<byte[]> ExportMovementsAsync(
        bool admin,
        bool xlsx,
        ClaimsPrincipal user)
    {
        var ownerId = user.FindFirstValue(ClaimTypes.NameIdentifier);

        if (user.Identity?.IsAuthenticated != true ||
            string.IsNullOrEmpty(ownerId))
        {
            throw new UnauthorizedAccessException("Sign in required.");
        }

        if (admin && !user.IsInRole("Admin"))
        {
            throw new UnauthorizedAccessException(
                "Administrator access is required.");
        }

        List<InventoryMovement> movements;

        if (admin)
        {
            await using var dbContext = await contextFactory.CreateDbContextAsync();

            movements = await dbContext.InventoryMovements.AsNoTracking()
                .Include(movement => movement.Product)
                    .ThenInclude(product => product!.Store)
                .Include(movement => movement.Variant)
                .OrderByDescending(movement => movement.CreatedAt)
                .ToListAsync();
        }
        else
        {
            movements = await GetMovementsByOwnerAsync(ownerId);
        }
        var headers = new[] { "Store", "Product", "Variant", "Type", "Reason", "Previous on hand", "Change", "Resulting on hand", "Previous reserved", "Resulting reserved", "Responsible user", "Order", "Timestamp UTC" };
        var rows = movements.Select(movement => new[]
        {
            movement.Product?.Store?.Name ?? "", movement.Product?.Name ?? "", movement.Variant?.Name ?? "",
            movement.MovementType, movement.Reason, N(movement.PreviousOnHand), N(movement.QuantityChange),
            N(movement.ResultingOnHand), N(movement.PreviousReserved), N(movement.ResultingReserved),
            movement.ResponsibleUserId ?? "System", movement.RelatedOrderId?.ToString(CultureInfo.InvariantCulture) ?? "",
            movement.CreatedAt.ToString("O", CultureInfo.InvariantCulture)
        }).ToList();
        if (!xlsx) return Encoding.UTF8.GetPreamble().Concat(Encoding.UTF8.GetBytes(
            string.Join("\r\n", new[] { headers }.Concat(rows).Select(row => string.Join(",", row.Select(Csv)))))
        ).ToArray();
        (string Name, string[] Headers, List<string[]> Rows)[] workbook = { ("Movements", headers, rows) };
        return BuildWorkbook(workbook);
    }

    private static string N(decimal value) => value.ToString("0.###", CultureInfo.InvariantCulture);
    private static string Csv(string value)
    {
        var safe = value.Length > 0 && value[0] is '=' or '+' or '-' or '@' ? "'" + value : value;
        return "\"" + safe.Replace("\"", "\"\"") + "\"";
    }

    private static byte[] BuildWorkbook((string Name, string[] Headers, List<string[]> Rows)[] sheets)
    {
        using var output = new MemoryStream();
        using (var archive = new ZipArchive(output, ZipArchiveMode.Create, true))
        {
            void Add(string path, string content)
            {
                var entry = archive.CreateEntry(path, CompressionLevel.Fastest);
                using var writer = new StreamWriter(entry.Open(), new UTF8Encoding(false));
                writer.Write(content);
            }
            Add("[Content_Types].xml", "<?xml version=\"1.0\" encoding=\"UTF-8\"?><Types xmlns=\"http://schemas.openxmlformats.org/package/2006/content-types\"><Default Extension=\"rels\" ContentType=\"application/vnd.openxmlformats-package.relationships+xml\"/><Default Extension=\"xml\" ContentType=\"application/xml\"/><Override PartName=\"/xl/workbook.xml\" ContentType=\"application/vnd.openxmlformats-officedocument.spreadsheetml.sheet.main+xml\"/><Override PartName=\"/xl/worksheets/sheet1.xml\" ContentType=\"application/vnd.openxmlformats-officedocument.spreadsheetml.worksheet+xml\"/></Types>");
            Add("_rels/.rels", "<?xml version=\"1.0\" encoding=\"UTF-8\"?><Relationships xmlns=\"http://schemas.openxmlformats.org/package/2006/relationships\"><Relationship Id=\"rId1\" Type=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships/officeDocument\" Target=\"xl/workbook.xml\"/></Relationships>");
            Add("xl/workbook.xml", $"<?xml version=\"1.0\" encoding=\"UTF-8\"?><workbook xmlns=\"http://schemas.openxmlformats.org/spreadsheetml/2006/main\" xmlns:r=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships\"><sheets><sheet name=\"{sheets[0].Name}\" sheetId=\"1\" r:id=\"rId1\"/></sheets></workbook>");
            Add("xl/_rels/workbook.xml.rels", "<?xml version=\"1.0\" encoding=\"UTF-8\"?><Relationships xmlns=\"http://schemas.openxmlformats.org/package/2006/relationships\"><Relationship Id=\"rId1\" Type=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships/worksheet\" Target=\"worksheets/sheet1.xml\"/></Relationships>");
            var allRows = new[] { sheets[0].Headers }.Concat(sheets[0].Rows).ToList();
            var xmlRows = allRows.Select((row, rowIndex) => $"<row r=\"{rowIndex + 1}\">" + string.Concat(row.Select((cell, columnIndex) => $"<c r=\"{Column(columnIndex + 1)}{rowIndex + 1}\" t=\"inlineStr\"><is><t xml:space=\"preserve\">{SecurityElement.Escape(cell)}</t></is></c>")) + "</row>");
            Add("xl/worksheets/sheet1.xml", "<?xml version=\"1.0\" encoding=\"UTF-8\"?><worksheet xmlns=\"http://schemas.openxmlformats.org/spreadsheetml/2006/main\"><sheetData>" + string.Concat(xmlRows) + "</sheetData></worksheet>");
        }
        return output.ToArray();
    }

    private static string Column(int index)
    {
        var result = "";
        while (index > 0) { index--; result = (char)('A' + index % 26) + result; index /= 26; }
        return result;
    }

    public async Task<List<InventoryMovement>> GetAllMovementsForAdminAsync()
    {
        var authState = await authenticationStateProvider.GetAuthenticationStateAsync();
        if (authState.User.Identity?.IsAuthenticated != true || !authState.User.IsInRole("Admin"))
            throw new UnauthorizedAccessException("Administrator access is required.");
        await using var dbContext = await contextFactory.CreateDbContextAsync();
        return await dbContext.InventoryMovements.AsNoTracking()
            .Include(movement => movement.Product).ThenInclude(product => product!.Store)
            .Include(movement => movement.Variant)
            .OrderByDescending(movement => movement.CreatedAt).ToListAsync();
    }

    public async Task<List<InventoryAlert>> GetMyAlertsAsync(bool includeDismissed = false)
    {
        var ownerId = await GetOwnerIdAsync();
        await using var dbContext = await contextFactory.CreateDbContextAsync();
        var storeId = await dbContext.Stores.Where(store => store.OwnerId == ownerId)
            .Select(store => (int?)store.Id).FirstOrDefaultAsync();
        if (!storeId.HasValue) return new();
        return await dbContext.InventoryAlerts.AsNoTracking()
            .Include(alert => alert.Product)
            .Include(alert => alert.Variant)
            .Where(alert => alert.Product!.StoreId == storeId &&
                (includeDismissed || (alert.IsActive && !alert.IsDismissed)))
            .OrderByDescending(alert => alert.CreatedAt)
            .ToListAsync();
    }

    public async Task<List<InventoryMovement>> GetMyMovementsAsync(int productId)
    {
        var ownerId = await GetOwnerIdAsync();
        await using var dbContext = await contextFactory.CreateDbContextAsync();
        var storeId = await dbContext.Stores.Where(store => store.OwnerId == ownerId)
            .Select(store => (int?)store.Id).FirstOrDefaultAsync();
        if (!storeId.HasValue) return new();
        return await dbContext.InventoryMovements.AsNoTracking()
            .Include(movement => movement.Product).ThenInclude(product => product!.Store)
            .Include(movement => movement.Variant)
            .Where(movement => movement.ProductId == productId && movement.Product!.StoreId == storeId)
            .OrderByDescending(movement => movement.CreatedAt)
            .ToListAsync();
    }

    private async Task<List<InventoryMovement>> GetMovementsByOwnerAsync(
    string ownerId)
    {
        await using var dbContext = await contextFactory.CreateDbContextAsync();

        return await dbContext.InventoryMovements.AsNoTracking()
            .Include(movement => movement.Product)
                .ThenInclude(product => product!.Store)
            .Include(movement => movement.Variant)
            .Where(movement =>
                movement.Product!.Store!.OwnerId == ownerId)
            .OrderByDescending(movement => movement.CreatedAt)
            .ToListAsync();
    }

    public async Task<List<InventoryAlert>> GetAllAlertsForAdminAsync()
    {
        var authState = await authenticationStateProvider.GetAuthenticationStateAsync();
        if (authState.User.Identity?.IsAuthenticated != true || !authState.User.IsInRole("Admin"))
            throw new UnauthorizedAccessException("Administrator access is required.");
        await using var dbContext = await contextFactory.CreateDbContextAsync();
        return await dbContext.InventoryAlerts.AsNoTracking()
            .Include(alert => alert.Product).ThenInclude(product => product!.Store)
            .Include(alert => alert.Variant)
            .OrderByDescending(alert => alert.CreatedAt).Take(500).ToListAsync();
    }

    public async Task AdjustVariantStockAsync(int variantId, decimal newOnHand, string reason)
    {
        var ownerId = await GetOwnerIdAsync();
        reason = reason?.Trim() ?? "";
        if (reason.Length is < 3 or > 500) throw new InvalidOperationException("Enter an inventory adjustment reason between 3 and 500 characters.");
        if (newOnHand < 0 || newOnHand > 1_000_000 || decimal.Round(newOnHand, 3) != newOnHand) throw new InvalidOperationException("Stock must be between 0 and 1,000,000 with up to three decimal places.");
        await using var dbContext = await contextFactory.CreateDbContextAsync();
        await using var transaction = await dbContext.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable);
        var variant = await dbContext.ProductVariants.Include(item => item.Product).ThenInclude(product => product!.Store)
            .FirstOrDefaultAsync(item => item.Id == variantId && item.Product!.Store!.OwnerId == ownerId)
            ?? throw new InvalidOperationException("You can only adjust inventory for your own product options.");
        if (newOnHand < variant.ReservedStock) throw new InvalidOperationException($"On-hand stock cannot be reduced below the {variant.ReservedStock:0.###} reserved unit(s).");
        var previous = variant.StockQuantity;
        variant.StockQuantity = newOnHand;
        dbContext.InventoryMovements.Add(new InventoryMovement
        {
            ProductId = variant.ProductId, VariantId = variant.Id, PreviousOnHand = previous,
            QuantityChange = newOnHand - previous, ResultingOnHand = newOnHand,
            PreviousReserved = variant.ReservedStock, ResultingReserved = variant.ReservedStock,
            MovementType = "ManualAdjustment", Reason = reason, ResponsibleUserId = ownerId, CreatedAt = DateTime.UtcNow
        });
        await SynchronizeVariantAlertsAsync(dbContext, variant.Product!, variant);
        await dbContext.SaveChangesAsync();
        await transaction.CommitAsync();
    }

    public async Task DismissAlertAsync(long alertId)
    {
        var ownerId = await GetOwnerIdAsync();
        await using var dbContext = await contextFactory.CreateDbContextAsync();
        var alert = await dbContext.InventoryAlerts
            .Include(item => item.Product)
            .ThenInclude(product => product!.Store)
            .FirstOrDefaultAsync(item => item.Id == alertId && item.Product!.Store!.OwnerId == ownerId)
            ?? throw new InvalidOperationException("You can only dismiss alerts for your store.");
        alert.IsDismissed = true;
        await dbContext.SaveChangesAsync();
    }

    public async Task AdjustStockAsync(int productId, decimal newOnHand, string reason)
    {
        var ownerId = await GetOwnerIdAsync();
        reason = reason?.Trim() ?? "";
        if (reason.Length is < 3 or > 500)
            throw new InvalidOperationException("Enter an inventory adjustment reason between 3 and 500 characters.");
        if (newOnHand < 0 || newOnHand > 1_000_000 || decimal.Round(newOnHand, 3) != newOnHand)
            throw new InvalidOperationException("Stock must be between 0 and 1,000,000.");

        await using var dbContext = await contextFactory.CreateDbContextAsync();
        await using var transaction = await dbContext.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable);
        var product = await dbContext.Products
            .Include(item => item.Store)
            .FirstOrDefaultAsync(item => item.Id == productId && item.Store!.OwnerId == ownerId)
            ?? throw new InvalidOperationException("You can only adjust inventory for your own products.");
        if (newOnHand < product.ReservedStock)
            throw new InvalidOperationException($"On-hand stock cannot be reduced below the {product.ReservedStock:0.###} reserved unit(s).");

        var previous = product.StockQuantity;
        product.StockQuantity = newOnHand;
        dbContext.InventoryMovements.Add(new InventoryMovement
        {
            ProductId = product.Id,
            PreviousOnHand = previous,
            QuantityChange = newOnHand - previous,
            ResultingOnHand = newOnHand,
            PreviousReserved = product.ReservedStock,
            ResultingReserved = product.ReservedStock,
            MovementType = "ManualAdjustment",
            Reason = reason,
            ResponsibleUserId = ownerId,
            CreatedAt = DateTime.UtcNow
        });
        await SynchronizeAlertsAsync(dbContext, product);
        await dbContext.SaveChangesAsync();
        await transaction.CommitAsync();
    }

    public static async Task SynchronizeAlertsAsync(MarketplaceDbContext dbContext, Product product)
    {
        var currentType = product.AvailableStock <= 0
            ? "OutOfStock"
            : product.LowStockThreshold > 0 && product.AvailableStock <= product.LowStockThreshold
                ? "LowStock"
                : null;
        var active = await dbContext.InventoryAlerts
            .Where(alert => alert.ProductId == product.Id && alert.IsActive)
            .ToListAsync();
        foreach (var alert in active.Where(alert => alert.Type != currentType))
        {
            alert.IsActive = false;
            alert.ResolvedAt = DateTime.UtcNow;
        }
        if (currentType != null && active.All(alert => alert.Type != currentType))
        {
            dbContext.InventoryAlerts.Add(new InventoryAlert
            {
                ProductId = product.Id,
                Type = currentType,
                AvailableQuantity = product.AvailableStock,
                CreatedAt = DateTime.UtcNow,
                IsActive = true
            });
        }
    }

    public static async Task SynchronizeVariantAlertsAsync(
        MarketplaceDbContext dbContext,
        Product product,
        ProductVariant variant)
    {
        var currentType = !variant.IsActive
            ? null
            : variant.AvailableStock <= 0
                ? "OutOfStock"
                : variant.LowStockThreshold > 0 && variant.AvailableStock <= variant.LowStockThreshold
                    ? "LowStock"
                    : null;
        var active = await dbContext.InventoryAlerts
            .Where(alert => alert.ProductId == product.Id && alert.VariantId == variant.Id && alert.IsActive)
            .ToListAsync();
        foreach (var alert in active.Where(alert => alert.Type != currentType))
        {
            alert.IsActive = false;
            alert.ResolvedAt = DateTime.UtcNow;
        }
        if (currentType != null && active.All(alert => alert.Type != currentType))
        {
            dbContext.InventoryAlerts.Add(new InventoryAlert
            {
                ProductId = product.Id,
                VariantId = variant.Id,
                Type = currentType,
                AvailableQuantity = variant.AvailableStock,
                CreatedAt = DateTime.UtcNow
            });
        }
    }

    private async Task<string> GetOwnerIdAsync()
    {
        var authState = await authenticationStateProvider.GetAuthenticationStateAsync();
        return authState.User.FindFirstValue(ClaimTypes.NameIdentifier)
            ?? throw new UnauthorizedAccessException("Sign in to manage store inventory.");
    }
}
