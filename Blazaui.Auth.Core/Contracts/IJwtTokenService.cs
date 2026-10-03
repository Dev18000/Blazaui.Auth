using Blazaui.Auth.Core.Models;

namespace Blazaui.Auth.Core.Contracts;

public interface IJwtTokenService
{
    string GenerateToken(ApplicationUser user);
}
