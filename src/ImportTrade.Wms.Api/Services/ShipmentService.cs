using System.Text.Json;
using ImportTrade.Wms.Api.Common;
using ImportTrade.Wms.Api.Data;
using ImportTrade.Wms.Api.Domain.Entities;
using ImportTrade.Wms.Api.Domain.Enums;
using ImportTrade.Wms.Api.Dtos;
using ImportTrade.Wms.Api.Integration;
using ImportTrade.Wms.Api.Repositories;
using Microsoft.EntityFrameworkCore;

namespace ImportTrade.Wms.Api.Services;

public interface IShipmentService
{
    Task<ShipmentDto> CreateAsync(CreateShipmentRequest req, CancellationToken ct = default);
    Task<ShipmentDto> GetAsync(Guid id, CancellationToken ct = default);
    Task<ShipmentDto> LoadBoxAsync(Guid id, LoadBoxRequest req, CancellationToken ct = default);
    Task<ShipmentDto> SealAsync(Guid id, SealShipmentRequest req, CancellationToken ct = default);
    Task<ShipmentDto> DepartAsync(Guid id, CancellationToken ct = default);
}

public class ShipmentService(
    WmsDbContext db,
    IShipmentRepository shipments,
    IBoxRepository boxes,
    ICurrentUser currentUser,
    IErpGateway erp) : IShipmentService
{
    /// <summary>
    /// Создание отгрузки. Нумерация сквозная внутри месяца: SHP-ГГГГММ-NNNN.
    /// Номер вычисляется по максимальному существующему в этом месяце, а не по общему
    /// количеству отгрузок — иначе внутри месяца нумерация не начиналась бы с 0001.
    /// От гонки двух одновременных запросов защищает уникальный индекс: при конфликте
    /// пробуем следующий номер.
    /// </summary>
    public async Task<ShipmentDto> CreateAsync(CreateShipmentRequest req, CancellationToken ct = default)
    {
        var prefix = $"SHP-{DateTimeOffset.UtcNow:yyyyMM}-";

        for (var attempt = 0; ; attempt++)
        {
            var lastNumber = await db.Shipments
                .Where(s => s.ShipmentNumber.StartsWith(prefix))
                .OrderByDescending(s => s.ShipmentNumber)
                .Select(s => s.ShipmentNumber)
                .FirstOrDefaultAsync(ct);

            var seq = lastNumber is null || !int.TryParse(lastNumber[prefix.Length..], out var parsed)
                ? 1
                : parsed + 1;

            var shipment = new Shipment
            {
                ShipmentNumber = $"{prefix}{seq:D4}",
                VehicleNumber = req.VehicleNumber,
                DriverName = req.DriverName,
                CreatedByUserId = currentUser.Id
            };
            db.Shipments.Add(shipment);

            try
            {
                await db.SaveChangesAsync(ct);
                return Mapping.ToDto((await shipments.GetFullAsync(shipment.Id, ct))!);
            }
            catch (DbUpdateException) when (attempt < 4)
            {
                // Номер занял параллельный запрос — освобождаем запись и берём следующий.
                db.Entry(shipment).State = EntityState.Detached;
            }
        }
    }

    public async Task<ShipmentDto> GetAsync(Guid id, CancellationToken ct = default)
    {
        var s = await shipments.GetFullAsync(id, ct) ?? throw AppException.NotFound("Отгрузка");
        return Mapping.ToDto(s);
    }

    /// <summary>Погрузка коробки: сканирование QR при загрузке в машину.</summary>
    public async Task<ShipmentDto> LoadBoxAsync(Guid id, LoadBoxRequest req, CancellationToken ct = default)
    {
        var shipment = await shipments.GetFullAsync(id, ct) ?? throw AppException.NotFound("Отгрузка");

        if (shipment.Status != ShipmentStatus.Loading)
            throw AppException.Conflict("not_loading", "Машина уже опломбирована, погрузка закрыта");

        var box = await boxes.GetByMarkingCodeAsync(req.MarkingCode.Trim(), ct)
                  ?? throw AppException.NotFound($"Коробка с кодом {req.MarkingCode}");

        if (box.ParentBoxId.HasValue)
            throw AppException.Conflict("box_in_pool",
                "Коробка входит в пул. Сканируйте код пула, а не отдельной коробки.");

        if (box.Status is BoxStatus.Loaded or BoxStatus.Shipped)
            throw AppException.Conflict("already_loaded", "Коробка уже погружена");

        if (shipment.Boxes.Any(sb => sb.BoxId == box.Id))
            return Mapping.ToDto(shipment);

        db.ShipmentBoxes.Add(new ShipmentBox
        {
            ShipmentId = shipment.Id,
            BoxId = box.Id,
            LoadedByUserId = currentUser.Id
        });

        box.Status = BoxStatus.Loaded;

        // Дочерние коробки пула уезжают вместе с ним.
        if (box.Kind == BoxKind.Pool)
        {
            var children = await db.Boxes.Where(b => b.ParentBoxId == box.Id).ToListAsync(ct);
            foreach (var child in children) child.Status = BoxStatus.Loaded;
        }

        db.BoxEvents.Add(new BoxEvent
        {
            BoxId = box.Id,
            Type = BoxEventType.Loaded,
            UserId = currentUser.Id,
            PayloadJson = JsonSerializer.Serialize(new { shipmentId = shipment.Id })
        });

        await db.SaveChangesAsync(ct);
        return Mapping.ToDto((await shipments.GetFullAsync(id, ct))!);
    }

    /// <summary>Опломбирование. Номер пломбы обязателен, фото прикладывается отдельным вызовом.</summary>
    public async Task<ShipmentDto> SealAsync(Guid id, SealShipmentRequest req, CancellationToken ct = default)
    {
        var shipment = await shipments.GetFullAsync(id, ct) ?? throw AppException.NotFound("Отгрузка");

        if (shipment.Status != ShipmentStatus.Loading)
            throw AppException.Conflict("not_loading", "Машина уже опломбирована");

        if (shipment.Boxes.Count == 0)
            throw AppException.Conflict("empty_shipment", "В машину не погружено ни одной коробки");

        if (string.IsNullOrWhiteSpace(req.SealNumber))
            throw AppException.Validation("Номер пломбы обязателен");

        shipment.SealNumber = req.SealNumber.Trim();
        shipment.SealedAt = DateTimeOffset.UtcNow;
        shipment.Status = ShipmentStatus.Sealed;

        await db.SaveChangesAsync(ct);
        return Mapping.ToDto((await shipments.GetFullAsync(id, ct))!);
    }

    /// <summary>Отправка машины. Здесь же в ERP уходит сообщение, что товар уехал.</summary>
    public async Task<ShipmentDto> DepartAsync(Guid id, CancellationToken ct = default)
    {
        var shipment = await shipments.GetFullAsync(id, ct) ?? throw AppException.NotFound("Отгрузка");

        if (shipment.Status != ShipmentStatus.Sealed)
            throw AppException.Conflict("not_sealed", "Сначала нужно опломбировать машину");

        var hasSealPhoto = shipment.Photos.Any(p => p.Kind == PhotoKind.Seal);
        if (!hasSealPhoto)
            throw AppException.Conflict("seal_photo_required", "Требуется фотография пломбы");

        shipment.Status = ShipmentStatus.Departed;
        shipment.DepartedAt = DateTimeOffset.UtcNow;

        var boxIds = shipment.Boxes.Select(b => b.BoxId).ToList();
        var allBoxes = await db.Boxes.Where(b => boxIds.Contains(b.Id) || (b.ParentBoxId.HasValue && boxIds.Contains(b.ParentBoxId.Value)))
            .ToListAsync(ct);

        foreach (var box in allBoxes)
        {
            box.Status = BoxStatus.Shipped;
            db.BoxEvents.Add(new BoxEvent
            {
                BoxId = box.Id,
                Type = BoxEventType.Shipped,
                UserId = currentUser.Id,
                PayloadJson = JsonSerializer.Serialize(new { shipmentId = shipment.Id, shipment.SealNumber })
            });
        }

        // Поставки, полностью уехавшие, закрываем.
        var deliveryIds = allBoxes.Select(b => b.DeliveryId).Distinct().ToList();
        var deliveries = await db.Deliveries.Include(d => d.Boxes)
            .Where(d => deliveryIds.Contains(d.Id)).ToListAsync(ct);

        foreach (var d in deliveries.Where(d => d.Boxes.All(b => b.Status is BoxStatus.Shipped or BoxStatus.Cancelled)))
            d.Status = DeliveryStatus.Shipped;

        await erp.EnqueueAsync(OutboxMessageType.ShipmentDeparted, new
        {
            shipmentId = shipment.Id,
            shipment.ShipmentNumber,
            shipment.VehicleNumber,
            shipment.SealNumber,
            departedAt = shipment.DepartedAt,
            boxes = allBoxes.Select(b => new { b.Id, b.MarkingCode, b.DeliveryId })
        }, ct);

        await db.SaveChangesAsync(ct);
        return Mapping.ToDto((await shipments.GetFullAsync(id, ct))!);
    }
}
