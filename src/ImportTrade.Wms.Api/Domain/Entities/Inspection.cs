using ImportTrade.Wms.Api.Domain.Enums;

namespace ImportTrade.Wms.Api.Domain.Entities;

/// <summary>Досмотр одной коробки: вскрытие, сверка количества, нанесение Честного знака.</summary>
public class Inspection
{
    public Guid Id { get; set; } = Guid.NewGuid();

    public Guid BoxId { get; set; }
    public Box Box { get; set; } = null!;

    public Guid InspectorUserId { get; set; }

    public InspectionStatus Status { get; set; } = InspectionStatus.InProgress;

    public DateTimeOffset StartedAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset? CompletedAt { get; set; }

    /// <summary>Сообщение о необходимости доп. упаковки показано и подтверждено досмотрщиком.</summary>
    public bool ExtraPackagingRequired { get; set; }
    public bool ExtraPackagingAcknowledged { get; set; }

    public List<InspectionItem> Items { get; set; } = [];
}
