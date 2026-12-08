using EducationExam.Api.Security;
using EducationExam.Application.Features.Users;
using EducationExam.Domain.Enums;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace EducationExam.Api.Controllers;

[Route("api/admin/users")]
[Authorize(Policy = Policies.Admin)]
public sealed class AdminUsersController(IUserService userService) : ApiControllerBase
{
    [HttpGet]
    public async Task<IActionResult> List(
        [FromQuery] string? search, [FromQuery] UserRole? role, [FromQuery] bool? isActive,
        [FromQuery] int? page, [FromQuery] int? pageSize, CancellationToken ct) =>
        Ok(await userService.ListAsync(new UserListQuery(search, role, isActive, page, pageSize), ct));

    [HttpGet("{id:int}")]
    public async Task<IActionResult> Get(int id, CancellationToken ct) =>
        FromResult(await userService.GetAsync(id, ct));

    [HttpPost]
    public async Task<IActionResult> Create([FromBody] CreateUserRequest request, CancellationToken ct)
    {
        var result = await userService.CreateAsync(request, ct);
        return result.IsSuccess
            ? CreatedAtAction(nameof(Get), new { id = result.Value.Id }, result.Value)
            : Problem(result.Error!);
    }

    [HttpPut("{id:int}")]
    public async Task<IActionResult> Update(int id, [FromBody] UpdateUserRequest request, CancellationToken ct) =>
        FromResult(await userService.UpdateAsync(id, request, ct));

    [HttpPost("{id:int}/reset-password")]
    public async Task<IActionResult> ResetPassword(int id, [FromBody] ResetPasswordRequest request, CancellationToken ct) =>
        FromResult(await userService.ResetPasswordAsync(id, request, ct));

    [HttpDelete("{id:int}/avatar")]
    public async Task<IActionResult> RemoveAvatar(int id, [FromServices] IAvatarService avatarService, CancellationToken ct) =>
        FromResult(await avatarService.RemoveAsync(id, ct));

    [HttpPost("{id:int}/unlock")]
    public async Task<IActionResult> Unlock(int id, CancellationToken ct) =>
        FromResult(await userService.UnlockAsync(id, ct));
}
