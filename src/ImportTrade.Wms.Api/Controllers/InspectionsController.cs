using ImportTrade.Wms.Api.Common;
using ImportTrade.Wms.Api.Dtos;
using ImportTrade.Wms.Api.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace ImportTrade.Wms.Api.Controllers;

/// <summary>Досмотр. Рабочий процесс досмотрщика от сканирования QR до завершения.</summary>
[ApiController]
[Route("api/inspections")]
[Authorize(Roles = Roles.InspectorOrAdmin)]
public class InspectionsController(IInspectionService inspections) : ControllerBase
{
    /// <summary>Сканирование QR: открывается план по коробке со списком позиций для подтверждения.</summary>
    [HttpPost("start")]
    public Task<InspectionDto> Start(StartInspectionRequest req, CancellationToken ct) => inspections.StartAsync(req, ct);

    [HttpGet("{id:guid}")]
    public Task<InspectionDto> Get(Guid id, CancellationToken ct) => inspections.GetAsync(id, ct);

    /// <summary>
    /// Определение товара в коробке. Кладовщик содержимое не знает — коробки приходят закрытыми,
    /// поэтому при старте перечислены все позиции заявки, а досмотрщик после вскрытия
    /// указывает нужную. Вызывается до подтверждения позиций.
    /// </summary>
    [HttpPost("{id:guid}/identify")]
    public Task<InspectionDto> Identify(Guid id, IdentifyBoxContentRequest req, CancellationToken ct) =>
        inspections.IdentifyContentAsync(id, req, ct);

    /// <summary>Подтверждение позиции: ввод фактического количества штук.</summary>
    [HttpPost("{id:guid}/items/{itemId:guid}/approve")]
    public Task<InspectionDto> ApproveItem(Guid id, Guid itemId, ApproveItemRequest req, CancellationToken ct) =>
        inspections.ApproveItemAsync(id, itemId, req, ct);

    /// <summary>Отметка о нанесении кода Честного знака.</summary>
    [HttpPost("{id:guid}/items/{itemId:guid}/chestny-znak")]
    public Task<InspectionDto> ApplyChestnyZnak(Guid id, Guid itemId, ApplyChestnyZnakRequest req, CancellationToken ct) =>
        inspections.ApplyChestnyZnakAsync(id, itemId, req, ct);

    /// <summary>Подтверждение того, что сообщение о необходимости доп. упаковки получено.</summary>
    [HttpPost("{id:guid}/acknowledge-packaging")]
    public Task<InspectionDto> AcknowledgePackaging(Guid id, CancellationToken ct) =>
        inspections.AcknowledgeExtraPackagingAsync(id, ct);

    /// <summary>Завершение досмотра. Расхождения превращаются в акты автоматически.</summary>
    [HttpPost("{id:guid}/complete")]
    public Task<InspectionDto> Complete(Guid id, CancellationToken ct) => inspections.CompleteAsync(id, ct);
}
