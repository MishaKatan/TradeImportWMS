using ImportTrade.Wms.Api.Common;
using ImportTrade.Wms.Api.Data;
using ImportTrade.Wms.Api.Domain.Entities;
using ImportTrade.Wms.Api.Domain.Enums;
using ImportTrade.Wms.Api.Dtos;
using ImportTrade.Wms.Api.Integration;
using ImportTrade.Wms.Api.Repositories;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace ImportTrade.Wms.Api.Services;

public class WarehouseOptions
{
    /// <summary>Требовать открывать акты строго по порядку внутри заявки.</summary>
    public bool EnforceSequentialDeliveries { get; set; } = true;
    public int DeliveryLockMinutes { get; set; } = 30;

    /// <summary>
    /// Допустимое отклонение фактического веса машины от планового, в процентах.
    /// Согласовано с заказчиком: до 2% — норма, больше — сообщаем в ERP.
    /// Груз принимается на склад в любом случае, отказа в приёмке по весу нет.
    /// </summary>
    public decimal WeightTolerancePercent { get; set; } = 2m;
}

public interface IDeliveryService
{
    Task<List<DeliveryListItemDto>> ListOpenAsync(CancellationToken ct = default);
    Task<DeliveryDetailDto> GetAsync(Guid id, CancellationToken ct = default);
    Task<Guid> CreateAsync(CreateDeliveryRequest req, CancellationToken ct = default);
    Task OpenForWorkAsync(Guid id, CancellationToken ct = default);
    Task ReleaseAsync(Guid id, CancellationToken ct = default);
    Task CloseReceivingAsync(Guid id, CloseReceivingRequest req, CancellationToken ct = default);
}

