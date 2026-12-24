using Microsoft.AspNetCore.Components.Forms;

namespace SimpleMarketplace.Services;

public class ProductImageService
{
    private const long MaxFileSize = 5 * 1024 * 1024;
    private readonly IWebHostEnvironment _environment;

    public ProductImageService(IWebHostEnvironment environment)
    {
        _environment = environment;
    }

    public async Task<string> SaveAsync(IBrowserFile file)
    {
        var extension = file.ContentType.ToLowerInvariant() switch
        {
            "image/jpeg" => ".jpg",
            "image/png" => ".png",
            "image/webp" => ".webp",
            _ => throw new InvalidOperationException("Choose a JPG, PNG, or WebP image.")
        };

        if (file.Size <= 0 || file.Size > MaxFileSize)
        {
            throw new InvalidOperationException("Product images must be between 1 byte and 5 MB.");
        }

        var relativeDirectory = Path.Combine("uploads", "product-images");
        var absoluteDirectory = Path.Combine(_environment.WebRootPath, relativeDirectory);
        Directory.CreateDirectory(absoluteDirectory);

        var fileName = $"{Guid.NewGuid():N}{extension}";
        var destination = Path.Combine(absoluteDirectory, fileName);
        await using var input = file.OpenReadStream(MaxFileSize);
        await using var output = File.Create(destination);
        await input.CopyToAsync(output);

        return $"/{relativeDirectory.Replace(Path.DirectorySeparatorChar, '/')}/{fileName}";
    }

    public void DeleteIfLocal(string? imageUrl)
    {
        const string localPrefix = "/uploads/product-images/";
        if (string.IsNullOrWhiteSpace(imageUrl) || !imageUrl.StartsWith(localPrefix, StringComparison.Ordinal))
        {
            return;
        }

        var fileName = Path.GetFileName(imageUrl);
        if (string.IsNullOrWhiteSpace(fileName))
        {
            return;
        }

        var path = Path.Combine(_environment.WebRootPath, "uploads", "product-images", fileName);
        if (File.Exists(path))
        {
            File.Delete(path);
        }
    }
}
