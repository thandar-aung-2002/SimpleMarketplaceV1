using Microsoft.AspNetCore.Identity;

namespace SimpleMarketplace.Models
{
    public class ApplicationUser : IdentityUser
    {
        public string FullName { get; set; } = "";
    }
}
