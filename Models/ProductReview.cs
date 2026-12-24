using System.ComponentModel.DataAnnotations;

namespace SimpleMarketplace.Models;

public class ProductReview
{
    public int Id { get; set; }
    public int ProductId { get; set; }

    [Required, StringLength(450)]
    public string UserId { get; set; } = "";

    [Required, StringLength(100)]
    public string ReviewerName { get; set; } = "";

    [Range(1, 5, ErrorMessage = "Choose a rating from 1 to 5 stars.")]
    public int Rating { get; set; }

    [Required, StringLength(1000)]
    public string Comment { get; set; } = "";

    public DateTime CreatedAt { get; set; }
    public DateTime? UpdatedAt { get; set; }
}
