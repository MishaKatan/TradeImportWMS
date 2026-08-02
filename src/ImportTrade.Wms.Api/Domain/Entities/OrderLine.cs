namespace ImportTrade.Wms.Api.Domain.Entities;

/// <summary>
/// Строка заявки — товарная позиция из таблицы клиента.
/// Состав полей соответствует реальной выгрузке из ERP (см. docs/erp-order-contract.md):
/// одна строка = один заводской артикул, разложенный по CartonCount одинаковым коробкам.
/// Сборных коробок с несколькими артикулами формат не предусматривает.
/// </summary>
public class OrderLine
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid OrderId { get; set; }
    public Order Order { get; set; } = null!;

    /// <summary>Идентификатор строки на стороне ERP, если он есть. Нужен для сопоставления при повторной выгрузке.</summary>
    public string? ErpLineId { get; set; }

    /// <summary>
    /// Заводской артикул (出厂货号). Заполнен во всех строках выгрузки и служит ключом позиции,
    /// когда ERP не присылает собственный ErpLineId.
    /// </summary>
    public string FactoryArticle { get; set; } = null!;

    /// <summary>
    /// Отгрузочная маркировка (唛头), например ALINA-6-80. Заполнена не везде,
    /// поэтому ключом позиции служить не может.
    /// </summary>
    public string? ShippingMark { get; set; }

    /// <summary>Наименование товара как в выгрузке — на китайском (样品名称).</summary>
    public string ProductName { get; set; } = null!;

    /// <summary>
    /// Наименование на русском. На складе в Китае работают с китайским,
    /// но в актах и претензиях нужен русский.
    /// ВОПРОС ОТКРЫТ: переводит ли ERP, или поле останется пустым.
    /// </summary>
    public string? ProductNameRu { get; set; }

    /// <summary>Адрес фотографии товара в ERP. Мы его не скачиваем, а показываем как ссылку.</summary>
    public string? PhotoUrl { get; set; }

    /// <summary>Количество коробок по позиции (箱数).</summary>
    public int CartonCount { get; set; }

    /// <summary>Плановое количество штук в одной коробке (外箱装量). Именно это число досмотрщик сверяет с фактом.</summary>
    public int UnitsPerCarton { get; set; }

    // Плановые габариты коробки в сантиметрах (箱规 长/宽/高). Заявлены клиентом до приёмки.
    // Фактические габариты кладовщик измеряет отдельно, они хранятся в Box.
    public decimal? CartonLengthCm { get; set; }
    public decimal? CartonWidthCm { get; set; }
    public decimal? CartonHeightCm { get; set; }

    /// <summary>Плановый вес брутто одной коробки в килограммах (外箱毛重). Заявляет клиент.</summary>
    public decimal? CartonGrossWeightKg { get; set; }

    /// <summary>Материал изделия (材质).</summary>
    public string? Material { get; set; }

    /// <summary>
    /// Особые отметки из выгрузки (注意事项). В разобранной заявке заполнена одна строка значением «M».
    /// ВОПРОС ОТКРЫТ: какой набор значений бывает и что они означают.
    /// </summary>
    public string? SpecialNote { get; set; }

    public string? TnVedCode { get; set; }

    /// <summary>Требуется ли нанесение кода Честного знака. Источник — ERP.</summary>
    public bool RequiresChestnyZnak { get; set; }

    /// <summary>
    /// Требуется ли дополнительная упаковка. Источник — ERP.
    /// ВОПРОС ОТКРЫТ: заказчик связывает это с ТН ВЭД, что не соответствует обычной практике
    /// (ТН ВЭД определяет пошлины и маркировку, а не хрупкость). Правило нужно уточнить.
    /// </summary>
    public bool RequiresExtraPackaging { get; set; }

    // ---- Производные величины ----
    // В выгрузке клиента им соответствуют колонки 外箱体积, 总体积 и 总毛重.
    // В базе не хранятся: при правке габаритов или веса они разъедутся с исходными полями.

    public int PlannedTotalUnits => CartonCount * UnitsPerCarton;

    /// <summary>
    /// Плановый объём одной коробки (外箱体积 = 长 × 宽 × 高 / 1 000 000).
    /// Округление до литра: сотых не хватило бы — коробка 20×20×20 дала бы нулевой объём.
    /// </summary>
    public decimal? CartonVolumeM3 =>
        CartonLengthCm.HasValue && CartonWidthCm.HasValue && CartonHeightCm.HasValue
            ? Math.Round(CartonLengthCm.Value * CartonWidthCm.Value * CartonHeightCm.Value / 1_000_000m, 3)
            : null;

    /// <summary>Плановый объём по позиции (总体积 = 箱数 × 外箱体积).</summary>
    public decimal? PlannedTotalVolumeM3 => CartonVolumeM3 * CartonCount;

    /// <summary>Плановый вес брутто по позиции (总毛重 = 箱数 × 外箱毛重).</summary>
    public decimal? PlannedGrossWeightKg => CartonGrossWeightKg * CartonCount;
}
