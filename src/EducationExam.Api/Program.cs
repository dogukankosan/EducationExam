using EducationExam.Api.Errors;
using EducationExam.Api.Logging;
using EducationExam.Api.Middleware;
using EducationExam.Api.Security;
using EducationExam.Application;
using EducationExam.Infrastructure;
using EducationExam.Infrastructure.Persistence;
using Serilog;
using Serilog.Events;

Log.Logger = SerilogSetup.CreateBootstrapLogger();

try
{
    var builder = WebApplication.CreateBuilder(args);
    builder.WebHost.ConfigureKestrel(o =>
    {
        o.AddServerHeader = false;
        o.Limits.MaxRequestBodySize = 10 * 1024 * 1024; // 10 MB (image uploads)
    });

    builder.Services.AddSerilog((_, logger) =>
        SerilogSetup.Configure(logger, builder.Configuration, builder.Environment));

    builder.Services.AddTurkishProblemDetails();
    builder.Services.AddExceptionHandler<GlobalExceptionHandler>();

    builder.Services.AddApplication();
    builder.Services.AddInfrastructure(builder.Configuration);
    builder.Services.AddApiSecurity(builder.Configuration);
    builder.Services.AddHostedService<EducationExam.Api.Background.ExamExpirationService>();
    builder.Services.AddHealthChecks().AddCheck<EducationExam.Api.Health.DatabaseHealthCheck>("database");

    builder.Services.AddControllers()
        .AddJsonOptions(o => o.JsonSerializerOptions.Converters.Add(new System.Text.Json.Serialization.JsonStringEnumConverter()));
    builder.Services.AddOpenApi();

    var app = builder.Build();

    // Database:AutoInitialize=false (production): never create the DB, run migrations or seed; the DB is restored/migrated by hand.
    if (app.Configuration.GetValue("Database:AutoInitialize", true))
        await app.Services.GetRequiredService<DatabaseInitializer>().InitializeAsync();

    app.UseMiddleware<RequestLogContextMiddleware>();
    app.UseExceptionHandler();
    app.UseStatusCodePages();
    app.UseSerilogRequestLogging(options =>
    {
        options.GetLevel = (ctx, elapsedMs, ex) =>
            ex is not null || ctx.Response.StatusCode >= 500 ? LogEventLevel.Error
            : ctx.Response.StatusCode >= 400 || elapsedMs > 2000 ? LogEventLevel.Warning
            : LogEventLevel.Debug;
    });
    app.UseMiddleware<SecurityHeadersMiddleware>();

    if (app.Environment.IsDevelopment())
    {
        app.MapOpenApi().AllowAnonymous();
    }
    else
    {
        app.UseHsts();
        app.UseHttpsRedirection();
    }

    app.UseCors();
    EducationExam.Api.Files.UploadsStaticFiles.UseUploadsStaticFiles(app); // public, before API key / auth (img tags send no headers)
    app.UseMiddleware<ApiKeyMiddleware>();
    app.UseAuthentication();
    app.UseMiddleware<UserLogContextMiddleware>();
    app.UseMiddleware<PasswordChangeRequiredMiddleware>();
    app.UseRateLimiter();
    app.UseAuthorization();

    app.MapControllers();
    // Public liveness for the host's monitor: no API key (outside /api), plain Healthy/Unhealthy, 503 when the DB is down.
    app.MapHealthChecks("/health").AllowAnonymous();

    await app.RunAsync();
}
catch (Exception ex) when (ex is not HostAbortedException)
{
    Log.Fatal(ex, "Application terminated unexpectedly");
    throw;
}
finally
{
    await Log.CloseAndFlushAsync();
}
