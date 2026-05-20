using System.Security.Claims;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.Options;
using MusicApp.Application.Common;
using MusicApp.Application.DTOs;
using MusicApp.Application.Interfaces;
using MusicApp.Application.Options;
using MusicApp.Application.UseCases.Auth;
using MusicApp.Domain.Entities;
using MusicApp.Web.Models;

namespace MusicApp.Web.Controllers;

[ApiController]
[Route("api/[controller]")]
[EnableRateLimiting("AuthPolicy")]
public class AuthController : ControllerBase
{
    private readonly RegisterUserHandler _registerUserHandler;
    private readonly LoginUserHandler _loginUserHandler;
    private readonly RefreshTokenHandler _refreshTokenHandler;
    private readonly LogoutHandler _logoutHandler;
    private readonly LogoutAllHandler _logoutAllHandler;
    private readonly IRefreshCookieHelper _refreshCookieHelper;
    private readonly IUserRepository _userRepository;
    private readonly IPasswordHasher _passwordHasher;
    private readonly IJwtService _jwtService;
    private readonly ISessionRepository _sessionRepository;
    private readonly JwtOptions _jwtOptions;
    private readonly bool _isDevelopment;

    public AuthController(
        RegisterUserHandler registerUserHandler,
        LoginUserHandler loginUserHandler,
        RefreshTokenHandler refreshTokenHandler,
        LogoutHandler logoutHandler,
        LogoutAllHandler logoutAllHandler,
        IRefreshCookieHelper refreshCookieHelper,
        IUserRepository userRepository,
        IPasswordHasher passwordHasher,
        IJwtService jwtService,
        ISessionRepository sessionRepository,
        IOptions<JwtOptions> jwtOptions,
        IWebHostEnvironment env)
    {
        _registerUserHandler = registerUserHandler;
        _loginUserHandler = loginUserHandler;
        _refreshTokenHandler = refreshTokenHandler;
        _logoutHandler = logoutHandler;
        _logoutAllHandler = logoutAllHandler;
        _refreshCookieHelper = refreshCookieHelper;
        _userRepository = userRepository;
        _passwordHasher = passwordHasher;
        _jwtService = jwtService;
        _sessionRepository = sessionRepository;
        _jwtOptions = jwtOptions.Value;
        _isDevelopment = env.IsDevelopment();
    }

    [HttpPost("register")]
    [AllowAnonymous]
    public async Task<IActionResult> Register([FromBody] RegisterRequest request)
    {
        var result = await _registerUserHandler.HandleAsync(request);
        if (!result.IsSuccess)
        {
            return result.ErrorCode switch
            {
                ErrorCodes.EmailAlreadyExists => StatusCode(
                    StatusCodes.Status409Conflict,
                    new ApiError(result.ErrorCode!, result.ErrorMessage!)),
                ErrorCodes.NicknameAlreadyExists => StatusCode(
                    StatusCodes.Status409Conflict,
                    new ApiError(result.ErrorCode!, result.ErrorMessage!)),
                ErrorCodes.UnderAge => StatusCode(
                    StatusCodes.Status422UnprocessableEntity,
                    new ApiError(result.ErrorCode!, result.ErrorMessage!)),
                ErrorCodes.InvalidEmailDomain => StatusCode(
                    StatusCodes.Status400BadRequest,
                    new ApiError(result.ErrorCode!, result.ErrorMessage!)),
                _ => StatusCode(
                    StatusCodes.Status400BadRequest,
                    new ApiError(result.ErrorCode ?? "BAD_REQUEST", result.ErrorMessage ?? "Richiesta non valida."))
            };
        }

        var payload = result.Value!;
        _refreshCookieHelper.SetRefreshCookie(Response, payload.RefreshToken, payload.RefreshTokenExpiry);
        SetAccessTokenCookie(payload.Response.AccessToken, payload.Response.ExpiresIn);
        return Ok(payload.Response);
    }

