using Yarp.ReverseProxy.Configuration;
using Yarp.ReverseProxy.Transforms;

namespace EducationExam.Web;

public static class WebSetup
{
    /// <summary>
    /// Forwards /api and /uploads to the API. The API key is added here (server-side), so the browser never sees it,
    /// and the real client IP is passed in X-Forwarded-For (the API trusts it only for proxy clients).
    /// </summary>
    public static IServiceCollection AddApiProxy(this IServiceCollection services, IConfiguration configuration)
    {
        var baseUrl = configuration["Api:BaseUrl"];
        var apiKey = configuration["Api:Key"];
        if (string.IsNullOrWhiteSpace(baseUrl) || !Uri.TryCreate(baseUrl, UriKind.Absolute, out _))
            throw new InvalidOperationException("Api:BaseUrl is not configured (appsettings.json / appsettings.Production.json).");
        if (string.IsNullOrWhiteSpace(apiKey))
            throw new InvalidOperationException("Api:Key is not configured (appsettings.Production.json on the server, user-secrets in development).");

        RouteConfig Route(string id, string path) => new()
        {
            RouteId = id,
            ClusterId = "api",
            Match = new RouteMatch { Path = path }
        };

        services.AddReverseProxy()
            .LoadFromMemory(
                [Route("api", "/api/{**rest}"), Route("uploads", "/uploads/{**rest}")],
                [new ClusterConfig
                {
                    ClusterId = "api",
                    Destinations = new Dictionary<string, DestinationConfig> { ["api"] = new() { Address = baseUrl } },
                    HttpRequest = new Yarp.ReverseProxy.Forwarder.ForwarderRequestConfig { ActivityTimeout = TimeSpan.FromSeconds(120) }
                }])
            .AddTransforms(ctx =>
            {
                ctx.AddRequestHeader("X-Api-Key", apiKey, append: false);
                ctx.AddXForwardedFor(action: ForwardedTransformActions.Set);
                ctx.AddRequestHeaderRemove("X-Client");
            });

        return services;
    }

    /// <summary>Strict CSP: only same-origin scripts/styles/fonts/images, no inline script.</summary>
    public static IApplicationBuilder UseSecurityHeaders(this IApplicationBuilder app) =>
        app.Use((context, next) =>
        {
            if (!context.Request.Path.StartsWithSegments("/api") && !context.Request.Path.StartsWithSegments("/uploads"))
            {
                context.Response.OnStarting(() =>
                {
                    var h = context.Response.Headers;
                    h.ContentSecurityPolicy =
                        "default-src 'self'; script-src 'self'; style-src 'self'; img-src 'self' data:; font-src 'self'; " +
                        "connect-src 'self'; object-src 'none'; base-uri 'self'; form-action 'self'; frame-ancestors 'none'";
                    h.XContentTypeOptions = "nosniff";
                    h.XFrameOptions = "DENY";
                    h["Referrer-Policy"] = "same-origin";
                    h["Permissions-Policy"] = "camera=(), microphone=(), geolocation=()";
                    return Task.CompletedTask;
                });
            }
            return next(context);
        });
}
