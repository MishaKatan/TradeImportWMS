using ImportTrade.Wms.Api.Data;
using ImportTrade.Wms.Api.Domain.Entities;
using ImportTrade.Wms.Api.Domain.Enums;
using Microsoft.EntityFrameworkCore;

namespace ImportTrade.Wms.Api.Repositories;

// Репозитории намеренно тонкие. DbContext сам по себе является Unit of Work,
// поэтому оборачивать его целиком смысла нет: здесь собраны только те запросы,
// которые повторяются в нескольких сервисах и выигрывают от единого места.

public interface IOrderRepository
{
    Task<Order?> GetByErpIdAsync(string erpOrderId, CancellationToken ct = default);
    Task<Order?> GetWithLinesAsync(Guid id, CancellationToken ct = default);
}

public class OrderRepository(WmsDbContext db) : IOrderRepository
{
    public Task<Order?> GetByErpIdAsync(string erpOrderId, CancellationToken ct = default) =>
        db.Orders.Include(o => o.Lines).FirstOrDefaultAsync(o => o.ErpOrderId == erpOrderId, ct);

    public Task<Order?> GetWithLinesAsync(Guid id, CancellationToken ct = default) =>
        db.Orders.Include(o => o.Lines).FirstOrDefaultAsync(o => o.Id == id, ct);
}

public interface IDeliveryRepository
{
    Task<Delivery?> GetAsync(Guid id, CancellationToken ct = default);
    Task<Delivery?> GetWithBoxesAsync(Guid id, CancellationToken ct = default);
    Task<List<Delivery>> ListOpenAsync(CancellationToken ct = default);
    Task<Delivery?> GetEarliestOpenAsync(Guid orderId, CancellationToken ct = default);
    Task<int> NextSequenceNumberAsync(Guid orderId, CancellationToken ct = default);
}

public class DeliveryRepository(WmsDbContext db) : IDeliveryRepository
{
    private static readonly DeliveryStatus[] OpenStatuses =
    [
        DeliveryStatus.AwaitingArrival, DeliveryStatus.Receiving, DeliveryStatus.Received,
        DeliveryStatus.Measuring, DeliveryStatus.Measured, DeliveryStatus.Inspecting
    ];

    public Task<Delivery?> GetAsync(Guid id, CancellationToken ct = default) =>
        db.Deliveries.Include(d => d.Order).FirstOrDefaultAsync(d => d.Id == id, ct);

    public Task<Delivery?> GetWithBoxesAsync(Guid id, CancellationToken ct = default) =>
        db.Deliveries
            .Include(d => d.Order).ThenInclude(o => o.Lines)
            .Include(d => d.Boxes).ThenInclude(b => b.OrderLine)
            .FirstOrDefaultAsync(d => d.Id == id, ct);

    public Task<List<Delivery>> ListOpenAsync(CancellationToken ct = default) =>
        db.Deliveries.Include(d => d.Order)
            .Where(d => OpenStatuses.Contains(d.Status))
            .OrderBy(d => d.Order.ReceivedFromErpAt).ThenBy(d => d.SequenceNumber)
            .ToListAsync(ct);

    public Task<Delivery?> GetEarliestOpenAsync(Guid orderId, CancellationToken ct = default) =>
        db.Deliveries
            .Where(d => d.OrderId == orderId && OpenStatuses.Contains(d.Status))
            .OrderBy(d => d.SequenceNumber)
            .FirstOrDefaultAsync(ct);

    public async Task<int> NextSequenceNumberAsync(Guid orderId, CancellationToken ct = default)
    {
        var max = await db.Deliveries.Where(d => d.OrderId == orderId)
            .Select(d => (int?)d.SequenceNumber).MaxAsync(ct);
        return (max ?? 0) + 1;
    }
}

public interface IBoxRepository
{
    Task<Box?> GetAsync(Guid id, CancellationToken ct = default);
    Task<Box?> GetByMarkingCodeAsync(string code, CancellationToken ct = default);
    Task<Box?> GetFullAsync(Guid id, CancellationToken ct = default);
    Task<bool> MarkingCodeExistsAsync(string code, CancellationToken ct = default);
}

public class BoxRepository(WmsDbContext db) : IBoxRepository
{
    public Task<Box?> GetAsync(Guid id, CancellationToken ct = default) =>
        db.Boxes.FirstOrDefaultAsync(x => x.Id == id, ct);

    public Task<Box?> GetByMarkingCodeAsync(string code, CancellationToken ct = default) =>
        db.Boxes
            .Include(x => x.Delivery).ThenInclude(d => d.Order).ThenInclude(o => o.Lines)
            .Include(x => x.OrderLine)
            .FirstOrDefaultAsync(x => x.MarkingCode == code, ct);

    public Task<Box?> GetFullAsync(Guid id, CancellationToken ct = default) =>
        db.Boxes
            .Include(x => x.Delivery).ThenInclude(d => d.Order).ThenInclude(o => o.Lines)
            .Include(x => x.OrderLine)
            .Include(x => x.Markings)
            .Include(x => x.ChildBoxes)
            .Include(x => x.Photos)
            .FirstOrDefaultAsync(x => x.Id == id, ct);

    public Task<bool> MarkingCodeExistsAsync(string code, CancellationToken ct = default) =>
        db.Boxes.AnyAsync(x => x.MarkingCode == code, ct);
}

public interface IInspectionRepository
{
    Task<Inspection?> GetFullAsync(Guid id, CancellationToken ct = default);
    Task<Inspection?> GetActiveByBoxAsync(Guid boxId, CancellationToken ct = default);
}

public class InspectionRepository(WmsDbContext db) : IInspectionRepository
{
    public Task<Inspection?> GetFullAsync(Guid id, CancellationToken ct = default) =>
        db.Inspections
            .Include(i => i.Box)
            .Include(i => i.Items).ThenInclude(it => it.OrderLine)
            .FirstOrDefaultAsync(i => i.Id == id, ct);

    public Task<Inspection?> GetActiveByBoxAsync(Guid boxId, CancellationToken ct = default) =>
        db.Inspections
            .Include(i => i.Items).ThenInclude(it => it.OrderLine)
            .FirstOrDefaultAsync(i => i.BoxId == boxId && i.Status == InspectionStatus.InProgress, ct);
}

public interface IShipmentRepository
{
    Task<Shipment?> GetFullAsync(Guid id, CancellationToken ct = default);
}

public class ShipmentRepository(WmsDbContext db) : IShipmentRepository
{
    public Task<Shipment?> GetFullAsync(Guid id, CancellationToken ct = default) =>
        db.Shipments
            .Include(s => s.Boxes).ThenInclude(sb => sb.Box)
            .Include(s => s.Photos)
            .FirstOrDefaultAsync(s => s.Id == id, ct);
}
