using EducationExam.Application.Abstractions;
using EducationExam.Application.Abstractions.Security;
using EducationExam.Application.Abstractions.Time;
using EducationExam.Infrastructure.Persistence;
using EducationExam.Infrastructure.Persistence.Repositories;
using EducationExam.Infrastructure.Security;
using EducationExam.Infrastructure.Time;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace EducationExam.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddInfrastructure(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddOptions<JwtOptions>()
            .Bind(configuration.GetSection(JwtOptions.SectionName))
            .Validate(o => !string.IsNullOrWhiteSpace(o.Issuer) && !string.IsNullOrWhiteSpace(o.Audience), "Jwt:Issuer and Jwt:Audience are required.")
            .Validate(o => IsBase64OfMinLength(o.SigningKey, 32), "Jwt:SigningKey must be base64 of at least 32 bytes (appsettings.Production.json / user-secrets).")
            .Validate(o => o.AccessTokenMinutes is > 0 and <= 1440, "Jwt:AccessTokenMinutes must be 1-1440.")
            .ValidateOnStart();

        services.AddMemoryCache(o => o.SizeLimit = 50_000);

        services.AddSingleton(TimeProvider.System);
        services.AddSingleton<IClock, TurkeyClock>();
        services.AddSingleton<ISqlConnectionFactory, SqlConnectionFactory>();
        services.AddSingleton<IPasswordHasher, Pbkdf2PasswordHasher>();
        services.AddSingleton<ITokenService, JwtTokenService>();
        services.AddSingleton<IEncryptionService, AesGcmEncryptionService>();

        services.AddSingleton<IUserRepository, UserRepository>();
        services.AddSingleton<IRefreshTokenRepository, RefreshTokenRepository>();
        services.AddSingleton<IApiClientRepository, ApiClientRepository>();
        services.AddSingleton<ICategoryRepository, CategoryRepository>();
        services.AddSingleton<IDifficultyRepository, DifficultyRepository>();
        services.AddSingleton<IQuestionRepository, QuestionRepository>();
        services.AddSingleton<ISettingsRepository, SettingsRepository>();
        services.AddSingleton<IExamRepository, ExamRepository>();
        services.AddSingleton<ILeagueRepository, LeagueRepository>();
        services.AddSingleton<IMockTemplateRepository, MockTemplateRepository>();
        services.AddSingleton<IQuestionReportRepository, QuestionReportRepository>();
        services.AddSingleton<IBadgeRepository, BadgeRepository>();
        services.AddSingleton<IDashboardRepository, DashboardRepository>();
        services.AddSingleton<IImageProcessor, Files.SkiaImageProcessor>();
        services.AddSingleton<IFileStorage, Files.LocalFileStorage>();
        services.AddSingleton<IAiProviderRepository, AiProviderRepository>();
        services.AddHttpClient<IAiChatClient, Ai.OpenAiCompatibleChatClient>(c => c.Timeout = TimeSpan.FromSeconds(90));

        services.AddSingleton<IUserSessionValidator, UserSessionValidator>();
        services.AddSingleton<IApiKeyValidator, ApiKeyValidator>();

        services.AddTransient<DatabaseInitializer>();
        return services;
    }

    private static bool IsBase64OfMinLength(string value, int minBytes)
    {
        if (string.IsNullOrWhiteSpace(value))
            return false;
        var buffer = new byte[value.Length];
        return Convert.TryFromBase64String(value, buffer, out var written) && written >= minBytes;
    }
}
