using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Mvc;

namespace EducationExam.Api.Errors;

/// <summary>Logs every unhandled exception and returns a safe ProblemDetails (no internal details to clients).</summary>
public sealed class GlobalExceptionHandler(ILogger<GlobalExceptionHandler> logger, IProblemDetailsService problemDetails)
    : IExceptionHandler
{
    public async ValueTask<bool> TryHandleAsync(HttpContext context, Exception exception, CancellationToken cancellationToken)
    {
        if (exception is OperationCanceledException && context.RequestAborted.IsCancellationRequested)
        {
            logger.LogInformation("Request cancelled by client: {Method} {Path}", context.Request.Method, context.Request.Path);
            context.Response.StatusCode = 499;
            return true;
        }

        // Malformed/oversized requests (e.g. body over the Kestrel limit) are client errors, not server faults.
        if (exception is BadHttpRequestException badRequest)
        {
            logger.LogWarning("Bad request: {Method} {Path} {StatusCode} {Message}",
                context.Request.Method, context.Request.Path, badRequest.StatusCode, badRequest.Message);
            context.Response.StatusCode = badRequest.StatusCode;
            return await problemDetails.TryWriteAsync(new ProblemDetailsContext
            {
                HttpContext = context,
                ProblemDetails = new ProblemDetails
                {
                    Status = badRequest.StatusCode,
                    Title = badRequest.StatusCode == StatusCodes.Status413PayloadTooLarge ? "İstek boyutu çok büyük." : "Geçersiz istek."
                }
            });
        }

        logger.LogError(exception, "Unhandled exception: {Method} {Path}", context.Request.Method, context.Request.Path);

        context.Response.StatusCode = StatusCodes.Status500InternalServerError;
        return await problemDetails.TryWriteAsync(new ProblemDetailsContext
        {
            HttpContext = context,
            Exception = exception,
            ProblemDetails = new ProblemDetails
            {
                Status = StatusCodes.Status500InternalServerError,
                Title = "Beklenmeyen bir hata oluştu.",
                Detail = "İşleminiz şu anda gerçekleştirilemiyor. Lütfen daha sonra tekrar deneyin."
            }
        });
    }
}
