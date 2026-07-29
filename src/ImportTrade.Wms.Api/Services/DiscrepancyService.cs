using ImportTrade.Wms.Api.Common;
using ImportTrade.Wms.Api.Data;
using ImportTrade.Wms.Api.Domain.Entities;
using ImportTrade.Wms.Api.Domain.Enums;
using ImportTrade.Wms.Api.Dtos;
using ImportTrade.Wms.Api.Integration;
using Microsoft.EntityFrameworkCore;

namespace ImportTrade.Wms.Api.Services;

public interface IDiscrepancyService
{
    Task<DiscrepancyDto> ReportAsync(Guid deliveryId, ReportDiscrepancyRequest req, CancellationToken ct = default);
    Task<List<DiscrepancyDto>> ListAsync(Guid? deliveryId, DiscrepancyStatus? status, CancellationToken ct = default);
    Task<DiscrepancyDto> ResolveAsync(Guid id, string comment, bool accepted, CancellationToken ct = default);
}

public class DiscrepancyService(WmsDbContext db, ICurrentUser currentUser, IErpGateway erp) : IDiscrepancyService
{
    public async Task<DiscrepancyDto> ReportAsync(Guid deliveryId, ReportDiscrepancyRequest req, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(req.Description))
            throw AppException.Validation("Комментарий обязателен");

        var delivery = await db.Deliveries.FirstOrDefaultAsync(d => d.Id == deliveryId, ct)
                       ?? throw AppException.NotFound("Поставка");

        var report = new DiscrepancyReport
        {
            DeliveryId = delivery.Id,
            BoxId = req.BoxId,
            InspectionItemId = req.InspectionItemId,
            Type = req.Type,
            PlannedValue = req.PlannedValue,
            ActualValue = req.ActualValue,
            Description = req.Description,
            ReportedByUserId = currentUser.Id
        };

        db.DiscrepancyReports.Add(report);

        if (req.BoxId.HasValue)
        {
            db.BoxEvents.Add(new BoxEvent
            {
                BoxId = req.BoxId.Value,
                Type = BoxEventType.DiscrepancyReported,
                UserId = currentUser.Id,
                PayloadJson = System.Text.Json.JsonSerializer.Serialize(new { req.Type, req.Description })
            });
        }

        await erp.EnqueueAsync(OutboxMessageType.DiscrepancyReported, new
        {
            deliveryId, req.BoxId, type = req.Type.ToString(), req.PlannedValue, req.ActualValue, req.Description
        }, ct);

        await db.SaveChangesAsync(ct);
        return Mapping.ToDto(report);
    }

    public async Task<List<DiscrepancyDto>> ListAsync(Guid? deliveryId, DiscrepancyStatus? status, CancellationToken ct = default)
    {
        var q = db.DiscrepancyReports.Include(d => d.Photos).AsQueryable();
        if (deliveryId.HasValue) q = q.Where(d => d.DeliveryId == deliveryId.Value);
        if (status.HasValue) q = q.Where(d => d.Status == status.Value);

        var list = await q.OrderByDescending(d => d.ReportedAt).Take(500).ToListAsync(ct);
        return list.Select(Mapping.ToDto).ToList();
    }

    /// <summary>
    /// Решение по акту. Роль руководителя склада пока не наполнена,
    /// поэтому право решения временно у администратора.
    /// </summary>
    public async Task<DiscrepancyDto> ResolveAsync(Guid id, string comment, bool accepted, CancellationToken ct = default)
    {
        var report = await db.DiscrepancyReports.Include(d => d.Photos)
            .FirstOrDefaultAsync(d => d.Id == id, ct) ?? throw AppException.NotFound("Акт о несоответствии");

        if (report.Status != DiscrepancyStatus.Open)
            throw AppException.Conflict("already_resolved", "По акту уже принято решение");

        report.Status = accepted ? DiscrepancyStatus.Resolved : DiscrepancyStatus.Rejected;
        report.ResolutionComment = comment;
        report.ResolvedByUserId = currentUser.Id;
        report.ResolvedAt = DateTimeOffset.UtcNow;

        await db.SaveChangesAsync(ct);
        return Mapping.ToDto(report);
    }
}
