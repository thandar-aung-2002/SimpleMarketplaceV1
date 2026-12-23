using System.ComponentModel.DataAnnotations;

namespace SimpleMarketplace.Models;

public class Product
{
    public int Id { get; set; }

    [Required(ErrorMessage = "Product name is required.")]
    public string Name { get; set; } = "";

    [Required(ErrorMessage = "Description is required.")]
    public string Description { get; set; } = "";

    [Range(0.01, 999999999, ErrorMessage = "Price must be greater than zero.")]
    public decimal Price { get; set; }

    public bool IsDeleted { get; set; } = false;
}