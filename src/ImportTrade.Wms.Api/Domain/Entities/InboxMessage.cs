namespace ImportTrade.Wms.Api.Domain.Entities;

/// <summary>
/// Входящее сообщение от ERP. Журнал: записывается каждая доставка вебхука, включая
/// повторные — они перезаписывают заявку, и без записи разобраться, что именно присылала
/// ERP, невозможно. Идемпотентность обеспечивается не этим журналом, а самой обработкой:
/// заявка ищется по ErpOrderId и обновляется, а не дублируется.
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
