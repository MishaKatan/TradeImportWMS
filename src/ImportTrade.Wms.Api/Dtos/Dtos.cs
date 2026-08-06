using System.ComponentModel.DataAnnotations;
using ImportTrade.Wms.Api.Domain.Enums;

namespace ImportTrade.Wms.Api.Dtos;

// ---------- Аутентификация ----------
public record LoginRequest([Required] string Login, [Required] string Password);
public record LoginResponse(string AccessToken, DateTimeOffset ExpiresAt, Guid UserId, string FullName, string Role);
public record CreateUserRequest([Required] string Login, [Required] string Password, [Required] string FullName, UserRole Role);
public record ResetPasswordRequest([Required] string NewPassword);
public record UserDto(Guid Id, string Login, string FullName, string Role, bool IsActive);

// ---------- Приём заявки из ERP ----------
// Состав полей повторяет выгрузку клиента, см. docs/erp-order-contract.md.
// Единицы измерения зашиты в имена полей: в исходной таблице они нигде не подписаны.
// Количества и признаки объявлены nullable намеренно: у int и bool нет состояния
// «не прислали», и забытое поле молча превращалось бы в 0 или false. С [Required]
// отсутствие поля даёт понятный 400 с именем поля вместо тихой порчи данных.
// Длины совпадают с ограничениями базы: без них превышение падало на уровне СУБД с 500.
public record ErpOrderLineDto(
    [StringLength(100)] string? ErpLineId,
    [Required][StringLength(100)] string FactoryArticle,
    [StringLength(200)] string? ShippingMark,
    [Required][StringLength(500)] string ProductName,
    [StringLength(500)] string? ProductNameRu,
    [StringLength(1000)] string? PhotoUrl,
    [Required][Range(1, 100000)] int? CartonCount,
    [Required][Range(1, 1000000)] int? UnitsPerCarton,
    [Range(0.01, 10000)] decimal? CartonLengthCm,
    [Range(0.01, 10000)] decimal? CartonWidthCm,
    [Range(0.01, 10000)] decimal? CartonHeightCm,
    [Range(0.001, 100000)] decimal? CartonGrossWeightKg,
    [StringLength(200)] string? Material,
    [StringLength(1000)] string? SpecialNote,
    [StringLength(20)] string? TnVedCode,
    [Required] bool? RequiresChestnyZnak,
    [Required] bool? RequiresExtraPackaging);

public record ErpOrderWebhookRequest(
    [Required][StringLength(100)] string ErpOrderId,
    [Required][StringLength(300)] string ClientName,
    DateOnly? ShipmentDate,
    [StringLength(200)] string? OriginCity,
    [Required] List<ErpOrderLineDto> Lines);

// ---------- Поставки (акты) ----------
public record DeliveryListItemDto(
    Guid Id, string ActNumber, string ClientName, string Status,
    int PlannedBoxCount, int? ActualBoxCount, DateTimeOffset? ArrivedAt,
    bool IsLocked, string? LockedByLogin);

public record DeliveryDetailDto(
    Guid Id, Guid OrderId, string ActNumber, string ClientName, string Status,
    int SequenceNumber, string? VehicleNumber, string? DriverName, DateTimeOffset? ArrivedAt,
    int PlannedBoxCount, int? ActualBoxCount, decimal? TotalWeightKg, decimal? AverageBoxWeightKg,
    DateTimeOffset? ClosedAt, bool IsLocked, Guid? LockedByUserId,
    List<OrderLineDto> PlannedLines, List<BoxListItemDto> Boxes);

/// <summary>
/// Плановая позиция заявки. Производные величины (объём коробки, объём и вес по позиции)
/// считаются на лету и в базе не хранятся.
/// </summary>
public record OrderLineDto(
    Guid Id, string FactoryArticle, string? ShippingMark,
    string ProductName, string? ProductNameRu, string? PhotoUrl,
    int CartonCount, int UnitsPerCarton, int PlannedTotalUnits,
    decimal? CartonLengthCm, decimal? CartonWidthCm, decimal? CartonHeightCm,
    decimal? CartonVolumeM3, decimal? PlannedTotalVolumeM3,
    decimal? CartonGrossWeightKg, decimal? PlannedGrossWeightKg,
    string? Material, string? SpecialNote,
    string? TnVedCode, bool RequiresChestnyZnak, bool RequiresExtraPackaging);

public record CreateDeliveryRequest([Required] Guid OrderId, int PlannedBoxCount, string? VehicleNumber, string? DriverName);

/// <summary>Закрытие акта: фактические места и суммарный вес. После этого водителя можно отпускать.</summary>
public record CloseReceivingRequest(
    [Range(0, 100000)] int ActualBoxCount,
    [Range(0, 1000000)] decimal TotalWeightKg,
    string? Comment);

