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

public interface IInspectionService
{
    Task<InspectionDto> StartAsync(StartInspectionRequest req, CancellationToken ct = default);
    Task<InspectionDto> GetAsync(Guid inspectionId, CancellationToken ct = default);
    Task<InspectionDto> IdentifyContentAsync(Guid inspectionId, IdentifyBoxContentRequest req, CancellationToken ct = default);
    Task<InspectionDto> ApproveItemAsync(Guid inspectionId, Guid itemId, ApproveItemRequest req, CancellationToken ct = default);
    Task<InspectionDto> ApplyChestnyZnakAsync(Guid inspectionId, Guid itemId, ApplyChestnyZnakRequest req, CancellationToken ct = default);
    Task<InspectionDto> AcknowledgeExtraPackagingAsync(Guid inspectionId, CancellationToken ct = default);
    Task<InspectionDto> CompleteAsync(Guid inspectionId, CancellationToken ct = default);
}

public class InspectionService(
    WmsDbContext db,
    IBoxRepository boxes,
    IInspectionRepository inspections,
    ICurrentUser currentUser,
    IErpGateway erp) : IInspectionService
{
    /// <summary>
    /// Досмотрщик сканирует QR — открывается план по коробке.
    /// Строки плана копируются из заявки: досмотрщик подтверждает каждую.
    /// </summary>
    public async Task<InspectionDto> StartAsync(StartInspectionRequest req, CancellationToken ct = default)
    {
        var box = await boxes.GetByMarkingCodeAsync(req.MarkingCode.Trim(), ct)
                  ?? throw AppException.NotFound($"Коробка с кодом {req.MarkingCode}");

        if (box.Status is BoxStatus.Shipped or BoxStatus.Loaded)
            throw AppException.Conflict("already_shipped", "Коробка уже отгружена");

        var existing = await inspections.GetActiveByBoxAsync(box.Id, ct);
        if (existing is not null)
        {
            existing.Box = box;
            return Mapping.ToDto(existing);
        }

        // Строки плана: привязанная позиция, если она известна, иначе весь состав заявки.
        var plannedLines = box.OrderLine is not null
            ? new List<OrderLine> { box.OrderLine }
            : box.Delivery.Order.Lines.ToList();

        if (plannedLines.Count == 0)
            throw AppException.Conflict("no_plan", "По заявке нет ни одной товарной позиции");

        var inspection = new Inspection
        {
            BoxId = box.Id,
            InspectorUserId = currentUser.Id,
            ExtraPackagingRequired = plannedLines.Any(l => l.RequiresExtraPackaging)
        };

        foreach (var line in plannedLines)
        {
            inspection.Items.Add(new InspectionItem
            {
                OrderLineId = line.Id,
                PlannedQuantity = line.UnitsPerCarton,
                ChestnyZnakRequired = line.RequiresChestnyZnak
            });
        }

        db.Inspections.Add(inspection);
        box.Status = BoxStatus.UnderInspection;

        db.BoxEvents.Add(new BoxEvent
        {
            BoxId = box.Id,
            Type = BoxEventType.InspectionStarted,
            UserId = currentUser.Id,
            PayloadJson = JsonSerializer.Serialize(new { inspectionId = inspection.Id })
        });

        if (box.Delivery.Status == DeliveryStatus.Measured || box.Delivery.Status == DeliveryStatus.Received)
            box.Delivery.Status = DeliveryStatus.Inspecting;

        await db.SaveChangesAsync(ct);

        var full = await inspections.GetFullAsync(inspection.Id, ct);
        return Mapping.ToDto(full!);
    }

    public async Task<InspectionDto> GetAsync(Guid inspectionId, CancellationToken ct = default)
    {
        var ins = await inspections.GetFullAsync(inspectionId, ct) ?? throw AppException.NotFound("Досмотр");
        return Mapping.ToDto(ins);
    }

    /// <summary>
    /// Досмотрщик вскрыл коробку и указывает, какой товар внутри. Кладовщик этого не знает:
    /// коробки приезжают закрытыми, поэтому при старте досмотра перечислены все позиции
    /// заявки как кандидаты, а после определения остаётся одна.
    /// </summary>
    public async Task<InspectionDto> IdentifyContentAsync(Guid inspectionId, IdentifyBoxContentRequest req, CancellationToken ct = default)
    {
        var ins = await inspections.GetFullAsync(inspectionId, ct) ?? throw AppException.NotFound("Досмотр");
        EnsureInProgress(ins);

        // Определять товар нужно до подтверждения позиций: иначе введённые количества
        // относились бы к строкам, которых в коробке нет.
        if (ins.Items.Any(i => i.IsApproved))
            throw AppException.Conflict("items_already_approved",
                "Позиции уже подтверждены. Товар в коробке нужно указать до подтверждения.");

        var box = await db.Boxes.FirstAsync(b => b.Id == ins.BoxId, ct);
        var line = await db.OrderLines.FirstOrDefaultAsync(l => l.Id == req.OrderLineId, ct)
                   ?? throw AppException.NotFound("Позиция заявки");

        var orderId = await db.Deliveries
            .Where(d => d.Id == box.DeliveryId)
            .Select(d => d.OrderId)
            .FirstAsync(ct);

        if (line.OrderId != orderId)
            throw AppException.Conflict("line_from_other_order", "Позиция относится к другой заявке");

        // Коробок по позиции не может быть больше, чем заявил клиент.
        // Считаем по всей заявке: позиция может приехать несколькими машинами.
        var alreadyBound = await db.Boxes.CountAsync(b => b.OrderLineId == req.OrderLineId && b.Id != box.Id, ct);
        if (alreadyBound >= line.CartonCount)
            throw AppException.Conflict("line_boxes_exceeded",
                $"По позиции {line.FactoryArticle} уже определено {alreadyBound} коробок из {line.CartonCount} заявленных");

        box.OrderLineId = line.Id;

        // В досмотре оставляем только определённую позицию.
        var extra = ins.Items.Where(i => i.OrderLineId != line.Id).ToList();
        db.InspectionItems.RemoveRange(extra);
        foreach (var e in extra) ins.Items.Remove(e);

        if (ins.Items.Count == 0)
        {
            ins.Items.Add(new InspectionItem
            {
                OrderLineId = line.Id,
                PlannedQuantity = line.UnitsPerCarton,
                ChestnyZnakRequired = line.RequiresChestnyZnak
            });
        }

        // Признак доп. упаковки теперь относится к конкретному товару, а не ко всей заявке.
        ins.ExtraPackagingRequired = line.RequiresExtraPackaging;

        db.BoxEvents.Add(new BoxEvent
        {
            BoxId = box.Id,
            Type = BoxEventType.ContentIdentified,
            UserId = currentUser.Id,
            PayloadJson = JsonSerializer.Serialize(new { orderLineId = line.Id, line.FactoryArticle })
        });

        await db.SaveChangesAsync(ct);

        var full = await inspections.GetFullAsync(inspectionId, ct);
        return Mapping.ToDto(full!);
    }

    /// <summary>Подтверждение строки: досмотрщик вводит фактическое количество.</summary>
    public async Task<InspectionDto> ApproveItemAsync(Guid inspectionId, Guid itemId, ApproveItemRequest req, CancellationToken ct = default)
    {
        var ins = await inspections.GetFullAsync(inspectionId, ct) ?? throw AppException.NotFound("Досмотр");
        EnsureInProgress(ins);

        var item = ins.Items.FirstOrDefault(i => i.Id == itemId) ?? throw AppException.NotFound("Строка досмотра");

        item.ActualQuantity = req.ActualQuantity;
        item.Comment = req.Comment;
        item.IsApproved = true;
        item.ApprovedAt = DateTimeOffset.UtcNow;

        await db.SaveChangesAsync(ct);
        return Mapping.ToDto(ins);
    }

    /// <summary>
    /// Отметка о нанесении кода Честного знака.
    /// ВОПРОС ОТКРЫТ: нужно ли сканировать каждый нанесённый код для подтверждения.
    /// Сейчас фиксируется только факт нанесения на позицию целиком.
    /// </summary>
    public async Task<InspectionDto> ApplyChestnyZnakAsync(Guid inspectionId, Guid itemId, ApplyChestnyZnakRequest req, CancellationToken ct = default)
    {
        var ins = await inspections.GetFullAsync(inspectionId, ct) ?? throw AppException.NotFound("Досмотр");
        EnsureInProgress(ins);

        var item = ins.Items.FirstOrDefault(i => i.Id == itemId) ?? throw AppException.NotFound("Строка досмотра");

        if (!item.ChestnyZnakRequired)
            throw AppException.Conflict("cz_not_required", "Для этой позиции маркировка Честным знаком не требуется");

        item.ChestnyZnakApplied = req.Applied;
        item.ChestnyZnakAppliedAt = req.Applied ? DateTimeOffset.UtcNow : null;

        db.BoxEvents.Add(new BoxEvent
        {
            BoxId = ins.BoxId,
            Type = BoxEventType.ChestnyZnakApplied,
            UserId = currentUser.Id,
            PayloadJson = JsonSerializer.Serialize(new { itemId, applied = req.Applied })
        });

        await db.SaveChangesAsync(ct);
        return Mapping.ToDto(ins);
    }

    public async Task<InspectionDto> AcknowledgeExtraPackagingAsync(Guid inspectionId, CancellationToken ct = default)
    {
        var ins = await inspections.GetFullAsync(inspectionId, ct) ?? throw AppException.NotFound("Досмотр");
        EnsureInProgress(ins);

        if (!ins.ExtraPackagingRequired)
            throw AppException.Conflict("packaging_not_required", "Доп. упаковка для этой коробки не требуется");

        ins.ExtraPackagingAcknowledged = true;
        await db.SaveChangesAsync(ct);
        return Mapping.ToDto(ins);
    }

    /// <summary>
    /// Завершение досмотра. Все строки должны быть подтверждены,
    /// а требуемая маркировка Честным знаком — нанесена.
    /// </summary>
    public async Task<InspectionDto> CompleteAsync(Guid inspectionId, CancellationToken ct = default)
    {
        var ins = await inspections.GetFullAsync(inspectionId, ct) ?? throw AppException.NotFound("Досмотр");
        EnsureInProgress(ins);

        if (ins.Items.Any(i => !i.IsApproved))
            throw AppException.Conflict("items_not_approved", "Не все позиции подтверждены");

        if (ins.Items.Any(i => i.ChestnyZnakRequired && !i.ChestnyZnakApplied))
            throw AppException.Conflict("cz_not_applied", "Не для всех позиций нанесён код Честного знака");

        if (ins.ExtraPackagingRequired && !ins.ExtraPackagingAcknowledged)
            throw AppException.Conflict("packaging_not_acknowledged", "Требуется подтвердить необходимость доп. упаковки");

        var hasDiscrepancy = ins.Items.Any(i => i.HasDiscrepancy);

        ins.Status = hasDiscrepancy ? InspectionStatus.CompletedWithDiscrepancy : InspectionStatus.Completed;
        ins.CompletedAt = DateTimeOffset.UtcNow;

        var box = await db.Boxes.FirstAsync(b => b.Id == ins.BoxId, ct);

        // У пула своё содержимое из нескольких коробок, к одной позиции он не сводится.
        if (box.Kind != BoxKind.Pool && box.OrderLineId is null)
            throw AppException.Conflict("box_not_identified",
                "Сначала укажите, какой товар в коробке");

        // Если по позиции нужна доп. упаковка, коробка уходит упаковщику — передача фиксируется,
        // а место на складе запрашивается уже после упаковки, в CompletePackagingAsync.
        // Остальным коробкам место запрашивается сразу: кладовщик отсканирует QR и увидит,
        // куда нести.
        if (ins.ExtraPackagingRequired)
        {
            box.Status = hasDiscrepancy ? BoxStatus.Discrepancy : BoxStatus.AwaitingPackaging;
            db.BoxEvents.Add(new BoxEvent
            {
                BoxId = box.Id,
                Type = BoxEventType.SentToPackaging,
                UserId = currentUser.Id,
                PayloadJson = JsonSerializer.Serialize(new { inspectionId = ins.Id })
            });
        }
        else
        {
            await AssignStorageLocationAsync(box, ct);
            // Расхождение важнее статуса размещения: по нему ещё нужно решение.
            box.Status = hasDiscrepancy ? BoxStatus.Discrepancy : BoxStatus.Placed;
        }

        // Автоматический акт по каждой разошедшейся позиции.
        foreach (var item in ins.Items.Where(i => i.HasDiscrepancy))
        {
            db.DiscrepancyReports.Add(new DiscrepancyReport
            {
                DeliveryId = box.DeliveryId,
                BoxId = box.Id,
                InspectionItemId = item.Id,
                Type = DiscrepancyType.QuantityMismatch,
                PlannedValue = item.PlannedQuantity,
                ActualValue = item.ActualQuantity,
                Description = item.Comment ?? "Расхождение по количеству выявлено при досмотре",
                ReportedByUserId = currentUser.Id
            });
        }

        db.BoxEvents.Add(new BoxEvent
        {
            BoxId = box.Id,
            Type = BoxEventType.InspectionCompleted,
            UserId = currentUser.Id,
            PayloadJson = JsonSerializer.Serialize(new { inspectionId = ins.Id, hasDiscrepancy })
        });

        await erp.EnqueueAsync(OutboxMessageType.InspectionCompleted, new
        {
            boxId = box.Id,
            markingCode = box.MarkingCode,
            hasDiscrepancy,
            items = ins.Items.Select(i => new
            {
                i.OrderLineId, i.PlannedQuantity, i.ActualQuantity, i.ChestnyZnakApplied
            })
        }, ct);

        await AdvanceDeliveryInspectedStatusAsync(box, ct);

        await db.SaveChangesAsync(ct);
        return Mapping.ToDto(ins);
    }

    /// <summary>
    /// Место на складе приходит от ERP. Запрашивается сразу после досмотра, чтобы кладовщик
    /// отсканировал QR и увидел, куда нести коробку. Статус выставляет вызывающий код.
    /// </summary>
    private async Task AssignStorageLocationAsync(Box box, CancellationToken ct)
    {
        var location = await erp.RequestStorageLocationAsync(box.Id, ct);
        box.StorageLocation = location;
        box.PlacedAt = DateTimeOffset.UtcNow;

        db.BoxEvents.Add(new BoxEvent
        {
            BoxId = box.Id,
            Type = BoxEventType.Placed,
            UserId = currentUser.Id,
            PayloadJson = JsonSerializer.Serialize(new { location })
        });
    }

    /// <summary>
    /// Поставка считается досмотренной автоматически, когда досмотрена последняя коробка.
    /// Пулы и отменённые коробки не учитываются: пул собирается уже после досмотра,
    /// а вложенные в него коробки досматривались по отдельности.
    /// </summary>
    private async Task AdvanceDeliveryInspectedStatusAsync(Box box, CancellationToken ct)
    {
        var delivery = await db.Deliveries.FirstOrDefaultAsync(d => d.Id == box.DeliveryId, ct);
        if (delivery is null || delivery.Status != DeliveryStatus.Inspecting) return;

        var pendingStatuses = new[]
        {
            BoxStatus.Planned, BoxStatus.Received, BoxStatus.Measured,
            BoxStatus.AwaitingInspection, BoxStatus.UnderInspection
        };

        var pending = await db.Boxes.CountAsync(b =>
            b.DeliveryId == box.DeliveryId &&
            b.Id != box.Id &&
            b.Kind == BoxKind.Single &&
            pendingStatuses.Contains(b.Status), ct);

        if (pending == 0) delivery.Status = DeliveryStatus.Inspected;
    }

    private void EnsureInProgress(Inspection ins)
    {
        if (ins.Status != InspectionStatus.InProgress)
            throw AppException.Conflict("inspection_closed", "Досмотр уже завершён");

        if (ins.InspectorUserId != currentUser.Id && currentUser.Role != UserRole.Admin)
            throw AppException.Forbidden("Досмотр ведёт другой сотрудник");
    }
}
