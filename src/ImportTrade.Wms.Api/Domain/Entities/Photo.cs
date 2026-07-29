using ImportTrade.Wms.Api.Domain.Enums;

namespace ImportTrade.Wms.Api.Domain.Entities;

/// <summary>
/// Фотография. Файл лежит на диске, в базе хранится только относительный путь.
/// Абсолютные пути и URL хранилища не сохраняются, чтобы перенос каталога не ломал ссылки.
/// </summary>
public class Photo
{
    public Guid Id { get; set; } = Guid.NewGuid();

    public PhotoKind Kind { get; set; }

    /// <summary>Путь относительно Storage:PhotoRoot, например 2026/07/ab12....jpg</summary>
    public string RelativePath { get; set; } = null!;

    public string OriginalFileName { get; set; } = null!;
    public string ContentType { get; set; } = null!;
    public long SizeBytes { get; set; }

    public Guid UploadedByUserId { get; set; }
    public DateTimeOffset UploadedAt { get; set; } = DateTimeOffset.UtcNow;

    public Guid? BoxId { get; set; }
    public Box? Box { get; set; }

    public Guid? InspectionItemId { get; set; }
    public InspectionItem? InspectionItem { get; set; }

    public Guid? DiscrepancyReportId { get; set; }
    public DiscrepancyReport? DiscrepancyReport { get; set; }

    public Guid? ShipmentId { get; set; }
    public Shipment? Shipment { get; set; }
}
