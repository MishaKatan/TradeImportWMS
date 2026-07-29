namespace ImportTrade.Wms.Api.Domain.Entities;

/// <summary>
/// Строка заявки — товарная позиция из таблицы клиента.
/// Состав полей минимальный и согласован: название, фото, количество коробок, штук в коробке.
/// ТН ВЭД и признаки маркировки приходят из ERP отдельно и могут быть заполнены позже.
/// </summary>
public class OrderLine
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid OrderId { get; set; }
    public Order Order { get; set; } = null!;

    /// <summary>Идентификатор строки на стороне ERP, если он есть. Нужен для сопоставления при повторной выгрузке.</summary>
    public string? ErpLineId { get; set; }

    public string ProductName { get; set; } = null!;

    /// <summary>Адрес фотографии товара в ERP. Мы его не скачиваем, а показываем как ссылку.</summary>
    public string? PhotoUrl { get; set; }

    public int PlannedBoxCount { get; set; }

    /// <summary>Плановое количество штук в одной коробке. Именно это число досмотрщик сверяет с фактом.</summary>
    public int UnitsPerBox { get; set; }

    public string? TnVedCode { get; set; }

    /// <summary>Требуется ли нанесение кода Честного знака. Источник — ERP.</summary>
    public bool RequiresChestnyZnak { get; set; }

    /// <summary>
    /// Требуется ли дополнительная упаковка. Источник — ERP.
    /// ВОПРОС ОТКРЫТ: заказчик связывает это с ТН ВЭД, что не соответствует обычной практике
    /// (ТН ВЭД определяет пошлины и маркировку, а не хрупкость). Правило нужно уточнить.
    /// </summary>
    public bool RequiresExtraPackaging { get; set; }

    public int PlannedTotalUnits => PlannedBoxCount * UnitsPerBox;
}
