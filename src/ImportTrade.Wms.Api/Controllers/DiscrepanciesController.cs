using ImportTrade.Wms.Api.Common;
using ImportTrade.Wms.Api.Domain.Enums;
using ImportTrade.Wms.Api.Dtos;
using ImportTrade.Wms.Api.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace ImportTrade.Wms.Api.Controllers;

[ApiController]
[Route("api/discrepancies")]
[Authorize]
public class DiscrepanciesController(IDiscrepancyService discrepancies) : ControllerBase
{
    [HttpGet]
    [Authorize(Roles = Roles.AnyWarehouse)]
    public Task<List<DiscrepancyDto>> List([FromQuery] Guid? deliveryId, [FromQuery] DiscrepancyStatus? status,
        CancellationToken ct) => discrepancies.ListAsync(deliveryId, status, ct);

    /// <summary>
    /// Решение по акту. Роль руководителя склада не наполнена,
    /// поэтому право временно закреплено за администратором.
    /// </summary>
    [HttpPost("{id:guid}/resolve")]
    [Authorize(Roles = Roles.Admin)]
    public Task<DiscrepancyDto> Resolve(Guid id, [FromBody] ResolveRequest req, CancellationToken ct) =>
        discrepancies.ResolveAsync(id, req.Comment, req.Accepted, ct);

    public record ResolveRequest(string Comment, bool Accepted);
}
