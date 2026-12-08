using EducationExam.Api.Security;
using EducationExam.Application.Features.Settings;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace EducationExam.Api.Controllers;

/// <summary>Read-only exam rules for every authenticated user (exam start screen).</summary>
[Route("api/settings")]
public sealed class SettingsController(ISettingsService settingsService) : ApiControllerBase
{
    [HttpGet("exam")]
    public async Task<IActionResult> Exam(CancellationToken ct) =>
        Ok(await settingsService.GetExamSettingsAsync(ct));
}

/// <summary>Dynamic settings editable from the admin panel. Changes apply to exams started afterwards.</summary>
[Route("api/admin/settings")]
[Authorize(Policy = Policies.Admin)]
public sealed class AdminSettingsController(ISettingsService settingsService) : ApiControllerBase
{
    [HttpGet]
    public async Task<IActionResult> List(CancellationToken ct) =>
        Ok(await settingsService.ListAsync(ct));

    [HttpPut]
    public async Task<IActionResult> Update([FromBody] UpdateSettingsRequest request, CancellationToken ct) =>
        FromResult(await settingsService.UpdateAsync(request, ct));
}