    [HttpPost("login")]
    [AllowAnonymous]
    public async Task<IActionResult> Login([FromBody] LoginRequest request)
    {
        var result = await _loginUserHandler.HandleAsync(request);
        if (!result.IsSuccess)
        {
            return result.ErrorCode switch
            {
                ErrorCodes.InvalidCredentials => StatusCode(
                    StatusCodes.Status401Unauthorized,
                    new ApiError(result.ErrorCode!, result.ErrorMessage!)),
                ErrorCodes.AccountInactive => StatusCode(
                    StatusCodes.Status403Forbidden,
                    new ApiError(result.ErrorCode!, result.ErrorMessage!)),
                _ => StatusCode(
                    StatusCodes.Status400BadRequest,
                    new ApiError(result.ErrorCode ?? "BAD_REQUEST", result.ErrorMessage ?? "Richiesta non valida."))
            };
        }

        var payload = result.Value!;
        _refreshCookieHelper.SetRefreshCookie(Response, payload.RefreshToken, payload.RefreshTokenExpiry);
        SetAccessTokenCookie(payload.Response.AccessToken, payload.Response.ExpiresIn);
        return Ok(payload.Response);
    }

    [HttpGet("login-microsoft")]
    [AllowAnonymous]
    public IActionResult LoginMicrosoft()
    {
        var redirectUrl = Url.Action("ExternalLoginCallback", "Auth");
        var properties = new AuthenticationProperties { RedirectUri = redirectUrl };
        return Challenge(properties, "Microsoft");
    }

    [HttpGet("register-microsoft")]
    [AllowAnonymous]
    public IActionResult RegisterMicrosoft([FromQuery] string role = "Studente")
    {
        if (role != "Studente" && role != "Insegnante")
            role = "Studente";

        var redirectUrl = Url.Action("ExternalLoginCallback", "Auth");
        var properties = new AuthenticationProperties { RedirectUri = redirectUrl };
        properties.Items["register_role"] = role;
        return Challenge(properties, "Microsoft");
    }

    [HttpGet("external-login-callback")]
    [AllowAnonymous]
    public async Task<IActionResult> ExternalLoginCallback()
    {
        var result = await HttpContext.AuthenticateAsync("External");
        if (!result.Succeeded)
            return Redirect("/login?error=microsoft_failed");

        var email = result.Principal.FindFirstValue(ClaimTypes.Email);
        var givenName = result.Principal.FindFirstValue(ClaimTypes.GivenName) ?? "";
        var surname = result.Principal.FindFirstValue(ClaimTypes.Surname) ?? "";

        if (string.IsNullOrEmpty(email))
            return Redirect("/login?error=no_email");

        string? registerRole = null;
        result.Properties?.Items.TryGetValue("register_role", out registerRole);

        await HttpContext.SignOutAsync("External");

        var user = await _userRepository.GetByEmailAsync(email);
        if (user == null)
        {
            var nickname = email.Split('@')[0].Replace(".", "").Replace("+", "");
            var counter = "";
            while (await _userRepository.NicknameExistsAsync(nickname + counter))
                counter = (counter == "" ? 1 : int.Parse(counter) + 1).ToString();
            nickname += counter;

            var roleId = registerRole == "Insegnante" ? 2 : 4;

            user = await _userRepository.CreateAsync(new User
            {
                Nome = givenName,
                Cognome = surname,
                Nickname = nickname,
                Email = email,
                PasswordHash = _passwordHasher.Hash(Guid.NewGuid().ToString()),
                DataNascita = new DateOnly(2000, 1, 1),
                RoleId = roleId,
                PlanId = 1,
                IsActive = true,
                CreatedAt = DateTime.UtcNow,
                UpdatedAt = DateTime.UtcNow
            });

            if (user.RoleId == 2)
            {
                // TeacherProfile created on first access to /api/teachers/me
            }
        }

        if (!user.IsActive)
            return Redirect("/login?error=inactive");

        user = await _userRepository.GetByIdWithDetailsAsync(user.Id)!;

        var accessToken = _jwtService.GenerateAccessToken(user!);
        var refreshToken = _jwtService.GenerateRefreshToken();
        var refreshTokenExpiry = DateTime.UtcNow.AddDays(_jwtOptions.RefreshTokenExpiryDays);

        await _sessionRepository.CreateAsync(new Session
        {
            UserId = user.Id,
            Token = refreshToken,
            ExpiresAt = refreshTokenExpiry
        });

        _refreshCookieHelper.SetRefreshCookie(Response, refreshToken, refreshTokenExpiry);
        SetAccessTokenCookie(accessToken, 900);

        // Store JWT in a temp cookie for the frontend to pick up
        Response.Cookies.Append("auth_success", "1", new CookieOptions
        {
            HttpOnly = false,
            Secure = !_isDevelopment,
            SameSite = SameSiteMode.Lax,
            Expires = DateTimeOffset.UtcNow.AddMinutes(1),
            Path = "/"
        });
        Response.Cookies.Append("user_data", System.Text.Json.JsonSerializer.Serialize(new
        {
            accessToken,
            user = new UserDto(
                user.Id,
                user.Nome,
                user.Cognome,
                user.Nickname,
                user.Email,
                user.Role?.Nome ?? (user.RoleId switch { 1 => "Admin", 2 => "Insegnante", 3 => "Utente Pro", 5 => "Utente Ultra", _ => "Utente" }),
                user.Plan?.Nome ?? (user.PlanId == 2 ? "Pro" : user.PlanId == 3 ? "Ultra" : "Standard"),
                user.IsActive,
                user.Strumento
            )
        }), new CookieOptions
        {
            HttpOnly = false,
            Secure = !_isDevelopment,
            SameSite = SameSiteMode.Lax,
            Expires = DateTimeOffset.UtcNow.AddMinutes(1),
            Path = "/"
        });

        return Redirect("/dashboard");
    }

