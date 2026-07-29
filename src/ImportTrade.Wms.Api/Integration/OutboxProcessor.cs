using ImportTrade.Wms.Api.Data;
using Microsoft.EntityFrameworkCore;

namespace ImportTrade.Wms.Api.Integration;

/// <summary>
/// Фоновая отправка сообщений в ERP с повторами и экспоненциальной задержкой.
/// Пока только пишет в лог: реальный HTTP-вызов появится после согласования контракта.
/// </summary>
public class OutboxProcessor(IServiceScopeFactory scopeFactory, ILogger<OutboxProcessor> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            try
            {
                using var scope = scopeFactory.CreateScope();
                var db = scope.ServiceProvider.GetRequiredService<WmsDbContext>();

                var now = DateTimeOffset.UtcNow;
                var batch = await db.OutboxMessages
                    .Where(m => m.ProcessedAt == null && (m.NextAttemptAt == null || m.NextAttemptAt <= now))
                    .OrderBy(m => m.Id).Take(50).ToListAsync(ct);

                foreach (var msg in batch)
                {
                    try
                    {
                        logger.LogInformation("Outbox -> ERP [{Type}] {Payload}", msg.Type, msg.PayloadJson);
                        msg.ProcessedAt = DateTimeOffset.UtcNow;
                        msg.LastError = null;
                    }
                    catch (Exception ex)
                    {
                        msg.Attempts++;
                        msg.LastError = ex.Message;
                        msg.NextAttemptAt = DateTimeOffset.UtcNow.AddSeconds(Math.Min(300, Math.Pow(2, msg.Attempts)));
                    }
                }

                if (batch.Count > 0) await db.SaveChangesAsync(ct);
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "Ошибка обработки outbox");
            }

            await Task.Delay(TimeSpan.FromSeconds(5), ct);
        }
    }
}
