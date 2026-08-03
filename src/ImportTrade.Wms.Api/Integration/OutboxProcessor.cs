using ImportTrade.Wms.Api.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace ImportTrade.Wms.Api.Integration;

public class ErpOptions
{
    /// <summary>
    /// Реальная отправка в ERP. Пока контракт не согласован — выключено.
    /// При выключенной отправке сообщения НЕ помечаются доставленными: они ждут в очереди,
    /// пока принимающая сторона не подтвердит приём кодом 200.
    /// </summary>
    public bool DeliveryEnabled { get; set; }

    /// <summary>Пауза перед повторным заходом, пока интеграция не настроена. Чтобы не забивать лог.</summary>
    public int RetryWhenDisabledMinutes { get; set; } = 60;
}

/// <summary>
/// Фоновая отправка сообщений в ERP с повторами и экспоненциальной задержкой.
/// Реальный HTTP-вызов появится после согласования контракта: сейчас сообщения только
/// пишутся в лог и остаются в очереди неотправленными.
/// </summary>
public class OutboxProcessor(
    IServiceScopeFactory scopeFactory,
    IOptions<ErpOptions> options,
    ILogger<OutboxProcessor> logger) : BackgroundService
{
    private readonly ErpOptions _erp = options.Value;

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

                        if (!_erp.DeliveryEnabled)
                        {
                            // Доставки не было. Сообщение остаётся в очереди и уйдёт, когда
                            // появится настроенный приёмник и ответит кодом 200.
                            msg.LastError = "Интеграция с ERP не настроена: сообщение ожидает отправки";
                            msg.NextAttemptAt = DateTimeOffset.UtcNow.AddMinutes(_erp.RetryWhenDisabledMinutes);
                            continue;
                        }

                        // TODO: реальный HTTP-вызов. Доставленным считается только ответ 2xx.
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
