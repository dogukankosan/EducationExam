using EducationExam.Domain.Enums;
using FluentValidation;

namespace EducationExam.Application.Features.Reports;

public sealed record CreateReportRequest(ReportReason Reason, string? Note);

/// <summary>Admin decision: Resolved or Rejected, optional note.</summary>
public sealed record CloseReportRequest(ReportStatus Status, string? AdminNote);

public sealed record QuestionReportDto(
    int Id, int QuestionId, string QuestionText, string CategoryPath, string QuestionStatus,
    int UserId, string UserName, string FullName, long? ExamId,
    string Reason, string? Note, string Status, string? AdminNote,
    DateTime CreatedAt, DateTime? ResolvedAt, string? ResolvedByUserName, int OpenCountForQuestion);

public sealed class CreateReportRequestValidator : AbstractValidator<CreateReportRequest>
{
    public CreateReportRequestValidator()
    {
        RuleFor(x => x.Reason).IsInEnum().WithMessage("Bildirim nedeni geçersiz.");
        RuleFor(x => x.Note).MaximumLength(500).WithMessage("Açıklama en fazla 500 karakter olabilir.");
        RuleFor(x => x.Note).NotEmpty().When(x => x.Reason == ReportReason.Other)
            .WithMessage("'Diğer' seçildiğinde kısa bir açıklama yazın.");
    }
}

public sealed class CloseReportRequestValidator : AbstractValidator<CloseReportRequest>
{
    public CloseReportRequestValidator()
    {
        RuleFor(x => x.Status).Must(s => s is ReportStatus.Resolved or ReportStatus.Rejected)
            .WithMessage("Durum 'Resolved' ya da 'Rejected' olmalı.");
        RuleFor(x => x.AdminNote).MaximumLength(500).WithMessage("Not en fazla 500 karakter olabilir.");
    }
}
