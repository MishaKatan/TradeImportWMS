using ImportTrade.Wms.Api.Domain.Enums;

namespace ImportTrade.Wms.Api.Domain.Entities;

/// <summary>
/// Поставка = акт = одна машина. Основной агрегат, вокруг которого работает кладовщик.
/// </summary>
public class Delivery
{
    public Guid Id { get; set; } = Guid.NewGuid();

    public Guid OrderId { get; set; }
    public Order Order { get; set; } = null!;

    /// <summary>Порядковый номер поставки внутри заявки. Используется правилом «открывать по очереди».</summary>
    public int SequenceNumber { get; set; }

    /// <summary>Человекочитаемый номер акта, например ORD-1042/2.</summary>
    public string ActNumber { get; set; } = null!;

    public DeliveryStatus Status { get; set; } = DeliveryStatus.AwaitingArrival;

    public string? VehicleNumber { get; set; }
    public string? DriverName { get; set; }
    public DateTimeOffset? ArrivedAt { get; set; }

    public int PlannedBoxCount { get; set; }

    /// <summary>Фактическое количество мест. Заполняется кладовщиком при пересчёте.</summary>
    public int? ActualBoxCount { get; set; }

    /// <summary>
    /// Суммарный фактический вес всей поставки в килограммах — единственный реально измеренный вес.
    /// Вес отдельной коробки в базе НЕ хранится: см. Box.EstimatedWeightKg.
    /// </summary>
    public decimal? TotalWeightKg { get; set; }

    /// <summary>Момент закрытия акта по местам и весу — после него водитель отпускается.</summary>
    public DateTimeOffset? ClosedAt { get; set; }
    public Guid? ClosedByUserId { get; set; }

    // Пессимистичная блокировка: один акт в один момент времени редактирует один кладовщик.
    public Guid? LockedByUserId { get; set; }
    public DateTimeOffset? LockedUntil { get; set; }

    public List<Box> Boxes { get; set; } = [];
    public List<DiscrepancyReport> Discrepancies { get; set; } = [];

    public bool IsLocked(DateTimeOffset now) => LockedUntil.HasValue && LockedUntil > now;

    /// <summary>Расчётный средний вес места. Оценка, а не измерение — использовать только для справки.</summary>
    public decimal? AverageBoxWeightKg =>
        TotalWeightKg.HasValue && ActualBoxCount is > 0
            ? Math.Round(TotalWeightKg.Value / ActualBoxCount.Value, 3)
            : null;
}
