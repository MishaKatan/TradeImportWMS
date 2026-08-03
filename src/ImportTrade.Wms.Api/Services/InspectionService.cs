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

        // Если по позиции нужна доп. упаковка, коробка уходит упаковщику — передача фиксируется.
        // Место на складе запрашивается уже после упаковки, в CompletePackagingAsync.
        if (hasDiscrepancy)
        {
            box.Status = BoxStatus.Discrepancy;
        }
        else if (ins.ExtraPackagingRequired)
        {
            box.Status = BoxStatus.AwaitingPackaging;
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
            box.Status = BoxStatus.Inspected;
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

        await db.SaveChangesAsync(ct);
        return Mapping.ToDto(ins);
    }

    private void EnsureInProgress(Inspection ins)
    {
        if (ins.Status != InspectionStatus.InProgress)
            throw AppException.Conflict("inspection_closed", "Досмотр уже завершён");

        if (ins.InspectorUserId != currentUser.Id && currentUser.Role != UserRole.Admin)
            throw AppException.Forbidden("Досмотр ведёт другой сотрудник");
    }
}
