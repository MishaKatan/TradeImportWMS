using ImportTrade.Wms.Api.Auth;
using ImportTrade.Wms.Api.Common;
using ImportTrade.Wms.Api.Dtos;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace ImportTrade.Wms.Api.Controllers;

[ApiController]
[Route("api/auth")]
public class AuthController(IAuthService auth) : ControllerBase
{
    /// <summary>Вход в систему. Возвращает JWT для заголовка Authorization: Bearer.</summary>
    [HttpPost("login")]
    [AllowAnonymous]
    public Task<LoginResponse> Login(LoginRequest req, CancellationToken ct) => auth.LoginAsync(req, ct);

    /// <summary>Создание учётной записи. Единственная задача администратора на текущем этапе.</summary>
    [HttpPost("users")]
    [Authorize(Roles = Roles.Admin)]
    public Task<UserDto> CreateUser(CreateUserRequest req, CancellationToken ct) => auth.CreateUserAsync(req, ct);

    [HttpGet("users")]
    [Authorize(Roles = Roles.Admin)]
    public Task<List<UserDto>> ListUsers(CancellationToken ct) => auth.ListUsersAsync(ct);

    [HttpPost("users/{id:guid}/deactivate")]
    [Authorize(Roles = Roles.Admin)]
    public async Task<IActionResult> Deactivate(Guid id, CancellationToken ct)
    {
        await auth.DeactivateUserAsync(id, ct);
        return NoContent();
    }
}
