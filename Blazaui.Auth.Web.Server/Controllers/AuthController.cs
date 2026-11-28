using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using Blazaui.Auth.Core.Contracts;
using Blazaui.Auth.Core.Dtos;
using Blazaui.Auth.Core.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace Blazaui.Auth.Web.Server.Controllers;

[ApiController]
[Route("api/auth")]
public class AuthController : ControllerBase
{
    private readonly UserManager<ApplicationUser> _userManager;
    private readonly SignInManager<ApplicationUser> _signInManager;
    private readonly IJwtTokenService _jwt;

    public AuthController(
        UserManager<ApplicationUser> userManager,
        SignInManager<ApplicationUser> signInManager,
        IJwtTokenService jwt)
    {
        _userManager = userManager;
        _signInManager = signInManager;
        _jwt = jwt;
    }

    [HttpPost("register")]
    [EnableRateLimiting("auth")]
    public async Task<IActionResult> Register(RegisterRequest req, [FromQuery] bool useCookies = false)
    {
        var user = new ApplicationUser
        {
            UserName = req.Email,
            Email = req.Email,
            DisplayName = req.DisplayName
        };

        var result = await _userManager.CreateAsync(user, req.Password);
        if (!result.Succeeded)
            return BadRequest(new ErrorResponse(result.Errors.Select(e => e.Description).ToArray()));

        // displayName is added to the principal by ApplicationClaimsPrincipalFactory,
        // not manually here — that way the claim survives periodic cookie revalidation too.
        if (useCookies)
        {
            await _signInManager.SignInAsync(user, isPersistent: false);
            return Ok(new AuthResponse(user.Id, user.Email!, user.DisplayName, Token: null));
        }

        return Ok(new AuthResponse(user.Id, user.Email!, user.DisplayName, _jwt.GenerateToken(user)));
    }

    [HttpPost("login")]
    [EnableRateLimiting("auth")]
    public async Task<IActionResult> Login(LoginRequest req, [FromQuery] bool useCookies = false)
    {
        var user = await _userManager.FindByEmailAsync(req.Email);
        if (user is null)
            return Unauthorized(ErrorResponse.Single("Неверный email или пароль."));

        // useCookies=true (Web, Wasm): PasswordSignInAsync also issues the Identity cookie.
        // Without it (MAUI): CheckPasswordSignInAsync only verifies the password and
        // lockout state — it never sets a cookie, so a bearer-only client doesn't pick up
        // credentials it has no use for.
        var result = useCookies
            ? await _signInManager.PasswordSignInAsync(user, req.Password, isPersistent: false, lockoutOnFailure: true)
            : await _signInManager.CheckPasswordSignInAsync(user, req.Password, lockoutOnFailure: true);

        if (result.IsLockedOut)
            return Unauthorized(ErrorResponse.Single("Аккаунт временно заблокирован из-за слишком большого числа неудачных попыток входа."));

        if (!result.Succeeded)
            return Unauthorized(ErrorResponse.Single("Неверный email или пароль."));

        var token = useCookies ? null : _jwt.GenerateToken(user);
        return Ok(new AuthResponse(user.Id, user.Email!, user.DisplayName, token));
    }

    [HttpPost("logout")]
    [Authorize]
    public async Task<IActionResult> Logout()
    {
        await _signInManager.SignOutAsync();
        return Ok();
    }

    // Accepts both the Identity cookie (Web, Wasm) and a JWT bearer token (MAUI) — see
    // the "CookieOrBearer" policy scheme registered in Program.cs.
    [HttpGet("me")]
    [Authorize(AuthenticationSchemes = "CookieOrBearer")]
    public IActionResult Me()
    {
        var id = User.FindFirstValue(ClaimTypes.NameIdentifier) ?? User.FindFirstValue(JwtRegisteredClaimNames.Sub);
        var email = User.FindFirstValue(ClaimTypes.Email) ?? User.FindFirstValue(JwtRegisteredClaimNames.Email);
        var displayName = User.FindFirstValue("displayName");

        if (id is null || email is null)
            return Unauthorized();

        return Ok(new MeResponse(id, email, displayName));
    }
}
