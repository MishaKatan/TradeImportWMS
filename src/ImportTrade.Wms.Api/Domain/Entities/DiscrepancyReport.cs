using ImportTrade.Wms.Api.Domain.Enums;

namespace ImportTrade.Wms.Api.Domain.Entities;

/// <summary>
/// Акт о несоответствии. Составляется при расхождении по местам, по количеству штук,
/// при повреждении или при поступлении товара, которого нет в заявке.
/// </summary>
public class DiscrepancyReport
{
    public Guid Id { get; set; } = Guid.NewGuid();

    public Guid DeliveryId { get; set; }
    public Delivery Delivery { get; set; } = null!;

    public Guid? BoxId { get; set; }
    public Box? Box { get; set; }

    public Guid? InspectionItemId { get; set; }
    public InspectionItem? InspectionItem { get; set; }

    public DiscrepancyType Type { get; set; }
    public DiscrepancyStatus Status { get; set; } = DiscrepancyStatus.Open;

    public int? PlannedValue { get; set; }
    public int? ActualValue { get; set; }

    /// <summary>Комментарий обязателен — без него акт не имеет смысла.</summary>
    public string Description { get; set; } = null!;

    public Guid ReportedByUserId { get; set; }
    public DateTimeOffset ReportedAt { get; set; } = DateTimeOffset.UtcNow;

    public Guid? ResolvedByUserId { get; set; }
    public DateTimeOffset? ResolvedAt { get; set; }
    public string? ResolutionComment { get; set; }

    public List<Photo> Photos { get; set; } = [];
}
