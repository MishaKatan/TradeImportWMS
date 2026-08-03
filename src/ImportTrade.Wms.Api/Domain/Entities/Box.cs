using ImportTrade.Wms.Api.Domain.Enums;

namespace ImportTrade.Wms.Api.Domain.Entities;

/// <summary>
/// Физическая коробка. Пул моделируется той же сущностью с Kind = Pool:
/// у пула есть собственный QR, собственные габариты и он отгружается как единое место,
/// а вложенные коробки продолжают существовать и ссылаются на него через ParentBoxId.
/// Такая схема обратима: пул можно разобрать, не теряя историю дочерних коробок.
/// </summary>
public class Box
{
    public Guid Id { get; set; } = Guid.NewGuid();

    public Guid DeliveryId { get; set; }
    public Delivery Delivery { get; set; } = null!;

    /// <summary>
    /// Плановая товарная позиция. Заполняется, только если известно, что в коробке лежит.
    /// ВОПРОС ОТКРЫТ: сообщает ли клиент состав в разрезе коробок или только общее количество.
    /// </summary>
    public Guid? OrderLineId { get; set; }
    public OrderLine? OrderLine { get; set; }

    public BoxKind Kind { get; set; } = BoxKind.Single;

    public Guid? ParentBoxId { get; set; }
    public Box? ParentBox { get; set; }
    public List<Box> ChildBoxes { get; set; } = [];

    /// <summary>
    /// Действующий код маркировки (значение QR). Генерируется внешней системой маркировки,
    /// мы его только присваиваем и проверяем на уникальность. История — в BoxMarking.
    /// </summary>
    public string? MarkingCode { get; set; }

    public BoxStatus Status { get; set; } = BoxStatus.Planned;

    // Габариты в сантиметрах. Измеряются кладовщиком после закрытия акта.
    public decimal? LengthCm { get; set; }
    public decimal? WidthCm { get; set; }
    public decimal? HeightCm { get; set; }

    /// <summary>
    /// Фактический вес коробки. Сейчас не заполняется: взвешивается только поставка целиком.
    /// Поле оставлено на случай перехода к поштучному взвешиванию — тогда расчётный вес станет ненужен.
    /// </summary>
    public decimal? ActualWeightKg { get; set; }

    /// <summary>Место на складе. Приходит из ERP по запросу.</summary>
    public string? StorageLocation { get; set; }
    public DateTimeOffset? PlacedAt { get; set; }

    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;

    public List<BoxMarking> Markings { get; set; } = [];
    public List<BoxEvent> Events { get; set; } = [];
    public List<Inspection> Inspections { get; set; } = [];
    public List<Photo> Photos { get; set; } = [];

    /// <summary>
    /// Фактический объём по обмеру. Округление до литра — как и плановый объём в
    /// OrderLine.CartonVolumeM3, иначе план и факт по одной и той же коробке расходятся
    /// на разряде округления.
    /// </summary>
    public decimal? VolumeM3 =>
        LengthCm.HasValue && WidthCm.HasValue && HeightCm.HasValue
            ? Math.Round(LengthCm.Value * WidthCm.Value * HeightCm.Value / 1_000_000m, 3)
            : null;

    public bool IsMeasured => LengthCm.HasValue && WidthCm.HasValue && HeightCm.HasValue;
}
