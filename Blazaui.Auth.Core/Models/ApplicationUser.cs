using Microsoft.AspNetCore.Identity;

namespace Blazaui.Auth.Core.Models;

public class ApplicationUser : IdentityUser
{
    public string? DisplayName { get; set; }
}
