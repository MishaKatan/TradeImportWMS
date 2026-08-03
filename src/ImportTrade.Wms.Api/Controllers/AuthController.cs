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

    /// <summary>
    /// Отключение учётной записи: вход становится невозможен, история сохраняется.
    /// Уже выданный токен продолжает действовать до истечения срока жизни.
    /// Последнего действующего администратора отключить нельзя.
    /// </summary>
    [HttpPost("users/{id:guid}/deactivate")]
    [Authorize(Roles = Roles.Admin)]
    public async Task<IActionResult> Deactivate(Guid id, CancellationToken ct)
    {
        await auth.DeactivateUserAsync(id, ct);
        return NoContent();
    }

    /// <summary>Возврат доступа отключённой учётной записи.</summary>
    [HttpPost("users/{id:guid}/activate")]
    [Authorize(Roles = Roles.Admin)]
    public async Task<IActionResult> Activate(Guid id, CancellationToken ct)
    {
        await auth.ActivateUserAsync(id, ct);
        return NoContent();
    }

    /// <summary>
    /// Сброс пароля администратором. Пользователь сменить свой пароль пока не может.
    /// Уже выданные токены продолжают действовать до истечения срока жизни.
    /// </summary>
    [HttpPost("users/{id:guid}/reset-password")]
    [Authorize(Roles = Roles.Admin)]
    public async Task<IActionResult> ResetPassword(Guid id, ResetPasswordRequest req, CancellationToken ct)
    {
        await auth.ResetPasswordAsync(id, req, ct);
        return NoContent();
    }
}
