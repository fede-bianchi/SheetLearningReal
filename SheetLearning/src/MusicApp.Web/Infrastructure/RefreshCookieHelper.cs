using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Hosting;
using MusicApp.Application.Interfaces;

namespace MusicApp.Web.Infrastructure;

public class RefreshCookieHelper : IRefreshCookieHelper
{
    private const string CookieName = "refresh_token";
    private readonly bool _isDevelopment;

    public RefreshCookieHelper(IHostEnvironment env)
    {
        _isDevelopment = env.IsDevelopment();
    }

    public void SetRefreshCookie(HttpResponse response, string token, DateTime expiresAt)
    {
        response.Cookies.Append(CookieName, token, new CookieOptions
        {
            HttpOnly = true,
            Secure = !_isDevelopment,
            SameSite = SameSiteMode.Strict,
            Expires = new DateTimeOffset(expiresAt),
            Path = "/api/auth"
        });
    }

    public void ClearRefreshCookie(HttpResponse response)
    {
        response.Cookies.Delete(CookieName, new CookieOptions
        {
            HttpOnly = true,
            Secure = !_isDevelopment,
            SameSite = SameSiteMode.Strict,
            Path = "/api/auth"
        });
    }

    public string? ReadRefreshToken(HttpRequest request)
    {
        return request.Cookies.TryGetValue(CookieName, out var token) ? token : null;
    }
}
