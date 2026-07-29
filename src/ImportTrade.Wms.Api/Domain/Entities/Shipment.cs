using ImportTrade.Wms.Api.Domain.Enums;

namespace ImportTrade.Wms.Api.Domain.Entities;

/// <summary>
/// Отгрузка: загрузка машины, опломбирование, отправка.
/// В машину могут попадать коробки из разных поставок, поэтому связь с Box идёт через ShipmentBox.
/// </summary>
public class Shipment
{
    public Guid Id { get; set; } = Guid.NewGuid();

    public string ShipmentNumber { get; set; } = null!;
    public ShipmentStatus Status { get; set; } = ShipmentStatus.Loading;

    public string? VehicleNumber { get; set; }
    public string? DriverName { get; set; }

    /// <summary>Номер пломбы. Обязателен для перехода в статус Sealed.</summary>
    public string? SealNumber { get; set; }
    public DateTimeOffset? SealedAt { get; set; }

    public DateTimeOffset? DepartedAt { get; set; }

    public Guid CreatedByUserId { get; set; }
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;

    public List<ShipmentBox> Boxes { get; set; } = [];
    public List<Photo> Photos { get; set; } = [];
}
