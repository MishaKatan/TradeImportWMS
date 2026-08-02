using System.Text.Json;
using ImportTrade.Wms.Api.Common;
using ImportTrade.Wms.Api.Data;
using ImportTrade.Wms.Api.Domain.Entities;
using ImportTrade.Wms.Api.Dtos;
using ImportTrade.Wms.Api.Repositories;
using Microsoft.EntityFrameworkCore;

namespace ImportTrade.Wms.Api.Services;

public interface IOrderIntakeService
{
    Task<Guid> HandleErpWebhookAsync(ErpOrderWebhookRequest req, CancellationToken ct = default);
}

/// <summary>
/// Приём заявки из ERP. Идемпотентен по ErpOrderId: повторная доставка того же вебхука
/// обновляет строки заявки, а не создаёт дубль.
/// </summary>
public class OrderIntakeService(WmsDbContext db, IOrderRepository orders) : IOrderIntakeService
{
    public async Task<Guid> HandleErpWebhookAsync(ErpOrderWebhookRequest req, CancellationToken ct = default)
    {
        if (req.Lines.Count == 0)
            throw AppException.Validation("Заявка не содержит ни одной строки");

        // Журнал входящих сообщений — след для разбора спорных ситуаций с ERP.
        var alreadySeen = await db.InboxMessages
            .AnyAsync(m => m.Source == "erp" && m.ExternalId == req.ErpOrderId, ct);

        if (!alreadySeen)
        {
            db.InboxMessages.Add(new InboxMessage
            {
                ExternalId = req.ErpOrderId,
                Type = "order.upserted",
                PayloadJson = JsonSerializer.Serialize(req),
                ProcessedAt = DateTimeOffset.UtcNow
            });
        }

        var order = await orders.GetByErpIdAsync(req.ErpOrderId, ct);

        if (order is null)
        {
            order = new Order { ErpOrderId = req.ErpOrderId, ClientName = req.ClientName };
            db.Orders.Add(order);
        }
        else
        {
            order.ClientName = req.ClientName;
            await RemoveVanishedLinesAsync(order, req, ct);
        }

        order.ShipmentDate = req.ShipmentDate;
        order.OriginCity = req.OriginCity;

        foreach (var line in req.Lines)
        {
            var key = LineKey(line.ErpLineId, line.FactoryArticle);
            var existing = order.Lines.FirstOrDefault(l => LineKey(l.ErpLineId, l.FactoryArticle) == key);

            if (existing is null)
            {
                existing = new OrderLine { ErpLineId = line.ErpLineId, FactoryArticle = line.FactoryArticle };
                order.Lines.Add(existing);
            }

            existing.ErpLineId = line.ErpLineId;
            existing.FactoryArticle = line.FactoryArticle;
            existing.ShippingMark = line.ShippingMark;
            existing.ProductName = line.ProductName;
            existing.ProductNameRu = line.ProductNameRu;
            existing.PhotoUrl = line.PhotoUrl;
            existing.CartonCount = line.CartonCount;
            existing.UnitsPerCarton = line.UnitsPerCarton;
            existing.CartonLengthCm = line.CartonLengthCm;
            existing.CartonWidthCm = line.CartonWidthCm;
            existing.CartonHeightCm = line.CartonHeightCm;
            existing.CartonGrossWeightKg = line.CartonGrossWeightKg;
            existing.Material = line.Material;
            existing.SpecialNote = line.SpecialNote;
            existing.TnVedCode = line.TnVedCode;
            existing.RequiresChestnyZnak = line.RequiresChestnyZnak;
            existing.RequiresExtraPackaging = line.RequiresExtraPackaging;
        }

        await db.SaveChangesAsync(ct);
        return order.Id;
    }

    /// <summary>
    /// Ключ позиции при повторной выгрузке: собственный идентификатор ERP, если он есть,
    /// иначе заводской артикул. Отгрузочная маркировка ключом быть не может — в разобранной
    /// заявке она пуста у 42 строк из 134.
    /// ВОПРОС ОТКРЫТ: подтвердить у заказчика, что именно ERP считает ключом строки.
    /// </summary>
    private static string LineKey(string? erpLineId, string factoryArticle) =>
        string.IsNullOrWhiteSpace(erpLineId) ? $"art:{factoryArticle}" : $"erp:{erpLineId}";

    /// <summary>
    /// Позиции, пропавшие из новой выгрузки, убираем — но только те, по которым ещё не начата
    /// работа: на строку заявки ссылаются карточки коробок и строки досмотра.
    /// </summary>
    private async Task RemoveVanishedLinesAsync(Order order, ErpOrderWebhookRequest req, CancellationToken ct)
    {
        var incoming = req.Lines.Select(l => LineKey(l.ErpLineId, l.FactoryArticle)).ToHashSet();

        var vanished = order.Lines
            .Where(l => !incoming.Contains(LineKey(l.ErpLineId, l.FactoryArticle)))
            .Select(l => l.Id)
            .ToList();

        if (vanished.Count == 0) return;

        var usedByBoxes = await db.Boxes
            .Where(b => b.OrderLineId.HasValue && vanished.Contains(b.OrderLineId.Value))
            .Select(b => b.OrderLineId!.Value)
            .ToListAsync(ct);

        var usedByInspections = await db.InspectionItems
            .Where(i => vanished.Contains(i.OrderLineId))
            .Select(i => i.OrderLineId)
            .ToListAsync(ct);

        var inUse = usedByBoxes.Concat(usedByInspections).ToHashSet();

        db.OrderLines.RemoveRange(order.Lines.Where(l => vanished.Contains(l.Id) && !inUse.Contains(l.Id)));
    }
}
