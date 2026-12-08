using EducationExam.Api.Security;
using EducationExam.Application.Features.Reports;
using EducationExam.Domain.Enums;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace EducationExam.Api.Controllers;

/// <summary>Users report faulty questions from their own exams.</summary>
[Route("api/exams/{examId:long}")]
public sealed class ExamReportsController(IQuestionReportService service) : ApiControllerBase
{
    [HttpPost("questions/{orderNo:int:range(1,255)}/report")]
    public async Task<IActionResult> Report(long examId, int orderNo, [FromBody] CreateReportRequest request, CancellationToken ct) =>
        FromResult(await service.CreateAsync(examId, (byte)orderNo, request, ct));

    /// <summary>Order numbers the caller already reported in this exam.</summary>
    [HttpGet("reports")]
    public async Task<IActionResult> Reported(long examId, CancellationToken ct) => Ok(await service.GetReportedAsync(examId, ct));
}

[Route("api/admin/question-reports")]
[Authorize(Policy = Policies.Admin)]
public sealed class AdminQuestionReportsController(IQuestionReportService service) : ApiControllerBase
{
    [HttpGet]
    public async Task<IActionResult> List([FromQuery] ReportStatus? status, [FromQuery] int? questionId, [FromQuery] int? page, [FromQuery] int? pageSize, CancellationToken ct) =>
        Ok(await service.ListAsync(status, questionId, page, pageSize, ct));

    [HttpGet("open-count")]
    public async Task<IActionResult> OpenCount(CancellationToken ct) => Ok(new { count = await service.CountOpenAsync(ct) });

    [HttpPut("{id:int}")]
    public async Task<IActionResult> Close(int id, [FromBody] CloseReportRequest request, CancellationToken ct) =>
        FromResult(await service.CloseAsync(id, request, ct));

    /// <summary>Closes every open report of the question; returns { count }.</summary>
    [HttpPut("questions/{questionId:int}")]
    public async Task<IActionResult> CloseAll(int questionId, [FromBody] CloseReportRequest request, CancellationToken ct)
    {
        var result = await service.CloseAllForQuestionAsync(questionId, request, ct);
        return result.IsSuccess ? Ok(new { count = result.Value }) : Problem(result.Error!);
    }
}
