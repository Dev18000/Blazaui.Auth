using Blazaui.Auth.Core.Contracts;
using Blazaui.Auth.Core.Dtos;
using Blazaui.Auth.Core.Models;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;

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
    public async Task<IActionResult> Register(RegisterRequest req)
    {
        var user = new ApplicationUser
        {
            UserName = req.Email,
            Email = req.Email,
            DisplayName = req.DisplayName
        };

        var result = await _userManager.CreateAsync(user, req.Password);
        if (!result.Succeeded)
            return BadRequest(new { errors = result.Errors.Select(e => e.Description) });

        // displayName is added to the principal by ApplicationClaimsPrincipalFactory,
        // not manually here — that way the claim survives periodic cookie revalidation too.
        await _signInManager.SignInAsync(user, isPersistent: false);

        return Ok(new AuthResponse(user.Id, user.Email!, user.DisplayName, _jwt.GenerateToken(user)));
    }

    [HttpPost("login")]
    public async Task<IActionResult> Login(LoginRequest req)
    {
        var result = await _signInManager.PasswordSignInAsync(
            req.Email, req.Password, isPersistent: false, lockoutOnFailure: false);

        if (!result.Succeeded)
            return Unauthorized(new { error = "Неверный email или пароль." });

        // PasswordSignInAsync already issued the cookie (via ApplicationClaimsPrincipalFactory),
        // no need to sign in again — we only fetch the user to build the DTO/JWT response.
        var user = await _userManager.FindByEmailAsync(req.Email);

        return Ok(new AuthResponse(user!.Id, user.Email!, user.DisplayName, _jwt.GenerateToken(user)));
    }

    [HttpPost("logout")]
    public async Task<IActionResult> Logout()
    {
        await _signInManager.SignOutAsync();
        return Ok();
    }
}
