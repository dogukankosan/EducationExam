using EducationExam.Application.Features.Auth;
using EducationExam.Domain.Enums;
using FluentValidation;

namespace EducationExam.Application.Features.Users;

public sealed record UserListQuery(string? Search, UserRole? Role, bool? IsActive, int? Page, int? PageSize);

public sealed record UserListItemDto(
    int Id, string UserName, string FullName, string Role, bool IsActive, bool IsLockedOut,
    DateTime? LastLoginAt, DateTime CreatedAt, string? AvatarUrl);

public sealed record UserDetailDto(
    int Id, string UserName, string FullName, string Role, bool IsActive, bool MustChangePassword,
    string Theme, short FailedLoginCount, DateTime? LockoutEnd, bool IsLockedOut,
    DateTime? LastLoginAt, DateTime CreatedAt, DateTime? UpdatedAt, string? AvatarUrl);

public sealed record CreateUserRequest(
    string UserName, string FullName, string Password, string ConfirmPassword, UserRole Role, bool MustChangePassword = true);

public sealed record UpdateUserRequest(string FullName, UserRole Role, bool IsActive);

public sealed record ResetPasswordRequest(string NewPassword, string ConfirmNewPassword, bool MustChangePassword = true);

public sealed record UpdateThemeRequest(ThemePreference Theme);

public sealed class CreateUserRequestValidator : AbstractValidator<CreateUserRequest>
{
    public CreateUserRequestValidator()
    {
        RuleFor(x => x.UserName)
            .NotEmpty().WithMessage("Kullanıcı adı zorunludur.")
            .Length(3, 50).WithMessage("Kullanıcı adı 3-50 karakter olmalıdır.")
            .Matches("^[a-zA-Z0-9._]+$").WithMessage("Kullanıcı adı sadece İngilizce harf, rakam, nokta ve alt çizgi içerebilir.");

        RuleFor(x => x.FullName).FullName();
        RuleFor(x => x.Password).Password();
        RuleFor(x => x.ConfirmPassword).Equal(x => x.Password).WithMessage("Şifre tekrarı şifreyle eşleşmiyor.");
        RuleFor(x => x.Role).IsInEnum().WithMessage("Geçersiz rol.");
    }
}

public sealed class UpdateUserRequestValidator : AbstractValidator<UpdateUserRequest>
{
    public UpdateUserRequestValidator()
    {
        RuleFor(x => x.FullName).FullName();
        RuleFor(x => x.Role).IsInEnum().WithMessage("Geçersiz rol.");
    }
}

public sealed class ResetPasswordRequestValidator : AbstractValidator<ResetPasswordRequest>
{
    public ResetPasswordRequestValidator()
    {
        RuleFor(x => x.NewPassword).Password();
        RuleFor(x => x.ConfirmNewPassword).Equal(x => x.NewPassword).WithMessage("Şifre tekrarı yeni şifreyle eşleşmiyor.");
    }
}

public sealed class UpdateThemeRequestValidator : AbstractValidator<UpdateThemeRequest>
{
    public UpdateThemeRequestValidator() =>
        RuleFor(x => x.Theme).IsInEnum().WithMessage("Geçersiz tema.");
}

internal static class UserRules
{
    public static IRuleBuilderOptions<T, string> FullName<T>(this IRuleBuilder<T, string> rule) =>
        rule
            .Must(v => !string.IsNullOrWhiteSpace(v)).WithMessage("Ad soyad zorunludur.")
            .Must(v => v is null || v.Trim().Length is >= 2 and <= 100).WithMessage("Ad soyad 2-100 karakter olmalıdır.");
}
