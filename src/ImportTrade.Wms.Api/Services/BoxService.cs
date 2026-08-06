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
    Task<BoxDetailDto> GetByMarkingCodeAsync(string code, bool resolvePool = false, CancellationToken ct = default);
    Task<List<BoxListItemDto>> ListAsync(BoxFilter filter, CancellationToken ct = default);
    Task RemoveFromPoolAsync(Guid boxId, CancellationToken ct = default);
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
    /// <summary>Верхняя граница выдачи списка: экран всё равно столько не покажет.</summary>
    private const int MaxPageSize = 500;

    public async Task<BoxDetailDto> GetAsync(Guid id, CancellationToken ct = default)
    {
        var box = await boxes.GetFullAsync(id, ct) ?? throw AppException.NotFound("Коробка");
        return await MapAsync(box, ct);
    }

    /// <summary>
    /// Поиск коробки по отсканированному коду.
    /// <paramref name="resolvePool"/> — вернуть пул, если отсканирован код вложенной коробки:
    /// при погрузке едет пул целиком, а на коробке внутри остался её собственный код.
    /// </summary>
    public async Task<BoxDetailDto> GetByMarkingCodeAsync(string code, bool resolvePool = false, CancellationToken ct = default)
    {
        var box = await boxes.GetByMarkingCodeAsync(code, ct)
                  ?? throw AppException.NotFound($"Коробка с кодом {code}");

        if (resolvePool && box.ParentBoxId.HasValue)
            box = await boxes.GetFullAsync(box.ParentBoxId.Value, ct) ?? box;

        return await MapAsync(box, ct);
    }

    /// <summary>
    /// Список коробок с фильтрами — основа рабочих экранов: задание упаковщику
    /// (статус AwaitingPackaging), задание погрузчику (размещённые по поставке),
    /// экран маркировки (коробки акта без кода).
    /// </summary>
    public async Task<List<BoxListItemDto>> ListAsync(BoxFilter filter, CancellationToken ct = default)
    {
        var q = db.Boxes.Include(b => b.OrderLine).AsQueryable();

        if (filter.DeliveryId.HasValue) q = q.Where(b => b.DeliveryId == filter.DeliveryId.Value);
        if (filter.Status.HasValue) q = q.Where(b => b.Status == filter.Status.Value);
        if (filter.Kind.HasValue) q = q.Where(b => b.Kind == filter.Kind.Value);
        if (filter.ParentBoxId.HasValue) q = q.Where(b => b.ParentBoxId == filter.ParentBoxId.Value);
        if (filter.Marked.HasValue)
            q = filter.Marked.Value ? q.Where(b => b.MarkingCode != null) : q.Where(b => b.MarkingCode == null);

        var list = await q
            .OrderBy(b => b.CreatedAt)
            .Take(Math.Clamp(filter.Take, 1, MaxPageSize))
            .ToListAsync(ct);

        return list.Select(Mapping.ToListItem).ToList();
    }

    /// <summary>
    /// Изъятие одной коробки из пула. Пул сохраняется; если внутри не осталось ни одной
    /// коробки, он закрывается — пустой пул отгружать нечем, а собрать в него заново нельзя.
    /// </summary>
    public async Task RemoveFromPoolAsync(Guid boxId, CancellationToken ct = default)
    {
        var box = await db.Boxes.FirstOrDefaultAsync(b => b.Id == boxId, ct)
                  ?? throw AppException.NotFound("Коробка");

        if (box.ParentBoxId is null)
            throw AppException.Conflict("not_pooled", "Коробка не входит в пул");

        var pool = await db.Boxes.Include(p => p.ChildBoxes)
            .FirstAsync(p => p.Id == box.ParentBoxId.Value, ct);

        if (pool.Status is BoxStatus.Loaded or BoxStatus.Shipped)
            throw AppException.Conflict("already_shipped", "Пул уже погружен, изымать коробку нельзя");

        var poolId = pool.Id;
        box.ParentBoxId = null;
        box.Status = RestoreStatusAfterPool(box);
        AddEvent(box.Id, BoxEventType.RemovedFromPool, new { poolId });

        // Изъяли последнюю — пул перестаёт существовать как грузовое место.
        if (pool.ChildBoxes.All(c => c.Id == box.Id))
        {
            pool.Status = BoxStatus.Cancelled;
            AddEvent(poolId, BoxEventType.Cancelled, new { reason = "Из пула изъята последняя коробка" });
        }

        await db.SaveChangesAsync(ct);
    }

    /// <summary>
    /// Статус коробки после выхода из пула: возвращаем то, что было до вложения.
    /// Размещённая на складе остаётся размещённой, обмеренная — обмеренной.
    /// </summary>
    private static BoxStatus RestoreStatusAfterPool(Box box) =>
        box.StorageLocation is not null ? BoxStatus.Placed
        : box.IsMeasured ? BoxStatus.Measured
        : BoxStatus.Received;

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

        box.MarkingCode = code;
        if (box.Status == BoxStatus.Planned) box.Status = BoxStatus.Received;

        db.BoxMarkings.Add(new BoxMarking { BoxId = box.Id, MarkingCode = code, AssignedByUserId = currentUser.Id });
        AddEvent(box.Id, BoxEventType.MarkingAssigned, new { code });

        await db.SaveChangesAsync(ct);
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
            child.Status = RestoreStatusAfterPool(child);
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