public class DeliveryService(
    WmsDbContext db,
    IDeliveryRepository deliveries,
    IOrderRepository orders,
    ICurrentUser currentUser,
    IErpGateway erp,
    IOptions<WarehouseOptions> options) : IDeliveryService
{
    private readonly WarehouseOptions _opt = options.Value;

    public async Task<List<DeliveryListItemDto>> ListOpenAsync(CancellationToken ct = default)
    {
        var list = await deliveries.ListOpenAsync(ct);
        var lockedBy = list.Where(d => d.LockedByUserId.HasValue).Select(d => d.LockedByUserId!.Value).Distinct().ToList();
        var logins = await db.Users.Where(u => lockedBy.Contains(u.Id))
            .ToDictionaryAsync(u => u.Id, u => u.Login, ct);

        var now = DateTimeOffset.UtcNow;
        return list.Select(d => new DeliveryListItemDto(
            d.Id, d.ActNumber, d.Order.ClientName, d.Status.ToString(),
            d.PlannedBoxCount, d.ActualBoxCount, d.ArrivedAt,
            d.IsLocked(now),
            d.LockedByUserId.HasValue && logins.TryGetValue(d.LockedByUserId.Value, out var l) ? l : null
        )).ToList();
    }

    public async Task<DeliveryDetailDto> GetAsync(Guid id, CancellationToken ct = default)
    {
        var d = await deliveries.GetWithBoxesAsync(id, ct) ?? throw AppException.NotFound("Поставка");
        var now = DateTimeOffset.UtcNow;

        return new DeliveryDetailDto(
            d.Id, d.OrderId, d.ActNumber, d.Order.ClientName, d.Status.ToString(),
            d.SequenceNumber, d.VehicleNumber, d.DriverName, d.ArrivedAt,
            d.PlannedBoxCount, d.ActualBoxCount, d.TotalWeightKg, d.AverageBoxWeightKg,
            d.ClosedAt, d.IsLocked(now), d.LockedByUserId,
            d.Order.Lines.Select(Mapping.ToDto).ToList(),
            d.Boxes.OrderBy(x => x.CreatedAt).Select(Mapping.ToListItem).ToList());
    }

    public async Task<Guid> CreateAsync(CreateDeliveryRequest req, CancellationToken ct = default)
    {
        var order = await orders.GetWithLinesAsync(req.OrderId, ct) ?? throw AppException.NotFound("Заявка");

        var seq = await deliveries.NextSequenceNumberAsync(order.Id, ct);
        var delivery = new Delivery
        {
            OrderId = order.Id,
            SequenceNumber = seq,
            ActNumber = $"{order.ErpOrderId}/{seq}",
            PlannedBoxCount = req.PlannedBoxCount > 0 ? req.PlannedBoxCount : order.PlannedBoxCount,
            VehicleNumber = req.VehicleNumber,
            DriverName = req.DriverName,
            Status = DeliveryStatus.AwaitingArrival
        };

        db.Deliveries.Add(delivery);
        order.Status = OrderStatus.InProgress;
        await db.SaveChangesAsync(ct);
        return delivery.Id;
    }

    /// <summary>Взять акт в работу: проверка очерёдности и захват блокировки.</summary>
    public async Task OpenForWorkAsync(Guid id, CancellationToken ct = default)
    {
        var d = await deliveries.GetAsync(id, ct) ?? throw AppException.NotFound("Поставка");
        var now = DateTimeOffset.UtcNow;

        if (d.IsLocked(now) && d.LockedByUserId != currentUser.Id)
            throw AppException.Conflict("delivery_locked", "Акт уже открыт другим сотрудником");

        if (_opt.EnforceSequentialDeliveries)
        {
            var earliest = await deliveries.GetEarliestOpenAsync(d.OrderId, ct);
            if (earliest is not null && earliest.Id != d.Id)
                throw AppException.Conflict("out_of_order",
                    $"Сначала нужно завершить акт {earliest.ActNumber}");
        }

        d.LockedByUserId = currentUser.Id;
        d.LockedUntil = now.AddMinutes(_opt.DeliveryLockMinutes);

        if (d.Status == DeliveryStatus.AwaitingArrival)
        {
            d.Status = DeliveryStatus.Receiving;
            d.ArrivedAt ??= now;
        }

        await db.SaveChangesAsync(ct);
    }

    public async Task ReleaseAsync(Guid id, CancellationToken ct = default)
    {
        var d = await deliveries.GetAsync(id, ct) ?? throw AppException.NotFound("Поставка");
        if (d.LockedByUserId != currentUser.Id && currentUser.Role != UserRole.Admin)
            throw AppException.Forbidden("Акт заблокирован другим сотрудником");

        d.LockedByUserId = null;
        d.LockedUntil = null;
        await db.SaveChangesAsync(ct);
    }

    /// <summary>
    /// Закрытие акта по местам и суммарному весу. После этого водителя можно отпускать.
    /// Здесь же автоматически создаётся акт о несоответствии, если факт разошёлся с планом.
    /// </summary>
    public async Task CloseReceivingAsync(Guid id, CloseReceivingRequest req, CancellationToken ct = default)
    {
        var d = await deliveries.GetWithBoxesAsync(id, ct) ?? throw AppException.NotFound("Поставка");
        EnsureLockedByMe(d);

        if (d.Status is not (DeliveryStatus.Receiving or DeliveryStatus.AwaitingArrival))
            throw AppException.Conflict("invalid_status", $"Акт нельзя закрыть в статусе {d.Status}");

        d.ActualBoxCount = req.ActualBoxCount;
        d.TotalWeightKg = req.TotalWeightKg;
        d.ClosedAt = DateTimeOffset.UtcNow;
        d.ClosedByUserId = currentUser.Id;
        d.Status = DeliveryStatus.Received;

        // Расхождение по количеству мест: груз принимаем, но ERP должна узнать сразу,
        // без порога — в отличие от веса, где до 2% считается погрешностью весов.
        if (req.ActualBoxCount != d.PlannedBoxCount)
        {
            db.DiscrepancyReports.Add(new DiscrepancyReport
            {
                DeliveryId = d.Id,
                Type = DiscrepancyType.BoxCountMismatch,
                PlannedValue = d.PlannedBoxCount,
                ActualValue = req.ActualBoxCount,
                Description = req.Comment ?? "Расхождение по количеству мест выявлено при приёмке",
                ReportedByUserId = currentUser.Id
            });

            await erp.EnqueueAsync(OutboxMessageType.DiscrepancyReported, new
            {
                deliveryId = d.Id,
                actNumber = d.ActNumber,
                type = nameof(DiscrepancyType.BoxCountMismatch),
                plannedBoxCount = d.PlannedBoxCount,
                actualBoxCount = req.ActualBoxCount,
                comment = req.Comment,
                accepted = true
            }, ct);
        }

        await ReportWeightDeviationIfNeededAsync(d, req.TotalWeightKg, ct);

        // Создаём карточки коробок под фактическое количество мест.
        // Коды маркировки присваиваются позже, при наклейке этикеток.
        var missing = req.ActualBoxCount - d.Boxes.Count;
        for (var i = 0; i < missing; i++)
            db.Boxes.Add(new Box { DeliveryId = d.Id, Status = BoxStatus.Received });

        await erp.EnqueueAsync(OutboxMessageType.DeliveryReceived, new
        {
            deliveryId = d.Id,
            actNumber = d.ActNumber,
            plannedBoxCount = d.PlannedBoxCount,
            actualBoxCount = req.ActualBoxCount,
            totalWeightKg = req.TotalWeightKg,
            closedAt = d.ClosedAt
        }, ct);

        await db.SaveChangesAsync(ct);
    }

    /// <summary>
    /// Сверка фактического веса машины с плановым. Плановый вес берётся из заявки:
    /// клиент указывает вес брутто одной коробки по каждой позиции.
    ///
    /// Груз принимается на склад в любом случае — отказа в приёмке по весу нет.
    /// При отклонении сверх допуска составляется акт о несоответствии и уходит сообщение в ERP:
    /// решение по расхождению принимает та сторона, а не склад.
    ///
    /// Акт может покрывать только часть мест заявки, а состав конкретной машины до маркировки
    /// неизвестен, поэтому плановый вес пересчитывается пропорционально количеству мест.
    /// Для акта на всю заявку это точное значение, для частичного — оценка.
    /// </summary>
    private async Task ReportWeightDeviationIfNeededAsync(Delivery d, decimal actualWeightKg, CancellationToken ct)
    {
        var orderWeight = d.Order.PlannedGrossWeightKg;
        var orderBoxes = d.Order.PlannedBoxCount;

        // Вес коробки заполнен не всегда: без него сверять не с чем.
        if (orderWeight is null or 0 || orderBoxes <= 0 || d.PlannedBoxCount <= 0) return;

        var expected = orderWeight.Value / orderBoxes * d.PlannedBoxCount;
        if (expected <= 0) return;

        var deviationPercent = Math.Abs(actualWeightKg - expected) / expected * 100m;
        if (deviationPercent <= _opt.WeightTolerancePercent) return;

        var isPartial = d.PlannedBoxCount != orderBoxes;
        var plannedRounded = Math.Round(expected, 3);
        var deviationRounded = Math.Round(deviationPercent, 2);

        db.DiscrepancyReports.Add(new DiscrepancyReport
        {
            DeliveryId = d.Id,
            Type = DiscrepancyType.WeightMismatch,
            Description =
                $"Расхождение по весу: план {plannedRounded} кг, факт {actualWeightKg} кг, " +
                $"отклонение {deviationRounded}% при допуске {_opt.WeightTolerancePercent}%. " +
                "Груз принят на склад, расхождение передано в ERP." +
                (isPartial ? " Плановый вес рассчитан пропорционально количеству мест в акте." : string.Empty),
            ReportedByUserId = currentUser.Id
        });

        await erp.EnqueueAsync(OutboxMessageType.DiscrepancyReported, new
        {
            deliveryId = d.Id,
            actNumber = d.ActNumber,
            type = nameof(DiscrepancyType.WeightMismatch),
            plannedWeightKg = plannedRounded,
            actualWeightKg,
            deviationPercent = deviationRounded,
            tolerancePercent = _opt.WeightTolerancePercent,
            // Для частичного акта плановый вес — оценка по доле мест, а не точное значение.
            plannedWeightIsEstimate = isPartial,
            accepted = true
        }, ct);
    }

    private void EnsureLockedByMe(Delivery d)
    {
        var now = DateTimeOffset.UtcNow;
        if (!d.IsLocked(now) || d.LockedByUserId != currentUser.Id)
            throw AppException.Conflict("not_locked", "Сначала возьмите акт в работу");
    }
}
