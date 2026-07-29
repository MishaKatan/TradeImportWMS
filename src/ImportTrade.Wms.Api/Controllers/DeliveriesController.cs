using ImportTrade.Wms.Api.Common;
using ImportTrade.Wms.Api.Domain.Enums;
using ImportTrade.Wms.Api.Dtos;
using ImportTrade.Wms.Api.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace ImportTrade.Wms.Api.Controllers;

/// <summary>Поставки (акты). Основной рабочий экран кладовщика.</summary>
[ApiController]
[Route("api/deliveries")]
[Authorize]
public class DeliveriesController(IDeliveryService deliveries, IDiscrepancyService discrepancies) : ControllerBase
{
    /// <summary>Список актов в работе, в порядке очереди.</summary>
    [HttpGet]
    [Authorize(Roles = Roles.AnyWarehouse)]
    public Task<List<DeliveryListItemDto>> List(CancellationToken ct) => deliveries.ListOpenAsync(ct);

    [HttpGet("{id:guid}")]
    [Authorize(Roles = Roles.AnyWarehouse)]
    public Task<DeliveryDetailDto> Get(Guid id, CancellationToken ct) => deliveries.GetAsync(id, ct);

    /// <summary>Создание акта под прибывшую машину. Одна машина — один акт.</summary>
    [HttpPost]
    [Authorize(Roles = Roles.StorekeeperOrAdmin)]
    public async Task<IActionResult> Create(CreateDeliveryRequest req, CancellationToken ct)
    {
        var id = await deliveries.CreateAsync(req, ct);
        return CreatedAtAction(nameof(Get), new { id }, new { id });
    }

    /// <summary>Взять акт в работу: проверяется очерёдность и захватывается блокировка.</summary>
    [HttpPost("{id:guid}/open")]
    [Authorize(Roles = Roles.StorekeeperOrAdmin)]
    public async Task<IActionResult> Open(Guid id, CancellationToken ct)
    {
        await deliveries.OpenForWorkAsync(id, ct);
        return NoContent();
    }

    [HttpPost("{id:guid}/release")]
    [Authorize(Roles = Roles.StorekeeperOrAdmin)]
    public async Task<IActionResult> Release(Guid id, CancellationToken ct)
    {
        await deliveries.ReleaseAsync(id, ct);
        return NoContent();
    }

    /// <summary>
    /// Закрытие акта по фактическим местам и суммарному весу.
    /// После успешного вызова водителя можно отпускать.
    /// </summary>
    [HttpPost("{id:guid}/close-receiving")]
    [Authorize(Roles = Roles.StorekeeperOrAdmin)]
    public async Task<IActionResult> CloseReceiving(Guid id, CloseReceivingRequest req, CancellationToken ct)
    {
        await deliveries.CloseReceivingAsync(id, req, ct);
        return NoContent();
    }

    [HttpGet("{id:guid}/discrepancies")]
    [Authorize(Roles = Roles.AnyWarehouse)]
    public Task<List<DiscrepancyDto>> Discrepancies(Guid id, [FromQuery] DiscrepancyStatus? status, CancellationToken ct) =>
        discrepancies.ListAsync(id, status, ct);

    /// <summary>Составление акта о несоответствии.</summary>
    [HttpPost("{id:guid}/discrepancies")]
    [Authorize(Roles = Roles.AnyWarehouse)]
    public Task<DiscrepancyDto> ReportDiscrepancy(Guid id, ReportDiscrepancyRequest req, CancellationToken ct) =>
        discrepancies.ReportAsync(id, req, ct);
}
