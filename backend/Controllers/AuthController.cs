using backend.Business;
using backend.DTOs;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace backend.Controllers;

[ApiController]
[Route("api/auth")]
public class AuthController : ControllerBase
{
    private readonly AuthService _authService;

    public AuthController(AuthService authService)
    {
        _authService = authService;
    }

    [HttpPost("register")]
    [AllowAnonymous]
    [EnableRateLimiting("auth")]
    public async Task<IActionResult> Register([FromBody] RegisterRequest request)
    {
        if (!ModelState.IsValid)
        {
            return BadRequest(new ErrorResponse(new ErrorPayload(
                "VALIDATION_ERROR",
                "Invalid registration request.",
                "بيانات التسجيل غير صالحة.")));
        }

        var (response, error) = await _authService.RegisterAsync(request);
        if (error is not null)
        {
            return error.Error.Code == "EMAIL_ALREADY_EXISTS"
                ? Conflict(error)
                : BadRequest(error);
        }

        return StatusCode(StatusCodes.Status201Created, response);
    }

    [HttpPost("login")]
    [AllowAnonymous]
    [EnableRateLimiting("auth")]
    public async Task<IActionResult> Login([FromBody] LoginRequest request)
    {
        if (!ModelState.IsValid)
        {
            return BadRequest(new ErrorResponse(new ErrorPayload(
                "VALIDATION_ERROR",
                "Invalid login request.",
                "بيانات تسجيل الدخول غير صالحة.")));
        }

        var (response, error) = await _authService.LoginAsync(request);
        if (error is not null)
        {
            return Unauthorized(error);
        }

        return Ok(response);
    }

    [HttpGet("me")]
    [Authorize]
    public async Task<IActionResult> Me()
    {
        if (!User.TryGetUserId(out var userId))
        {
            return Unauthorized(new ErrorResponse(new ErrorPayload(
                "UNAUTHORIZED",
                "Invalid authentication token.",
                "رمز المصادقة غير صالح.")));
        }

        var profile = await _authService.GetProfileAsync(userId);
        if (profile is null)
        {
            return NotFound(new ErrorResponse(new ErrorPayload(
                "USER_NOT_FOUND",
                "User account not found.",
                "الحساب غير موجود.")));
        }

        return Ok(profile);
    }
}