// ---------- Коробки ----------
public record BoxListItemDto(
    Guid Id, string? MarkingCode, string Status, string Kind,
    decimal? LengthCm, decimal? WidthCm, decimal? HeightCm, decimal? VolumeM3,
    string? StorageLocation, Guid? ParentBoxId,
    Guid? OrderLineId, string? FactoryArticle);

public record BoxDetailDto(
    Guid Id, Guid DeliveryId, string ActNumber, string? MarkingCode, string Status, string Kind,
    decimal? LengthCm, decimal? WidthCm, decimal? HeightCm, decimal? VolumeM3,
    decimal? EstimatedWeightKg, decimal? ActualWeightKg,
    string? StorageLocation, Guid? ParentBoxId, List<Guid> ChildBoxIds,
    List<OrderLineDto> PlannedLines, List<BoxEventDto> Events);

public record BoxEventDto(long Id, string Type, string? PayloadJson, Guid UserId, DateTimeOffset OccurredAt);

/// <summary>
/// Фильтры списка коробок. Все поля необязательны и складываются по «и».
/// <paramref name="Marked"/>: true — только с присвоенным кодом, false — только без кода.
/// </summary>
public record BoxFilter(
    Guid? DeliveryId = null,
    BoxStatus? Status = null,
    BoxKind? Kind = null,
    bool? Marked = null,
    Guid? ParentBoxId = null,
    int Take = 200);

/// <summary>
/// Наклейка этикетки. Товар в коробке здесь не указывается: кладовщик его не знает —
/// коробки приходят закрытыми, содержимое определяет досмотрщик при вскрытии.
/// </summary>
public record AssignMarkingRequest([Required] string MarkingCode);
public record ReissueMarkingRequest([Required] string NewMarkingCode, [Required] string Reason);
public record SetDimensionsRequest(
    [Range(0.1, 10000)] decimal LengthCm,
    [Range(0.1, 10000)] decimal WidthCm,
    [Range(0.1, 10000)] decimal HeightCm);

public record CreatePoolRequest([Required] List<Guid> BoxIds, [Required] string PoolMarkingCode);

// ---------- Досмотр ----------
public record StartInspectionRequest([Required] string MarkingCode);

/// <summary>
/// Определение товара в коробке. Досмотрщик вскрыл коробку и указывает, какая позиция заявки
/// внутри. До этого в досмотре перечислены все позиции заявки как кандидаты.
/// </summary>
public record IdentifyBoxContentRequest([Required] Guid OrderLineId);

public record InspectionDto(
    Guid Id, Guid BoxId, string? MarkingCode, string Status,
    bool ExtraPackagingRequired, bool ExtraPackagingAcknowledged,
    DateTimeOffset StartedAt, DateTimeOffset? CompletedAt,
    List<InspectionItemDto> Items);

public record InspectionItemDto(
    Guid Id, Guid OrderLineId, string ProductName, string? PhotoUrl,
    int PlannedQuantity, int? ActualQuantity, bool IsApproved,
    bool ChestnyZnakRequired, bool ChestnyZnakApplied, string? Comment,
    bool HasDiscrepancy, List<Guid> PhotoIds);

public record ApproveItemRequest([Range(0, 1000000)] int ActualQuantity, string? Comment);
public record ApplyChestnyZnakRequest(bool Applied);

// ---------- Расхождения ----------
public record ReportDiscrepancyRequest(
    DiscrepancyType Type,
    Guid? BoxId,
    Guid? InspectionItemId,
    int? PlannedValue,
    int? ActualValue,
    [Required] string Description);

public record DiscrepancyDto(
    Guid Id, Guid DeliveryId, Guid? BoxId, string Type, string Status,
    int? PlannedValue, int? ActualValue, string Description,
    Guid ReportedByUserId, DateTimeOffset ReportedAt, List<Guid> PhotoIds);

// ---------- Отгрузка ----------
public record CreateShipmentRequest(string? VehicleNumber, string? DriverName);
public record LoadBoxRequest([Required] string MarkingCode);
public record SealShipmentRequest([Required] string SealNumber);

public record ShipmentDto(
    Guid Id, string ShipmentNumber, string Status, string? VehicleNumber,
    string? DriverName, string? SealNumber, DateTimeOffset? SealedAt, DateTimeOffset? DepartedAt,
    List<BoxListItemDto> Boxes, List<Guid> PhotoIds);

// ---------- Фото ----------
public record PhotoDto(Guid Id, string Kind, string OriginalFileName, long SizeBytes, DateTimeOffset UploadedAt);
