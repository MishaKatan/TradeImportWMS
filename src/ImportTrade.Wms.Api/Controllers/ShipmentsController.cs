using ImportTrade.Wms.Api.Common;
using ImportTrade.Wms.Api.Dtos;
using ImportTrade.Wms.Api.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace ImportTrade.Wms.Api.Controllers;

/// <summary>Отгрузка: погрузка, пломба, отправка.</summary>
[ApiController]
[Route("api/shipments")]
[Authorize(Roles = Roles.StorekeeperOrAdmin)]
public class ShipmentsController(IShipmentService shipments) : ControllerBase
{
    [HttpPost]
    public Task<ShipmentDto> Create(CreateShipmentRequest req, CancellationToken ct) => shipments.CreateAsync(req, ct);

    [HttpGet("{id:guid}")]
    public Task<ShipmentDto> Get(Guid id, CancellationToken ct) => shipments.GetAsync(id, ct);

    /// <summary>Сканирование коробки при погрузке в машину.</summary>
    [HttpPost("{id:guid}/load")]
    public Task<ShipmentDto> LoadBox(Guid id, LoadBoxRequest req, CancellationToken ct) =>
        shipments.LoadBoxAsync(id, req, ct);

    /// <summary>Опломбирование машины с записью номера пломбы.</summary>
    [HttpPost("{id:guid}/seal")]
    public Task<ShipmentDto> Seal(Guid id, SealShipmentRequest req, CancellationToken ct) =>
        shipments.SealAsync(id, req, ct);

    /// <summary>Отправка машины. Требуется фотография пломбы. В ERP уходит сообщение об отгрузке.</summary>
    [HttpPost("{id:guid}/depart")]
    public Task<ShipmentDto> Depart(Guid id, CancellationToken ct) => shipments.DepartAsync(id, ct);
}
