using EducationExam.Api.Security;
using EducationExam.Application.Features.Mock;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace EducationExam.Api.Controllers;

/// <summary>Active mock exam templates for the start screen.</summary>
[Route("api/mock-templates")]
public sealed class MockTemplatesController(IMockTemplateService service) : ApiControllerBase
{
    [HttpGet]
    public async Task<IActionResult> List(CancellationToken ct) => Ok(await service.ListAsync(includeInactive: false, ct));
}

[Route("api/admin/mock-templates")]
[Authorize(Policy = Policies.Admin)]
public sealed class AdminMockTemplatesController(IMockTemplateService service) : ApiControllerBase
{
    [HttpGet]
    public async Task<IActionResult> List(CancellationToken ct) => Ok(await service.ListAsync(includeInactive: true, ct));

    [HttpGet("{id:int}")]
    public async Task<IActionResult> Get(int id, CancellationToken ct) => FromResult(await service.GetAsync(id, ct));

    [HttpPost]
    public async Task<IActionResult> Create([FromBody] SaveMockTemplateRequest request, CancellationToken ct)
    {
        var result = await service.CreateAsync(request, ct);
        return result.IsSuccess ? StatusCode(StatusCodes.Status201Created, result.Value) : Problem(result.Error!);
    }

    [HttpPut("{id:int}")]
    public async Task<IActionResult> Update(int id, [FromBody] SaveMockTemplateRequest request, CancellationToken ct) =>
        FromResult(await service.UpdateAsync(id, request, ct));

    /// <summary>Returns { result: "Deleted" | "Deactivated" } (used templates are only deactivated).</summary>
    [HttpDelete("{id:int}")]
    public async Task<IActionResult> Delete(int id, CancellationToken ct)
    {
        var result = await service.DeleteAsync(id, ct);
        return result.IsSuccess ? Ok(new { result = result.Value }) : Problem(result.Error!);
    }
}
