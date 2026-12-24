using System.ComponentModel.DataAnnotations;

namespace SimpleMarketplace.Models;

public sealed class Store
{
    public int Id { get; set; }

    [Required, StringLength(100, MinimumLength = 2)]
    public string Name { get; set; } = "";

    [StringLength(1000)]
    public string Description { get; set; } = "";

    [Required]
    public string OwnerId { get; set; } = "";

    public ApplicationUser? Owner { get; set; }
    public bool IsSuspended { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}
