using System.ComponentModel.DataAnnotations;

namespace SimpleMarketplace.Models;

public class Category
{
    public int Id { get; set; }

    [Required, StringLength(80)]
    public string Name { get; set; } = "";

    public bool IsActive { get; set; } = true;
}
