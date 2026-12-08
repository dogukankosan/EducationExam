using EducationExam.Api.Security;
using EducationExam.Application.Features.Ai;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace EducationExam.Api.Controllers;

/// <summary>AI provider management. API keys are stored encrypted and never returned (only the last 4 characters).</summary>
[Route("api/admin/ai-providers")]
[Authorize(Policy = Policies.Admin)]
public sealed class AdminAiProvidersController(IAiProviderService providerService) : ApiControllerBase
{
    [HttpGet]
    public async Task<IActionResult> List(CancellationToken ct) => Ok(await providerService.ListAsync(ct));

    /// <summary>Supported provider types with default address, a suggested model and the key page.</summary>
    [HttpGet("presets")]
    public IActionResult Presets() => Ok(AiProviderPresets.All);

    [HttpPost]
    public async Task<IActionResult> Create([FromBody] SaveAiProviderRequest request, CancellationToken ct)
    {
        var result = await providerService.CreateAsync(request, ct);
        return result.IsSuccess ? StatusCode(StatusCodes.Status201Created, result.Value) : Problem(result.Error!);
    }

    [HttpPut("{id:int}")]
    public async Task<IActionResult> Update(int id, [FromBody] SaveAiProviderRequest request, CancellationToken ct) =>
        FromResult(await providerService.UpdateAsync(id, request, ct));

    [HttpDelete("{id:int}")]
    public async Task<IActionResult> Delete(int id, CancellationToken ct) =>
        FromResult(await providerService.DeleteAsync(id, ct));

    /// <summary>Sends a tiny prompt to verify key and model.</summary>
    [HttpPost("{id:int}/test")]
    public async Task<IActionResult> Test(int id, CancellationToken ct) =>
        FromResult(await providerService.TestAsync(id, ct));
}

[Route("api/admin/questions")]
[Authorize(Policy = Policies.Admin)]
public sealed class AdminQuestionGenerationController(IQuestionGenerationService generationService) : ApiControllerBase
{
    /// <summary>Generates up to 10 questions as drafts (Source = Ai); they need approval before entering exams.</summary>
    [HttpPost("generate")]
    public async Task<IActionResult> Generate([FromBody] GenerateQuestionsRequest request, CancellationToken ct) =>
        FromResult(await generationService.GenerateAsync(request, ct));
}
