using System.ComponentModel.DataAnnotations;

namespace SimpleMarketplace.Models;

public sealed class CancellationRequest
{
    public long Id { get; set; }
    public int OrderId { get; set; }
    public Order? Order { get; set; }
    public int? StoreOrderId { get; set; }
    public StoreOrder? StoreOrder { get; set; }
    [Required]
    public string RequesterUserId { get; set; } = "";
    [Required, StringLength(20)]
    public string RequesterRole { get; set; } = "Buyer";
    [Required, StringLength(1000, MinimumLength = 3)]
    public string Reason { get; set; } = "";
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    [Required, StringLength(20)]
    public string Status { get; set; } = "Pending";
    public DateTime? ResolvedAt { get; set; }
    public string? ResolvedByUserId { get; set; }
}
