namespace ImportTrade.Wms.Api.Domain.Enums;

/// <summary>
/// Роли пользователей. Работа передаётся по цепочке: кладовщик → досмотрщик → упаковщик.
/// Погрузчик на схеме есть, но пока не заведён: не решено, работает он в системе сам
/// или его действия отмечает кладовщик.
/// </summary>
public enum UserRole
{
    Admin = 1,
    Storekeeper = 2,      // Кладовщик: приёмка мест и веса, маркировка, обмер, отгрузка
    Inspector = 3,        // Досмотрщик: вскрытие, сверка, Честный знак, расхождения
    WarehouseManager = 4, // Руководитель склада. Пока только чтение; действия не согласованы.
    Packer = 5            // Упаковщик: доп. упаковка, перевыпуск QR, объединение в пул
}

/// <summary>Статус заявки из ERP. Одна заявка может породить несколько поставок.</summary>
public enum OrderStatus
{
    Received = 1,
    InProgress = 2,
    Completed = 3,
    Cancelled = 4
}

/// <summary>
/// Статус поставки (акта). Одна поставка = одна машина = один акт.
/// Допустимые переходы описаны в docs/domain-model.md и проверяются в DeliveryService.
/// </summary>
public enum DeliveryStatus
{
    AwaitingArrival = 1,  // Ожидается
    Receiving = 2,        // Идёт пересчёт и взвешивание
    Received = 3,         // Акт закрыт: зафиксированы количество мест и суммарный вес
    Measuring = 4,        // Идёт обмер коробок
    Measured = 5,         // Все коробки обмерены
    Inspecting = 6,       // Идёт досмотр
    Inspected = 7,        // Досмотр завершён
    Shipped = 8           // Отгружена
}

public enum BoxKind
{
    Single = 1,  // Обычная коробка
    Pool = 2     // Пул: коробка-контейнер, внутри которой лежат другие коробки
}

public enum BoxStatus
{
    Planned = 1,            // Ожидается по плану, физически ещё не принята
    Received = 2,           // Принята и промаркирована
    Measured = 3,           // Обмерена
    AwaitingInspection = 4,
    UnderInspection = 5,
    Inspected = 6,
    Discrepancy = 7,        // Зафиксировано расхождение, требуется решение
    Pooled = 8,             // Вложена в пул, самостоятельно не перемещается
    Placed = 9,             // Размещена на складе
    Loaded = 10,            // Погружена в машину
    Shipped = 11,
    Cancelled = 12,
    AwaitingPackaging = 13, // Передана упаковщику, ждёт доп. упаковки
    Packed = 14             // Доп. упаковка выполнена, можно запрашивать место
}

public enum InspectionStatus
{
    InProgress = 1,
    Completed = 2,
    CompletedWithDiscrepancy = 3
}

public enum DiscrepancyType
{
    BoxCountMismatch = 1,   // Разошлось количество мест
    QuantityMismatch = 2,   // Разошлось количество штук в коробке
    Damage = 3,             // Повреждение
    UnknownGoods = 4,       // Товар, которого нет в заявке
    WeightMismatch = 5,
    Other = 99
}

public enum DiscrepancyStatus
{
    Open = 1,
    Resolved = 2,
    Rejected = 3
}

public enum PhotoKind
{
    Product = 1,        // Один вид каждого товара при досмотре
    BoxExterior = 2,
    Discrepancy = 3,
    Seal = 4,           // Пломба
    LoadedVehicle = 5
}

public enum ShipmentStatus
{
    Loading = 1,
    Sealed = 2,
    Departed = 3
}

public enum BoxEventType
{
    Created = 1,
    MarkingAssigned = 2,
    MarkingReissued = 3,
    Measured = 4,
    InspectionStarted = 5,
    InspectionCompleted = 6,
    DiscrepancyReported = 7,
    ChestnyZnakApplied = 8,
    AddedToPool = 9,
    RemovedFromPool = 10,
    Placed = 11,
    Loaded = 12,
    Shipped = 13,
    Cancelled = 14,
    SentToPackaging = 15,   // Передана упаковщику
    Packed = 16,            // Упаковщик закончил
    ContentIdentified = 17  // Досмотрщик определил, какой товар внутри
}

public enum OutboxMessageType
{
    DeliveryReceived = 1,
    BoxMeasured = 2,
    InspectionCompleted = 3,
    DiscrepancyReported = 4,
    ShipmentDeparted = 5,
    StorageLocationRequested = 6
}
