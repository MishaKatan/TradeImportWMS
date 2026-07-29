using ImportTrade.Wms.Api.Common;
using ImportTrade.Wms.Api.Data;
using ImportTrade.Wms.Api.Domain.Entities;
using ImportTrade.Wms.Api.Domain.Enums;
using ImportTrade.Wms.Api.Dtos;
using ImportTrade.Wms.Api.Storage;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace ImportTrade.Wms.Api.Services;

public interface IPhotoService
{
    Task<PhotoDto> UploadAsync(PhotoKind kind, IFormFile file, Guid? boxId, Guid? inspectionItemId,
        Guid? discrepancyReportId, Guid? shipmentId, CancellationToken ct = default);
    Task<(Stream Content, string ContentType, string FileName)> DownloadAsync(Guid id, CancellationToken ct = default);
}

public class PhotoService(WmsDbContext db, IPhotoStorage storage, ICurrentUser currentUser,
    IOptions<StorageOptions> options) : IPhotoService
{
    private readonly StorageOptions _opt = options.Value;

    public async Task<PhotoDto> UploadAsync(PhotoKind kind, IFormFile file, Guid? boxId, Guid? inspectionItemId,
        Guid? discrepancyReportId, Guid? shipmentId, CancellationToken ct = default)
    {
        if (file.Length == 0) throw AppException.Validation("Файл пуст");
        if (file.Length > _opt.MaxPhotoSizeBytes)
            throw new AppException("payload_too_large",
                $"Файл больше допустимого размера {_opt.MaxPhotoSizeBytes / 1024 / 1024} МБ", 413);

        if (boxId is null && inspectionItemId is null && discrepancyReportId is null && shipmentId is null)
            throw AppException.Validation("Фотография должна быть привязана к объекту");

        await using var stream = file.OpenReadStream();
        var relativePath = await storage.SaveAsync(stream, file.FileName, ct);

        var photo = new Photo
        {
            Kind = kind,
            RelativePath = relativePath,
            OriginalFileName = file.FileName,
            ContentType = file.ContentType,
            SizeBytes = file.Length,
            UploadedByUserId = currentUser.Id,
            BoxId = boxId,
            InspectionItemId = inspectionItemId,
            DiscrepancyReportId = discrepancyReportId,
            ShipmentId = shipmentId
        };

        db.Photos.Add(photo);
        await db.SaveChangesAsync(ct);

        return new PhotoDto(photo.Id, photo.Kind.ToString(), photo.OriginalFileName, photo.SizeBytes, photo.UploadedAt);
    }

    public async Task<(Stream, string, string)> DownloadAsync(Guid id, CancellationToken ct = default)
    {
        var photo = await db.Photos.FirstOrDefaultAsync(p => p.Id == id, ct) ?? throw AppException.NotFound("Фотография");
        var stream = await storage.OpenAsync(photo.RelativePath, ct);
        return (stream, photo.ContentType, photo.OriginalFileName);
    }
}
