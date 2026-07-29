using System.Security.Claims;
using ImportTrade.Wms.Api.Domain.Enums;

namespace ImportTrade.Wms.Api.Common;

public interface ICurrentUser
{
    Guid Id { get; }
    UserRole Role { get; }
    string Login { get; }
}

public class CurrentUser(IHttpContextAccessor accessor) : ICurrentUser
{
    private ClaimsPrincipal? P => accessor.HttpContext?.User;

    public Guid Id => Guid.TryParse(P?.FindFirstValue(ClaimTypes.NameIdentifier), out var id)
        ? id
        : throw AppException.Forbidden("Пользователь не определён");

    public UserRole Role => Enum.TryParse<UserRole>(P?.FindFirstValue(ClaimTypes.Role), out var r)
        ? r
        : throw AppException.Forbidden("Роль не определена");

    public string Login => P?.FindFirstValue(ClaimTypes.Name) ?? "unknown";
}
