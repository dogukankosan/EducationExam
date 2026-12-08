using System.Security.Claims;
using System.Threading.RateLimiting;
using EducationExam.Application.Abstractions;
using EducationExam.Application.Abstractions.Security;
using EducationExam.Domain.Enums;
using EducationExam.Infrastructure.Security;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;

namespace EducationExam.Api.Security;

public static class Policies
{
    public const string Admin = "AdminOnly";
}

public static class RateLimitPolicies
{
    public const string Login = "login";
    public const string Refresh = "refresh";
    public const string ClientLogs = "client-logs";
}

public static class SecuritySetup
{
    public static IServiceCollection AddApiSecurity(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddHttpContextAccessor();
        services.AddScoped<ICurrentUser, HttpCurrentUser>();

        services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme).AddJwtBearer();
        services.AddOptions<JwtBearerOptions>(JwtBearerDefaults.AuthenticationScheme)
            .Configure<IOptions<JwtOptions>>((bearer, jwtOptions) =>
            {
                var jwt = jwtOptions.Value;
                bearer.MapInboundClaims = false;
                bearer.TokenValidationParameters = new TokenValidationParameters
                {
                    ValidateIssuer = true,
                    ValidIssuer = jwt.Issuer,
                    ValidateAudience = true,
                    ValidAudience = jwt.Audience,
                    ValidateIssuerSigningKey = true,
                    IssuerSigningKey = jwt.GetSecurityKey(),
                    ValidAlgorithms = [SecurityAlgorithms.HmacSha256],
                    ValidateLifetime = true,
                    ClockSkew = TimeSpan.FromSeconds(30),
                    NameClaimType = AppClaims.UserName,
                    RoleClaimType = AppClaims.Role
                };
                bearer.Events = new JwtBearerEvents
                {
                    // Deactivated users / changed passwords invalidate tokens immediately (security stamp).
                    OnTokenValidated = async ctx =>
                    {
                        var principal = ctx.Principal!;
                        if (!int.TryParse(principal.FindFirstValue(AppClaims.UserId), out var userId) ||
                            !Guid.TryParseExact(principal.FindFirstValue(AppClaims.SecurityStamp), "N", out var stamp))
                        {
                            ctx.Fail("Invalid token claims.");
                            return;
                        }

                        var validator = ctx.HttpContext.RequestServices.GetRequiredService<IUserSessionValidator>();
                        if (!await validator.IsValidAsync(userId, stamp, ctx.HttpContext.RequestAborted))
                            ctx.Fail("Session is no longer valid.");
                    }
                };
            });

        services.AddAuthorizationBuilder()
            // Secure by default: every endpoint requires authentication unless [AllowAnonymous].
            .SetFallbackPolicy(new AuthorizationPolicyBuilder().RequireAuthenticatedUser().Build())
            .AddPolicy(Policies.Admin, p => p.RequireAuthenticatedUser().RequireRole(nameof(UserRole.Admin)));

        services.AddRateLimiter(options =>
        {
            var permitPerMinute = configuration.GetValue("RateLimiting:PermitPerMinute", 120);
            // Per IP: a classroom behind one NAT shares an address. Per-account brute force is stopped by lockout.
            var loginPerMinute = configuration.GetValue("RateLimiting:LoginPermitPerMinute", 30);
            var refreshPerMinute = configuration.GetValue("RateLimiting:RefreshPermitPerMinute", 120);

            options.GlobalLimiter = PartitionedRateLimiter.Create<HttpContext, string>(ctx =>
                RateLimitPartition.GetFixedWindowLimiter(PartitionKey(ctx), _ => new FixedWindowRateLimiterOptions
                {
                    PermitLimit = permitPerMinute,
                    Window = TimeSpan.FromMinutes(1),
                    QueueLimit = 0
                }));

            options.AddPolicy(RateLimitPolicies.Login, ctx =>
                RateLimitPartition.GetFixedWindowLimiter($"login:{ClientIp(ctx)}", _ => new FixedWindowRateLimiterOptions
                {
                    PermitLimit = loginPerMinute,
                    Window = TimeSpan.FromMinutes(1),
                    QueueLimit = 0
                }));

            // Refresh needs a valid 64-byte random token, so it is not guessable; limit only against floods.
            options.AddPolicy(RateLimitPolicies.Refresh, ctx =>
                RateLimitPartition.GetFixedWindowLimiter($"refresh:{ClientIp(ctx)}", _ => new FixedWindowRateLimiterOptions
                {
                    PermitLimit = refreshPerMinute,
                    Window = TimeSpan.FromMinutes(1),
                    QueueLimit = 0
                }));

            // Client error reports: a broken page must not be able to flood dbo.Logs.
            options.AddPolicy(RateLimitPolicies.ClientLogs, ctx =>
                RateLimitPartition.GetFixedWindowLimiter($"client-logs:{ClientIp(ctx)}", _ => new FixedWindowRateLimiterOptions
                {
                    PermitLimit = configuration.GetValue("RateLimiting:ClientLogPermitPerMinute", 20),
                    Window = TimeSpan.FromMinutes(1),
                    QueueLimit = 0
                }));

            options.OnRejected = async (ctx, ct) =>
            {
                var http = ctx.HttpContext;
                http.RequestServices.GetRequiredService<ILoggerFactory>().CreateLogger("RateLimiting")
                    .LogWarning("Rate limit exceeded: {Partition} {Path}", PartitionKey(http), http.Request.Path);

                http.Response.StatusCode = StatusCodes.Status429TooManyRequests;
                if (ctx.Lease.TryGetMetadata(MetadataName.RetryAfter, out var retryAfter))
                    http.Response.Headers.RetryAfter = ((int)retryAfter.TotalSeconds).ToString();

                await http.RequestServices.GetRequiredService<IProblemDetailsService>().WriteAsync(new ProblemDetailsContext
                {
                    HttpContext = http,
                    ProblemDetails = new ProblemDetails { Status = StatusCodes.Status429TooManyRequests }
                });
            };
        });

        var origins = configuration.GetSection("Cors:AllowedOrigins").Get<string[]>() ?? [];
        services.AddCors(o => o.AddDefaultPolicy(p => p
            .WithOrigins(origins)
            .WithMethods("GET", "POST", "PUT", "PATCH", "DELETE")
            .WithHeaders("Content-Type", "Authorization", ApiKeyMiddleware.HeaderName, "X-Correlation-Id", AuthCookie.ClientHeader)
            .WithExposedHeaders("X-Correlation-Id", "Retry-After")
            .AllowCredentials()
            .SetPreflightMaxAge(TimeSpan.FromHours(1))));

        return services;
    }

    private static string PartitionKey(HttpContext ctx) =>
        ctx.User.FindFirstValue(AppClaims.UserId) is { } userId ? $"user:{userId}" : $"ip:{ClientIp(ctx)}";

    private static string ClientIp(HttpContext ctx) => ctx.Connection.RemoteIpAddress?.ToString() ?? "unknown";
}

public sealed class HttpCurrentUser(IHttpContextAccessor accessor) : ICurrentUser
{
    private ClaimsPrincipal? Principal => accessor.HttpContext?.User;

    public int? UserId =>
        Principal?.Identity?.IsAuthenticated == true && int.TryParse(Principal.FindFirstValue(AppClaims.UserId), out var id)
            ? id
            : null;

    public bool IsAdmin => Principal?.IsInRole(nameof(UserRole.Admin)) == true;

    public string? IpAddress => accessor.HttpContext?.Connection.RemoteIpAddress?.ToString();
}