    [HttpPost("refresh")]
    [AllowAnonymous]
    public async Task<IActionResult> Refresh()
    {
        var token = _refreshCookieHelper.ReadRefreshToken(Request);
        if (string.IsNullOrWhiteSpace(token))
        {
            return StatusCode(
                StatusCodes.Status401Unauthorized,
                new ApiError(ErrorCodes.InvalidRefreshToken, "Refresh token non valido."));
        }

        var result = await _refreshTokenHandler.HandleAsync(token);
        if (!result.IsSuccess)
        {
            if (result.ErrorCode is ErrorCodes.InvalidRefreshToken or ErrorCodes.ExpiredRefreshToken or ErrorCodes.AccountInactive)
            {
                _refreshCookieHelper.ClearRefreshCookie(Response);
            }

            return result.ErrorCode switch
            {
                ErrorCodes.InvalidRefreshToken => StatusCode(
                    StatusCodes.Status401Unauthorized,
                    new ApiError(result.ErrorCode!, result.ErrorMessage!)),
                ErrorCodes.ExpiredRefreshToken => StatusCode(
                    StatusCodes.Status401Unauthorized,
                    new ApiError(result.ErrorCode!, result.ErrorMessage!)),
                ErrorCodes.AccountInactive => StatusCode(
                    StatusCodes.Status403Forbidden,
                    new ApiError(result.ErrorCode!, result.ErrorMessage!)),
                _ => StatusCode(
                    StatusCodes.Status400BadRequest,
                    new ApiError(result.ErrorCode ?? "BAD_REQUEST", result.ErrorMessage ?? "Richiesta non valida."))
            };
        }

        var payload = result.Value!;
        _refreshCookieHelper.SetRefreshCookie(Response, payload.RefreshToken, payload.RefreshTokenExpiry);
        SetAccessTokenCookie(payload.Response.AccessToken, payload.Response.ExpiresIn);
        return Ok(payload.Response);
    }

    [HttpPost("logout")]
    [Authorize]
    public async Task<IActionResult> Logout()
    {
        var token = _refreshCookieHelper.ReadRefreshToken(Request);
        if (string.IsNullOrWhiteSpace(token))
        {
            ClearAccessTokenCookie();
            return NoContent();
        }

        await _logoutHandler.HandleAsync(token);
        _refreshCookieHelper.ClearRefreshCookie(Response);
        ClearAccessTokenCookie();
        return NoContent();
    }

    [HttpPost("logout-all")]
    [Authorize]
    public async Task<IActionResult> LogoutAll()
    {
        var userId = int.Parse(User.FindFirstValue("sub")!);

        await _logoutAllHandler.HandleAsync(userId);
        _refreshCookieHelper.ClearRefreshCookie(Response);
        ClearAccessTokenCookie();
        return NoContent();
    }

    private void SetAccessTokenCookie(string token, int expiresInSeconds)
    {
        Response.Cookies.Append("access_token", token, new CookieOptions
        {
            HttpOnly = true,
            Secure = !_isDevelopment,
            SameSite = _isDevelopment ? SameSiteMode.Lax : SameSiteMode.Strict,
            Expires = DateTimeOffset.UtcNow.AddSeconds(expiresInSeconds),
            Path = "/"
        });
    }

    private void ClearAccessTokenCookie()
    {
        Response.Cookies.Delete("access_token", new CookieOptions
        {
            HttpOnly = true,
            Secure = !_isDevelopment,
            SameSite = _isDevelopment ? SameSiteMode.Lax : SameSiteMode.Strict,
            Path = "/"
        });
    }
}
