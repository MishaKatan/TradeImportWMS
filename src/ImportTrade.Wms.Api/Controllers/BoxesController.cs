using ImportTrade.Wms.Api.Common;
using ImportTrade.Wms.Api.Dtos;
using ImportTrade.Wms.Api.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace ImportTrade.Wms.Api.Controllers;

[ApiController]
[Route("api/boxes")]
[Authorize]
public class BoxesController(IBoxService boxes) : ControllerBase
{
    /// <summary>
    /// Список коробок с фильтрами. Основа рабочих экранов: задание упаковщику —
    /// <c>?status=AwaitingPackaging</c>, задание погрузчику — <c>?deliveryId=..&amp;status=Placed</c>,
    /// экран маркировки — <c>?deliveryId=..&amp;marked=false</c>.
    /// </summary>
    [HttpGet]
    [Authorize(Roles = Roles.AnyWarehouse)]
    public Task<List<BoxListItemDto>> List([FromQuery] BoxFilter filter, CancellationToken ct) =>
        boxes.ListAsync(filter, ct);

    [HttpGet("{id:guid}")]
    [Authorize(Roles = Roles.AnyWarehouse)]
    public Task<BoxDetailDto> Get(Guid id, CancellationToken ct) => boxes.GetAsync(id, ct);

    /// <summary>
    /// Поиск коробки по отсканированному QR. Точка входа для всех операций со сканером.
    /// <c>resolvePool=true</c> вернёт пул, если отсканирован код вложенной коробки —
    /// при погрузке едет пул целиком.
    /// </summary>
    [HttpGet("by-code/{code}")]
    [Authorize(Roles = Roles.AnyWarehouse)]
    public Task<BoxDetailDto> GetByCode(string code, [FromQuery] bool resolvePool, CancellationToken ct) =>
        boxes.GetByMarkingCodeAsync(code, resolvePool, ct);

    /// <summary>Наклейка этикетки: присвоение кода из внешней системы маркировки.</summary>
    [HttpPost("{id:guid}/marking")]
    [Authorize(Roles = Roles.StorekeeperOrAdmin)]
    public async Task<IActionResult> AssignMarking(Guid id, AssignMarkingRequest req, CancellationToken ct)
    {
        await boxes.AssignMarkingAsync(id, req, ct);
        return NoContent();
    }

    /// <summary>
    /// Перевыпуск QR. Коробка остаётся прежней, меняется только этикетка.
    /// Зона упаковщика: код перевыпускается после переупаковки.
    /// </summary>
    [HttpPost("{id:guid}/marking/reissue")]
    [Authorize(Roles = Roles.PackerOrAdmin)]
    public async Task<IActionResult> ReissueMarking(Guid id, ReissueMarkingRequest req, CancellationToken ct)
    {
        await boxes.ReissueMarkingAsync(id, req, ct);
        return NoContent();
    }

    /// <summary>Обмер коробки. Объём рассчитывается автоматически.</summary>
    [HttpPost("{id:guid}/dimensions")]
    [Authorize(Roles = Roles.StorekeeperOrAdmin)]
    public async Task<IActionResult> SetDimensions(Guid id, SetDimensionsRequest req, CancellationToken ct)
    {
        await boxes.SetDimensionsAsync(id, req, ct);
        return NoContent();
    }

    /// <summary>Запрос места на складе у ERP.</summary>
    [HttpPost("{id:guid}/request-location")]
    [Authorize(Roles = Roles.AnyWarehouse)]
    public async Task<IActionResult> RequestLocation(Guid id, CancellationToken ct)
    {
        await boxes.RequestStorageLocationAsync(id, ct);
        return NoContent();
    }

    /// <summary>
    /// Передача коробки упаковщику на доп. упаковку. При завершении досмотра, где доп. упаковка
    /// требуется, передача фиксируется автоматически — этот вызов нужен для остальных случаев.
    /// </summary>
    [HttpPost("{id:guid}/send-to-packaging")]
    [Authorize(Roles = Roles.InspectorOrAdmin)]
    public async Task<IActionResult> SendToPackaging(Guid id, CancellationToken ct)
    {
        await boxes.SendToPackagingAsync(id, ct);
        return NoContent();
    }

    /// <summary>
    /// Упаковщик закончил доп. упаковку. Место на складе запрашивается у ERP здесь же.
    /// </summary>
    [HttpPost("{id:guid}/packaging-complete")]
    [Authorize(Roles = Roles.PackerOrAdmin)]
    public async Task<IActionResult> CompletePackaging(Guid id, CancellationToken ct)
    {
        await boxes.CompletePackagingAsync(id, ct);
        return NoContent();
    }

    /// <summary>Объединение коробок в пул после переупаковки. Зона упаковщика.</summary>
    [HttpPost("pools")]
    [Authorize(Roles = Roles.PackerOrAdmin)]
    public async Task<IActionResult> CreatePool(CreatePoolRequest req, CancellationToken ct)
    {
        var id = await boxes.CreatePoolAsync(req, ct);
        return CreatedAtAction(nameof(Get), new { id }, new { id });
    }

    [HttpPost("pools/{id:guid}/dissolve")]
    [Authorize(Roles = Roles.PackerOrAdmin)]
    public async Task<IActionResult> DissolvePool(Guid id, CancellationToken ct)
    {
        await boxes.DissolvePoolAsync(id, ct);
        return NoContent();
    }

    /// <summary>
    /// Изъятие одной коробки из пула. Остальные остаются в пуле; если изъяли последнюю,
    /// пул закрывается.
    /// </summary>
    [HttpPost("{id:guid}/remove-from-pool")]
    [Authorize(Roles = Roles.PackerOrAdmin)]
    public async Task<IActionResult> RemoveFromPool(Guid id, CancellationToken ct)
    {
        await boxes.RemoveFromPoolAsync(id, ct);
        return NoContent();
    }
}
