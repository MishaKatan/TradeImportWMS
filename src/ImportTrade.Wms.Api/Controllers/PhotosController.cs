using ImportTrade.Wms.Api.Common;
using ImportTrade.Wms.Api.Domain.Enums;
using ImportTrade.Wms.Api.Dtos;
using ImportTrade.Wms.Api.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace ImportTrade.Wms.Api.Controllers;

[ApiController]
[Route("api/photos")]
[Authorize(Roles = Roles.AnyWarehouse)]
public class PhotosController(IPhotoService photos) : ControllerBase
{
    /// <summary>Загрузка фотографии с привязкой к коробке, позиции досмотра, акту или отгрузке.</summary>
    [HttpPost]
    [RequestSizeLimit(20 * 1024 * 1024)]
    public Task<PhotoDto> Upload(
        [FromForm] PhotoKind kind,
        IFormFile file,
        [FromForm] Guid? boxId,
        [FromForm] Guid? inspectionItemId,
        [FromForm] Guid? discrepancyReportId,
        [FromForm] Guid? shipmentId,
        CancellationToken ct) =>
        photos.UploadAsync(kind, file, boxId, inspectionItemId, discrepancyReportId, shipmentId, ct);

    [HttpGet("{id:guid}")]
    public async Task<IActionResult> Download(Guid id, CancellationToken ct)
    {
        var (content, contentType, fileName) = await photos.DownloadAsync(id, ct);
        return File(content, contentType, fileName);
    }
}
