namespace ImportTrade.Wms.Api.Domain.Entities;

/// <summary>
/// Входящее сообщение от ERP. Хранится для идемпотентности: повторная доставка того же
/// вебхука с тем же ExternalId не создаёт дублей.
/// </summary>
public class InboxMessage
{
    public long Id { get; set; }

    public string Source { get; set; } = "erp";
    public string ExternalId { get; set; } = null!;
    public string Type { get; set; } = null!;
    public string PayloadJson { get; set; } = null!;

    public DateTimeOffset ReceivedAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset? ProcessedAt { get; set; }
    public string? Error { get; set; }
}
