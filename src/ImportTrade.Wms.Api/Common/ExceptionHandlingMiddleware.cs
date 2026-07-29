using System.Text.Json;
using Microsoft.EntityFrameworkCore;

namespace ImportTrade.Wms.Api.Common;

public class ExceptionHandlingMiddleware(RequestDelegate next, ILogger<ExceptionHandlingMiddleware> logger)
{
    public async Task Invoke(HttpContext ctx)
    {
        try
        {
            await next(ctx);
        }
        catch (AppException ex)
        {
            await Write(ctx, ex.StatusCode, ex.Code, ex.Message);
        }
        catch (DbUpdateConcurrencyException)
        {
            await Write(ctx, 409, "stale_version",
                "Запись изменена другим пользователем. Обновите данные и повторите действие.");
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Unhandled exception");
            await Write(ctx, 500, "internal_error", "Внутренняя ошибка сервера");
        }
    }

    private static async Task Write(HttpContext ctx, int status, string code, string message)
    {
        if (ctx.Response.HasStarted) return;
        ctx.Response.StatusCode = status;
        ctx.Response.ContentType = "application/problem+json";
        await ctx.Response.WriteAsync(JsonSerializer.Serialize(new
        {
            type = "about:blank",
            title = message,
            status,
            code
        }));
    }
}
