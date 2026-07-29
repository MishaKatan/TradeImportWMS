namespace ImportTrade.Wms.Api.Common;

/// <summary>Ошибка бизнес-правила. Превращается в ProblemDetails с указанным кодом состояния.</summary>
public class AppException(string code, string message, int statusCode = 409) : Exception(message)
{
    public string Code { get; } = code;
    public int StatusCode { get; } = statusCode;

    public static AppException NotFound(string what) => new("not_found", $"{what} не найден", 404);
    public static AppException Conflict(string code, string message) => new(code, message, 409);
    public static AppException Validation(string message) => new("validation_failed", message, 400);
    public static AppException Forbidden(string message) => new("forbidden", message, 403);
}
