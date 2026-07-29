using ImportTrade.Wms.Api.Domain.Enums;

namespace ImportTrade.Wms.Api.Domain.Entities;

/// <summary>
/// Исходящее сообщение в ERP. Паттерн Outbox: сообщение пишется в той же транзакции,
/// что и бизнес-изменение, и отправляется фоновым воркером с повторами.
/// Так факт отгрузки не потеряется, если ERP в этот момент недоступен.
/// </summary>
public class OutboxMessage
{
    public long Id { get; set; }

    public OutboxMessageType Type { get; set; }
    public string PayloadJson { get; set; } = null!;

    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset? ProcessedAt { get; set; }

    public int Attempts { get; set; }
    public DateTimeOffset? NextAttemptAt { get; set; }
    public string? LastError { get; set; }
}
