using System.Text.Json;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Options;
using MusicApp.Application.Common;
using MusicApp.Application.DTOs;
using MusicApp.Application.Interfaces;
using MusicApp.Application.Options;
using MusicApp.Application.UseCases;
using MusicApp.Domain.Entities;

namespace MusicApp.Application.UseCases.Auth;

public class GoogleLoginHandler
{
    private readonly IUserRepository _userRepository;
    private readonly IPasswordHasher _passwordHasher;
    private readonly IJwtService _jwtService;
    private readonly ISessionRepository _sessionRepository;
    private readonly JwtOptions _jwtOptions;
    private readonly string _googleClientId;

    public GoogleLoginHandler(
        IUserRepository userRepository,
        IPasswordHasher passwordHasher,
        IJwtService jwtService,
        ISessionRepository sessionRepository,
        IOptions<JwtOptions> jwtOptions,
        IConfiguration configuration)
    {
        _userRepository = userRepository;
        _passwordHasher = passwordHasher;
        _jwtService = jwtService;
        _sessionRepository = sessionRepository;
        _jwtOptions = jwtOptions.Value;
        _googleClientId = configuration["Google:ClientId"] ?? "";
    }

    public async Task<Result<(AuthResponse Response, string RefreshToken, DateTime RefreshTokenExpiry)>> HandleAsync(GoogleLoginRequest request)
    {
        if (string.IsNullOrWhiteSpace(request.Credential))
            return Result<(AuthResponse, string, DateTime)>.Fail(ErrorCodes.InvalidCredentials, "Credenziale Google non valida.");

        var payload = DecodeGoogleJwt(request.Credential);
        if (payload == null)
            return Result<(AuthResponse, string, DateTime)>.Fail(ErrorCodes.InvalidCredentials, "Token Google non valido.");

        var email = payload.ContainsKey("email") ? payload["email"].ToString() : "";
        var name = payload.ContainsKey("given_name") ? payload["given_name"].ToString() : "";
        var surname = payload.ContainsKey("family_name") ? payload["family_name"].ToString() : "";
        var aud = payload.ContainsKey("aud") ? payload["aud"].ToString() : "";

        if (string.IsNullOrEmpty(email))
            return Result<(AuthResponse, string, DateTime)>.Fail(ErrorCodes.InvalidCredentials, "Email non trovata nel token Google.");

        if (!string.IsNullOrEmpty(_googleClientId) && aud != _googleClientId)
            return Result<(AuthResponse, string, DateTime)>.Fail(ErrorCodes.InvalidCredentials, "Audience token Google non corrisponde.");

        var exp = payload.ContainsKey("exp") ? (long)(payload["exp"] is JsonElement e ? e.GetInt64() : 0) : 0;
        var expDate = DateTimeOffset.FromUnixTimeSeconds(exp).UtcDateTime;
        if (expDate < DateTime.UtcNow)
            return Result<(AuthResponse, string, DateTime)>.Fail(ErrorCodes.InvalidCredentials, "Token Google scaduto.");

        var user = await _userRepository.GetByEmailAsync(email);
        if (user == null)
        {
            var nickname = email!.Split('@')[0].Replace(".", "").Replace("+", "");
            var counter = "";
            while (await _userRepository.NicknameExistsAsync(nickname + counter))
                counter = (counter == "" ? 1 : int.Parse(counter) + 1).ToString();
            nickname += counter;

            user = await _userRepository.CreateAsync(new User
            {
                Nome = string.IsNullOrWhiteSpace(name) ? email.Split('@')[0] : name,
                Cognome = string.IsNullOrWhiteSpace(surname) ? "" : surname,
                Nickname = nickname,
                Email = email,
                PasswordHash = _passwordHasher.Hash(Guid.NewGuid().ToString()),
                DataNascita = new DateOnly(2000, 1, 1),
                RoleId = 4,
                PlanId = 1,
                IsActive = true,
                CreatedAt = DateTime.UtcNow,
                UpdatedAt = DateTime.UtcNow
            });

            if (user.RoleId == 2)
            {
                // TeacherProfile created separately via the teacher profile endpoint
            }
        }

        if (!user.IsActive)
            return Result<(AuthResponse, string, DateTime)>.Fail(ErrorCodes.AccountInactive, "Account disattivato.");

        var accessToken = _jwtService.GenerateAccessToken(user);
        var refreshToken = _jwtService.GenerateRefreshToken();
        var refreshTokenExpiry = DateTime.UtcNow.AddDays(_jwtOptions.RefreshTokenExpiryDays);

        await _sessionRepository.CreateAsync(new Session
        {
            UserId = user.Id,
            Token = refreshToken,
            ExpiresAt = refreshTokenExpiry
        });

        var authResponse = new AuthResponse(accessToken, 900, user.ToUserDto());
        return Result<(AuthResponse, string, DateTime)>.Ok((authResponse, refreshToken, refreshTokenExpiry));
    }

    private static Dictionary<string, object>? DecodeGoogleJwt(string credential)
    {
        try
        {
            var parts = credential.Split('.');
            if (parts.Length < 2) return null;

            var payloadBase64 = parts[1];
            payloadBase64 = payloadBase64.Replace('-', '+').Replace('_', '/');
            switch (payloadBase64.Length % 4)
            {
                case 2: payloadBase64 += "=="; break;
                case 3: payloadBase64 += "="; break;
            }

            var payloadBytes = Convert.FromBase64String(payloadBase64);
            var json = System.Text.Encoding.UTF8.GetString(payloadBytes);
            var dict = JsonSerializer.Deserialize<Dictionary<string, object>>(json);
            return dict;
        }
        catch
        {
            return null;
        }
    }
}
