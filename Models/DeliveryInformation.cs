using System.ComponentModel.DataAnnotations;

namespace SimpleMarketplace.Models;

public class DeliveryInformation
{
    [Required(ErrorMessage = "Recipient name is required.")]
    [StringLength(100, ErrorMessage ="Recipient name cannot exceed 100 characters.")]
    public string RecipientName { get; set; } = "";

    [Required(ErrorMessage = "Phone number is required.")]
    [Phone(ErrorMessage ="please enter a valid phone number.")]
    [StringLength(20, ErrorMessage ="Phone number cannot exceed 20 characters.")]
    public string PhoneNumber { get; set; } = "";

    [Required(ErrorMessage = "Region or state is required.")]
    [StringLength(100, ErrorMessage = "Region or state cannot exceed 100 characters.")]
    public string RegionOrState { get; set; } = "";

    [Required(ErrorMessage = "Township is required.")]
    [StringLength(100, ErrorMessage = "Township cannot exceed 100 characters.")]
    public string Township { get; set; } = "";

    [Required(ErrorMessage = "Delivery address is required.")]
    [StringLength(500, ErrorMessage = "Delivery address cannot exceed 500 characters.")]
    public string Address { get; set; } = "";
}
