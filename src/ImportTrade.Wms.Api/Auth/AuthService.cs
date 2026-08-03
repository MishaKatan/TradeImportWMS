using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Text;
using ImportTrade.Wms.Api.Common;
using ImportTrade.Wms.Api.Data;
using ImportTrade.Wms.Api.Domain.Entities;
using ImportTrade.Wms.Api.Domain.Enums;
using ImportTrade.Wms.Api.Dtos;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;

namespace ImportTrade.Wms.Api.Auth;

public interface IAuthService
{
    Task<LoginResponse> LoginAsync(LoginRequest req, CancellationToken ct = default);
    Task<UserDto> CreateUserAsync(CreateUserRequest req, CancellationToken ct = default);
    Task<List<UserDto>> ListUsersAsync(CancellationToken ct = default);
    Task DeactivateUserAsync(Guid id, CancellationToken ct = default);
    Task ActivateUserAsync(Guid id, CancellationToken ct = default);
    Task ResetPasswordAsync(Guid id, ResetPasswordRequest req, CancellationToken ct = default);
}

public class AuthService(WmsDbContext db, IOptions<JwtOptions> options) : IAuthService
{
    private readonly JwtOptions _jwt = options.Value;

    public async Task<LoginResponse> LoginAsync(LoginRequest req, CancellationToken ct = default)
    {
        var user = await db.Users.FirstOrDefaultAsync(u => u.Login == req.Login, ct)
                   ?? throw new AppException("invalid_credentials", "Неверный логин или пароль", 401);

        if (!user.IsActive)
            throw new AppException("user_disabled", "Учётная запись отключена", 403);

        if (!BCrypt.Net.BCrypt.Verify(req.Password, user.PasswordHash))
            throw new AppException("invalid_credentials", "Неверный логин или пароль", 401);

        user.LastLoginAt = DateTimeOffset.UtcNow;
        await db.SaveChangesAsync(ct);

        var expires = DateTimeOffset.UtcNow.AddMinutes(_jwt.AccessTokenLifetimeMinutes);
        var key = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(_jwt.SigningKey));

        var token = new JwtSecurityToken(
            issuer: _jwt.Issuer,
            audience: _jwt.Audience,
            claims:
            [
                new Claim(ClaimTypes.NameIdentifier, user.Id.ToString()),
                new Claim(ClaimTypes.Name, user.Login),
                new Claim(ClaimTypes.Role, user.Role.ToString()),
                new Claim("full_name", user.FullName)
            ],
            expires: expires.UtcDateTime,
            signingCredentials: new SigningCredentials(key, SecurityAlgorithms.HmacSha256));

        return new LoginResponse(
            new JwtSecurityTokenHandler().WriteToken(token),
            expires, user.Id, user.FullName, user.Role.ToString());
    }

    public async Task<UserDto> CreateUserAsync(CreateUserRequest req, CancellationToken ct = default)
    {
        if (await db.Users.AnyAsync(u => u.Login == req.Login, ct))
            throw AppException.Conflict("login_taken", "Пользователь с таким логином уже существует");

        if (req.Password.Length < 8)
            throw AppException.Validation("Пароль должен содержать не менее 8 символов");

        var user = new User
        {
            Login = req.Login,
            FullName = req.FullName,
            Role = req.Role,
            PasswordHash = BCrypt.Net.BCrypt.HashPassword(req.Password)
        };

        db.Users.Add(user);
        await db.SaveChangesAsync(ct);
        return Map(user);
    }

    public async Task<List<UserDto>> ListUsersAsync(CancellationToken ct = default) =>
        (await db.Users.OrderBy(u => u.Login).ToListAsync(ct)).Select(Map).ToList();

    /// <summary>
    /// Отключение учётной записи. Пользователь не удаляется: на его идентификатор
    /// ссылаются журнал событий, акты и отгрузки, авторство терять нельзя.
    /// </summary>
    public async Task DeactivateUserAsync(Guid id, CancellationToken ct = default)
    {
        var user = await db.Users.FindAsync([id], ct) ?? throw AppException.NotFound("Пользователь");

        // Последнего действующего администратора отключать нельзя: учётными записями
        // управляет только он, и вернуть доступ будет уже некому.
        if (user is { Role: UserRole.Admin, IsActive: true })
        {
            var otherActiveAdmins = await db.Users
                .CountAsync(u => u.Role == UserRole.Admin && u.IsActive && u.Id != user.Id, ct);

            if (otherActiveAdmins == 0)
                throw AppException.Conflict("last_admin",
                    "Нельзя отключить последнего действующего администратора");
        }

        user.IsActive = false;
        await db.SaveChangesAsync(ct);
    }

    /// <summary>Возврат доступа ранее отключённой учётной записи.</summary>
    public async Task ActivateUserAsync(Guid id, CancellationToken ct = default)
    {
        var user = await db.Users.FindAsync([id], ct) ?? throw AppException.NotFound("Пользователь");
        user.IsActive = true;
        await db.SaveChangesAsync(ct);
    }

    /// <summary>
    /// Сброс пароля администратором. Смены пароля самим пользователем пока нет:
    /// заказчик выбрал минимальный вариант.
    /// Уже выданные токены продолжают действовать до истечения срока жизни.
    /// </summary>
    public async Task ResetPasswordAsync(Guid id, ResetPasswordRequest req, CancellationToken ct = default)
    {
        var user = await db.Users.FindAsync([id], ct) ?? throw AppException.NotFound("Пользователь");

        if (req.NewPassword.Length < 8)
            throw AppException.Validation("Пароль должен содержать не менее 8 символов");

        user.PasswordHash = BCrypt.Net.BCrypt.HashPassword(req.NewPassword);
        await db.SaveChangesAsync(ct);
    }

    private static UserDto Map(User u) => new(u.Id, u.Login, u.FullName, u.Role.ToString(), u.IsActive);
}
