namespace EducationExam.Api.Security;

/// <summary>
/// Web clients keep the refresh token in an HttpOnly cookie (not readable by JS).
/// Mobile clients send "X-Client: mobile" and receive/send the refresh token in the body instead.
/// </summary>
public static class AuthCookie
{
    public const string Name = "ee_refresh";
    public const string ClientHeader = "X-Client";
    private const string CookiePath = "/api/auth";

    public static bool IsMobile(HttpRequest request) =>
        string.Equals(request.Headers[ClientHeader], "mobile", StringComparison.OrdinalIgnoreCase);

    public static void Set(HttpResponse response, string token, DateTimeOffset expires) =>
        response.Cookies.Append(Name, token, new CookieOptions
        {
            HttpOnly = true,
            Secure = true,
            SameSite = SameSiteMode.Strict,
            Path = CookiePath,
            Expires = expires,
            IsEssential = true
        });

    public static void Clear(HttpResponse response) =>
        response.Cookies.Delete(Name, new CookieOptions
        {
            HttpOnly = true,
            Secure = true,
            SameSite = SameSiteMode.Strict,
            Path = CookiePath
        });
}
