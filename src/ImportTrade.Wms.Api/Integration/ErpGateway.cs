using System.Text.Json;
using ImportTrade.Wms.Api.Data;
using ImportTrade.Wms.Api.Domain.Entities;
using ImportTrade.Wms.Api.Domain.Enums;

namespace ImportTrade.Wms.Api.Integration;

/// <summary>
/// Исходящая связь с ERP. Реализация-заглушка: сообщения складываются в outbox
/// и «отправляются» в лог. Когда контракт ERP будет согласован, меняется только отправщик.
/// </summary>
public interface IErpGateway
{
    Task EnqueueAsync(OutboxMessageType type, object payload, CancellationToken ct = default);

    /// <summary>Запрос места на складе. Пока возвращает детерминированную заглушку.</summary>
    Task<string> RequestStorageLocationAsync(Guid boxId, CancellationToken ct = default);
}

public class ErpGateway(WmsDbContext db, ILogger<ErpGateway> logger) : IErpGateway
{
    public Task EnqueueAsync(OutboxMessageType type, object payload, CancellationToken ct = default)
    {
        db.OutboxMessages.Add(new OutboxMessage
        {
            Type = type,
            PayloadJson = JsonSerializer.Serialize(payload),
            NextAttemptAt = DateTimeOffset.UtcNow
        });
        // SaveChanges вызывает сервис — сообщение попадает в ту же транзакцию, что и бизнес-изменение.
        return Task.CompletedTask;
    }

    public Task<string> RequestStorageLocationAsync(Guid boxId, CancellationToken ct = default)
    {
        // ЗАГЛУШКА. Реальный контракт с ERP не согласован.
        var stub = $"A-{Math.Abs(boxId.GetHashCode()) % 20 + 1:D2}-{Math.Abs(boxId.GetHashCode() / 20) % 50 + 1:D2}";
        logger.LogInformation("ERP stub: место для коробки {BoxId} = {Location}", boxId, stub);
        return Task.FromResult(stub);
    }
}

/// <summary>
/// Внешняя система маркировки, генерирующая коды QR.
/// Мы коды не создаём, только присваиваем и проверяем формат.
/// </summary>
public interface IMarkingCodeValidator
{
    bool IsWellFormed(string code);
}

public class MarkingCodeValidator : IMarkingCodeValidator
{
    // ЗАГЛУШКА. Реальный формат кода из системы маркировки не известен.
    public bool IsWellFormed(string code) =>
        !string.IsNullOrWhiteSpace(code) && code.Trim().Length is >= 4 and <= 200;
}
