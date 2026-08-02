namespace ImportTrade.Wms.Api.Domain.Entities;

/// <summary>
/// Строка досмотра: одна товарная позиция внутри коробки.
/// Досмотрщик подтверждает каждую строку — отсюда «апрув каждого поля».
/// </summary>
public class InspectionItem
{
    public Guid Id { get; set; } = Guid.NewGuid();

    public Guid InspectionId { get; set; }
    public Inspection Inspection { get; set; } = null!;

    public Guid OrderLineId { get; set; }
    public OrderLine OrderLine { get; set; } = null!;

    /// <summary>Сколько штук должно быть по плану. Копируется из OrderLine.UnitsPerCarton на момент досмотра.</summary>
    public int PlannedQuantity { get; set; }

    /// <summary>Сколько штук фактически. Заполняет досмотрщик.</summary>
    public int? ActualQuantity { get; set; }

    public bool IsApproved { get; set; }
    public DateTimeOffset? ApprovedAt { get; set; }

    public bool ChestnyZnakRequired { get; set; }
    public bool ChestnyZnakApplied { get; set; }
    public DateTimeOffset? ChestnyZnakAppliedAt { get; set; }

    public string? Comment { get; set; }

    public List<Photo> Photos { get; set; } = [];

    public bool HasDiscrepancy => ActualQuantity.HasValue && ActualQuantity.Value != PlannedQuantity;
}
