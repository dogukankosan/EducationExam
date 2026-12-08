using EducationExam.Application.Features.Auth;
using FluentValidation;
using Microsoft.Extensions.DependencyInjection;

namespace EducationExam.Application;

public static class DependencyInjection
{
    public static IServiceCollection AddApplication(this IServiceCollection services)
    {
        services.AddValidatorsFromAssembly(typeof(DependencyInjection).Assembly, ServiceLifetime.Singleton);
        services.AddScoped<IAuthService, AuthService>();
        services.AddScoped<Features.Users.IUserService, Features.Users.UserService>();
        services.AddScoped<Features.Categories.ICategoryService, Features.Categories.CategoryService>();
        services.AddScoped<Features.Questions.IQuestionService, Features.Questions.QuestionService>();
        services.AddScoped<Features.Questions.IQuestionImageService, Features.Questions.QuestionImageService>();
        services.AddScoped<Features.Users.IAvatarService, Features.Users.AvatarService>();
        services.AddSingleton<Features.Settings.ISettingsService, Features.Settings.SettingsService>();
        services.AddScoped<Features.Exams.IExamService, Features.Exams.ExamService>();
        services.AddScoped<Features.League.ILeagueService, Features.League.LeagueService>();
        services.AddScoped<Features.Mock.IMockTemplateService, Features.Mock.MockTemplateService>();
        services.AddScoped<Features.Reports.IQuestionReportService, Features.Reports.QuestionReportService>();
        services.AddScoped<Features.Badges.IBadgeService, Features.Badges.BadgeService>();
        services.AddScoped<Features.Dashboard.IDashboardService, Features.Dashboard.DashboardService>();
        services.AddScoped<Features.Ai.IAiProviderService, Features.Ai.AiProviderService>();
        services.AddScoped<Features.Ai.IQuestionGenerationService, Features.Ai.QuestionGenerationService>();
        return services;
    }
}
