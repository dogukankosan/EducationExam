using EducationExam.Web;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddRazorPages(o => o.Conventions.ConfigureFilter(new Microsoft.AspNetCore.Mvc.IgnoreAntiforgeryTokenAttribute()));
builder.Services.AddApiProxy(builder.Configuration);
EducationExam.Web.Logging.ApiLogging.AddApiLogging(builder);
builder.Services.AddHttpClient(ApiHealthCheck.ClientName, c =>
{
    c.BaseAddress = new Uri(builder.Configuration["Api:BaseUrl"]!.TrimEnd('/') + "/");
    c.Timeout = TimeSpan.FromSeconds(5);
});
builder.Services.AddHealthChecks().AddCheck<ApiHealthCheck>("api");
builder.Services.AddWebOptimizer(pipeline =>
{
    pipeline.AddJavaScriptBundle("/js/app.js", "js/core/*.js");
    pipeline.MinifyJsFiles("js/pages/*.js", "js/theme-init.js");
    pipeline.AddCssBundle("/css/app.css", "css/site.css");
});

var app = builder.Build();

app.UseSecurityHeaders();

if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/hata/500");
    app.UseHsts();
    app.UseHttpsRedirection();
}

// HTML error pages for page requests only; /api, /uploads and /health responses pass through untouched.
app.UseWhen(
    ctx => !ctx.Request.Path.StartsWithSegments("/api") && !ctx.Request.Path.StartsWithSegments("/uploads") && !ctx.Request.Path.StartsWithSegments("/health"),
    branch => branch.UseStatusCodePagesWithReExecute("/hata/{0}"));

app.UseWebOptimizer();
app.UseStaticFiles(new StaticFileOptions
{
    OnPrepareResponse = ctx =>
    {
        // Versioned URLs (?v=hash from the tag helpers) never change; others revalidate.
        ctx.Context.Response.Headers.CacheControl = ctx.Context.Request.Query.ContainsKey("v")
            ? "public, max-age=31536000, immutable"
            : "public, max-age=3600";
    }
});

app.UseRouting();
app.MapRazorPages();
app.MapReverseProxy();
// Public liveness for the host's monitor: plain Healthy/Unhealthy, 503 when the API (or its database) is down.
app.MapHealthChecks("/health");

app.Run();
