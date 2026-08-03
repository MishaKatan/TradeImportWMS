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

public interface IBoxService
{
    Task<BoxDetailDto> GetAsync(Guid id, CancellationToken ct = default);
    Task<BoxDetailDto> GetByMarkingCodeAsync(string code, CancellationToken ct = default);
    Task AssignMarkingAsync(Guid boxId, AssignMarkingRequest req, CancellationToken ct = default);
    Task ReissueMarkingAsync(Guid boxId, ReissueMarkingRequest req, CancellationToken ct = default);
    Task SetDimensionsAsync(Guid boxId, SetDimensionsRequest req, CancellationToken ct = default);
    Task<Guid> CreatePoolAsync(CreatePoolRequest req, CancellationToken ct = default);
    Task DissolvePoolAsync(Guid poolId, CancellationToken ct = default);
    Task RequestStorageLocationAsync(Guid boxId, CancellationToken ct = default);
    Task SendToPackagingAsync(Guid boxId, CancellationToken ct = default);
    Task CompletePackagingAsync(Guid boxId, CancellationToken ct = default);
}

public class BoxService(
    WmsDbContext db,
    IBoxRepository boxes,
    ICurrentUser currentUser,
    IErpGateway erp,
    IMarkingCodeValidator markingValidator) : IBoxService
{
    public async Task<BoxDetailDto> GetAsync(Guid id, CancellationToken ct = default)
    {
        var box = await boxes.GetFullAsync(id, ct) ?? throw AppException.NotFound("Коробка");
        return await MapAsync(box, ct);
    }

    public async Task<BoxDetailDto> GetByMarkingCodeAsync(string code, CancellationToken ct = default)
    {
        var box = await boxes.GetByMarkingCodeAsync(code, ct)
                  ?? throw AppException.NotFound($"Коробка с кодом {code}");
        return await MapAsync(box, ct);
    }

    /// <summary>Наклейка этикетки: присвоение коробке кода из внешней системы маркировки.</summary>
    public async Task AssignMarkingAsync(Guid boxId, AssignMarkingRequest req, CancellationToken ct = default)
    {
        var code = req.MarkingCode.Trim();
        if (!markingValidator.IsWellFormed(code))
            throw AppException.Validation("Код маркировки имеет недопустимый формат");

        var box = await boxes.GetAsync(boxId, ct) ?? throw AppException.NotFound("Коробка");

        if (box.MarkingCode is not null)
            throw AppException.Conflict("already_marked",
                "У коробки уже есть код. Для замены используйте перевыпуск.");

        if (await boxes.MarkingCodeExistsAsync(code, ct))
            throw AppException.Conflict("code_taken", "Этот код уже присвоен другой коробке");

        if (req.OrderLineId.HasValue)
            await BindToOrderLineAsync(box, req.OrderLineId.Value, ct);

        box.MarkingCode = code;
        if (box.Status == BoxStatus.Planned) box.Status = BoxStatus.Received;

        db.BoxMarkings.Add(new BoxMarking { BoxId = box.Id, MarkingCode = code, AssignedByUserId = currentUser.Id });
        AddEvent(box.Id, BoxEventType.MarkingAssigned, new { code, orderLineId = req.OrderLineId });

        await db.SaveChangesAsync(ct);
    }

    /// <summary>
    /// Привязка коробки к позиции заявки. В выгрузке клиента одна строка — это один заводской
    /// артикул, разложенный по одинаковым коробкам, поэтому коробка принадлежит ровно одной позиции.
    /// Благодаря привязке досмотрщику показывается одна позиция вместо всего состава заявки.
    /// </summary>
    private async Task BindToOrderLineAsync(Box box, Guid orderLineId, CancellationToken ct)
    {
        var line = await db.OrderLines.FirstOrDefaultAsync(l => l.Id == orderLineId, ct)
                   ?? throw AppException.NotFound("Позиция заявки");

        var orderId = await db.Deliveries
            .Where(d => d.Id == box.DeliveryId)
            .Select(d => d.OrderId)
            .FirstAsync(ct);

        if (line.OrderId != orderId)
            throw AppException.Conflict("line_from_other_order",
                "Позиция относится к другой заявке");

        // Коробок по позиции не может быть больше, чем заявил клиент.
        // Считаем по всей заявке: позиция может приехать несколькими машинами.
        var alreadyBound = await db.Boxes.CountAsync(b => b.OrderLineId == orderLineId && b.Id != box.Id, ct);
        if (alreadyBound >= line.CartonCount)
            throw AppException.Conflict("line_boxes_exceeded",
                $"По позиции {line.FactoryArticle} уже промаркировано {alreadyBound} коробок из {line.CartonCount} заявленных");

        box.OrderLineId = orderLineId;
    }

    /// <summary>
    /// Перевыпуск QR. Коробка остаётся той же сущностью: габариты, история и досмотр сохраняются,
    /// меняется только действующая этикетка. Старый код уходит в историю с указанием причины.
    /// </summary>
    public async Task ReissueMarkingAsync(Guid boxId, ReissueMarkingRequest req, CancellationToken ct = default)
    {
        var code = req.NewMarkingCode.Trim();
        if (!markingValidator.IsWellFormed(code))
            throw AppException.Validation("Код маркировки имеет недопустимый формат");

        if (string.IsNullOrWhiteSpace(req.Reason))
            throw AppException.Validation("Причина перевыпуска обязательна");

        var box = await db.Boxes.Include(b => b.Markings).FirstOrDefaultAsync(b => b.Id == boxId, ct)
                  ?? throw AppException.NotFound("Коробка");

        if (await boxes.MarkingCodeExistsAsync(code, ct))
            throw AppException.Conflict("code_taken", "Этот код уже присвоен другой коробке");

        var active = box.Markings.FirstOrDefault(m => m.IsActive);
        if (active is not null)
        {
            active.RevokedAt = DateTimeOffset.UtcNow;
            active.RevokedByUserId = currentUser.Id;
            active.RevokeReason = req.Reason;
        }

        var oldCode = box.MarkingCode;
        box.MarkingCode = code;
        db.BoxMarkings.Add(new BoxMarking { BoxId = box.Id, MarkingCode = code, AssignedByUserId = currentUser.Id });
        AddEvent(box.Id, BoxEventType.MarkingReissued, new { oldCode, newCode = code, reason = req.Reason });

        await db.SaveChangesAsync(ct);
    }

    /// <summary>Обмер коробки. Выполняется после закрытия акта, сканированием QR.</summary>
    public async Task SetDimensionsAsync(Guid boxId, SetDimensionsRequest req, CancellationToken ct = default)
    {
        var box = await boxes.GetAsync(boxId, ct) ?? throw AppException.NotFound("Коробка");

        if (box.MarkingCode is null)
            throw AppException.Conflict("not_marked", "Сначала присвойте коробке код маркировки");

        box.LengthCm = req.LengthCm;
        box.WidthCm = req.WidthCm;
        box.HeightCm = req.HeightCm;
        if (box.Status is BoxStatus.Received) box.Status = BoxStatus.Measured;

        await AdvanceDeliveryMeasuringStatusAsync(box, ct);

        AddEvent(box.Id, BoxEventType.Measured, new { req.LengthCm, req.WidthCm, req.HeightCm, volumeM3 = box.VolumeM3 });

        await erp.EnqueueAsync(OutboxMessageType.BoxMeasured, new
        {
            boxId = box.Id, markingCode = box.MarkingCode,
            req.LengthCm, req.WidthCm, req.HeightCm, volumeM3 = box.VolumeM3
        }, ct);

        await db.SaveChangesAsync(ct);
    }

    /// <summary>
    /// Объединение коробок в пул. Пул — это коробка с Kind = Pool и собственным кодом.
    /// Дочерние коробки продолжают существовать и сохраняют свою историю, поэтому пул разбираем.
    /// </summary>
    public async Task<Guid> CreatePoolAsync(CreatePoolRequest req, CancellationToken ct = default)
    {
        if (req.BoxIds.Count < 2)
            throw AppException.Validation("В пул нужно объединить не менее двух коробок");

        var code = req.PoolMarkingCode.Trim();
        if (await boxes.MarkingCodeExistsAsync(code, ct))
            throw AppException.Conflict("code_taken", "Этот код уже присвоен другой коробке");

        var children = await db.Boxes.Where(b => req.BoxIds.Contains(b.Id)).ToListAsync(ct);
        if (children.Count != req.BoxIds.Count)
            throw AppException.NotFound("Часть коробок");

        if (children.Select(c => c.DeliveryId).Distinct().Count() > 1)
            throw AppException.Conflict("mixed_deliveries", "Нельзя объединить коробки из разных поставок");

        if (children.Any(c => c.ParentBoxId.HasValue))
            throw AppException.Conflict("already_pooled", "Часть коробок уже входит в пул");

        var pool = new Box
        {
            DeliveryId = children[0].DeliveryId,
            Kind = BoxKind.Pool,
            MarkingCode = code,
            Status = BoxStatus.Received
        };
        db.Boxes.Add(pool);
        db.BoxMarkings.Add(new BoxMarking { BoxId = pool.Id, MarkingCode = code, AssignedByUserId = currentUser.Id });

        foreach (var child in children)
        {
            child.ParentBoxId = pool.Id;
            child.Status = BoxStatus.Pooled;
            AddEvent(child.Id, BoxEventType.AddedToPool, new { poolId = pool.Id, poolCode = code });
        }

        AddEvent(pool.Id, BoxEventType.Created, new { kind = "Pool", childIds = req.BoxIds });

        await db.SaveChangesAsync(ct);
        return pool.Id;
    }

    public async Task DissolvePoolAsync(Guid poolId, CancellationToken ct = default)
    {
        var pool = await db.Boxes.Include(b => b.ChildBoxes).FirstOrDefaultAsync(b => b.Id == poolId, ct)
                   ?? throw AppException.NotFound("Пул");

        if (pool.Kind != BoxKind.Pool)
            throw AppException.Validation("Указанная коробка не является пулом");

        if (pool.Status is BoxStatus.Loaded or BoxStatus.Shipped)
            throw AppException.Conflict("already_shipped", "Пул уже погружен, разобрать нельзя");

        foreach (var child in pool.ChildBoxes)
        {
            child.ParentBoxId = null;
            child.Status = child.IsMeasured ? BoxStatus.Measured : BoxStatus.Received;
            AddEvent(child.Id, BoxEventType.RemovedFromPool, new { poolId });
        }

        pool.Status = BoxStatus.Cancelled;
        await db.SaveChangesAsync(ct);
    }

    /// <summary>Запрос места на складе у ERP и его сохранение.</summary>
    public async Task RequestStorageLocationAsync(Guid boxId, CancellationToken ct = default)
    {
        var box = await boxes.GetAsync(boxId, ct) ?? throw AppException.NotFound("Коробка");
        await AssignStorageLocationAsync(box, ct);
        await db.SaveChangesAsync(ct);
    }

    /// <summary>
    /// Передача коробки упаковщику. Фиксируется отдельно, потому что доп. упаковка —
    /// самостоятельный этап между досмотром и размещением на складе.
    /// </summary>
    public async Task SendToPackagingAsync(Guid boxId, CancellationToken ct = default)
    {
        var box = await boxes.GetAsync(boxId, ct) ?? throw AppException.NotFound("Коробка");

        if (box.Status is BoxStatus.Loaded or BoxStatus.Shipped)
            throw AppException.Conflict("already_shipped", "Коробка уже отгружена");

        if (box.Status == BoxStatus.AwaitingPackaging)
            throw AppException.Conflict("already_in_packaging", "Коробка уже передана упаковщику");

        box.Status = BoxStatus.AwaitingPackaging;
        AddEvent(box.Id, BoxEventType.SentToPackaging, new { });

        await db.SaveChangesAsync(ct);
    }

    /// <summary>
    /// Упаковщик закончил. Место на складе запрашивается здесь же: по процессу оно
    /// запрашивается после доп. упаковки.
    /// </summary>
    public async Task CompletePackagingAsync(Guid boxId, CancellationToken ct = default)
    {
        var box = await boxes.GetAsync(boxId, ct) ?? throw AppException.NotFound("Коробка");

        if (box.Status != BoxStatus.AwaitingPackaging)
            throw AppException.Conflict("not_in_packaging", "Коробка не передавалась упаковщику");

        box.Status = BoxStatus.Packed;
        AddEvent(box.Id, BoxEventType.Packed, new { });

        await AssignStorageLocationAsync(box, ct);
        await db.SaveChangesAsync(ct);
    }

    private async Task AssignStorageLocationAsync(Box box, CancellationToken ct)
    {
        var location = await erp.RequestStorageLocationAsync(box.Id, ct);
        box.StorageLocation = location;
        box.PlacedAt = DateTimeOffset.UtcNow;
        box.Status = BoxStatus.Placed;

        AddEvent(box.Id, BoxEventType.Placed, new { location });
    }

    /// <summary>
    /// Поставка считается обмеренной автоматически, когда обмерена последняя коробка.
    /// Пулы и отменённые коробки в расчёт не идут: у пула свои габариты, а отменённые
    /// места мерить нечего.
    /// </summary>
    private async Task AdvanceDeliveryMeasuringStatusAsync(Box box, CancellationToken ct)
    {
        var delivery = await db.Deliveries.FirstOrDefaultAsync(d => d.Id == box.DeliveryId, ct);
        if (delivery is null) return;

        if (delivery.Status is not (DeliveryStatus.Received or DeliveryStatus.Measuring)) return;

        var pending = await db.Boxes.CountAsync(b =>
            b.DeliveryId == box.DeliveryId &&
            b.Id != box.Id &&
            b.Status != BoxStatus.Cancelled &&
            b.Kind == BoxKind.Single &&
            (b.LengthCm == null || b.WidthCm == null || b.HeightCm == null), ct);

        delivery.Status = pending == 0 ? DeliveryStatus.Measured : DeliveryStatus.Measuring;
    }

    private void AddEvent(Guid boxId, BoxEventType type, object payload) =>
        db.BoxEvents.Add(new BoxEvent
        {
            BoxId = boxId,
            Type = type,
            PayloadJson = JsonSerializer.Serialize(payload),
            UserId = currentUser.Id
        });

    private async Task<BoxDetailDto> MapAsync(Box box, CancellationToken ct)
    {
        var events = await db.BoxEvents.Where(e => e.BoxId == box.Id)
            .OrderByDescending(e => e.OccurredAt).Take(100).ToListAsync(ct);

        // Плановые позиции: либо привязанная строка, либо весь состав заявки,
        // если разбивка по коробкам от клиента не приходит.
        var lines = box.OrderLine is not null
            ? new List<OrderLineDto> { Mapping.ToDto(box.OrderLine) }
            : box.Delivery.Order.Lines.Select(Mapping.ToDto).ToList();

        return new BoxDetailDto(
            box.Id, box.DeliveryId, box.Delivery.ActNumber, box.MarkingCode,
            box.Status.ToString(), box.Kind.ToString(),
            box.LengthCm, box.WidthCm, box.HeightCm, box.VolumeM3,
            box.Delivery.AverageBoxWeightKg, box.ActualWeightKg,
            box.StorageLocation, box.ParentBoxId,
            box.ChildBoxes.Select(c => c.Id).ToList(),
            lines,
            events.Select(e => new BoxEventDto(e.Id, e.Type.ToString(), e.PayloadJson, e.UserId, e.OccurredAt)).ToList());
    }
}
