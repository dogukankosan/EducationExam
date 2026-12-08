using EducationExam.Application.Features.Exams;

namespace EducationExam.Api.Background;

/// <summary>Every minute, closes exams whose time is up so results and league points are recorded
/// even if the user never comes back.</summary>
public sealed class ExamExpirationService(IServiceScopeFactory scopeFactory, ILogger<ExamExpirationService> logger) : BackgroundService
{
    private static readonly TimeSpan Interval = TimeSpan.FromMinutes(1);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(Interval);
        do
        {
            try
            {
                await using var scope = scopeFactory.CreateAsyncScope();
                await scope.ServiceProvider.GetRequiredService<IExamService>().FinishExpiredAsync(stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "Expired exam cleanup failed");
            }
        }
        while (await timer.WaitForNextTickAsync(stoppingToken));
    }
}
