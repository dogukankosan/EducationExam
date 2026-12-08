using EducationExam.Application.Features.Exams;
using Microsoft.AspNetCore.Mvc;

namespace EducationExam.Api.Controllers;

/// <summary>Exams of the current user (user id from token). Admins may read others' finished exams.</summary>
[Route("api/exams")]
public sealed class ExamsController(IExamService examService) : ApiControllerBase
{
    [HttpPost]
    public async Task<IActionResult> Start([FromBody] StartExamRequest request, CancellationToken ct)
    {
        var result = await examService.StartAsync(request, ct);
        return result.IsSuccess
            ? CreatedAtAction(nameof(Get), new { id = result.Value.Id }, result.Value)
            : Problem(result.Error!);
    }

    /// <summary>Running exam to resume after a page refresh; 204 when there is none.</summary>
    [HttpGet("active")]
    public async Task<IActionResult> Active(CancellationToken ct) =>
        await examService.GetActiveAsync(ct) is { } session ? Ok(session) : NoContent();

    [HttpGet("{id:long}")]
    public async Task<IActionResult> Get(long id, CancellationToken ct) =>
        FromResult(await examService.GetAsync(id, ct));

    [HttpPut("{id:long}/answers/{orderNo:int:range(1,255)}")]
    public async Task<IActionResult> SaveAnswer(long id, int orderNo, [FromBody] SaveAnswerRequest request, CancellationToken ct) =>
        FromResult(await examService.SaveAnswerAsync(id, (byte)orderNo, request, ct));

    [HttpPost("{id:long}/finish")]
    public async Task<IActionResult> Finish(long id, CancellationToken ct) =>
        FromResult(await examService.FinishAsync(id, ct));

    /// <summary>Exam history. userId is only allowed for admins.</summary>
    [HttpGet]
    public async Task<IActionResult> List([FromQuery] int? userId, [FromQuery] int? page, [FromQuery] int? pageSize, CancellationToken ct) =>
        FromResult(await examService.ListAsync(userId, page, pageSize, ct));
}
