using Microsoft.AspNetCore.Identity;

namespace SimpleMarketplace.Models
{
    public class ApplicationUser : IdentityUser
    {
        [System.ComponentModel.DataAnnotations.Required]
        [System.ComponentModel.DataAnnotations.StringLength(100)]
        public string FullName { get; set; } = "";
    }
}
