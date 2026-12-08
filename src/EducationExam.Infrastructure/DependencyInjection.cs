using EducationExam.Application.Abstractions.Security;
using EducationExam.Application.Abstractions.Time;
using EducationExam.Infrastructure.Persistence;
using EducationExam.Infrastructure.Security;
using EducationExam.Infrastructure.Time;
using Microsoft.Extensions.DependencyInjection;

namespace EducationExam.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddInfrastructure(this IServiceCollection services)
    {
        services.AddSingleton(TimeProvider.System);
        services.AddSingleton<IClock, TurkeyClock>();
        services.AddSingleton<ISqlConnectionFactory, SqlConnectionFactory>();
        services.AddSingleton<IPasswordHasher, Pbkdf2PasswordHasher>();
        services.AddTransient<DatabaseInitializer>();
        return services;
    }
}
