using EducationExam.Api.Errors;
using EducationExam.Api.Logging;
using EducationExam.Api.Middleware;
using EducationExam.Infrastructure;
using EducationExam.Infrastructure.Persistence;
using Serilog;
using Serilog.Events;

Log.Logger = SerilogSetup.CreateBootstrapLogger();

try
{
    var builder = WebApplication.CreateBuilder(args);

    builder.Services.AddSerilog((services, logger) =>
        SerilogSetup.Configure(logger, builder.Configuration, builder.Environment));

    builder.Services.AddProblemDetails(options =>
        options.CustomizeProblemDetails = ctx =>
            ctx.ProblemDetails.Extensions["correlationId"] = ctx.HttpContext.TraceIdentifier);
    builder.Services.AddExceptionHandler<GlobalExceptionHandler>();

    builder.Services.AddInfrastructure();
    builder.Services.AddControllers();
    builder.Services.AddOpenApi();

    var app = builder.Build();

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

    if (app.Environment.IsDevelopment())
        app.MapOpenApi();

    app.UseHttpsRedirection();
    app.UseAuthorization();
    app.MapControllers();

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
