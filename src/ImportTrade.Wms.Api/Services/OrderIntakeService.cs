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
            // Строки, по которым уже начата работа, не трогаем — просто пересобираем справочную часть.
            db.OrderLines.RemoveRange(order.Lines.Where(l => l.ErpLineId is not null &&
                req.Lines.All(rl => rl.ErpLineId != l.ErpLineId)));
        }

        foreach (var line in req.Lines)
        {
            var existing = line.ErpLineId is null
                ? null
                : order.Lines.FirstOrDefault(l => l.ErpLineId == line.ErpLineId);

            if (existing is null)
            {
                order.Lines.Add(new OrderLine
                {
                    ErpLineId = line.ErpLineId,
                    ProductName = line.ProductName,
                    PhotoUrl = line.PhotoUrl,
                    PlannedBoxCount = line.PlannedBoxCount,
                    UnitsPerBox = line.UnitsPerBox,
                    TnVedCode = line.TnVedCode,
                    RequiresChestnyZnak = line.RequiresChestnyZnak,
                    RequiresExtraPackaging = line.RequiresExtraPackaging
                });
            }
            else
            {
                existing.ProductName = line.ProductName;
                existing.PhotoUrl = line.PhotoUrl;
                existing.PlannedBoxCount = line.PlannedBoxCount;
                existing.UnitsPerBox = line.UnitsPerBox;
                existing.TnVedCode = line.TnVedCode;
                existing.RequiresChestnyZnak = line.RequiresChestnyZnak;
                existing.RequiresExtraPackaging = line.RequiresExtraPackaging;
            }
        }

        await db.SaveChangesAsync(ct);
        return order.Id;
    }
}
