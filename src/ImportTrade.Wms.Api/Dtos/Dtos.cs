using System.ComponentModel.DataAnnotations;
using ImportTrade.Wms.Api.Domain.Enums;

namespace ImportTrade.Wms.Api.Dtos;

// ---------- Аутентификация ----------
public record LoginRequest([Required] string Login, [Required] string Password);
public record LoginResponse(string AccessToken, DateTimeOffset ExpiresAt, Guid UserId, string FullName, string Role);
public record CreateUserRequest([Required] string Login, [Required] string Password, [Required] string FullName, UserRole Role);
public record UserDto(Guid Id, string Login, string FullName, string Role, bool IsActive);

// ---------- Приём заявки из ERP ----------
public record ErpOrderLineDto(
    string? ErpLineId,
    [Required] string ProductName,
    string? PhotoUrl,
    [Range(0, 100000)] int PlannedBoxCount,
    [Range(0, 1000000)] int UnitsPerBox,
    string? TnVedCode,
    bool RequiresChestnyZnak,
    bool RequiresExtraPackaging);

public record ErpOrderWebhookRequest(
    [Required] string ErpOrderId,
    [Required] string ClientName,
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

public record OrderLineDto(
    Guid Id, string ProductName, string? PhotoUrl, int PlannedBoxCount, int UnitsPerBox,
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
    string? StorageLocation, Guid? ParentBoxId);

public record BoxDetailDto(
    Guid Id, Guid DeliveryId, string ActNumber, string? MarkingCode, string Status, string Kind,
    decimal? LengthCm, decimal? WidthCm, decimal? HeightCm, decimal? VolumeM3,
    decimal? EstimatedWeightKg, decimal? ActualWeightKg,
    string? StorageLocation, Guid? ParentBoxId, List<Guid> ChildBoxIds,
    List<OrderLineDto> PlannedLines, List<BoxEventDto> Events);

public record BoxEventDto(long Id, string Type, string? PayloadJson, Guid UserId, DateTimeOffset OccurredAt);

public record AssignMarkingRequest([Required] string MarkingCode);
public record ReissueMarkingRequest([Required] string NewMarkingCode, [Required] string Reason);
public record SetDimensionsRequest(
    [Range(0.1, 10000)] decimal LengthCm,
    [Range(0.1, 10000)] decimal WidthCm,
    [Range(0.1, 10000)] decimal HeightCm);

public record CreatePoolRequest([Required] List<Guid> BoxIds, [Required] string PoolMarkingCode);

// ---------- Досмотр ----------
public record StartInspectionRequest([Required] string MarkingCode);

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
