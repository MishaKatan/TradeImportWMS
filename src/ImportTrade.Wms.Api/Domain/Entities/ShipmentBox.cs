namespace ImportTrade.Wms.Api.Domain.Entities;

public class ShipmentBox
{
    public Guid ShipmentId { get; set; }
    public Shipment Shipment { get; set; } = null!;

    public Guid BoxId { get; set; }
    public Box Box { get; set; } = null!;

    public DateTimeOffset LoadedAt { get; set; } = DateTimeOffset.UtcNow;
    public Guid LoadedByUserId { get; set; }
}
