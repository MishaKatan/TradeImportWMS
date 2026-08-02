using ImportTrade.Wms.Api.Domain.Enums;

namespace ImportTrade.Wms.Api.Domain.Entities;

/// <summary>
/// Заявка клиента, пришедшая из ERP. Это «таблица», которую клиент загружает в ERP.
/// Одна заявка может быть привезена несколькими машинами — тогда у неё несколько Delivery (актов).
/// </summary>
public class Order
{
    public Guid Id { get; set; } = Guid.NewGuid();

    /// <summary>Идентификатор заявки на стороне ERP. Уникален, служит ключом идемпотентности при повторной доставке вебхука.</summary>
    public string ErpOrderId { get; set; } = null!;

    public string ClientName { get; set; } = null!;
    public OrderStatus Status { get; set; } = OrderStatus.Received;

    /// <summary>Дата отгрузки, заявленная клиентом в выгрузке.</summary>
    public DateOnly? ShipmentDate { get; set; }

    /// <summary>Город отправления, например 义乌 (Иу).</summary>
    public string? OriginCity { get; set; }

    public DateTimeOffset ReceivedFromErpAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;

    public List<OrderLine> Lines { get; set; } = [];
    public List<Delivery> Deliveries { get; set; } = [];

    /// <summary>Плановое количество мест по всей заявке.</summary>
    public int PlannedBoxCount => Lines.Sum(l => l.CartonCount);

    /// <summary>Плановый вес брутто по всей заявке. Нужен для сверки с фактическим весом машин.</summary>
    public decimal? PlannedGrossWeightKg =>
        Lines.Any(l => l.CartonGrossWeightKg.HasValue)
            ? Lines.Sum(l => l.PlannedGrossWeightKg ?? 0m)
            : null;
}
